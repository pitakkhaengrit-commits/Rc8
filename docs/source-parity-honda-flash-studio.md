# Source parity audit — Honda Flash Studio

Reference archive: `honda-flash-studio-src-main (1).zip`
Reference files copied verbatim to `reference/HondaFlashStudio/`.
The earlier `honda-pure-js.zip` was compared with this archive.

## Findings

- `js/link.js` is the same link implementation as the earlier `link.mjs`, with an IIFE/global export wrapper replacing the ES-module export.
- `js/flash.js` is the same flasher implementation as the earlier `write.mjs`, with an IIFE/global export wrapper and a revised header comment.
- `read-rom.html` embeds the earlier `read.mjs` read engine and adds the web page, account/stock access flow, ignition prompts, and serial/parent-bridge orchestration.
- The source `HANDOFF-DEV.md` states the ROM read size map and access policy. Its claims about physical validation are source-owner notes, not tests performed by this C# port.

## C# implementation status against the reference

### Present in C#
- Honda init and attach/read-info command sequence.
- Keihin/Shindengen ECU signature detection and automatic offsets.
- Keihin checksum and Shindengen checksum/key routines.
- Keihin and Shindengen pre-write sequences.
- Chunked flash packets, blank-block skipping, retries, and finalization.
- ROM read map, `0x82` read request builder, block probing, bank-boundary splitting, and retry loop.
- Serial K-Line transport and a J2534 transport shell.

### Not yet equivalent / not verified
- The reference `HFLink` implements FTDI WebUSB, Web Serial, and OpenPort USB transport. The C# project does not yet contain a direct OpenPort USB implementation that reproduces the vendor AT command and raw bulk endpoint flow.
- The reference uses BREAK control as part of ECU initialization. Standard J2534 has no portable K-Line BREAK operation; the current C# J2534 path cannot claim full init/flash parity.
- Scanmatik 2 Pro-specific channel/BREAK behavior is not implemented.
- The web ROM page's account authorization and stock-file selection are not part of the desktop C# ROM protocol engine; they are web application behavior.
- Exact byte-for-byte TX/RX parity has not been tested on hardware.
- The C# source has not been built in this environment because the .NET SDK is unavailable.

## Safety / validation gate

Do not treat a successful transport connection as proof of flash compatibility. Before enabling ECU write for a transport, validate:
1. BREAK and init behavior against the reference.
2. Exact transmitted bytes, echo length, response length, and checksum.
3. ECU family detection and seed/key results against known fixtures.
4. Read-back equality and write acknowledgement behavior on a bench ECU.
5. Recovery procedure and stable power.

The reference source is retained verbatim in this project to keep future C# changes anchored to the working implementation rather than guessed protocol behavior.
