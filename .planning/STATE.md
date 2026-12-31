# State

Fas: 5 av 5, teknisk leverans klar 2026-10-18. Windows 1.0.0 och webb 1.0.0-web är lokalt paketerade och tekniskt verifierade. Produktcommit: b0bb9be33a2fe3077dc85431fc64f65dd650d4e0. Fysisk användaracceptans: **human_needed**, enligt Simons uttryckliga val att leverera med handproven kvar. Windows 1.0.1 med UI-putsningen (261019-wui) och 1.0.2 med granskningsfynd 1–5 (261020-asp, 261021-uxf) är paketerade. Sedan 2026-11-05 är 1.0.2 installerat utan autostart på den bärbara datorn; se Installation nedan.

2026-10-29: webb 1.1.0 med tidsmarkeringar under inspelning publiceras på https://www.sp1e.se/screenprompt/ (endast Admin). Se [261029-lvm](quick/261029-lvm-web-markers-and-sp1e-publish/261029-lvm-SUMMARY.md). Windows-koden är oförändrad sedan 1.0.2.

2026-10-29: webb 1.2.0 lägger till beskärning efter stopp. Exporten och nya bilder visar bara det valda området, och övertäckningarna följer med. Se [261029-crp](quick/261029-crp-web-crop/261029-crp-SUMMARY.md). Webb 1.2.0 är live på sp1e.se sedan sp1e/sp1e.se#388 (c4718e2).

2026-10-29: webb 1.3.0 lägger till tidsstyrda färgade ramar bredvid svarta rutor. Se [261029-frm](quick/261029-frm-web-timed-frames/261029-frm-SUMMARY.md). Webb 1.3.1 gick ut via sp1e/sp1e.se#391 (e3eaf7e).

2026-10-29: webb 1.4.0 tar bilder vid alla markerade tidpunkter med ett klick. Se [261029-blk](quick/261029-blk-web-marker-images/261029-blk-SUMMARY.md). Webb 1.4.1 rättar Codex-fyndet i sp1e/sp1e.se#393: uppspelning stoppar serien före nästa sökning. 1.4.1 är live på sp1e.se sedan sp1e/sp1e.se#393 (cf1c451).

2026-10-29: webb 1.5.0 lägger knappen **Nu** bredvid varje start- och sluttid. Se [261029-now](quick/261029-now-web-playhead-times/261029-now-SUMMARY.md). 1.5.0 är live sedan sp1e/sp1e.se#396 (02fc996).

2026-10-29: webb 1.6.0 laddar ned källvideon som den är med **Ladda ned original**. Se [261029-org](quick/261029-org-web-original-download/261029-org-SUMMARY.md). 1.6.0 är live sedan sp1e/sp1e.se#399 (0e3a4c6).

2026-10-29: webb 1.7.0 visar hur mycket av videon exporten behåller och skriver listornas tider med decimalkomma. Se [261029-len](quick/261029-len-web-kept-length/261029-len-SUMMARY.md). 1.7.0 är live sedan sp1e/sp1e.se#400 (f72bb4f).

2026-10-29: webb 1.8.0 lägger knapparna **−0,1 s** och **+0,1 s** bredvid **Spela**. Se [261029-stp](quick/261029-stp-web-step-buttons/261029-stp-SUMMARY.md). 1.8.0 är live sedan sp1e/sp1e.se#402 (7aa5558).

