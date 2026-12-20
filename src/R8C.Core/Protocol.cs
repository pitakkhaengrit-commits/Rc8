namespace R8C.Core;

public interface IEcuProtocol
{
    string ProfileId { get; }
    Task<string> IdentifyAsync(IEcuTransport transport, CancellationToken ct = default);
    Task<byte[]> ReadMemoryAsync(IEcuTransport transport, uint address, int length, CancellationToken ct = default);
    Task WriteMemoryAsync(IEcuTransport transport, uint address, ReadOnlyMemory<byte> data, CancellationToken ct = default);
}

// Deliberately fail closed until a verified protocol definition is supplied.
// Sending guessed seed/key, erase, or flash commands can brick an ECU.
public sealed class UnconfiguredProtocol(string profileId) : IEcuProtocol
{
    public string ProfileId => profileId;
    private static NotSupportedException Missing() =>
        new("This ECU profile has no verified protocol definition. Import a validated protocol package before ECU identification, memory read, or flash write.");
    public Task<string> IdentifyAsync(IEcuTransport transport, CancellationToken ct = default) => throw Missing();
    public Task<byte[]> ReadMemoryAsync(IEcuTransport transport, uint address, int length, CancellationToken ct = default) => throw Missing();
    public Task WriteMemoryAsync(IEcuTransport transport, uint address, ReadOnlyMemory<byte> data, CancellationToken ct = default) => throw Missing();
}
