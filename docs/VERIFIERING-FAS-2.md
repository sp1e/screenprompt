# Slutrapport: Windows 0.2, fas 2

Verifierat 2026-10-17. Fas 2 är implementerad, paketerad och installerad. De tekniska proven passerade. Status för användaracceptans är `human_needed`; handproven nedan återstår. Transkribering och promptförslag hör till fas 3, webbversion till fas 4.

## Levererad funktion

Windows-appen har målval för område, fönster och skärm, separata reglage och enhetsval för mikrofon/datorljud, synlig inspelningspanel, live-markeringar och manuella bilder. Snål kvalitet, högst 720p/20 bilder per sekund, är standard. Inspelningen begränsas till fem minuter.

Videogranskningen har sökbar förhandsvisning, trimning, borttagning av mittavsnitt, tidsatta opaka övertäckningar, ångra/gör om och bilduttag till bildeditorn. Kopiera och Spara video renderar redigeringen. Ctrl+C kan kopiera videofilen utan föregående spara-dialog. Uppspelning öppnar den renderade filen i användarens vanliga spelare; granskningen håller en bildruta i minnet.

Projekt sparas på begäran och bevarar originalvideo, ljudkällor, redigeringar och valda bilder. Ett projekt kan därför innehålla material som har täckts eller klippts bort i videoexporten. Arbetscachen städas vid appstart och vid nya sessioner, med sju dagars ålder och 5 GiB som mjuk utrymmesgräns. Aktiva sessioner och aktuellt filurklipp skyddas. Sparade användarprojekt ingår inte i städningen.

## Automatiska kontroller

| Svit | Godkända | Omfattning |
|---|---:|---|
| Windows-grund | 17 | Annotering, övertäckning, historik, koordinater, teman, kortkommandokonflikt och beständigt bild-/filurklipp |
| Media och projekt | 19 | Dekodade exportpixlar, klippordning, längd, VFR/stillastående ramar, ljudval, 48 ritlager, avbrott, processavslut, lokala protokoll och projekt/cache |
| Inspelningskontrakt och PCM | 9 | Validerade mål/filplatser samt separata ljudfiler med offset, ordning och tystnadsutfyllnad |
| Granskningsfönstrets livslängd | 9 | Spara/stäng/avbryt, väntande jobb och frigjorda sessioner utan att ta fokus |
| **Totalt** | **54** | Inga rapporterade fel eller överhoppade fall |

`scripts/Verify-Phase2.ps1` kopierar kandidatens exakta produkt-DLL-filer till testvärdarna och kontrollerar deras SHA-256 mot rapporterna. Det samlade resultatet finns lokalt i `artifacts/verification/phase2-suite.json`. Mediesvitens 19 kontroller kördes även om efter att exportmätningen tillkom, med samma levererade Media-DLL.

Ljudproven använder konstruerade signaler och PCM-paket. De verifierar filformat, källval, tidslinje och exportmix. Faktisk mikrofon, datorloopback och enheternas synk ingår inte i dessa prov.

Huvudfönster, bildeditor, inspelningsval och videogranskning granskades i ljust och mörkt tema. Lokala bildbevis finns i `artifacts/verification/phase2-ui-final/`. Fysisk tangentbordsanvändning och blandad DPI återstår som handprov.

## Resursmätningar

Måldator: Windows x64, Ryzen AI 7 PRO 350, 16 logiska processorer, Radeon 860M. Byggmiljö: .NET SDK 10.0.401. Mediebearbetningen använde lokalt installerad FFmpeg/ffprobe 8.1.2.

| Prov | Genomsnittlig CPU | Högsta Working Set | Högsta Private Bytes |
|---|---:|---:|---:|
| Vila efter ren tray-start, hela egna processträdet | 0,000 % | 46,36 MiB | 10,88 MiB |
| Vila efter tre inspelnings-/export-/granskningsomgångar, hela egna processträdet | 0,0031 % | 75,46 MiB | 22,61 MiB |
| Aktiv inspelningsmotor, fem minuter, eget testfönster och ljud av | 1,79 % | 259,65 MiB | 234,89 MiB |
| Aktiv redigerad export, provvärd och observerade egna hjälpprocesser | 12,54 % | 142,67 MiB | 101,96 MiB |

CPU normaliseras över 16 logiska processorer. Working Set är resident processminne; Private Bytes redovisar privat allokerat minne. MiB betyder 1 048 576 byte. Båda viloproven klarade CPU under 0,5 procent samt både Working Set och Private Bytes under 100 000 000 byte, cirka 95,37 MiB. Nollvärdet anger mätningens upplösning, inte ett löfte om att processen aldrig använder CPU.

Viloproven hade 15 sekunders uppvärmning och 60 mätpunkter vardera. Processträdsinventeringen tog tid utöver den önskade sekundtakten; mätperioderna blev 71,84 respektive 61,74 sekunder. Inga tvingade GC-anrop eller minnestrimningar användes. Inspelnings- och exportprocesserna avslutades mellan jobben. GDI-resurserna var 30/30/30 och USER-resurserna 20/21/21 efter de tre omgångarna. Det visar stabilisering i detta avgränsade prov, inte ett långtidsbevis för all användning.

### Femminutersinspelningen

Provet fångade endast ett eget, helt övertäckt och icke aktiverande testfönster via Windows Graphics Capture. Det spelade inte in användarskrivbord, mikrofon eller datorljud. Testbilden ändrades över tid.

