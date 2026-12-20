using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Text;

namespace R8C.Core;

public interface IEcuTransport : IAsyncDisposable
{
    bool IsConnected { get; }
    string Name { get; }
    Task ConnectAsync(CancellationToken ct = default);
    Task DisconnectAsync();
    Task PurgeAsync();
    Task SetBreakAsync(bool enabled);
    Task<int> SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default);
    Task<byte[]> ReceiveAsync(int maxBytes, int timeoutMs, CancellationToken ct = default);
}

public sealed class SerialKLineTransport : IEcuTransport
{
    private readonly SerialPort _port;
    public SerialKLineTransport(string portName, int baudRate = 10400)
    {
        _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
        { ReadTimeout = 1000, WriteTimeout = 1000, DtrEnable = false, RtsEnable = false };
    }
    public bool IsConnected => _port.IsOpen;
    public string Name => $"K-Line Serial ({_port.PortName})";
    public Task ConnectAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!_port.IsOpen) _port.Open();
        return Task.CompletedTask;
    }
    public Task DisconnectAsync()
    {
        if (_port.IsOpen) _port.Close();
        return Task.CompletedTask;
    }
    public Task PurgeAsync() { if (_port.IsOpen) _port.DiscardInBuffer(); return Task.CompletedTask; }
    public Task SetBreakAsync(bool enabled) { if (_port.IsOpen) _port.BreakState = enabled; return Task.CompletedTask; }
    public async Task<int> SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
    {
        if (!_port.IsOpen) throw new InvalidOperationException("COM port is not connected.");
        await _port.BaseStream.WriteAsync(data, ct);
        await _port.BaseStream.FlushAsync(ct);
        return data.Length;
    }
    public async Task<byte[]> ReceiveAsync(int maxBytes, int timeoutMs, CancellationToken ct = default)
    {
        if (!_port.IsOpen) throw new InvalidOperationException("COM port is not connected.");
        if (maxBytes < 1) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);
        var buffer = new byte[maxBytes];
        var count = 0;
        try
        {
            while (count < maxBytes)
            {
                var n = await _port.BaseStream.ReadAsync(buffer.AsMemory(count, maxBytes-count), timeout.Token);
                if (n == 0) break;
                count += n;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        return buffer[..count];
    }
    public ValueTask DisposeAsync() { _port.Dispose(); return ValueTask.CompletedTask; }
}


/// <summary>
/// SAE J2534 PassThru transport. Loads the vendor DLL (e.g. Tactrix OpenPort
/// J2534 driver) and uses ISO9141/K-Line framing. The ECU-specific Honda
/// message/checksum layer remains in HondaFlashEngine.
/// </summary>
public sealed class J2534Transport : IEcuTransport
{
    // OpenPort's supplied link.mjs opens channel 4 as ISO14230 with
    // K_LINE_ONLY | NO_CHECKSUM, then falls back to NO_CHECKSUM alone.
    private const uint ProtocolIso14230 = 4;
    private const uint ConnectFlagsKLineNoChecksum = 0x1200;
    private const uint ConnectFlagsNoChecksum = 0x0200;
    private const uint IoctlSetConfig = 0x02;
    private const uint ConfigLoopback = 0x03;
    private const uint StatusNoError = 0;
    private const uint StatusTimeout = 0x09;
    private const uint TxFlags = 0;

    private readonly string _dllPath;
    private IntPtr _dll, _device = IntPtr.Zero;
    private uint _channel;
    private bool _connected;
    public string Name => $"J2534 ({Path.GetFileName(_dllPath)})";
    public bool IsConnected => _connected;

    public J2534Transport(string? dllPath = null)
    {
        _dllPath = dllPath ?? Environment.GetEnvironmentVariable("J2534_DLL")
            ?? FindDefaultDll() ?? throw new FileNotFoundException(
                "J2534 DLL not found. Install the adapter vendor driver or set J2534_DLL.");
    }

