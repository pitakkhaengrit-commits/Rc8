# v0.6 — transport layer update

## J2534
- Replaced the previous placeholder with a native SAE J2534 PassThru wrapper.
- Supports loading a vendor DLL via the `J2534_DLL` environment variable or selecting the DLL in the UI.
- Uses PassThruOpen / PassThruConnect (ISO9141 at 10400 baud) / PassThruWriteMsgs / PassThruReadMsgs / PassThruIoctl buffer clears / disconnect and close.
- This is the standard message transport only. The source Honda init sequence requires a physical K-Line BREAK (70 ms). SAE J2534 does not define a portable BREAK operation, so `SetBreakAsync` intentionally reports unsupported. A vendor-specific BREAK extension or a driver feature is required before ECU identification / flash can be used through J2534. Do not assume OpenPort 2.0 or Scanmatik 2 Pro drivers expose this extension.

## OpenPort 2.0
OpenPort 2.0 can be selected through its installed J2534 driver DLL. The application does not implement a separate raw USB/WinUSB backend yet. The driver must match the application's architecture (this project targets the installed .NET runtime architecture) and expose the standard PassThru exports.

## Validation
- Source-level review and ZIP integrity only.
- .NET SDK is not installed in the current build environment, so compilation and runtime validation were not possible.
- No adapter or ECU is connected here.
- J2534 is not yet considered flash-ready because BREAK is not implemented; serial COM K-Line remains the only path that can attempt the source init sequence.
