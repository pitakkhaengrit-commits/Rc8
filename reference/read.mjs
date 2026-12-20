'use strict';
// ROM read map. 32/48/56 KB = small Keihin (16-bit addr in bank 0).
// 96/128/256/384 KB and 1 MB use the 0x82 read command extended to a 3-byte
// address (bank:offset, 64 KB banks). `start` is each ECU's flash base.
// Response layout per frame: 9 echo + 4 header + N data + 1 cs.
const READ_MAP = {
  32:   { total: 32768,   start: 0x8000,   big: false },  // Keihin, mapped 0x8000-0xFFFF
  48:   { total: 49152,   start: 0x4000,   big: false },  // Keihin, mapped 0x4000-0xFFFF
  56:   { total: 57344,   start: 0x2000,   big: false },  // Keihin, mapped 0x2000-0xFFFF
  96:   { total: 98304,   start: 0x8000,   big: true  },  // Keihin 96K, mapped 0x8000-0x1FFFF
  128:  { total: 131072,  start: 0xE0000,  big: true  },  // Keihin 128K, mapped 0xE0000-0xFFFFF
  256:  { total: 262144,  start: 0x00000,  big: true  },  // Shindengen ecuType 4
  384:  { total: 393216,  start: 0x00000,  big: true  },  // Shindengen ecuType 5
  1024: { total: 1048576, start: 0x00000,  big: true  }   // Keihin 1M (full image from 0x0)
};
// Build an 0x82 read request for `want` bytes at absolute address `addr`
// (bank = addr>>16, 16-bit offset in-bank). Appends the checksum.
function readReq(addr, want) {
  const bank = (addr >> 16) & 0xFF, off16 = addr & 0xFFFF;
  const r = [130, 130, bank, 9, 0, off16 & 255, (off16 >> 8) & 255, want];
  r.push((-r.reduce((s, b) => s + b, 0)) & 255);
  return r;
}
async function readRom({size, exchange, signal = new AbortController().signal, progress = () => {}, log}) {
  const cfg = READ_MAP[size];
  if (!Object.hasOwn(READ_MAP,size)) throw new Error('Unsupported ROM size');
  const total = cfg.total, out = new Uint8Array(total);
  // Small ECUs keep the proven 12-byte frame. Big (Shindengen) ECUs probe for
  // the largest block the ECU honours (faster), falling back to 12 if not.
  let blk = 12;
  if (cfg.big) {
    for (const n of [240, 128, 64, 12]) {
      signal.throwIfAborted();
      const want = Math.min(n, 0x10000 - (cfg.start & 0xFFFF));
      const req = readReq(cfg.start, want);
      const data = await exchange(req);
      if (data.length === 14 + want && req.every((b, i) => b === data[i])) {
        blk = n; out.set(data.slice(13, 13 + want), 0);
        if (log) log('บล็อกอ่าน ' + n + ' ไบต์/เฟรม');
        break;
      }
    }
  }
  let offset = 0;
  // if the big-probe already filled the first block, skip past it
  if (cfg.big && blk > 12) offset = Math.min(blk, 0x10000 - (cfg.start & 0xFFFF));
  while (offset < total) {
    signal.throwIfAborted();
    const addr = cfg.start + offset;
    const off16 = addr & 0xFFFF;
    // never let one frame cross a 64 KB bank boundary
    const want = Math.min(blk, total - offset, 0x10000 - off16);
    const request = readReq(addr, want);
    let payload;
    for (let attempt = 0; attempt < 3; attempt++) {
      signal.throwIfAborted();
      const data = await exchange(request);
      signal.throwIfAborted();
      if (data.length === 14 + want && request.every((byte, i) => byte === data[i])) {
        payload = data.slice(13, 13 + want);
        break;
      }
    }
    if (!payload) throw new Error('อ่านไม่ครบที่ตำแหน่ง 0x' + addr.toString(16).toUpperCase());
    const count = Math.min(want, total - offset);
    out.set(payload.subarray(0, count), offset);
    progress(offset + count, total);
    offset += count;
  }
  return out;
}
function merge64(read, original) {
  if (read.length !== 32768 || original.length !== 65536) throw Error('ขนาดข้อมูล 64 KB ไม่ถูกต้อง');
  const output = original.slice();
  output.set(read, 0);
  return output;
}
export { READ_MAP, readReq, readRom, merge64 };

// Caller supplies an exclusive, open link in an authorized ROM read session.
// link.rx contains incoming bytes including echo. size is in KiB.
export async function dumpRom(link, {size, stock, signal = new AbortController().signal, progress, log}) {
  if (size === 64 && (!(stock instanceof Uint8Array) || stock.length !== 65536))
    throw Error('64 KiB mode requires a 65536-byte stock image');
  const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
  const checksum = bytes => bytes.reduce((s,b)=>s+b,0) & 255;
  async function exchange(command) {
    signal.throwIfAborted();
    if (!link.isOpen) throw Error('Port closed');
    link.clearRx();
    await link.write(Uint8Array.from(command));
    const expected = 14 + command[7];
    const deadline = performance.now() + 90 + command[7]*2;
    do {
      signal.throwIfAborted();
      const bytes = link.rx;
      if (bytes.length === expected && command.every((b,i)=>bytes[i]===b) && checksum(bytes.slice(9))===0) {
        const frame = Uint8Array.from(bytes);
        await sleep(15);
        return frame;
      }
      await sleep(4);
    } while (performance.now() < deadline);
    return new Uint8Array();
  }
  const data = await readRom({size:size===64?32:size, exchange, signal, progress, log});
  return size===64 ? merge64(data,stock) : data;
}
