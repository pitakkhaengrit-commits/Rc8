# Honda Pure JS source review

Input archive: `honda-pure-js.zip` (link.mjs, read.mjs, write.mjs).

## Transport (`link.mjs`)
- Unified byte-link abstraction with `open`, `write`, `rx`, `clearRx`, `purge`, `setBreak`, `setRTS`, `close`.
- Backends include FTDI WebUSB, Tactrix OpenPort 2.0 WebUSB, and Web Serial.
- OpenPort has a dedicated device transport; it is not equivalent to a generic COM serial adapter.
- The current C# project implements COM serial only. J2534 remains an adapter integration point; OpenPort/Scanmatik require vendor-specific J2534 or native transport work.

## ROM read (`read.mjs`)
- Read request: `82 82 bank 09 00 offset-low offset-high count checksum`.
- Frame response is expected to contain the 9-byte request echo, 4-byte response header, payload, and final checksum.
- Memory map in the source:
  - 32 KiB at 0x08000
  - 48 KiB at 0x04000
  - 56 KiB at 0x02000
  - 96 KiB at 0x08000
  - 128 KiB at 0xE0000
  - 256 / 384 / 1024 KiB at 0x00000
- Large-memory reads probe for 240, 128, 64, then 12-byte blocks, and do not cross a 64 KiB bank boundary.
- 64 KiB mode is assembled by replacing the first 32 KiB of a supplied 64 KiB stock image.

The C# `RomReadEngine` ports this read map, request framing, block probing, retries, echo validation, checksum validation, and 64 KiB merge behavior. It is only a source-faithful port; it has not yet been bench-validated against each ECU revision.

## Flash write (`write.mjs`)
- Contains initialization, ECU identification, flash count query, checksum routines, seed/key calculations, pre-write sequences, erase, and flash write logic for Keihin and Shindengen paths.
- This write path is not enabled or ported into the Windows app in this build. It includes erase/write commands and recovery behavior that require exact ECU/part-number validation, a stable power/communication setup, and bench testing before use.
- The source itself warns that mismatched model/image data can damage the ECU. The current Windows UI therefore keeps Write ROM disabled.

## Validation still required
- Exact ECU part number and board/revision.
- Confirmed adapter wiring, K-Line electrical interface, and baud/timing.
- Known-good capture or bench ECU test for each profile.
- Read-back comparison and verified recovery procedure before enabling write.