- Begärt: 300 sekunder, 960 × 540, 30 bilder per sekund, H.264 med programvarukodning och låg latens.
- Resultat: 299,966633 sekunder, 8 999 videoramar, 7 381 240 byte på disk.
- Hela inspelningsprocessen inklusive start/slutförande: 303,70 sekunder.
- Genomsnittligt Working Set under sekund 30–90: 239,46 MiB. Under sista minuten: 238,64 MiB.
- Fullständig avkodning passerade. Dekodade bilder nära början och slutet klarade pixelprovet och hade olika hash.

Underlaget visar ingen växande minnesnivå i detta prov. GPU-minne, tappade ramar som separat räknare och resursåtgång med verkliga ljudenheter mättes inte. Tray-processen ingår inte i den aktiva inspelningsmotorns rad i tabellen.

Råunderlag: `artifacts/verification/capture-software-lowlatency-cddaec8ddf3e463bb9bcbc2e24d2bfbe/performance.json`.

### Redigerad export

Exportprovet använde samma syntetiska video utan ljud. Det trimmade en sekund i vardera änden, tog bort sekund 60–90 och lade en opak ruta under sekund 20–40. FFmpeg använde `h264_amf`.

Resultatet blev 267,966666 sekunder och 6 384 744 byte. Exporten tog 27,58 sekunder. Fullständig avkodning och pixelprov passerade. Mediesvitens separata tester kontrollerade övertäckningens pixlar före/under/efter intervallet och ljudets klippning/källval.

Mätningen omfattar provvärden och dess observerade FFmpeg/ffprobe-barn, inklusive slutförande. Värden väntar minst 50 ms mellan processinventeringarna; själva inventeringen tar ytterligare tid. Mycket kortlivade barn kan missas. Huvudappens tray-process ingår inte. Råunderlag: `artifacts/verification/export-performance.json`.

## Kodarval och ljudgränser

Media Foundations hårdvarukodning gav bildfel på denna Radeon-konfiguration. Även försöket med justerade bildmått underkändes. Inspelningens standard använder därför den provade programvarukodaren med låg latens, Baseline och CBR. Den separata FFmpeg-exportens AMD-kodare klarade exportprovet ovan. När den kodaren misslyckas visar appen CPU-reserven i status; mediesviten provade den vägen.

Råvideons native AAC-mix behåller inspelningsmotorns gemensamma ljud-/videotidslinje. Separata WAV-filer använder monoton callbacktid och tyst utfyllnad. Bibliotekets publika callback saknar native sampletimestamp; sidofilernas precision begränsas av callbacklatens. Exporten behåller native mix när alla inspelade källor är valda. Ändrat källval använder WAV-filerna och kräver lyssningsprov med verkliga enheter.

## Leveransens identitet

Produktkodens bascommit är `4859044ef3a693534de8e3b3c64d7ac9ce2728ce`. Slutcommiten tillför rapporter, fasstatus och stöd för verifiering/paketering; produktkoden under `src/` ändras inte där. DLL-hasharna identifierar de faktiskt testade och levererade filerna även när byggmetadata skiljer sig mellan komponenterna.

| Fil | SHA-256 |
|---|---|
| `ScreenPrompt.dll` | `392095B9D797C7AFE45A7D55C07E9893A00DA83634247B9280D9CFAF8DD06EAA` |
| `ScreenPrompt.Media.dll` | `5DA1E184776DEBCD6071E93D4259FEF9997A8BCCF06E472739A4919AA8C0DE4F` |
| `capture/ScreenPrompt.CaptureWorker.dll` | `A035741B3B3AF13C08327BF02126BAF16844E885F3AE101B3F5502700DB6125D` |
| `ScreenPrompt-0.2.0-win-x64.zip` | `E3332123923509000643DBF66AB03C380E5B12A3540CA8DD7AF3A9F9E1BC9A8F` |

ZIP innehåller 20 filer. Varje arkivpost kontrollerades mot kandidatens storlek och SHA-256, och den installerade katalogen kontrollerades mot samma manifest. ScreenRecorderLibs MIT-text följer med. .NET/VC++/Media Foundation och den befintliga FFmpeg-installationen krävs enligt `BEROENDEN.md`; ZIP är inte ett fristående runtimepaket.

Appen finns i `artifacts/release/win-x64/ScreenPrompt.exe`. Vid installationskontrollen rapporterade den 0.2.0 och autostart för aktuell användare. En extra `--tray`-start avslutades med kod 0 och lämnade samma enda bakgrundsinstans. Inga inspelnings-/mediehjälpare fanns kvar. Föregående installation finns i `artifacts/rollback/before-0.2-20261017-131515/`, och ZIP för 0.1 finns kvar.

Underlagen finns lokalt i `artifacts/packages/manifest.json`, `artifacts/verification/phase2-delivery.json` och `artifacts/verification/phase2-installed-lifecycle.json`. De ignorerade binärerna, medierna och rårapporterna följer inte med källkodens push till det privata repot `sp1e/screenprompt`.

## Återstående acceptans

Följ `MANUELL-VERIFIERING-FAS-2.md`: verkliga mål och skärmar/DPI, mikrofon/datorljud och synk, live-ritning exakt en gång, manuella bilder, fysisk kortkommandoanvändning, projektflödet, avbrott, mottagarinklistrning och ny Windows-inloggning. Automatiseringen har inte skickat något till Claude/Codex eller spelat in användarens ljud. Fasstatusen behåller dessa punkter som väntande handprov.
