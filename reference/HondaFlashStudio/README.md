# Honda Flash Studio — source (private)

Private source for the Honda Flash Studio mobile PWA.
**Do not make this repository public** — it contains the readable source, the
plaintext BIN/XDF library, and the license logic.

## Build

```bash
npm install
node build.js      # -> dist/   (obfuscated JS + AES-256-GCM encrypted assets)
```

`dist/` is what gets deployed (Cloudflare Pages). Each build generates a fresh
random asset key, encrypts every bundled BIN/XDF, and embeds the key into the
obfuscated `assets.js`. The readable source never contains the key.

- **Build command (Cloudflare Pages):** `npm install && node build.js`
- **Build output directory:** `dist`

## Test

```bash
npm test           # verifies obfuscation preserves flash checksum/XDF semantics
```

## Layout

- `js/` — readable source modules (link, ecu, flash, xdf, license, assets, app)
- `assets/bins`, `assets/defs` — plaintext BIN/XDF library (encrypted at build)
- `build.js` — obfuscation + encryption pipeline
- `index.html`, `css/`, `icons/`, `sw.js`, `manifest.webmanifest` — app shell
