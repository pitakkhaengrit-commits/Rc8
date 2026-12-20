# R8C ROM Programmer

Windows desktop starter project targeting .NET 8 / Windows Forms.

## Included now (v0.3 work-in-progress)
- Dark desktop UI based on the supplied reference screenshot.
- COM port discovery and real serial-port open/close.
- Configurable baud rate (default 10400).
- Firmware BIN/ROM loading.
- Source-derived ROM read engine for 32/48/56/96/128/256/384/1024 KiB maps, with block probing, retries, echo/checksum validation and progress.
- SUM8, SUM16 and CRC32 calculation.
- ECU family profile selector (Keihin, Shindengen, Honda ECM).
- Safe protocol interface; ROM read is available only after connecting and confirming a read session. ROM write remains disabled pending ECU-specific validation.
- Original uploaded Honda JavaScript sources retained under `reference/`; review notes in `docs/honda-pure-js-analysis.md`.
- J2534 transport integration seam with explicit vendor-driver requirement.

## Build on Windows 10/11
1. Install the .NET 8 SDK (Windows Desktop workload/runtime).
2. Open `R8C_ROM_Programmer.sln` in Visual Studio 2022, or run:
   `dotnet restore`
   `dotnet build -c Release`
3. Run `src/R8C.App/bin/Release/net8.0-windows/R8C.App.exe` (after build).

## Important hardware/protocol boundary
A screenshot does not contain the Keihin/Shindengen ECU command sets, memory maps, initialization sequences, checksum rules, or seed/key algorithm. This project does not invent those details. ECU identification, memory read and flash write are intentionally disabled until a validated protocol package for the exact ECU/part number is provided and tested. This avoids sending guessed erase/write commands that could brick an ECU.

The uploaded `honda-pure-js.zip` sources are retained under `reference/`. The read implementation is ported into `RomReadEngine`; the JavaScript write implementation is retained for review but not executed by this Windows build.

J2534 support requires a concrete PassThru provider for the installed vendor DLL and its device-specific configuration. OpenPort 2.0 and Scanmatik 2 Pro are not interchangeable at the driver/API layer; each needs validation against its installed J2534 driver.

## Next integration inputs
- Exact Honda Wave 125i / MSX ECU model and part number.
- A known-good communication capture (connect/init/identify/read) from authorized equipment.
- Memory layout and verified read/write protocol documentation.
- J2534 vendor driver/API details and device.

- 64 KiB merge mode: reads 32 KiB and overlays it on the first half of a supplied exact 64 KiB stock image, matching the reference JavaScript.
- Read-only BIN analyzer: signature/size hints and checksum-offset hints derived from `write.mjs`; it never edits the BIN or computes seed/key values.
- `R8C.SelfTest`: dependency-free console checks for frame layout, request checksum, 64 KiB merge behavior, and a simulated 32 KiB ROM read.

## Self-test
From a Windows developer terminal:
`dotnet run --project src/R8C.SelfTest/R8C.SelfTest.csproj -c Release`

## Current limits
- The read engine is source-faithful to the supplied JavaScript, but it has not been bench-validated on each ECU/adapter. Treat family/offset analysis as hints, not an ECU identity guarantee.
- OpenPort 2.0 and Scanmatik 2 Pro still need their concrete native/J2534 driver integrations.
- Flash erase/write, seed-key unlocking and recovery write commands remain disabled. No security access algorithm has been ported into the app.

## v0.4 protocol integration
- Added C# Honda ECU initialization / identification / flash-count session based on the supplied JavaScript reference.
- Added K-Line BREAK support to the serial transport and an `Identify ECU` UI action.
- Full flash write state machine and native OpenPort/J2534 backends are still pending; see `docs/protocol-port-v0.4.md`.


## v0.5 protocol port

The supplied JavaScript write pipeline has been ported into `R8C.Core/HondaFlashEngine.cs` and connected to the WinForms Write ROM action. See `docs/protocol-port-v0.5.md` for exact scope and validation limitations. The J2534 and OpenPort USB physical transports are still pending; the included serial transport is the only implemented transport.


## v0.6 transport update

A native J2534 PassThru wrapper is included. Select the adapter's vendor DLL in the UI or set `J2534_DLL`. Standard J2534 does not expose portable K-Line BREAK, which this Honda protocol requires during initialization; therefore J2534 identification/flashing remains blocked until a supported vendor-specific BREAK operation is added. OpenPort 2.0 currently uses its J2534 driver path, not a raw USB backend. See `docs/protocol-port-v0.6.md`.


## v0.7 safety and abort

Added Abort Flash and disabled ECU operations while connected through generic J2534 because the source handshake requires K-Line BREAK, which standard PassThru does not provide. See `docs/protocol-port-v0.7.md`.


## v0.7

Added an Abort Flash control and cancellation-token wiring. Generic J2534 connection is displayed, but ECU operations are gated off because the required 70 ms K-Line BREAK is not available in the standard API. Additional self-test assertions cover Keihin signature detection and the 48 KiB offset profile.


## v0.8 protocol alignment

J2534 now uses the OpenPort source's ISO14230 connect flags and LOOPBACK configuration, and the Shindengen recovery-key byte order was corrected. J2534 ECU operations remain disabled until the OpenPort vendor BREAK command is implemented through a verified driver interface. See `docs/protocol-port-v0.8.md`.
