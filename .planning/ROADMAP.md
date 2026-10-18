# Roadmap: ScreenPrompt

## Phase 1: Windows-grund och tekniska verifieringar
Mål: körbar native tray-app, manuell skärmbild, annotering, bild/text/fil-urklipp, autostart och verklig prestandarapport. Separat videoartefakt för att verifiera filkopiering. Mottagarnas faktiska inklistring redovisas separat.
- [x] 01-01-PLAN.md: grund implementerad och tekniskt verifierad; fysisk användaracceptans återstår.

## Phase 2: Inspelning och videoredigering
Mål: hårdvarukodning där provad, område/fönster/skärm, separata ljudkällor, live-markeringar, manuella bilder, tidslinje, klipp, övertäckningar och frivillig projektlagring.

- [x] 02-01-PLAN.md: Windows 0.2 implementerad, tekniskt verifierad, paketerad och installerad. Full användaracceptans har status `human_needed`.
- Tekniska belägg: 54 kontroller, båda viloproven, femminutersprov och redigerad export. Se `docs/VERIFIERING-FAS-2.md`.
- Handprov: verkliga mål/DPI, ljudenheter/synk, live-markeringar, mottagarinklistrning och ny inloggning enligt fasens `02-HUMAN-UAT.md`.
- Inspelningsstandard: provad programvarukodning med låg latens. Media Foundations hårdvarukodning underkändes på måldatorn; FFmpegs separata AMD-export klarade provet.

## Phase 3: Transkribering och prompt
Mål: lokal efterstopp-transkribering, valbar live/extern transkribering, svenska/engelska, originaltranskript, promptförslag och granskad AI-överlämning.

- [x] Teknisk kärna i 03-01-PLAN.md: Windows 0.3, lokal motor, separat promptarbetsyta, valt bildurval och uttryckliga live-/externa tillval. 150 kontroller och båda viloproven passerade.
- [ ] Full fasacceptans: svenska/blandat språk, faktiska ljudkällor och liveinspelning, egen extern leverantör samt Claude/Codex-inklistrning. Status `human_needed`; se fasens `03-HUMAN-UAT.md`.
- Detaljer och kandidatidentitet: `docs/VERIFIERING-FAS-3.md`. Fas 2:s öppna handprov kvarstår.

## Phase 4: Fristående webbversion och helhetsacceptans
Mål: webbinspelning och granskning med tydliga funktionsgränser, export utan Windowsberoende, båda teman och genomgående användarprov.

Alla fyra faser ingår i kravbilden. Windows-grunden, fas 2 och fas 3:s tekniska kärna är levererade med kvarstående handprov. Full fas 3 hålls öppen för kvalitets-/tillvalsprov. Fas 4:s tekniska webbversion är levererad; full fas- och produktacceptans är human_needed. En färdig implementationsplan innebär inte full produktacceptans.

- [x] 04-01: fristående capture/import, begränsad lagring och lokal statisk server.
- [x] 04-02: granskning, videoexport, bildmarkering och promptpaket.
- [x] 04-03: avkodade prov, resurser, extraherat paket och Impeccable-UI med dokumenterat designsystem.
- [ ] Handprov och helhetsacceptans enligt 04-HUMAN-UAT.md; tidigare fas 2/3-prov kvarstår.

## Phase 5: Version 1.0 och slutverifiering
Goal: Leverera tekniskt verifierade Windows 1.0.0 och webb 1.0.0-web med rättade avbrott, sammanhängande versions-/paketväg, aktuell resursrapport och spårbara paket. Full fysisk användaracceptans redovisas separat som human_needed.

Tillagd 2026-10-18 enligt Simons uppdrag att fortsätta utvecklingen till version 1.0. Befintlig kravbild består; inga nya produktfunktioner eller publik drift ingår.

Requirements: WIN-01, WIN-02, CAP-01, CAP-02, CLIP-01, CLIP-02, PERF-01, REC-01, REC-02, REC-03, EDIT-01, STT-01, PROMPT-01, SAVE-01, WEB-01, UI-01.

Plans: 3 sekventiella planer.
- [x] 05-01-PLAN.md: avbrott och sen städning i webbimport/export.
- [x] 05-02-PLAN.md: version 1.0, separat kandidatbygge och verifierbar paketering.
- [x] 05-03-PLAN.md: extraherade paketprov, resursmätning, slutrapport och privat källpush.

Teknisk 1.0-leverans: lokal Windows- och webbpaketering verifierad. Se `docs/VERIFIERING-1.0.md` för prov, resursmått och tidigare misslyckade körningar. Full produktacceptans är fortsatt **human_needed**; Simon valde att leverera med handproven kvar.
