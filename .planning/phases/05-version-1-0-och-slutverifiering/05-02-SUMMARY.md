---
phase: 05-version-1-0-och-slutverifiering
plan: 02
status: complete
subsystem: release
tags: [windows, powershell, provenance]
requires: [05-01]
provides: [version-1.0-candidate-build, parameterized-six-suite-verification, strict-packagers]
affects: [05-03]
tech-stack:
  added: []
  patterns: [separate-candidate-build, hash-bound-verification]
key-files:
  created: [Directory.Build.props, scripts/Verify-Release.ps1]
  modified: [scripts/Build.ps1, scripts/Package.ps1, scripts/Package-Web.ps1, scripts/Verify-Phase3.ps1, README.md, docs/BEROENDEN.md, docs/WEBBVERSION.md]
key-decisions:
  - Build uses a new output directory and never installs a shared model.
  - Native packaging requires the exact clean commit recorded by the build.
  - Verification records skipped clipboard cases as incomplete, never passed.
completed: 2026-10-18
---

# Fas 5 plan 02: 1.0-kandidat och releaseverktyg

Windowsassemblies har produktversion 1.0.0. Byggning skapar en separat kandidat och verifiering använder sex befintliga sviter mot kandidatens DLL-filer. Paketering kräver ren källa, rätt version och nya målsökvägar.

## Commits

- `2b45ff5`: gemensam produktversion, separat bygge och aktuella guider.
- `ed26651`: parametriserad verifiering och strikt Windows-/webbpaketering.

## Utfört

Build kopierar de 13 lokalt hämtade, låsta whisper-filerna och licensen till kandidaten. Det hämtar inga transkriberingsberoenden, kör inte `--install-local` och skriver inte i den delade modellmappen. Modellens SHA-256 var samma före och efter bygget: `422F1AE452ADE6F30A004D7E5C6A43195E4433BC370BF23FAC9CC591F01A8898`. Ingen installation eller autostart ändrades.

Byggkvittot ligger bredvid kandidatmappen och innehåller källcommit, dirty-status, version och hash för samtliga 36 filer. Båda packagerna vägrar skriva över tidigare mål. Windows kräver att byggkvittots rena commit är aktuell HEAD och kontrollerar samtliga kandidatfiler. Webben har en uttrycklig allowlist med 14 produkt-/start-/guidefiler. Båda skriver ZIP-poster med `/` och verifierar arkivets namn, antal, storlek och hash.

`Verify-Release.ps1` accepterar kandidat, rapportrot, syntetiska medier, runtime, modell och pin-fil som parametrar. `-Preflight` kontrollerar indata utan prov eller rapportskrivning. Full körning kräver en ny rapportmapp. Kärnsvitens ClipboardSnapshot och sekvenskontroller finns kvar; ej bevarbart eller externt ändrat urklipp ger ej körda prov och `allPassed=false`. Phase3-skriptet är en kompatibel ingång med ny rapportrot och skriver inte över historiska fas3-kvitton.

## Verifiering

```powershell
rtk proxy powershell -NoProfile -File scripts/Build.ps1 -OutputDirectory artifacts/candidate-1.0/win-x64
rtk proxy powershell -NoProfile -File scripts/Verify-Release.ps1 -ApplicationDirectory artifacts/candidate-1.0/win-x64 -ReportDirectory artifacts/verification/v1.0/native
rtk proxy powershell -NoProfile -File scripts/Package-Web.ps1 -Preflight
```

- **150/150 kontroller passerade:** core 26, media 29, capturekontrakt 9, UI-stängning 9, transkribering 51 och prompt-UI 26. Inga ej körda prov. Kärnsviten bevarade och återställde urklippet.
- Media omfattar format 2-rundresa och format 1 med tom promptarbetsyta. Produktversionen ändrar inte projektformaten.
- Kandidatens app-, media-, transcription- och worker-hash matchar sviternas uppmätta DLL-hash. Riktiga lokala whisper-/FFmpeg-processer använde syntetiska medier. Extern adapter använde lokal testtransport.
- Alla fem PowerShell-skript parserkontrollerades; `git diff --check` passerade.
- Båda packagerna avvisade dirty källa utan att skapa arkiv. Efter commit passerade webbens rena preflight med 14 filer. Native-packagern avvisade avsiktligt den tidigare kandidatens dirty-byggkvitto. Phase3-ingångens preflight passerade.

Kvitton under ignorerade artifacts:

- `artifacts/candidate-1.0/win-x64.build.json`
- `artifacts/candidate-1.0/win-x64.pins.json`
- `artifacts/candidate-1.0/shared-model-unchanged.json`
- `artifacts/candidate-1.0/packaging-dirty-rejected.json`
- `artifacts/candidate-1.0/dirty-candidate-rejected.json`
- `artifacts/verification/v1.0/native/suite.json` och sex delrapporter.

App-DLL SHA-256: `19CD7CB470234420EA9B9EA35CDBD296F511D6103C9FB390F5EC6EDF8E1E6BE5`.

## Begränsning och nästa steg

Kandidaten byggdes under kodändringen: kvittot anger korrekt `4839014ac86e19faee9e5c26afa0ca123c898389`, `sourceDirty=true`. Den är tekniskt provad men får inte paketeras som ren release. Plan 05-03 bygger en ny kandidat från den då rena källcommiten, verifierar slutliga byte och skapar paket. Ange en ny kandidat-/rapportmapp; inga befintliga mål ska raderas. Vid verifiering av extraherat Windows-paket anges byggningens pin-fil med `-DependencyPinsPath`.

Inga slutliga ZIP-filer skapades och ingen push gjordes i denna plan. Verkliga skärm-/mikrofonkällor, ljudsynk, DPI, inloggning och Claude/Codex-inklistrning är fortsatt **human_needed**.

## Avvikelser

Första byggförsöket avbröts av att `dotnet publish` inte accepterar `--locked-mode`. Skriptet använder nu MSBuild-property `RestoreLockedMode=true`. Den ofullständiga kandidatens mapp flyttades inom `artifacts/candidate-1.0` till `win-x64-incomplete`; det efterföljande bygget passerade. Slutpaketering har inte körts i förtid.

## Self-Check: PASSED

Båda produktcommits finns. Kandidat, pin-/byggkvitto och alla sex provrapporter finns. Sammanfattningens antal och hash kommer från aktuellt suite.json. Huvudagenten uppdaterar STATE och ROADMAP efter överlämningen.