    private static string? FindDefaultDll()
    {
        string[] candidates =
        {
            @"C:\Program Files (x86)\Tactrix\Openport 2.0\op20pt32.dll",
            @"C:\Program Files\Tactrix\Openport 2.0\op20pt64.dll",
            @"C:\Windows\SysWOW64\op20pt32.dll",
            @"C:\Windows\System32\op20pt64.dll",
            @"C:\Windows\SysWOW64\J2534.dll",
            @"C:\Windows\System32\J2534.dll"
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SConfig { public uint Parameter; public uint Value; }
    [StructLayout(LayoutKind.Sequential)]
    private struct SConfigList { public uint NumOfParams; public IntPtr ConfigPtr; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PassThruMsg
    {
        public uint ProtocolID, RxStatus, TxFlags, Timestamp, DataSize, ExtraDataIndex;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4128)]
        public byte[] Data;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate uint OpenDelegate(string? name, out IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint CloseDelegate(IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ConnectDelegate(IntPtr device, uint protocol, uint flags, uint baud, out uint channel);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint DisconnectDelegate(uint channel);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint WriteMsgsDelegate(uint channel, [In] PassThruMsg[] msgs, ref uint count, uint timeout);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReadMsgsDelegate(uint channel, [Out] PassThruMsg[] msgs, ref uint count, uint timeout);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint IoctlDelegate(uint channel, uint ioctl, IntPtr input, IntPtr output);

    private T Get<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_dll, name));

    private OpenDelegate Open => Get<OpenDelegate>("PassThruOpen");
    private CloseDelegate Close => Get<CloseDelegate>("PassThruClose");
    private ConnectDelegate Connect => Get<ConnectDelegate>("PassThruConnect");
    private DisconnectDelegate Disconnect => Get<DisconnectDelegate>("PassThruDisconnect");
    private WriteMsgsDelegate WriteMsgs => Get<WriteMsgsDelegate>("PassThruWriteMsgs");
    private ReadMsgsDelegate ReadMsgs => Get<ReadMsgsDelegate>("PassThruReadMsgs");
    private IoctlDelegate Ioctl => Get<IoctlDelegate>("PassThruIoctl");

    public Task ConnectAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_connected) return Task.CompletedTask;
        _dll = NativeLibrary.Load(_dllPath);
        try
        {
            Check(Open(null, out _device), "PassThruOpen");
            var connectStatus = Connect(_device, ProtocolIso14230, ConnectFlagsKLineNoChecksum, 10400, out _channel);
            if (connectStatus != StatusNoError)
                connectStatus = Connect(_device, ProtocolIso14230, ConnectFlagsNoChecksum, 10400, out _channel);
            Check(connectStatus, "PassThruConnect ISO14230/K-Line");
            _connected = true;
            // Match OpenPort link.mjs: ats4 3 1 (loopback TX echo).
            var cfg = Marshal.AllocHGlobal(Marshal.SizeOf<SConfig>());
            var list = Marshal.AllocHGlobal(Marshal.SizeOf<SConfigList>());
            try
            {
                Marshal.StructureToPtr(new SConfig { Parameter=ConfigLoopback, Value=1 }, cfg, false);
                Marshal.StructureToPtr(new SConfigList { NumOfParams=1, ConfigPtr=cfg }, list, false);
                Check(Ioctl(_channel, IoctlSetConfig, list, IntPtr.Zero), "PassThruIoctl SET_CONFIG LOOPBACK");
            }
            finally { Marshal.FreeHGlobal(list); Marshal.FreeHGlobal(cfg); }
            return Task.CompletedTask;
        }
        catch { if (_device != IntPtr.Zero) { try { Close(_device); } catch { } _device = IntPtr.Zero; } NativeLibrary.Free(_dll); _dll=IntPtr.Zero; throw; }
    }
    public Task DisconnectAsync()
    {
        if (_connected) { try { Disconnect(_channel); } finally { _connected=false; _channel=0; } }
        if (_device != IntPtr.Zero) { Check(Close(_device), "PassThruClose"); _device=IntPtr.Zero; }
        if (_dll != IntPtr.Zero) { NativeLibrary.Free(_dll); _dll=IntPtr.Zero; }
        return Task.CompletedTask;
    }
    public Task PurgeAsync()
    {
        EnsureConnected();
        // J2534 standard CLEAR_TX_BUFFER=0x07 and CLEAR_RX_BUFFER=0x08
        Check(Ioctl(_channel, 0x07, IntPtr.Zero, IntPtr.Zero), "CLEAR_TX_BUFFER");
        Check(Ioctl(_channel, 0x08, IntPtr.Zero, IntPtr.Zero), "CLEAR_RX_BUFFER");
        return Task.CompletedTask;
    }
    public Task SetBreakAsync(bool enabled) =>
        throw new NotSupportedException("J2534 standard API has no portable K-Line BREAK operation. OpenPort's source backend uses vendor command atv 7 -2 / atv 7 -1; this driver-specific control is not exposed through the generic PassThru API.");
    public Task<int> SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested(); EnsureConnected();
        if (data.Length > 4128) throw new ArgumentOutOfRangeException(nameof(data), "J2534 message exceeds the PassThruMsg data buffer.");
        var m = new PassThruMsg { ProtocolID=ProtocolIso14230, TxFlags=TxFlags, DataSize=(uint)data.Length,
            Data=data.ToArray().Concat(new byte[4128-data.Length]).ToArray() };
        uint count=1; Check(WriteMsgs(_channel,new[]{m},ref count,1000),"PassThruWriteMsgs");
        if(count!=1) throw new IOException("J2534 did not accept the complete transmit message.");
        return Task.FromResult(data.Length);
    }
    public Task<byte[]> ReceiveAsync(int maxBytes,int timeoutMs,CancellationToken ct=default)
    {
        ct.ThrowIfCancellationRequested(); EnsureConnected();
        var msgs = new[] { new PassThruMsg { Data=new byte[4128] } }; uint count=1;
        var status=ReadMsgs(_channel,msgs,ref count,(uint)Math.Max(1,timeoutMs));
        if(status==StatusTimeout||count==0)return Task.FromResult(Array.Empty<byte>());
        Check(status,"PassThruReadMsgs");
        var m=msgs[0]; var buffer=m.Data ?? Array.Empty<byte>();
        return Task.FromResult(buffer.Take((int)Math.Min((uint)maxBytes,m.DataSize)).ToArray());
    }
    private void EnsureConnected(){if(!_connected||_dll==IntPtr.Zero)throw new InvalidOperationException("J2534 is not connected.");}
    private static void Check(uint status,string call){if(status!=StatusNoError)throw new IOException($"{call} failed: J2534 status 0x{status:X2}.");}
    public async ValueTask DisposeAsync(){await DisconnectAsync();}
}

public static class PortDiscovery
{
    public static string[] GetPorts() => SerialPort.GetPortNames().OrderBy(x => x).ToArray();
}