2026-10-29: webb 1.9.0 sparar och öppnar redigeringar som en JSON-fil. Se [261029-edf](quick/261029-edf-web-edits-file/261029-edf-SUMMARY.md). Webb 1.9.1 rättar fynden från granskningarna av 1.8.0 och 1.9.0: strikta taltyper i filen, en fråga innan filen ersätter redigeringar, och stegknapparnas fall vid videons slut och under **Spela**. Webb 1.9.2 rättar de fem låga fynden från granskningen av 1.9.1. 1.9.2 är live sedan sp1e/sp1e.se#405 (3adf923).
2026-10-30: webb 1.10.0 lägger knappen **Markera** och tangenten M i granskningen. De lägger spelhuvudets tid till de markerade tidpunkterna. Se [261029-mrk](quick/261029-mrk-web-review-marks/261029-mrk-SUMMARY.md). Webb 1.10.1 rättar granskningens tre fynd: M markerar med fokus på tidsreglaget, **Markera** och M markerar inte medan bilder tas, och provet trycker M med fokus kvar på reglaget. 1.10.1 är live sedan sp1e/sp1e.se#406 (1bc8f40). Webb 1.10.2 rättar de tre låga fynden från granskningen av 1.10.1: **Markera** är avstängd även medan **Ta bild** öppnar bilden.
2026-10-30: webb 1.11.0 lägger kortkommandon i granskningen: K spelar och pausar, komma och punkt flyttar 0,1 s. Se [261030-kbd](quick/261030-kbd-web-review-keys/261030-kbd-SUMMARY.md). Webb 1.11.1 rättar granskningsfynden: provet bevisar att K pausar, tangenterna provas i bilddialogen och knapparna har `aria-keyshortcuts`.
2026-10-30: webb 1.12.0 lägger **Ändra** på varje klipp och övertäckning. Se [261030-edt](quick/261030-edt-web-edit-items/261030-edt-SUMMARY.md).

150 Windowskontroller mot paketets DLL-filer (26 + 29 + 9 + 9 + 51 + 26), 53 webbenhetstester och 18 browserprov mot extraherad webb. Separata prov för start/återanvändning/stopp, femminutersinspelning och tre resurscykler passerade. Ljust och mörkt tema granskades visuellt; systemval, beständighet, fokus och mobil ordning provades automatiskt.

Windows i färsk vila: 0 % CPU, 48,61 MiB working set och 11,20 MiB privata byte. Efter två slutförda och en avbruten transkribering: 0.0008 % CPU, 79.8 MiB working set och 25.08 MiB privata byte. Båda viloproven klarade målen utan tvingad GC. Chromium mäts separat och omfattas inte av Windows 100 MB-mål. Åtta registrerade webbtestprocesser kontrollerades avslutade.

Första nativepaketkörningen gav 149/150. Långa provsökvägar är en möjlig orsak till motorfelet. Tre omprov nådde tvåminutersgränsen; datorns höga belastning är en möjlig, inte fastställd, förklaring. Därefter passerade två kärnomprov med oförändrade produktfiler och tidsgränser. Slutantalet använder t/core.json och övriga fem sviter från native-package/. Misslyckade kvitton sparas och redovisas i slutrapporten.

Detaljer och pakethashar: [slutrapport](../docs/VERIFIERING-1.0.md). Nästa steg för användaren: [återstående handprov](phases/05-version-1-0-och-slutverifiering/05-HUMAN-UAT.md). Öppna krav står kvar. Webben saknar transkribering, liveritning, Windows filurklipp och redigerbara Windowsprojekt.

Källkod levereras till sp1e/screenprompt. Paket, modellvikter och råkvitton ligger lokalt under artifacts och ingår inte i Git. Pushidentitet kontrolleras efter dokumentationscommit; paketens produktcommit förblir den ovan.

## Installation

Kontrollerat 2026-10-20: ingen ScreenPrompt-process körs och HKCU Run saknar värdet `ScreenPrompt.sp1e`.

