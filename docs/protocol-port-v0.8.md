# v0.8 — OpenPort J2534 settings aligned to reference

Compared the supplied `reference/link.mjs` OpenPort backend with the C# J2534 wrapper and aligned the generic PassThru setup with the source configuration:

- Uses J2534 protocol ID ISO14230 (4), not ISO9141 (3).
- First attempts connect flags `0x1200` (K_LINE_ONLY + NO_CHECKSUM), then falls back to `0x0200` (NO_CHECKSUM), matching `ato4 4608 ...` and `ato4 512 ...`.
- Sets the J2534 LOOPBACK configuration (`0x03 = 1`) to request TX echo, matching `ats4 3 1`.
- Corrected the C# Shindengen recovery-key seed word byte order to match the supplied JavaScript expression.

## Remaining limitation

The source OpenPort backend sends a vendor command `atv 7 -2` to ground K-Line and `atv 7 -1` to release it for the 70 ms BREAK. Those commands are part of the OpenPort USB command protocol and are not exposed by standard J2534. The generic J2534 transport therefore still cannot perform the required wake-up and the UI continues to disable ECU operations through J2534. This update does not claim OpenPort BREAK support.

## Validation
- Reviewed against the uploaded `reference/link.mjs` and `reference/write.mjs`.
- ZIP integrity checked.
- .NET SDK is unavailable in this environment; no compile, driver, or ECU test has been performed.
