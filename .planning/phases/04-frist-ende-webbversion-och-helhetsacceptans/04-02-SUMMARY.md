---
phase: 04-frist-ende-webbversion-och-helhetsacceptans
plan: 02
subsystem: web-review-export-prompt
status: implemented-bounded-verification
tags: [canvas, native-export, png, zip-store]
requires: [04-01]
provides: [timeline-review, flattened-annotations, edited-video-export, manual-prompt-package]
affects: [04-03]
tech-stack:
  added: []
  patterns: [shared-source-clock-rendering, isolated-export-video, flattened-png]
key-files:
  created: [web/lib/annotations.mjs, web/lib/export.mjs, web/lib/zip.mjs, web/tests/smoke-browser.mjs]
  modified: [web/index.html, web/styles.css, web/app.mjs, web/lib/domain.mjs]
completed: 2026-10-18
---

# Plan 04-02: Granskning, utplattning och redigerad export

Teknisk kandidat implementerad och genom grundprov. Precisa dekodade pixel-/tonprov och resursmätning överlämnas till huvudagenten i 04-03; dessa markeras inte godkända av smoke.

Granskningen visar en canvas och använder källtider för trim, mittklipp och tidsstyrda svarta rektanglar. Uppspelning följer behållna intervall; pausad seek kan inspektera källan. renderFrame används både i granskning och videoexport. Svarta rutor använder full opacitet och utåtrundade pixelgränser. Drag samt numeriska kontroller finns.

Bilddialogen ger penna, ellips, rektangel, pil, svart övertäckning och text, med undo/redo, högst 64 actions och 1 024 punkter. En basbitmap och åtgärdslista används under redigering. Sparade bilder är utplattade PNG. Arbetsytan har högst tolv bilder, uttryckligt urval/ordning och små separata thumbnails; tolv fullstora bilder avkodas inte samtidigt.

runExport använder separat video/canvas och native MediaRecorder i realtid. Ljud går via en egen AudioContext till MediaStreamDestination utan högtalaranslutning. Inspelare/ljud pausas före seek mellan intervall och en 65 ms codecguard slutar före klippgränsen. Jobbet har fryst snapshot, framdrift och avbrott. Fel avbryter aktivt intervall, tar bort egen partial och bevarar källa/föregående export. Timerhandles, tracks, video och AudioContext stängs. URL:er släpps före resultatdispose. Varje färdig video har eget generationsnamn för direkt ny nedladdning.

Originalunderlaget bevaras separat från redigerbart utkast. Generering från original är explicit; ersättning av ändrat utkast kräver tydligt produktval. Textkopiering använder aktuell draft med markerbar fallback. PNG-kopiering har explicit nedladdningsfallback. ZIP STORE med CRC32 innehåller bara aktuell draft och valda PNG. ZIP-jobb serialiseras och nedladdningsleases har antal-/bytegränser. Video levereras separat. UI beskriver avsaknad av webb-STT, Windows FileDrop och Windows projektimport.

## Körda prov

- Domän-/lagrings-/capture-/serverproven: 18 passerade, 0 fel/skips.
- `rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite review`: 9 smoke-steg passerade efter senaste produktändring. Provet kör syntetisk native capture, bildannotation/utplattning, bevarat original och ändrad draft, faktisk ZIP-download, native redigerad videodownload och avkodad återimport, följt av reset utan sidfel eller levande fixturetracks.
- ZIP-unit jämför faktiska STORE-poster, aktuella promptbyte och PNG-byte. Domän-unit jämför halvöppna intervall, bildurval och redaktionsgränser.

## Avgränsningar och nästa ägare

Smoke bevisar körbar grund och avkodningsbar nedladdning. Det bevisar inte ännu toleranser för längd, bild-/segmentordning, bortklippta toner, AV-synk, alla sex verktygs pixlar eller resource accounting i riktig browser. Huvudagenten har förberett oberoende syntetiskt tresegmentsprov och äger slutlig browser-proof.mjs, paket, dokumentation och prestanda. Fysisk capture, ljudenheter, DPI och Claude/Codex-inklistrning förblir human_needed.

Inga stubbar eller externa runtimeanrop infördes. Ingen egen commit/push eller Windowsändring gjordes. Git och kravstatus uppdateras av huvudagenten.

## Self-Check: PASSED inom angiven grundomfattning

Produkt- och testfiler finns och de redovisade proverna passerar. Precisions- och acceptansbelägg återstår enligt ovan.
