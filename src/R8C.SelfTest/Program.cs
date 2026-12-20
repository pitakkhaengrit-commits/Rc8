using R8C.Core;

static void Assert(bool ok, string message)
{
    if (!ok) throw new Exception("FAIL: " + message);
    Console.WriteLine("PASS: " + message);
}

var request = RomReadEngine.BuildReadRequest(0x08000, 12);
Assert(request.Length == 9, "read request is 9 bytes");
Assert(request[0] == 0x82 && request[1] == 0x82 && request[2] == 0 &&
       request[3] == 9 && request[5] == 0 && request[6] == 0x80 && request[7] == 12,
       "read request fields match reference read.mjs");
Assert(request.Sum(x => x) % 256 == 0, "request checksum sums to zero");
Assert(RomReadEngine.Maps[128].StartAddress == 0xE0000, "128 KiB map starts at 0xE0000");
Assert(RomReadEngine.Maps[1024].TotalBytes == 1048576, "1 MiB map size");
var bankRequest = RomReadEngine.BuildReadRequest(0x1FF00, 240);
Assert(bankRequest[2] == 1 && bankRequest[5] == 0x00 && bankRequest[6] == 0xFF,
       "read request encodes bank and little-endian offset");

var stock = Enumerable.Repeat((byte)0xFF, 65536).ToArray();
var small = Enumerable.Range(0, 32768).Select(i => (byte)(i & 0xFF)).ToArray();
var merged64 = (byte[])stock.Clone();
Array.Copy(small, merged64, small.Length);
Assert(merged64.Length == 65536 && merged64[0] == 0 && merged64[32767] == 255 && merged64[32768] == 255,
       "64 KiB merge layout keeps upper half of stock image");

var fake = new FakeTransport();
await fake.ConnectAsync();
var rom = await RomReadEngine.ReadAsync(fake, 32);
Assert(rom.Length == 32768, "32 KiB simulated ROM read returns exact length");
Assert(rom[0] == 0x00 && rom[1] == 0x01 && rom[255] == 0xFF && rom[256] == 0x00,
       "simulated payload is copied from response offset 13");
var fake64 = new FakeTransport();
await fake64.ConnectAsync();
var mergedRead = await RomReadEngine.ReadAsync(fake64, 64, stock64KiB: stock);
Assert(mergedRead.Length == 65536 && mergedRead[0] == 0 && mergedRead[32768] == 255,
       "64 KiB mode reads 32 KiB and preserves stock upper half");
var flash = new HondaFlashEngine(fake);
var keihin32 = Enumerable.Repeat((byte)0xFF, 32768).ToArray();
keihin32[^4] = 0xFF; keihin32[^3] = 0xFF; keihin32[^2] = 0xAA; keihin32[^1] = 0xAA;
var detected = flash.DetectEcuType(keihin32);
Assert(detected.EcuType == 1, "Keihin 32 KiB signature detection");
var offsets = flash.GetAutoOffsets(Enumerable.Repeat((byte)0xFF, 49152).ToArray());
Assert(offsets.StartOffset == "4000" && offsets.ChecksumOffset == "7600", "48 KiB automatic offsets");
Console.WriteLine("All self-tests passed.");

sealed class FakeTransport : IEcuTransport
{
    private byte[] _last = [];
    public bool IsConnected { get; private set; }
    public string Name => "Fake test transport";
    public Task ConnectAsync(CancellationToken ct = default) { IsConnected = true; return Task.CompletedTask; }
    public Task DisconnectAsync() { IsConnected = false; return Task.CompletedTask; }
    public Task PurgeAsync() => Task.CompletedTask;
    public Task SetBreakAsync(bool enabled) => Task.CompletedTask;
    public Task<int> SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
    { _last = data.ToArray(); return Task.FromResult(_last.Length); }
    public Task<byte[]> ReceiveAsync(int maxBytes, int timeoutMs, CancellationToken ct = default)
    {
        var count = _last[7];
        var frame = new byte[14 + count];
        Array.Copy(_last, frame, 9);
        for (var i = 0; i < count; i++) frame[13 + i] = (byte)(((_last[5] | _last[6] << 8) + i) & 0xFF);
        byte sum = 0;
        for (var i = 9; i < frame.Length - 1; i++) sum = unchecked((byte)(sum + frame[i]));
        frame[^1] = unchecked((byte)-sum);
        return Task.FromResult(frame);
    }
    public ValueTask DisposeAsync() { IsConnected = false; return ValueTask.CompletedTask; }
}
