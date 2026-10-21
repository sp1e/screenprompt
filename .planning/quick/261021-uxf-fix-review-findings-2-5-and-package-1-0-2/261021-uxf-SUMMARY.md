---
phase: quick-261021-uxf
plan: 01
status: complete
physical_acceptance: human_needed
---

# Granskningsfynd 2–5 och paket 1.0.2

Fynd 2–5 från UX-granskningen 2026-10-20 är åtgärdade i källcommit 4008f84. Version 1.0.2 är paketerad från 3ceaf68. Fynd 6 (temaväljaren i fyra fönster) lämnades som det är: valet fungerar i varje fönster och inget belägg visar att dubbleringen stör.

- **Bildlistan** i promptgranskningen visar "Bild 1 · bildruta med ritning", "bildruta ur videon" eller "tagen under inspelningen". Numret följer raden efter Flytta upp/ned.
- **Inaktuellt transkript** får en egen rad i rollen Danger: "Originaltranskriptet gäller inte längre: ljudkällor eller tidslinje har ändrats. Transkribera igen innan du kopierar prompten." Källor, språk och motor visas som mikrofon, datorljud, engelska och lokal eller extern tjänst.
- **Tider** i videogranskningen visar decimalkomma även på en en-GB-dator. `SwedishNumericUpDown` läser både "1,5" och "1.5". Standardfältet hade läst "1,5" som 15 under en-GB. Övriga kulturberoende anrop är orörda.
- **Tomma listor** för mittavsnitt, övertäckningar och markerade bilder visar hur de fylls. Återställ, Ta bort och Öppna är grå tills en rad är vald. Statusraden säger "borttagna mittavsnitt" i stället för "mittklipp".

## Verifiering 2026-10-21

- Bygget av appen och båda UI-sviterna gav 0 varningar (TreatWarningsAsErrors).
- `ScreenPrompt.Ui.Verification`: 14/14. De nya kontrollerna gäller tom lista och grå knapp, listraden "00:00,500 – 00:01,250", att knappen tänds vid vald rad och att tidsfältet läser komma och punkt.
- `ScreenPrompt.Prompt.Ui.Verification`: 28/28. Kontrollerna gäller den separata varningsraden i rollen Danger, att testets "microphone" och "en" visas på svenska och radtexterna "Bild 1–3 · bildruta med ritning".
- Skärmbilder: `--video-ui-proof` och promptsvitens temabilder visar ändringarna i ljust och mörkt tema (lokalt i `artifacts/ux-fix-20261021/ui/` och `artifacts/verification/v1.0/w/`).
- Kandidat `artifacts/candidate-1.0.2/win-x64`: 36 filer, ProductVersion 1.0.2+3ceaf68. `--status` gav version 1.0.2 och `autoStartBlockedReason` satt. HKCU Run saknar `ScreenPrompt.sp1e`.
- Arkiv `artifacts/packages/ScreenPrompt-1.0.2-win-x64.zip`, SHA-256 DAF704CBFF9828E37BF0C15678EA2A3D72EBDE70B705C5D296EA0ABBD4AA52A7. `Package.ps1` jämförde varje post mot kandidatens hashar.

Kärnsviten (`ScreenPrompt.Verification`) kördes 2026-10-21 när Simon sa att urklippet var fritt, med fas 3-argumenten och motorn från `artifacts/candidate-1.0.2/win-x64/transcription`. Två körningar (`artifacts/verification/v1.0/x/` och `y/`) gav båda 26/27. `phase3.live.real-local-chunks-skip-old-preview-and-cancel-cleanly` transkriberade det första avsnittet rätt ("0–20 s: This is a local test recording …") men väntade förgäves i 70 s på det andra. Processorn låg på 100 % före och efter omprovet, och OneDrive använde 1,9 GB arbetsminne. Samma svit med samma låsta motorfiler gav 27/27 den 2026-10-20. `LiveTranscriptionSession` och provet är oförändrade sedan dess. Hög belastning är en trolig förklaring, men den är inte fastställd. De övriga 26 kontrollerna passerade, bland dem alla urklippsprov och `startup.blocked-for-unsigned-onedrive-copy`.

Capture-, media- och transkriberingssviterna kördes inte mot 1.0.2. Ändringen rör bara Windows-projektets fönster.

## Kvar

- Handprov med 1.0.2: promptgranskning efter ändrad tidslinje, videogranskningens tidsfält med komma och de tomma listorna.
- Omprov av livetextprovet när datorn är mindre belastad.
- Installation kräver IT-undantag eller signerad kopia utanför OneDrive.