- 2026-10-18 ersatte Codex 0.3 med 1.0.0 i `artifacts/release/win-x64` och satte autostart med `--tray`. Kvitto: `artifacts/verification/v1.0/installation-20261018-214112.json`. Rollback av 0.3: `artifacts/rollback/before-1.0-20261018-214112`.
- 2026-10-19 01:09 tog Microsoft Defender bort `ScreenPrompt.exe` och Run-värdet `ScreenPrompt.sp1e` (`Behavior:Win32/SuspiciousFileInRunKey.A!cl`, hot-id 2147763638). De övriga 35 filerna i 1.0-installationen ligger kvar. 01:20 tog Defender även bort `ScreenPrompt.exe` i tre testmappar under `tests/*/bin/Release`, med samma hot-id.
- 1.0.2 finns som `artifacts/packages/ScreenPrompt-1.0.2-win-x64.zip`, SHA-256 DAF704CBFF9828E37BF0C15678EA2A3D72EBDE70B705C5D296EA0ABBD4AA52A7, byggd från ren källa 3ceaf68 till kandidaten `artifacts/candidate-1.0.2/win-x64` (36 filer). `--status` på kandidaten gav version 1.0.2 och spärrad autostart. Mot källan passerade videogranskningens stängning och liststatus 14/14 och promptgranskningen 28/28. Kärnsviten gav 26/27 i två körningar 2026-10-21: livetextprovet nådde tidsgränsen på 70 s vid 100 % processorlast (27/27 dagen innan med samma motor). Capture-, media- och transkriberingssviterna kördes inte mot 1.0.2.
- 1.0.1 finns som `artifacts/packages/ScreenPrompt-1.0.1-win-x64.zip`, SHA-256 5A742A20A4F2425229B8A68AA83075CAA6ECDAC62DACB4832D673CDCDFD53EC9, och som kandidat i `artifacts/candidate-1.0.1/win-x64`. Mot 1.0.1 passerade promptgranskningen 26/26 och videogranskningens stängning 9/9. Kärn-, capture-, media- och transkriberingssviterna kördes inte.
- 2026-10-30 på Simons privata skrivbordsdator (NVIDIA GTX 1660 SUPER, installationen ligger utanför OneDrive): 1.10.0 byggd från ren källa b2e7e1c och packad som `artifacts/packages/ScreenPrompt-1.10.0-win-x64.zip` (22 filer), SHA-256 538F866C8914FCABCD02A221CB5CC14E42124BD385B16891FD646D0AA557A533. Paketet är uppackat i `artifacts/release/win-x64`, med genvägen `ScreenPrompt.lnk` på skrivbordet och utan autostart. `Verify-Windows.ps1 -SkipBuild` godkände kärnsviten 18/18, UI-provet, tolv editorcykler och båda vilomätningarna (0 % CPU, högst 71,6 MiB arbetsminne). Datorn saknar transkriberingsmotor och modell, och capture-, media- och transkriberingssviterna kördes inte. Windowskoden under `src` och `tests` är oförändrad sedan 1.0.2; versionsnumret följer `Directory.Build.props`.
- 2026-11-05 på den bärbara datorn: paketet 1.0.2 uppackat till `%LOCALAPPDATA%\Programs\ScreenPrompt`, utanför OneDrive. Alla 36 filer stämde mot `manifest-1.0.2.json`. Genvägen `ScreenPrompt.lnk` ligger i Start-menyn, och autostart är avslagen. `--status` gav version 1.0.2, `autoStartEnabled: false` och `autoStartBlockedReason: null`, eftersom spärren bara gäller OneDrive-kopior. Datamappen och modellen ligger kvar i `artifacts/user-data`, så lokal transkribering fungerar utan ny nedladdning. En inspelning startades i appen 11:24, två minuter efter installationen, och EXE-filen låg kvar efteråt.
- 2026-12-30 på Simons privata skrivbordsdator: 1.22.1 byggd från ren källa 284e781 till `artifacts/candidate-1.22.1/win-x64` (22 filer) och kopierad till `artifacts/release/win-x64`, utanför OneDrive. Simon bad om autostart, så `Install-Startup.ps1` skrev `ScreenPrompt.sp1e` i HKCU Run. Appen startades med det registrerade kommandot och kör därifrån. 1.10.0 ligger kvar i `artifacts/release/win-x64-1.10.0`. Kärnsviten gav 18/18 och vilomätningen 0 % CPU och högst 41,9 MiB arbetsminne. Ny inloggning i Windows är inte provad.

Registrera inte autostart på nytt för en osignerad EXE under OneDrive och återställ inte filen ur karantän. Slå inte heller på autostart för kopian i `%LOCALAPPDATA%\Programs\ScreenPrompt` ännu: appen tillåter det där, men ingen har provat hur Defender reagerar. Nästa installation med autostart kräver ett undantag i Defender eller en signerad installation utanför OneDrive. Från 1.0.2 spärrar appen själv autostart för osignerade kopior i OneDrive; paket 1.0.1 saknar spärren.

## Quick Tasks Completed

