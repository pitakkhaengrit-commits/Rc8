# R8C ROM Programmer — v0.9 engineering update

## Changes
- Corrected the J2534 transmit message protocol identifier to ISO14230 (protocol ID 4), matching the channel opened by `PassThruConnect`.
- Removed stray literal `\\n` tokens that made `MainForm.cs` and the self-test source syntactically invalid.
- Corrected the ECU information dialog to use normal C# newline escapes.
- Expanded self-tests for the supported ROM map table and bank/offset encoding.

## Validation
- Source-level checks and ZIP integrity are performed for this package.
- A .NET SDK is not available in the current build environment, so this revision has **not** been compiled or executed here.
- No physical ECU, OpenPort 2.0, Scanmatik 2 Pro, or J2534 adapter test has been performed.

## Known hardware/transport gates
- The supplied JavaScript OpenPort backend uses vendor-specific USB bulk endpoints and AT commands, including `atv 7 -2` / `atv 7 -1` for BREAK. A generic J2534 interface does not expose this portable operation.
- Direct OpenPort USB/WinUSB transport is not implemented in this revision. Therefore the J2534 route remains unsuitable for ECU initialization/write flows that require BREAK.
- Scanmatik 2 Pro vendor-specific BREAK and channel setup are not implemented.
- Treat all write operations as experimental until built on Windows and validated against a bench ECU with a verified backup and stable power.

## Next required validation on Windows
1. Build the solution with .NET 8 SDK.
2. Run `R8C.SelfTest`.
3. Verify COM K-Line initialization and read-only ROM dump on a bench ECU.
4. Validate OpenPort USB BREAK and loopback behavior before enabling OpenPort write.
5. Validate each ECU family/profile separately; do not infer compatibility from a successful connection.
