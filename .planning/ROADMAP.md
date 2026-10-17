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

## Phase 4: Fristående webbversion och helhetsacceptans
Mål: webbinspelning och granskning med tydliga funktionsgränser, export utan Windowsberoende, båda teman och genomgående användarprov.

Alla fyra faser ingår i kravbilden. Windows-grunden och fas 2 är levererade med kvarstående handprov. Fas 3 och 4 är inte påbörjade. En färdig implementationsplan innebär inte full produktacceptans.
