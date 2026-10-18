# State

Fas: 3 av 4, transkribering och prompt. Teknisk kärna levererad; full fasacceptans är `human_needed` och fas 3 hålls öppen.

Status 2026-10-18: Windows 0.3.0 är byggd, tekniskt verifierad, paketerad och installerad. 150 kontroller passerade utan fel eller skips. Den installerade katalogens 36 filer matchar paketets verifierade manifest. En tray-instans kör, extra start avslutades med kod 0 och inga egna hjälpprocesser finns kvar i vila. Autostart är registrerad för aktuell användare; ny Windows-inloggning är inte verifierad.

Repoägare: sp1e. https://github.com/sp1e/screenprompt verifierades privat 2026-10-18. Produktrevision: 3a29f3ef3f065b88d1def49050e4993ea6f1ac24. Senare dokumentations-/testcommit ändrar inte de levererade produktbyte som binds av SHA-256.

App: artifacts/release/win-x64/ScreenPrompt.exe. ZIP: artifacts/packages/ScreenPrompt-0.3.0-win-x64.zip. Paketets källcommit: 842dc1eaabee6ead465e0f1b6befe67f1297e0ad. ZIP SHA-256: 3C5B26C931E7938FC8FEE14FB7B8A612B7DFE0190E27B4560713A106C5EA4EBC.

Återgång: den tidigare 0.2-installationen finns i artifacts/rollback/before-0.3-20261018-084324. Återgång kräver att den körande appen avslutas; inga användarprojekt ska ersättas. Modell och tillfälligt arbete ligger separat under artifacts/user-data.

Resurser: ren tray 0,0000 % CPU, högst 46,14 MiB Working Set och 10,62 MiB Private Bytes. Vila efter tre transkriptionscykler: 0,0029 %, 83,68 respektive 29,21 MiB. Båda proven använder 15 s uppvärmning + 60 s mätning och klarar CPU <0,5 % samt båda minnesmåtten <100 000 000 byte utan tvingad GC. Aktivt syntetiskt filprov redovisas separat: cirka 23,07 s, 1,84 % observerad CPU, 245,14 MiB Working Set och 680,53 MiB Private Bytes; alla observerade processer avslutades.

Kravstatus: PROMPT-01 är tekniskt verifierat. STT-01 hålls öppet för svenska/blandat tal, faktisk inspelning med ljud/livetext och vald extern leverantör. Externa protokollprov använde injicerad transport; ingen faktisk leverantör anropades. Claude/Codex-inklistrning är inte godkänd genom intern urklippsverifiering. Fas 2:s öppna prov för verkliga mål, ljudenheter/synk, blandad DPI, live-ritning, kortkommandon och ny inloggning kvarstår.

Belägg: docs/VERIFIERING-FAS-3.md, docs/MANUELL-VERIFIERING-FAS-3.md samt phases/03-transkribering-och-prompt/03-01-SUMMARY.md, 03-VERIFICATION.md och 03-HUMAN-UAT.md. Lokala råunderlag och leverans-/installationsstatus finns i artifacts/verification/phase3. Medier, utskrifter, vikter och binärer ingår inte i Git.

Nästa säkra steg: handproven i 03-HUMAN-UAT.md med användarens röst, enheter och mottagarappar. Fas 4 har inte påbörjats. Inga handprov markeras godkända genom en teknisk installation eller push.
