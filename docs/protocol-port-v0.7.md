# v0.7 — operation safety and abort

- Added an Abort Flash UI control wired to the Flash Engine cancellation token.
- The engine checks cancellation/abort between transfer chunks and during pre-write countdowns.
- J2534 can connect at the standard PassThru layer, but the UI now keeps ECU Identify / Read / Write disabled on J2534 because this Honda protocol requires a 70 ms K-Line BREAK and standard J2534 has no portable BREAK operation. This prevents an apparently connected J2534 device from being mistaken for a ready ECU transport.
- Serial COM remains the only exposed ECU-operation path in this build.

## Still required before hardware release
1. Implement and verify the adapter-specific K-Line BREAK method for each installed driver (OpenPort 2.0 and Scanmatik 2 Pro). Do not guess vendor IOCTL numbers.
2. Fix and validate J2534 message/echo semantics against a real driver. Standard J2534 may not echo TX bytes, while the source protocol's `_send` parser expects an echo-length prefix.
3. Compile with .NET 8 Windows SDK, run self-tests, and bench-test read/identify before any write.
4. Compare every generated TX frame against a capture from the known-working JavaScript implementation.
