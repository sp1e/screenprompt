---
phase: 04-frist-ende-webbversion-och-helhetsacceptans
plan: 01
subsystem: web-capture-storage
status: implemented-bounded-verification
tags: [web, native-media, opfs, web-locks]
requires: []
provides: [standalone-web-shell, bounded-capture, temporary-storage, loopback-server]
affects: [04-02, 04-03]
tech-stack:
  added: []
  patterns: [vanilla-es-modules, native-media-recorder, owned-sinks]
key-files:
  created: [web/index.html, web/styles.css, web/app.mjs, web/lib/domain.mjs, web/lib/storage.mjs, web/lib/media.mjs, web/lib/capture.mjs, scripts/Serve-Web.mjs, scripts/Start-Web.ps1, scripts/Verify-Web.ps1]
completed: 2026-10-18
---

# Plan 04-01: Webbskal, capture och lagring

Teknisk kandidat implementerad. Grundproven passerar; huvudagentens samlade browser-, prestanda- och paketprov i 04-03 återstår. Fysiska källor och användaracceptans har inte provats.

Webbskalet har svenska kontroller, system/ljust/mörkt tema och sparat explicit val. Capture startar getDisplayMedia direkt från klicket, begär mikrofon och datorljud separat, visar faktiska ljudspår och använder native MediaRecorder. Källans videospår återanvänds när faktiska mått/fps uppfyller 720p20; canvas används som normaliseringsreserv. Inspelning stoppar vid 300 sekunder. Avbrott hanterar även sent anlända display- och mikrofonlöften.

TemporaryStore har OPFS med Web Lock under filens hela ägarskap, FIFO, 16 MiB väntande byte och 128 MiB filgräns. RAM-reserven räknar 64 MiB gemensamt över egna sinks och resultat. Fel i create/write/close/getFile tar bort egen partial och släpper låset. Rensning berör appens namngivna, olåsta filer. Import kontrollerar byte, avkodning, dimensioner och ändlig längd; WebM utan längdmetadata får en begränsad seek till 301 sekunder. Gammal källa består vid importfel.

Servern exporterar createWebServer({webRoot, port, host}) och har CLI --web-root/--port. Den binder 127.0.0.1 och serverar en fast lista produktfiler. Den avvisar andra metoder, Host/Origin, otillåtna sökvägar och symlänkar, och skickar CSP med connect-src 'none'. Start-Web använder hidden helper och återanvänder enbart server med rätt hälsoidentitet och webbrot.

## Körda prov

- `rtk node --test web/tests/domain.test.mjs web/tests/storage.test.mjs web/tests/capture.test.mjs web/tests/server.test.mjs`: 18 passerade, 0 fel/skips. Omfattar intervall, opak pixelavrundning, prompt/ZIP, FIFO, gemensam RAM-budget, OPFS-fel, aktiv/annan fil, pending chooser/mikrofon och servergränser.
- `rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite capture`: 5 smoke-steg passerade i native Chromium. Syntetisk capture, nekad mikrofon, sen chooser efter avbrott, temaväxling och reset. Inga sidfel eller levande fixturetracks efter reset.
- Ljust och mörkt helsidesunderlag under `artifacts/verification/phase4/smoke/` granskades visuellt.

## Avgränsningar och nästa ägare

Grundharnessen är `web/tests/smoke-browser.mjs`; Verify-Web föredrar huvudagentens kommande browser-proof.mjs. Smoke använder installerad Playwright via lokal absolut sökväg och en autoplayflagga. Huvudagenten ersätter denna testentry för portabel verktygsupptäckt och kör det samlade beviset utan autoplayundantag. Fullt tvåfliksprov i riktig browser, femminutersprov, mobil/tangentbord, tillstånd vid alla fel och mätningar återstår i 04-03. Mockat låsprov bevisar logiken, inte faktisk browserkonkurrens.

Ingen commit, push, Windowsändring eller deployment gjordes av exekveringsagenten. Huvudagenten äger integration, statusuppdatering och Git enligt mandatet.

## Self-Check: PASSED inom angiven grundomfattning

Angivna produkt- och testfiler finns. Testkommandona ovan passerar. Samlad fasacceptans är inte markerad klar.
