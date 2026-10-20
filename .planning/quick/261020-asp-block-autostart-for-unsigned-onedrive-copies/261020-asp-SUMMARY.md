---
phase: quick-261020-asp
plan: 01
status: complete
physical_acceptance: human_needed
---

# Autostart spärrad för osignerade kopior i OneDrive

En osignerad `ScreenPrompt.exe` under en OneDrive-rot kan inte längre slå på autostart. Hemfönstret visar rutan grå med förklaringen under, och ikonmenyn visar "Starta med Windows (spärrad i OneDrive)". `--enable-autostart` avslutar med kod 3 utan att skriva Run-värdet. Finns en registrering redan går den att slå av från alla tre ställena.

Regeln ligger i `StartupRegistration.BlockReason`. Signaturen kontrolleras med `WinVerifyTrust` utan UI, spärrkontroll eller nätverkshämtning. En signerad kopia eller en kopia utanför OneDrive släpps igenom.

## Verifiering 2026-10-20

- Bygge: appen och kärnverifieringen bygger med 0 varningar (TreatWarningsAsErrors).
- Fristående prov mot den byggda `ScreenPrompt.dll`: 6/6. Osignerad i OneDrive spärras, signerad i OneDrive släpps, utanför OneDrive släpps, syskonmappen `OneDrive - Org2` släpps, skiftläge och avslutande snedstreck hanteras.
- Riktiga filer: en kopierad `dotnet.exe` (Authenticode Valid) i OneDrive släpps, den nya `ScreenPrompt.exe` i OneDrive spärras och samma EXE i `%TEMP%` släpps.
- Bygget i OneDrive: `--status` gav version 1.0.1 och `autoStartBlockedReason` satt. `--enable-autostart` gav exitkod 3. Run-värdet `ScreenPrompt.sp1e` saknades före och efter.
- `--ui-proof` visar den grå rutan och förklaringen i båda teman. Bilder och statusfiler ligger lokalt i `artifacts/autostart-guard-20261020-215624/`.

Kärnverifieringen (`ScreenPrompt.Verification`) kördes 2026-10-20 när Simon sa att urklippet var fritt. Den fick den nya kontrollen `startup.blocked-for-unsigned-onedrive-copy`.

- Utan fas 3-argumenten: 18/18.
- Med fas 3-argumenten som i `Verify-Release.ps1`, rapportrot `artifacts/autostart-guard-20261020-215624/core-full/`: 26/27. `phase3.live.real-local-chunks-skip-old-preview-and-cancel-cleanly` gav motorfelet "Den lokala motorn kunde inte transkribera ljudet.", samma fel som `native-package/core.json` fick i 1.0 med en lång rapportrot.
- Omprov med kort rapportrot `artifacts/verification/v1.0/u/`: 27/27. Motor och modell kom från `artifacts/candidate-1.0.1/win-x64/transcription` och `artifacts/dependencies/models/ggml-base-q5_1.bin`.

Inget nytt paket är byggt; 1.0.1-arkivet saknar spärren.

## Kvar

- Handprov: öppna hemfönstret och ikonmenyn från en kopia i OneDrive och kontrollera texten.
