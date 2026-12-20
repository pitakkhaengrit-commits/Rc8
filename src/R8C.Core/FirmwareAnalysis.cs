namespace R8C.Core;

public sealed record FirmwareAnalysis(
    string FamilyHint, string EcuTypeHint, string StartOffsetHint,
    string ChecksumOffsetHint, int ImageSize, IReadOnlyList<string> Findings);

public static class FirmwareAnalyzer
{
    private static readonly byte[] Shindengen = [17,18,19,20,21,21,23];
    private static bool At(ReadOnlySpan<byte> data, int offset, ReadOnlySpan<byte> signature) =>
        offset >= 0 && offset + signature.Length <= data.Length &&
        data.Slice(offset, signature.Length).SequenceEqual(signature);
    private static bool Ends(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
        At(data, data.Length - signature.Length, signature);

    // Read-only heuristic port of signatures and offsets in reference/write.mjs.
    // It does not modify firmware or generate security keys.
    public static FirmwareAnalysis Analyze(ReadOnlySpan<byte> data)
    {
        var n = data.Length;
        var findings = new List<string>();
        var family = "Unknown / manual verification required";
        var ecu = "Unclassified";
        var start = "Unknown";
        var checksum = "Unknown";
        var hasShin = false;
        var hasSv8 = false;
        var hasSh8 = false;

        for (var i = 0; i <= n - Shindengen.Length; i++)
        {
            if (At(data, i, Shindengen)) hasShin = true;
            if (At(data, i, new byte[] { 83,86,56,53,48 })) hasSv8 = true;
            if (At(data, i, new byte[] { 83,72,56,53,48 })) hasSh8 = true;
        }

        if (Ends(data, new byte[] { 90,90,90,90 }) && (hasShin || hasSv8 || hasSh8))
        {
            family = "Shindengen (signature hint)";
            ecu = hasSv8 ? "Type 3 signature" : hasSh8 ? "Type 4/5 signature" : "Type 3 signature family";
            start = hasSh8 && n > 40965 && At(data, 40960, new byte[] { 165,165,165,165,0 }) ? "0x0A000" : "0x010000";
            findings.Add("Shindengen marker and terminal 0x5A signature detected.");
        }
        else
        {
            family = "Keihin (size-based hint)";
            start = n switch
            {
                32768 => "0x08000",
                49152 => "0x04000",
                57344 => "0x00000 (write-side heuristic; read map uses 0x02000)",
                65536 or 98304 => "0x08000",
                131072 => "0xE0000",
                _ => "0x00000"
            };
            if (Ends(data, new byte[] { 255,255,170,170 })) ecu = "Keihin type-1 signature";
            else if (Ends(data, new byte[] { 255,255,255,170,170,170,170 })) ecu = "Keihin type-2 signature";
            else ecu = "Keihin / unknown variant";
            if (n == 49152) checksum = "0x07600";
            else if (n == 57344) checksum = "0x0DFEF";
            else if (n == 65536 || n == 98304) checksum = "0x00000";
            else if (n == 131072) checksum = "0x0B000";
            else if (n == 262144) checksum = "0x3FFF8 (only if known tail signature matches)";
            else if (n == 524288 && Ends(data, new byte[] {255,255,255,255,255,255,255})) checksum = "0x7FFF8";
            else if (n == 1048576) checksum = "0xFFFF8 or 0x7FFF8 (variant-dependent)";
            findings.Add("Family classification is heuristic and must be checked against ECU part number.");
        }

        if (checksum == "Unknown") findings.Add("No checksum location was confidently inferred.");
        findings.Add("No checksum bytes were changed; analysis is read-only.");
        return new FirmwareAnalysis(family, ecu, start, checksum, n, findings);
    }
}
