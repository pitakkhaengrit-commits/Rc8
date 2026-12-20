namespace R8C.Core;

public sealed record RomReadMap(int SizeKiB, int TotalBytes, uint StartAddress, bool LargeBlocks);
public sealed record RomReadProgress(int Completed, int Total);

public static class RomReadEngine
{
    public static readonly IReadOnlyDictionary<int, RomReadMap> Maps = new Dictionary<int, RomReadMap>
    {
        [32] = new(32, 32768, 0x08000, false),
        [48] = new(48, 49152, 0x04000, false),
        [56] = new(56, 57344, 0x02000, false),
        [96] = new(96, 98304, 0x08000, true),
        [128] = new(128, 131072, 0xE0000, true),
        [256] = new(256, 262144, 0x00000, true),
        [384] = new(384, 393216, 0x00000, true),
        [1024] = new(1024, 1048576, 0x00000, true)
    };

    public static byte[] BuildReadRequest(uint address, int count)
    {
        if (count is < 1 or > 255) throw new ArgumentOutOfRangeException(nameof(count));
        var bank = (byte)((address >> 16) & 0xFF);
        var offset = (ushort)(address & 0xFFFF);
        byte[] frame = [0x82, 0x82, bank, 0x09, 0x00,
            (byte)(offset & 0xFF), (byte)(offset >> 8), (byte)count, 0];
        frame[^1] = unchecked((byte)-frame.Take(8).Sum(x => x));
        return frame;
    }

    public static async Task<byte[]> ReadAsync(
        IEcuTransport transport, int sizeKiB, byte[]? stock64KiB = null,
        IProgress<RomReadProgress>? progress = null, Action<string>? log = null,
        CancellationToken ct = default)
    {
        if (sizeKiB == 64)
        {
            if (stock64KiB is null || stock64KiB.Length != 65536)
                throw new ArgumentException("64 KiB mode requires an exact 65536-byte stock image.", nameof(stock64KiB));
        }
        else if (!Maps.ContainsKey(sizeKiB))
            throw new ArgumentException("Unsupported ROM size.", nameof(sizeKiB));
        if (!transport.IsConnected) throw new InvalidOperationException("Transport is not connected.");

        async Task<byte[]> Exchange(byte[] request, int count)
        {
            await transport.PurgeAsync();
            await transport.SendAsync(request, ct);
            var response = await transport.ReceiveAsync(14 + count, 700, ct);
            if (response.Length != 14 + count) return [];
            if (!request.SequenceEqual(response.Take(9))) return [];
            if (response.Skip(9).Aggregate(0, (s, b) => (s + b) & 0xFF) != 0) return [];
            return response;
        }

        var effectiveSize = sizeKiB == 64 ? 32 : sizeKiB;
        var cfg = Maps[effectiveSize];
        var output = new byte[cfg.TotalBytes];
        var block = 12;
        var offset = 0;

        if (cfg.LargeBlocks)
        {
            foreach (var candidate in new[] { 240, 128, 64, 12 })
            {
                ct.ThrowIfCancellationRequested();
                var want = Math.Min(candidate, 0x10000 - (int)(cfg.StartAddress & 0xFFFF));
                var request = BuildReadRequest(cfg.StartAddress, want);
                var response = await Exchange(request, want);
                if (response.Length == 14 + want && request.SequenceEqual(response.Take(9)))
                {
                    block = candidate;
                    Array.Copy(response, 13, output, 0, want);
                    if (block > 12) offset = want;
                    log?.Invoke($"Read block size: {candidate} bytes/frame");
                    break;
                }
            }
        }

        while (offset < cfg.TotalBytes)
        {
            ct.ThrowIfCancellationRequested();
            var address = cfg.StartAddress + (uint)offset;
            var inBank = (int)(address & 0xFFFF);
            var count = Math.Min(block, Math.Min(cfg.TotalBytes - offset, 0x10000 - inBank));
            var request = BuildReadRequest(address, count);
            byte[] response = [];
            for (var attempt = 0; attempt < 3; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                response = await Exchange(request, count);
                if (response.Length == 14 + count) break;
            }
            if (response.Length != 14 + count)
                throw new IOException($"ROM read failed at 0x{address:X6}.");
            Array.Copy(response, 13, output, offset, count);
            offset += count;
            progress?.Report(new RomReadProgress(offset, cfg.TotalBytes));
        }

        if (sizeKiB == 64)
        {
            var merged = (byte[])stock64KiB!.Clone();
            Array.Copy(output, 0, merged, 0, output.Length);
            return merged;
        }
        return output;
    }
}
