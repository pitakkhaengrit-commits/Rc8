# Protocol integration v0.4

## Implemented in C#
- `HondaEcuSession`: Honda K-Line initialization sequence (70 ms BREAK), init retry, keep-alive negotiation, ECU ID request and flash-count request, following the supplied `reference/write.mjs` sequence.
- Transport interface now includes BREAK signaling. Serial COM transport maps it to `SerialPort.BreakState`.
- Main UI has an `Identify ECU` action available after a serial transport connects.
- ROM read engine and BIN analyzer from v0.3 remain included.

## Not yet ported
- The complete `startFlash` pipeline and its Keihin/Shindengen pre-write, erase, chunk-write and finalize state machines are not yet enabled in C#.
- The seed/key and recovery key functions remain only in the retained reference source, not in the running C# app.
- OpenPort 2.0 native USB and vendor-specific J2534 transports are not implemented. Serial COM only is currently operational.
- EEPROM-specific read/write is not defined by the supplied read.mjs; no EEPROM commands are guessed.

## Validation
The C# implementation mirrors the request byte sequences from the reference but requires a bench test with the exact ECU revision and adapter. A successful COM open does not prove K-Line electrical compatibility or ECU protocol compatibility. Flash write remains disabled pending byte-for-byte trace comparison and bench recovery testing.
