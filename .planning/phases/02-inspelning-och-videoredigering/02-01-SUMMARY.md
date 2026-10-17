---
phase: 02-inspelning-och-videoredigering
plan: 01
status: implementation-complete
technical_checks: passed
acceptance: human_needed
requirements: [REC-01, REC-02, REC-03, EDIT-01, SAVE-01, CLIP-01, CLIP-02, PERF-01, UI-01]
completed: 2026-10-17
---

# Genomfört

Windows 0.2 tillför separat inspelningsprocess, målval för område/fönster/skärm, mikrofon/datorljud med separata reglage och enhetsval, live-markeringar och manuella bilder. Inspelningens standard är högst 720p/20 bilder per sekund och fem minuter. Ljudkällor och val inför fas 3 bevaras i projektmetadata; transkribering utförs ännu inte.

Granskningen använder originalets tidslinje för trimning, mittklipp, övertäckningar och bilduttag. Renderad MP4 kan kopieras via beständigt filurklipp utan manuell sparning. Projekt sparas på begäran och bevarar originalmaterialet. Versionsmärkt projektformat och appägd cache validerar sökvägar, referenser och storleksgränser samt skyddar aktiva sessioner.

# Verifierat

54 kontroller passerade: 17 för Windows-grunden, 19 för media/projekt, 9 för inspelningskontrakt/PCM och 9 för granskningsfönstrets livslängd. Kandidatens exakta produkt-DLL-filer användes. Båda teman granskades i de nya flödena.

Ren tray-start gav högst 46,36 MiB Working Set och 0,000 procent CPU. Vila efter tre egna inspelnings-/export-/granskningsomgångar gav 75,46 MiB och 0,0031 procent. Båda proven klarade även Private Bytes under 100 000 000 byte utan tvingad GC.

Det egna testfönstrets femminutersinspelning, 960 × 540/30 fps utan ljud, passerade full avkodning och pixelprov. Inspelningsmotorn använde i genomsnitt 1,79 procent CPU och högst 259,65 MiB Working Set. Minnesnivån under sista minuten översteg inte den tidiga stabila perioden. En separat redigerad export tog 27,58 sekunder med 12,54 procent CPU och högst 142,67 MiB för provvärd och observerade hjälpprocesser. Aktiv belastning har annan omfattning än viloproven.

ZIP-paketets 20 filer och den installerade katalogen matchar det verifierade manifestet. Version 0.2.0, autostartregistrering och en enda bakgrundsinstans kontrollerades. Föregående installation finns kvar för återgång. Detaljer, SHA-256 och lokala råunderlag finns i `docs/VERIFIERING-FAS-2.md`.

# Beslut och rättningar

Media Foundations hårdvaruväg gav bildfel på Radeon 860M. Inspelningen använder därför provad programvarukodning med låg latens; FFmpegs separata AMD-export klarade sitt eget prov. Native AAC-mix behålls när alla inspelade ljudkällor väljs. Ny mix använder WAV-sidofiler vars tidsnoggrannhet begränsas av callbacklatens.

Integrationsrättningarna samordnar start/avbryt/import/avslut, respekterar Avbryt i spara-frågan och frigör arbetare och förhandsvisningar. Exporten hanterar glesa och oregelbundna videoramar så att klipp och täckning följer rätt tid. Paketskriptet skapar standardiserade ZIP-sökvägar även under Windows PowerShell.

Uppspelning sker i den vanliga videospelaren efter renderad export; appens granskning använder sökbara stillbilder för att begränsa minne och bakgrundsarbete. Automatiska captureprov använder endast ett eget, täckt testfönster med ljud av. Faktiska område/skärm/DPI och ljudenheter behandlas som handprov enligt fasplanen.

# Återstående acceptans

Fasens implementation och tekniska verifiering är färdiga. REC-01/02/03 och fysisk användaracceptans är fortsatt öppna. `02-HUMAN-UAT.md` och `docs/MANUELL-VERIFIERING-FAS-2.md` beskriver verkliga mål, ljud/synk, live-ritning, manuella bilder, mottagarinklistrning och ny inloggning. Fas 3 och 4 är inte påbörjade.

Produktkodens bascommit är `4859044ef3a693534de8e3b3c64d7ac9ce2728ce`. Slutcommiten samlar rapporter, fasstatus och återstående stödskript. Den ändrar inte `src/`. Endast källkod, tester, skript och dokumentation ingår i pushen till det privata repot.
