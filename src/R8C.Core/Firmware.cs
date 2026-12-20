namespace R8C.Core;

public sealed record FirmwareImage(string FilePath, byte[] Data)
{
    public int Length => Data.Length;
    public string FileName => Path.GetFileName(FilePath);
    public static async Task<FirmwareImage> LoadAsync(string path, CancellationToken ct = default) =>
        new(path, await File.ReadAllBytesAsync(path, ct));
}

public static class Checksums
{
    public static byte Sum8(ReadOnlySpan<byte> data)
    {
        byte sum = 0;
        foreach (var b in data) sum = unchecked((byte)(sum + b));
        return sum;
    }
    public static ushort Sum16(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        foreach (var b in data) sum = (sum + b) & 0xFFFF;
        return (ushort)sum;
    }
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}

public sealed record EcuProfile(string Id, string DisplayName, string Family, string Transport,
    int DefaultBaud, bool ProtocolVerified, string Notes);

public static class BuiltInProfiles
{
    // These are UI/profile placeholders, not verified ECU command definitions.
    public static readonly IReadOnlyList<EcuProfile> All = new[]
    {
        new EcuProfile("honda-keihin", "Honda / Keihin", "Keihin", "K-Line", 10400, false, "Requires verified ECU-specific init, memory map and security procedure."),
        new EcuProfile("honda-shindengen", "Honda / Shindengen", "Shindengen", "K-Line", 10400, false, "Requires verified ECU-specific init, memory map and security procedure."),
        new EcuProfile("honda-ecm", "Honda ECM (generic)", "Honda ECM", "K-Line", 10400, false, "Generic profile only; no read/write commands are assumed.")
    };
}
