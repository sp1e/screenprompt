---
phase: quick-261020-asp
plan: 01
status: complete
owner: Claude Code
---

# Spärra autostart för osignerade kopior i OneDrive

Simon bad om åtgärden 2026-10-20 efter UX-granskningen av Windows 1.0.1. Rutan "Starta med Windows" sa "Autostart är på", och Microsoft Defender tog sedan bort EXE-filen och Run-värdet (`SuspiciousFileInRunKey`, 2026-10-19 01:09).

## Ramar

- Appen får inte skriva Run-värdet för en osignerad kopia under OneDrive. Att slå av en befintlig registrering ska fortsätta fungera.
- Spärren gäller hemfönstret, ikonmenyn och `--enable-autostart`.
- Inga undantag i Defender, ingen återställning ur karantän och ingen skrivning av Run-värdet under proven.

## Uppgifter

1. `StartupRegistration.BlockReason`: OneDrive-rötter från `OneDrive`, `OneDriveCommercial` och `OneDriveConsumer` plus Authenticode-kontroll med `WinVerifyTrust` utan UI och nätverk. `SetEnabled(true)` kastar när spärren gäller.
2. Hemfönstret: grå ruta med förklaring under. Ikonmenyn: grått val med texten "(spärrad i OneDrive)".
3. CLI: `--enable-autostart` avslutar med kod 3 utan att skriva. `--status` visar `autoStartBlockedReason`. `Install-Startup.ps1` förklarar kod 3.
4. Verifiering: regeln i kärnverifieringen och ett fristående prov mot det byggda bygget.
