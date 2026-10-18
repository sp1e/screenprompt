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
