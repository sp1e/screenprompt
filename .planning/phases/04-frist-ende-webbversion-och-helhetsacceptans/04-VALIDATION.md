---
phase: 04
slug: 04-frist-ende-webbversion-och-helhetsacceptans
status: technically-verified-human-needed
nyquist_compliant: true
wave_0_complete: true
created: 2026-10-18
---

# Fas 4: Validering

Plan 04-01 skapar testgrunden före sina verifieringskörningar: `web/tests/domain.test.mjs`, `web/tests/storage.test.mjs`, `web/tests/browser-proof.mjs` och `scripts/Verify-Web.ps1`. Använd installerad Playwright och node:test. Råunderlag ligger i ignorerade `artifacts/verification/phase4`. Markera inte testgrunden som färdig eller nyquist_compliant förrän motsvarande prov har verifierats.

| Plan/våg | Krav | Bevis och kommando |
|---|---|---|
| 04-01 / 1 | WEB-01, PERF-01 | Domän, FIFO, bytegränser och cacheägarskap: `rtk node --test web/tests/domain.test.mjs web/tests/storage.test.mjs` |
| 04-01 / 1 | WEB-01, UI-01 | Native capture/import med syntetiska källor, capability-fel och temagrund: `rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite capture` |
| 04-02 / 2 | WEB-01 | Dekodad nedladdning med rätt längd/segment/pixlar/toner, PNG/ZIP/draft/urval och avbrott: `rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite review` samt domänproven ovan |
| 04-03 / 3 | WEB-01, UI-01 | Hela flödet, OPFS/RAM/fel, båda teman, tangentbord och dialoger: `rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite release` |
| 04-03 / 3 | PERF-01 | Hela isolerade browserträdet och separat renderer-heap: `rtk proxy powershell -NoProfile -File scripts/Measure-Web.ps1 -Cycles 3 -WarmupSeconds 15 -SampleSeconds 60` |
| 04-03 / 3 | WEB-01 | Manifest och browserproof av extraherade paketbyte: `rtk proxy powershell -NoProfile -File scripts/Package-Web.ps1` |

Kör relevanta kortprov efter ändring och planens svit före SUMMARY. Delprov bör ge återkoppling inom 60 s. Obligatoriska fel eller saknade belägg ger felkod. Injektion ersätter endast källor med egen canvas/oscillator före sidladdning; tester anropar aldrig verklig skärm eller mikrofon. MediaRecorder, export, playback, avkodning och downloads förblir native.

## Långkörande prov

Native export går i realtid. Femminutersgräns, längre export och 15 s uppvärmning + 60 s vila före/efter tre arbetscykler körs som separata steg med framdrift och råkvitton. Ingen tvingad GC. Redovisa browser/version och processträd, normaliserad CPU, Working Set, Private Bytes och renderer-heap separat. Aktiv capture/export får egna värden. Överför inte Windowsgränsen 100 MB till ett löfte om hela Chrome. Bestäm frame-/codec-tolerans före bedömning; färg-/tonprov ska visa både behållet och borttaget innehåll. Kontrollera frigjorda tracks, writers, AudioContext, URL:er och renderloopar efter avbrott/reset.

## Human-needed

Fysisk skärm-/fönster-/områdesväljare, riktiga ljudenheter/synk, DPI, Claude/Codex-inklistrning och oprövade browserkombinationer kräver användarprov. Dokumentera dem i 04-HUMAN-UAT.md. Fas 2/3:s kvarstående prov behåller status. Ingen ny användargrind införs före det redan godkända bygget.

Slutkvitto 2026-10-18: 18 enhetstester, 11 fulla browserprov på extraherat paket, manifest/start/reuse/stop samt fulla resursfönster före/efter tre cykler passerade. Ingen användaracceptans tillskrivs dessa prov. Se docs/VERIFIERING-FAS-4.md.
