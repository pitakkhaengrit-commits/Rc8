# Development notes — v0.3

## Read engine corrections
- 64 KiB mode now requires a 65,536-byte stock BIN, reads the 32 KiB map at 0x08000, and overlays those bytes onto stock offsets 0x0000–0x7FFF, preserving stock bytes 0x8000–0xFFFF.
- The map and frame structure are sourced from `reference/read.mjs`.
- Response layout is treated as 9-byte request echo + 4-byte header + payload + 1-byte checksum.
- The read loop validates the echo and zero-sum response checksum, retries up to three times, and caps each request at a 64 KiB bank boundary.

## Firmware analysis
- `FirmwareAnalyzer` is read-only. It reports heuristic family, ECU type, start offset, and checksum-offset hints based on signatures/size checks in `reference/write.mjs`.
- Conflicting heuristics are surfaced in the result text. Do not use the output as permission to flash an image.

## Self-test
- A dependency-free fake transport exercises a 32 KiB read response and validates request framing/checksum and payload placement.
- Run with `dotnet run --project src/R8C.SelfTest/R8C.SelfTest.csproj -c Release`.
- The test project has not been executed in this environment because the .NET SDK is unavailable.

## Safety boundary
- No erase, flash-write, seed/key, or recovery-write commands are enabled.
- Do not connect a live ECU until the adapter wiring, voltage, baud/timing, and exact ECU part number are confirmed.