| ID | Datum | Uppgift | Källcommit | Status |
|---|---|---|---|---|
| 261018-jdy | 2026-10-18 | Capture-livscykel, tomma canvasbuffertar och exportstart; teknisk verifiering och paket 0.4.1-web | d1bcef7 | complete; fysisk acceptans human_needed |
| 261018-kqh | 2026-10-18 | Konkreta svenska UI-texter med stop-slop; båda teman och paket 0.4.2-web | 0993491 | complete; fysisk acceptans human_needed |
| 261018-nrt | 2026-10-18 | Avbrytbara startsteg och sen resursstädning; paket 0.4.3-web | 5103cfe | complete; fysisk acceptans human_needed |
| 261019-wui | 2026-10-19 | Windows-UI/UX: delat tema, egenritade kontroller och samma fönsterupplägg i nio fönster; paket 1.0.1 byggt, inte installerat | f3b59d8, 0381304 | complete; handprov human_needed |
| 261020-asp | 2026-10-20 | Autostart spärrad för osignerade kopior i OneDrive: hemfönster, ikonmeny och `--enable-autostart` (exitkod 3); inget nytt paket | se git-loggen | complete; kärnsviten 27/27 (kort rapportrot), handprov human_needed |
| 261021-uxf | 2026-10-21 | Granskningsfynd 2–5: bildnamn, synlig varning för inaktuellt transkript, decimalkomma, tomma listor; paket 1.0.2 | 4008f84, 3ceaf68 | complete; UI-sviter 14/14 och 28/28, kärnsviten 26/27 (livetextens tidsgräns vid hög last), handprov human_needed |
| 261029-lvm | 2026-10-29 | Webb 1.1.0: relativa sökvägar, tidsmarkeringar under inspelning (knapp, M, kontrollfönster) och publicering på sp1e.se/screenprompt/ bakom Admin | se git-loggen | complete; webb 55/55 + 19/19, handprov human_needed |
| 261029-crp | 2026-10-29 | Webb 1.2.0: beskärning efter stopp i granskning, bilder och export; övertäckningar mappas in i området | se git-loggen | complete; webb 56/56 + 20/20, live på sp1e.se, handprov human_needed |
| 261029-frm | 2026-10-29 | Webb 1.3.0: tidsstyrda färgade ramar i granskning, bilder och export; svarta rutor ritas alltid överst | se git-loggen | complete; 1.3.1 rättar förifyllda sluttider (Codex-fynd i sp1e/sp1e.se#388); webb 59/59 + 21/21, handprov human_needed |
| 261029-blk | 2026-10-29 | Webb 1.4.0: **Ta bilder vid alla tidpunkter** skapar omarkerade bilder vid varje markering, högst tolv | se git-loggen | complete; 1.4.1 stoppar serien vid uppspelning (Codex-fynd i sp1e/sp1e.se#393) och provar musdragen; webb 59/59 + 21/21, handprov human_needed |
| 261029-now | 2026-10-29 | Webb 1.5.0: **Nu** fyller start- och sluttider för trimning, mittavsnitt och övertäckningar från spelhuvudet | se git-loggen | complete; webb 59/59 + 22/22, handprov human_needed |
| 261029-org | 2026-10-29 | Webb 1.6.0: **Ladda ned original** hämtar källvideon utan redigeringar och omkodning | se git-loggen | complete; webb 59/59 + 22/22, handprov human_needed |
| 261029-len | 2026-10-29 | Webb 1.7.0: raden "Exporten behåller …" under klipplistan; decimalkomma i listorna för klipp, rutor och ramar | se git-loggen | complete; webb 59/59 + 22/22, handprov human_needed |
| 261029-stp | 2026-10-29 | Webb 1.8.0: **−0,1 s** och **+0,1 s** pausar och flyttar spelhuvudet i källtid | se git-loggen | complete; webb 59/59 + 22/22, handprov human_needed |
| 261029-edf | 2026-10-29 | Webb 1.9.0: **Spara redigeringar** och **Öppna redigeringar** med kontroll mot videons längd och bildstorlek | se git-loggen | complete; webb 60/60 + 23/23, handprov human_needed |
| 261029-edf | 2026-10-29 | Webb 1.9.1: granskningsfynden i 1.8.0 och 1.9.0 | se git-loggen | complete; webb 61/61 + 23/23, handprov human_needed |
| 261029-edf | 2026-10-29 | Webb 1.9.2: granskningsfynden i 1.9.1 | se git-loggen | complete; webb 61/61 + 23/23, handprov human_needed |
| 261029-mrk | 2026-10-30 | Webb 1.10.0: **Markera** och M lägger spelhuvudets tid till de markerade tidpunkterna | se git-loggen | complete; webb 61/61 + 24/24, handprov human_needed |
| 261029-mrk | 2026-10-30 | Webb 1.10.1: granskningsfynden i 1.10.0 | se git-loggen | complete; webb 61/61 + 24/24, handprov human_needed |
| 261029-mrk | 2026-10-30 | Webb 1.10.2: granskningsfynden i 1.10.1 | se git-loggen | complete; webb 61/61 + 24/24, handprov human_needed |
| 261030-kbd | 2026-10-30 | Webb 1.11.0: K, komma och punkt i granskningen | se git-loggen | complete; webb 61/61 + 25/25, handprov human_needed |
| 261030-kbd | 2026-10-30 | Webb 1.11.1: granskningsfynden i 1.11.0 | se git-loggen | complete; webb 61/61 + 25/25, handprov human_needed |
| 261030-edt | 2026-10-30 | Webb 1.12.0: Ändra klipp och övertäckningar | se git-loggen | complete; webb 61/61 + 26/26, handprov human_needed |
| 261030-edt | 2026-10-30 | Webb 1.12.1: granskningsfynden i 1.12.0 | se git-loggen | complete; webb 61/61 + 26/26, handprov human_needed |
| 261030-edt | 2026-10-30 | Webb 1.12.2: dragna rutor avrundas utåt | se git-loggen | complete; webb 62/62 + 26/26, handprov human_needed |
| 261030-edt | 2026-10-30 | Webb 1.12.3: granskningsfynden i 1.12.2 | se git-loggen | complete; webb 64/64 + 26/26, handprov human_needed |
| 261030-mov | 2026-10-30 | Webb 1.13.0: Gå till och Flytta hit för markerade tidpunkter | se git-loggen | complete; webb 65/65 + 26/26, handprov human_needed |
| 261030-und | 2026-10-30 | Webb 1.14.0: Ångra efter Ta bort | se git-loggen | complete; webb 65/65 + 26/26, handprov human_needed |
| 261030-uim | 2026-10-30 | Webb 1.15.0: Ångra efter Ta bort bild | se git-loggen | complete; webb 66/66 + 26/26, handprov human_needed |
| 261030-esc | 2026-10-30 | Webb 1.16.0: fråga innan en bild med markeringar stängs | se git-loggen | complete; webb 67/67 + 26/26, handprov human_needed |
| 261030-imv | 2026-10-30 | Webb 1.17.0: bildlistan beter sig som de andra listorna | se git-loggen | complete; webb 68/68 + 26/26, handprov human_needed |
| 261030-png | 2026-10-30 | Webb 1.18.0: PNG får plats och tid i namnet och går att ladda ned i rad | se git-loggen | complete; webb 69/69 + 26/26, handprov human_needed |
| 261113-pol | 2026-11-13 | Webb 1.19.0: revisionens fynd och UI-polish | se git-loggen | complete; webb 71/71 + 26/26, handprov human_needed |
| 261113-rst | 2026-11-13 | Webb 1.20.0: Rensa arbete frågar först, temat sätts före cachen | se git-loggen | complete; webb 71/71 + 27/27, handprov human_needed |
| 261113-src | 2026-11-13 | Webb 1.21.0: import frågar före källbyte, redigering väntar på bildserien | se git-loggen | complete; 1.21.1 nämner ångra-läget i frågan (Codex-fynd i sp1e/sp1e.se#526); webb 73/73 + 27/27, handprov human_needed |
| 261115-rec | 2026-11-15 | Webb 1.22.0: Starta inspelning frågar före källbyte, oförändrad trimning är ingen redigering | se git-loggen | complete; webb 73/73 + 27/27, handprov human_needed |
| 261118-und | 2026-11-18 | Webb 1.22.1: sparat ja släpps vid källbyte, provsteg för importfrågans ångra-mening | se git-loggen | complete; webb 73/73 + 27/27 |
| 261204-uix | 2026-12-14 | Webb 1.23.0: ny layout, granskaren och Ta bild inom första skärmen, fast promptrad; exporten startar om en video som webbläsaren pausar | se git-loggen | complete; webb 73/73 + 28/28, publicerad 2026-12-30 (sp1e/sp1e.se#616) |
| 261230-qpl | 2026-12-30 | Windows: vänsterklick på ikonen öppnar en snabbpanel | 284e781 | complete; UI-provet 32/32, klick och knappar provade i den körande appen med simulerade ikonmeddelanden; panelen under en riktig inspelning human_needed |
| 261230-rad | 2026-12-30 | Webb 1.23.1: knappraden i promptpanelen ligger på en rad vid 961–1100 px, så den täcker inte raden man skriver på | se git-loggen | complete; webb 73/73 + 29/29, publicerad 2026-12-30 (sp1e/sp1e.se#618) |
| 261230-kgr | 2026-12-30 | Windows och webb 1.24.0: rättningar från kodgranskningen av hela projektet. FFmpeg 7 är lägsta version | dc3b175 | complete; Windows kärna 53/53, transkribering 73/73, granskningsfönster 79/79, promptfönster 37/37, inspelare 14/14 och medieproven mot kandidaten; webb 88/88 + 49/49 mot det uppackade paketet. Webben publicerad 2026-12-30 (sp1e/sp1e.se#622), Windows 1.24.0 installerad med autostart samma dag. human_needed: riktig skärminspelning med text- och färgdialog, områdesmarkering med mus, fem minuters inspelning och export i webben |
| 261230-vvr | 2026-12-31 | Windows och webb 1.25.0: nytt utseende enligt utkastet Vägvisaren, med tre steg (Spela in, Granska, Lämna över), typsnittet Overpass och stöd för Windows kontrastteman | d588b87 | complete; mergad till main. Webben publicerad 2026-12-31 (sp1e/sp1e.se#631), Windows 1.25.0 installerad med autostart samma dag, i vila 0 % processor och 45 MiB. Alla sex Windowssviter mot kandidaten: kärna 57/57, medier 41/41, inspelare 14/14, fönster 296/296, transkribering 73/73, promptfönster 128/128; webb 88/88 + 56/56 mot det uppackade paketet. human_needed: handprov i den körande appen, verklig skärmskalning, verkligt kontrasttema och skärmläsare |
| 261231-bvn | 2026-12-31 | Webb 1.25.1: en vald bild som saknar en svart ruta från videon får en varning under Granska, under Lämna över och i statusraden | 96188e9 | complete; mergad till main och publicerad 2026-12-31 (sp1e/sp1e.se#633). Webb 90/90 + 57/57 mot det uppackade paketet. Windows-appen är oförändrad. human_needed: inloggad kontroll på sajten och skärmläsare |
| 261231-mod | 2026-12-31 | Windows och webb 1.26.0: fyra moduler ur arkitekturgenomgången (`ReviewWork`, `EditedProject`, `RecordingRun` och mediereglerna i `ScreenPrompt.Media`), se `GLOSSARY.md`. Ändrad prompttext ger inte längre en ny videoexport | d89b4b0 | complete; webb 1.26.0 publicerad 2026-12-31 (sp1e/sp1e.se#636), paketprov 58/58, sajtens skript, stilar och typsnitt identiska med de provade. Windows 1.26.0 installerad med autostart, i vila 0 % processor och 45 MiB. Alla sex Windowssviter mot kandidaten: kärna 63/63, medier 49/49, inspelare 14/14, fönster 296/296, transkribering 73/73, promptfönster 128/128; webb 102/102 + 58/58 mot källkoden. human_needed: riktig inspelning i den nya versionen |

Repot fick ny historik när det blev offentligt 2026-12-20. Commit-hashar i äldre rapporter och paketmanifest avser den tidigare historiken och finns inte här.
