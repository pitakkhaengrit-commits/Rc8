# Honda Flash Studio — คู่มือพัฒนาต่อ (Handoff)

สรุปสถาปัตยกรรม ฟีเจอร์ และวิธีดีพลอย สำหรับนำซอร์สไปพัฒนาต่อ
อัปเดตล่าสุด: 2026-12-05

---

## 1. ภาพรวม
เว็บแอปจูน/แฟลชกล่อง ECU Honda (PWA) ทำงานบน **Cloudflare Pages + Pages Functions + D1 (SQLite)**
- โดเมน: `hondaflash.online` (และ `www.`)
- Repo: `pitak2540/honda-flash-studio-src` (private)
- ต่อ ECU ผ่าน WebUSB / Web Serial (FTDI/OpenPort K-line) ในเบราว์เซอร์

มี 2 แอปในโปรเจกต์เดียว:
- **แอปหลัก** = ไฟล์ที่ราก (`index.html`, `js/`, `css/`, `functions/`) — แฟลช/จูน/บัญชี/แชท ฯลฯ
- **`/studio`** = แอป UI ธีม Carbon แยกต่างหาก (เรียกเอนจินจริงชุดเดียวกับแอปหลักผ่าน `/js/*.js`)

---

## 2. โครงสร้างไฟล์
```
index.html            หน้าแอปหลัก (โหลด js/*.js ตามลำดับ)
read-rom.html         หน้าอ่าน/สำรอง ROM + EEPROM (iframe, ยืมพอร์ตจากหน้าแรก)
build.js              สคริปต์ build -> dist/ (obfuscate js, เข้ารหัส assets, ใส่เวอร์ชัน)
schema.sql            สคีมา D1 (บางตารางสร้างอัตโนมัติตอนรันไทม์ด้วย ดูข้อ 5)
sw.js                 service worker (ไม่ cache /api/*)
_headers              no-cache headers
package.json          build: npm install && node build.js

js/
  link.js      ตัวต่อสาย (WebUSB/Web Serial/FTDI/OpenPort) -> window.HFLink
  ecu.js       K-line protocol: connect/init, readDTC/clearDTC, readLive, polling -> window.HFEcu (มี bus: EventTarget 'state'/'live'/'log')
  flash.js     เอนจินแฟลช: seed-key, erase, block write, auto checksum -> window.HFFlasher
  xdf.js       อ่าน/แก้ตารางจูนจากไฟล์ .bin ตามนิยาม XDF -> window.HFXdf
  license.js   ตรวจไลเซนส์ ECDSA (HFLicense)
  account.js   บัญชี Google + สิทธิ์ทดลอง/ไลเซนส์ (HFAccount: getState/onChange/refresh/consumeFlash/activate/googleLogin)
  assets.js    ถอดรหัสไฟล์ในตัว (HFAssets.bin/def) — คีย์ถูกฝังตอน build
  app.js       wiring หน้าหลัก (DOM, แฟลชเกต, admin dashboard, toast, pollNotifications)
  --- ฟีเจอร์ที่เพิ่มภายหลัง (self-contained, สร้าง UI เอง) ---
  net.js       ตัวคุม polling กลาง: หยุดเมื่อ tab ซ่อน, กันยิงซ้อน, backoff เมื่อ 429 (window.HFNet)
  fp.js        device fingerprint -> แนบ header x-hfs-fp ไป /api/flash และ /api/share-bonus
  chat.js      แชทลูกค้า↔แอดมิน (ปุ่มลอยขวาล่าง) + guest chat (ไม่ล็อกอินก็คุยได้) + แนบรูป/ไฟล์ (บีบอัดรูปฝั่ง client, โหลดไฟล์แนบแบบ lazy)
  notify.js    กระดิ่งแจ้งเตือน + ประวัติ (ขวาบน)
  admin.js     แผงจัดการผู้ใช้ (owner): ออนไลน์/แบน/ลบ (ขวาบน)
  share.js     ปุ่มแชร์ Facebook รับสิทธิ์ฟรี +5 (ในการ์ดบัญชี)
  buy.js       หน้า "ซื้อสิทธิ์ใช้งาน" (ปุ่ม #buyLicense): QR พร้อมเพย์ (SVG สร้างจาก payload จริง, static) + บัญชีธนาคาร + โปรโมชั่น (500฿/3เดือน, 1000฿/ถาวร) + แนบสลิป -> ส่งเข้าแชทแอดมินผ่าน HFChat.attachToAdmin
  presence.js  ตัวนับผู้เข้าชม+ออนไลน์ (ซ้ายล่าง, เห็นเฉพาะแอดมิน)

functions/api/
  _lib.js            core: PBKDF2, HMAC token, verifyGoogleToken, requireAccount, requireOwner,
                     isOwner, stateOf, notifyOwners, clientIp, TRIAL_MAX, handler()
  _bonus.js          ensureBonus(): สร้างตาราง device_trials + คอลัมน์ trial_bonus/share_claimed/banned (lazy)
  _presence.js       ensurePresence(): ตาราง presence + คอลัมน์ banned (lazy)
  google.js          verify Google ID token -> upsert บัญชี (บันทึก created_ip)
  config.js          คืน googleClientId
  flash.js           หักสิทธิ์ทดลอง 1 ครั้ง (กันโกง: ต่อ fingerprint + ต่อ IP, บล็อก banned)
  share-bonus.js     ให้ +5 ครั้งเดียว/บัญชี + ครั้งเดียว/อุปกรณ์, แจ้งแอดมิน
  visit.js           presence heartbeat + ตัวนับผู้เข้าชม (public)
  notifications.js   GET=toast(mark seen) / POST=ประวัติ(ไม่ mark)
  request-days.js    ลูกค้าขอเติมวัน -> แจ้งแอดมิน
  chat/send.js       ส่งข้อความ + แนบรูป/ไฟล์ (ลูกค้า/guest -> แอดมิน, แอดมิน -> ลูกค้า)
  chat/thread.js     ดึงบทสนทนา 1 ห้อง (+mark read) — ส่งเฉพาะ metadata ของไฟล์แนบ ไม่ส่ง base64
  chat/att.js        ดึงไฟล์แนบ 1 ชิ้น (base64) แบบ lazy + ตรวจสิทธิ์ (เจ้าของห้อง/แอดมิน)
  chat/admin/threads.js  owner: รายการแชททุกคน + ยังไม่อ่าน
  chat/_util.js      ensureChat(), threadEmail(), guestKey()
  admin/list.js      owner: รายชื่อลูกค้า
  admin/users.js     owner: ผู้ใช้ + สถานะออนไลน์ + banned + IP
  admin/ban.js       owner: แบน/ปลดแบน/ลบบัญชี
  admin/grant.js     owner: เติมวันใช้งาน (day-based)
  admin/revoke.js    owner: ถอนสิทธิ์
  admin/notify.js    owner: ส่งข้อความลอยหาลูกค้า

assets/bins/   ไฟล์ .bin ดิบ (สต็อก) + manifest.json     — build เข้ารหัสเป็น .enc (ใช้ตอนทดลองได้)
assets/tunes/  ไฟล์จูนสำเร็จรูป + manifest.json          — build เข้ารหัสเป็น .enc (เฉพาะลูกค้าที่ซื้อ/paid เท่านั้น)
assets/defs/   นิยาม XDF (ตารางจูน) + manifest.json     — build เข้ารหัสเป็น .enc
studio/        แอป UI แยก (index.html + wire.js)
```

