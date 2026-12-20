# Protocol port v0.5

## Ported from the supplied `reference/write.mjs`

- ECU signature detection and automatic start/checksum offsets.
- Keihin checksum byte and Shindengen 32-bit checksum routine.
- Shindengen write-key and recovery-key derivation.
- Keihin pre-write sequence: programming mode, countdown, erase, start.
- Shindengen pre-write sequence: seed/key, erase, start.
- Chunked ROM write for Keihin type 1 (64-byte chunks), Keihin type 2/default (128-byte chunks), and Shindengen (128-byte chunks), including blank-block skipping, retries, progress, cancellation and finalization.
- WinForms Write ROM action with ECU identification prerequisite and a destructive-operation confirmation.

## Important implementation boundary

The protocol state machine and byte constants above are translated from the supplied JavaScript reference; this is not a claim of successful ECU flashing. `SerialKLineTransport` is the only implemented physical transport. OpenPort-specific USB/WebUSB and native vendor J2534 transports are not yet implemented, so the J2534 selection remains a placeholder. The current serial receive timing/echo behavior must be validated against the actual adapter before a real write. The JavaScript source's finalization treats a missing post-write acknowledgement as success because some ECUs reset; this behavior is retained and should be bench-verified.

No .NET SDK/compiler was available in this execution environment, so this package has not been compiled or run. No physical ECU or adapter test was performed. Start with a bench ECU and stable regulated power; verify a known-good backup and exact ROM/model match before enabling any real write.
