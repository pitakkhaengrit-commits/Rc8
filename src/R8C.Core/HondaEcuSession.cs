namespace R8C.Core;

public sealed record HondaEcuInfo(string EcmId, int FlashCount, bool RecoveryMode, string KeepAliveMode);

/// <summary>
/// C# port of the initialization, keep-alive, ECU-ID and flash-count exchange
/// sequence in the supplied reference/write.mjs. Requires an already-open exclusive K-Line link.
/// </summary>
public sealed class HondaEcuSession(IEcuTransport transport)
{
    private byte[]? _keepAlive;
    public HondaEcuInfo? Info { get; private set; }

    private static byte[] B(params byte[] bytes) => bytes;
    private static bool ValidChecksum(ReadOnlySpan<byte> frame)
    {
        int sum = 0;
        foreach (var b in frame) sum = (sum + b) & 0xFF;
        return sum == 0;
    }

    private async Task<bool> InitAsync(CancellationToken ct)
    {
        try
        {
            await transport.SetBreakAsync(true);
            await Task.Delay(70, ct);
            await transport.SetBreakAsync(false);
            await transport.PurgeAsync();
            await Task.Delay(130, ct);
            await transport.PurgeAsync();
            await transport.SendAsync(B(254, 4, 114, 140), ct);
            var first = await transport.ReceiveAsync(16, 100, ct);
            if (first.Length >= 4) return true;

            await transport.PurgeAsync();
            await transport.SendAsync(B(114, 5, 113, 0, 24), ct);
            var second = await transport.ReceiveAsync(16, 800, ct);
            return second.Length >= 5;
        }
        catch { return false; }
    }

    private async Task<byte[]?> SendAsync(byte[] command, int timeoutMs = 0, int preDelayMs = 0, CancellationToken ct = default)
    {
        if (!transport.IsConnected) return null;
        await transport.PurgeAsync();
        await transport.SendAsync(command, ct);
        if (preDelayMs > 0) await Task.Delay(preDelayMs, ct);

        var started = Environment.TickCount64;
        var expected = 0;
        var buffer = new List<byte>();
        var timeout = timeoutMs > 0 ? timeoutMs : 50 + command.Length * 2;
        while (Environment.TickCount64 - started < timeout)
        {
            ct.ThrowIfCancellationRequested();
            var chunk = await transport.ReceiveAsync(256, 8, ct);
            if (chunk.Length > 0) buffer.AddRange(chunk);
            if (expected == 0 && buffer.Count >= command.Length + 2)
            {
                expected = buffer[command.Length + 1];
                if (expected == 0 || expected > 200) { await transport.PurgeAsync(); return null; }
            }
            if (expected > 0 && buffer.Count - command.Length == expected)
            {
                var reply = buffer.Skip(command.Length).Take(expected).ToArray();
                await transport.PurgeAsync();
                return ValidChecksum(reply) ? reply : null;
            }
            await Task.Delay(1, ct);
        }
        await transport.PurgeAsync();
        return null;
    }

    public async Task<HondaEcuInfo> AttachAndReadInfoAsync(string? presetEcmId = null, CancellationToken ct = default)
    {
        if (!transport.IsConnected) throw new InvalidOperationException("K-Line transport is not connected.");
        if (!await InitAsync(ct))
        {
            await Task.Delay(400, ct);
            if (!await InitAsync(ct)) throw new IOException("ECU initialization failed.");
        }

        await SendAsync(B(254, 4, 114, 140), ct: ct);
        var ka = await SendAsync(B(114, 5, 0, 240, 153), ct: ct);
        if (ka is not null) _keepAlive = B(114, 5, 0, 240, 153);
        else
        {
            var alt = await SendAsync(B(126, 6, 1, 1, 0, 122), ct: ct);
            _keepAlive = alt is not null && alt.Length > 3 && alt[3] != 15
                ? B(126, 6, 1, 1, 0, 122)
                : B(114, 5, 0, 240, 153);
        }

        var keepAliveReply = await SendAsync(_keepAlive, ct: ct);
        if (keepAliveReply is null) throw new IOException("ECU did not respond to keep-alive.");

        var ecmId = presetEcmId ?? "-";
        var idReply = await SendAsync(B(114, 7, 114, 0, 0, 5, 16), ct: ct);
        if (idReply is { Length: >= 10 })
            ecmId = Convert.ToHexString(idReply.AsSpan(5, 5));

        var flashCount = 0;
        var countReply = await SendAsync(B(125, 6, 1, 1, 3, 120), ct: ct);
        if (countReply is { Length: >= 7 }) flashCount = countReply[6];
        else
        {
            countReply = await SendAsync(B(123, 6, 2, 1, 3, 121), ct: ct);
            if (countReply is { Length: >= 7 }) flashCount = countReply[6];
        }

        var recovery = ecmId.Length >= 4 && ecmId.EndsWith("0000", StringComparison.Ordinal);
        Info = new HondaEcuInfo(ecmId, flashCount, recovery,
            Convert.ToHexString(_keepAlive));
        return Info;
    }
}