---

## 3. ลำดับการโหลด js ใน index.html (สำคัญ)
`net.js` ต้องมาก่อน poller อื่น จากนั้น `fp.js`, แล้ว `share.js`, engine (`link/ecu/...`),
`app.js`, และท้ายสุด `chat.js` → `notify.js` → `admin.js` → `presence.js`
(build.js ใส่ `?v=<buildId>` ให้ js/ ทุกไฟล์อัตโนมัติเพื่อ bust cache)

---

## 4. โมเดลสิทธิ์ / กันโกง
- สมัคร Google = ทดลองฟรี 5 ครั้ง (`TRIAL_MAX` ใน _lib.js)
- แชร์ Facebook = +5 (ครั้งเดียว/บัญชี + ครั้งเดียว/อุปกรณ์)
- `trialLeft = TRIAL_MAX + trial_bonus - trial_used` (คิดใน stateOf)
- **ระดับสิทธิ์ 2 ชั้น** (assets.js): `licensed()` = จ่ายแล้ว **หรือ** ทดลองเหลือ (ใช้ไฟล์สต็อก/XDF, ดูดรอม 32/48/64 ได้) · `paidLicensed()` = จ่ายจริงเท่านั้น (ไม่รวมทดลอง) → ใช้กับ **ไฟล์จูน** (HFAssets.tune, ปุ่ม #tuneUse) และ **ดูดรอม 256/384KB**. ไฟล์จูนทุกคนเห็นรายการได้ แต่กดใช้แล้วถ้าไม่จ่ายจะเด้งหน้า "ซื้อสิทธิ์" (HFBuy)
- การหักสิทธิ์จริงอยู่ที่ `POST /api/flash` (atomic UPDATE) — มีไลเซนส์ = ไม่จำกัด
- **กันเปลี่ยนอีเมลรับสิทธิ์ซ้ำ:** นับสิทธิ์ฟรีรวม **ต่อ device fingerprint** (หลัก) และ **ต่อ IP ตอนสมัคร** (สำรอง). ข้อความตอนบล็อกเหมือน "ใช้ครบ 5 ครั้ง" เป๊ะ ไม่เปิดเผยกลไก
- เว็บอ่าน IMEI ไม่ได้ — fingerprint (js/fp.js) คือสัญญาณต่ออุปกรณ์ที่ดีที่สุด

---

## 5. ฐานข้อมูล D1
- Database: `honda-flash-studio` (binding `DB`)
- `schema.sql` มีตารางหลัก; ตาราง/คอลัมน์ที่เพิ่มภายหลังถูก **สร้างอัตโนมัติตอนรันไทม์** (lazy) ไม่ต้อง migrate เอง:
  - `chat` (chat/_util.js), `device_trials` (_bonus.js), `presence` (_presence.js)
  - คอลัมน์ `accounts.trial_bonus / share_claimed / banned`
- ตารางหลัก: `accounts`, `notifications` (+ `license`/คีย์ ตาม schema.sql)

---

## 6. Env / Secrets (ตั้งใน Cloudflare Pages → Settings → Environment variables)
- `HFS_SECRET` — ลับ สำหรับ sign HMAC session token
- `GOOGLE_CLIENT_ID` — สำหรับ verify Google ID token (public ได้)
- (asset key สุ่มใหม่ทุก build โดย build.js ไม่ต้องตั้ง)
**เก็บแยกนอก repo (ไม่รวมในบันเดิลนี้ และห้ามแจกจ่าย):**
- Private key ECDSA สำหรับเซ็นไลเซนส์ + ตัว keygen / KeyManager.html
- `cf.json` / token Cloudflare
> บันเดิลนี้ไม่มีคีย์ลับใดๆ (ตรวจแล้ว) — ต้องนำ secrets ข้างบนมาตั้งเองในที่ dev ใหม่

---

## 7. Build / Deploy
```bash
npm install
node build.js        # -> dist/ (obfuscate js, เข้ารหัส assets, ใส่ ?v=buildId)
```
Deploy: push ขึ้น `main` → Cloudflare Pages build (`npm install && node build.js`, output = `dist/`) และ deploy อัตโนมัติ
- ต้องผูก D1 binding `DB` และตั้ง env `HFS_SECRET`, `GOOGLE_CLIENT_ID` ใน Pages
- เรื่อง cache: ถ้า js ไม่อัปเดต ใช้ Purge Everything + ตรวจ `?v=` ใน index.html

---

## 8. จุดที่ควรรู้ / TODO ที่ค้าง
- แชท guest ยังไม่มี rate-limit ฝั่งเซิร์ฟเวอร์ (กันสแปมได้ถ้าจำเป็น)
- ตัวนับผู้เข้าชม /api/visit เขียน D1 ทุก ~45 วิ/คน (ถ้าทราฟฟิกสูงมาก ย้ายไป KV/cache ได้)
- read-rom: ด่าน init ทำให้ยืดหยุ่นแล้ว; ถ้าเจอรุ่นที่ติดขั้น "ยืนยันสิทธิ์อ่าน ROM" อาจต้องผ่อนเช่นกัน
- read-rom รองรับหลายขนาด (ตั้งที่ `READ_MAP` ใน read-rom.html): 32/48/56/64KB (Keihin เล็ก, 16-bit), 96/128KB (Keihin ใหญ่), 256/384KB (Shindengen), 1MB (Keihin). ใช้คำสั่งอ่าน 0x82 ต่อยอดเป็น 3-byte address (bank:offset) สำหรับ >64KB, มี probe บล็อก (240/128/64/12) + fallback, กันเฟรมคร่อม bank. ทุกขนาดทดสอบกับกล่องจริงแล้ว = โหมดพร้อมใช้ ไม่มีข้อความเตือน. **base (จุดเริ่มดูด) = จุดเขียนแฟลชของกล่อง**: เล็ก=0x10000−size (32→0x8000,48→0x4000,56→0x2000); 96→0x8000, 128→0xE0000, 256/384→0x0, 1024→0x0. 256/384 ยืนยันกับกล่องจริงแล้ว; 56/96/128/1024 derived จากโค้ดแฟลชที่ใช้งานจริง (96KB ยืนยันจากชื่อไฟล์ "_8000-1FFFF")
- สิทธิ์ดูดรอม: ทดลองได้ **32/48/56/64/96**; ขนาดใหญ่ (128/256/384/1024) ต้อง paidLicensed()
- ไฟล์จูน (assets/tunes) sync จากโฟลเดอร์ลูกค้า "H:\...\MZA-TUNER33\ไฟล์จูน" (36 ไฟล์) ชื่อ label ตัดคำรก (.bin ซ้ำ/mo_) ออก
- หมายเหตุ XDF: ไฟล์ XDF ของลูกค้าส่วนใหญ่เป็น **binary TunerPro** (magic 05 22 97 00) แต่ HFXdf อ่านเฉพาะ **XML** (`<XDFFORMAT>`/`<XDFTABLE>`) — ต้อง export เป็น XML ก่อนถึงจะเพิ่มลง assets/defs ได้ (เพิ่มรุ่นที่ขาด: K64-N04, K04-A71, KZZ-902, K0B-T01/Forza300, KYJ-971/CBR250, K45-N42/CBR150, KZZ-J01)
- การให้สิทธิ์แชร์ตรวจ "ไป FB แล้วกลับมา" + ปุ่ม "กดรับสิทธิ์" เป็นตาข่าย (เว็บยืนยันการโพสจริงไม่ได้)
- ไฟล์แนบในแชทเก็บเป็น base64 ใน D1 (คอลัมน์ `chat.att_data`) จำกัด ~2MB/ชิ้น (`ATT_MAX` ใน chat/_util.js + js/chat.js) รูปถูกบีบอัดฝั่ง client (≤1600px, JPEG). ถ้าในอนาคตปริมาณไฟล์เยอะมาก ย้ายไปเก็บ R2 ได้ (ต้องเพิ่ม R2 binding ใน Pages) โดยเปลี่ยนเฉพาะ send.js/att.js ให้ put/get จาก R2 แทนคอลัมน์

ดูประวัติการแก้ทั้งหมดใน `git log` (รวม .git มาด้วยในบันเดิลนี้)
