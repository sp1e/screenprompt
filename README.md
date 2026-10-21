# ScreenPrompt

Ett personligt Windows-verktyg för att förklara uppgifter för Claude Desktop och Codex Desktop med skärmbilder, markeringar och korta inspelningar.

Windows 1.0 innehåller lokal transkribering efter stopp, ett separat redigerbart promptförslag och valda markerade bilder. Den fristående webbversionen 1.0 har inspelning, granskning, bildmarkering och separat export av video och promptpaket. Versionen anger den tekniska leveransen; handproven med dina enheter och mottagarappar återstår.

Windows 1.0.1 har samma funktioner med putsat gränssnitt: knappar, listor, reglage och rullister följer mörkt tema, och alla nio fönster har samma upplägg med leveransknappen till höger i foten. `--status` visar nu rätt version.

Windows 1.0.2 rättar fynd från UX-granskningen 2026-10-20. Bildlistan i promptgranskningen visar "Bild 2 · bildruta med ritning" i stället för filnamn. Ett inaktuellt originaltranskript får en egen röd varningsrad, och källor och språk visas på svenska. Tiderna i videogranskningen har decimalkomma oavsett Windows-region. Tomma listor förklarar hur de fylls, och knappar för en vald rad är grå tills du väljer en rad. 1.0.2 innehåller också spärren mot autostart nedan.

## Fristående webbversion

Starta från projektroten med Node.js installerat:

```powershell
rtk proxy powershell -NoProfile -File scripts/Start-Web.ps1
```

Öppna den lokala adress som visas. Windows-appen behöver inte köras. Webbgränssnittet har en stor granskare, ett kontaktark för valda bilder och ett separat promptfält. På mobil kommer prompten före de separata videoverktygen. System, ljust och mörkt tema finns i sidhuvudet.

Välj inspelning eller import, granska en tidpunkt och välj **Ta bild**. Markera med penna, ellips, rektangel, pil, text eller svart övertäckning. **Kopiera prompt** använder ditt aktuella utkast. Promptpaketet innehåller bara utkastet och dina valda, utplattade PNG-bilder; videon redigeras och laddas ned separat.

Webben transkriberar inte ljud och har inte Windows filurklipp, ritning under inspelning eller stöd för redigerbara `.screenprompt`-projekt. Inspelnings- och datorljudsstöd beror på webbläsaren och vald källa. Arbetsfiler hanteras lokalt, med begränsad diskcache eller RAM-reserv. Inga modeller eller externa tjänster laddas i webbappen.

Se [webbguiden](docs/WEBBVERSION.md), [verifieringen av 1.0](docs/VERIFIERING-1.0.md) och [återstående handprov](.planning/phases/05-version-1-0-och-slutverifiering/05-HUMAN-UAT.md). Det lokala webbpaketet skapas med `scripts/Package-Web.ps1`; det innehåller inga personliga medier och kräver ingen publik driftsättning.

## Använda

Packa upp Windows-paketet och starta `ScreenPrompt.exe`. Appen fortsätter i bakgrunden när huvudfönstret stängs. Dubbelklicka på ikonen vid Windows-klockan för att öppna den igen. Avsluta i ikonens meny stänger appen med spara/kasta/avbryt-val för osparad videoredigering. Avsluta en tidigare version själv före bytet; en byggning ersätter inte installationen eller autostarten.

**Autostart på måldatorn:** Microsoft Defender tog 2026-10-19 bort den installerade `ScreenPrompt.exe` och autostartvärdet (`SuspiciousFileInRunKey`). Samma natt tog Defender även bort ScreenPrompt.exe i tre testmappar som saknade autostart. Registrera inte autostart på nytt för en osignerad kopia under OneDrive. Installera först när IT har godkänt ett undantag eller med en signerad kopia utanför OneDrive. Läget står i `.planning/STATE.md`.

Från 1.0.2 spärrar appen autostart för en osignerad kopia i OneDrive. Rutan i hemfönstret och valet i ikonmenyn är grå med en förklaring, och `--enable-autostart` avslutar med kod 3 utan att skriva något. `--status` visar skälet i `autoStartBlockedReason`. En befintlig autostart går fortfarande att slå av.

- **Ctrl+Alt+Shift+S** tar en områdesskärmbild. Under inspelning tar det en bild från videokällan.
- **Ctrl+Alt+Shift+R** öppnar inspelningsvalet eller stoppar inspelningen.
- **Ctrl+C** kopierar den färdiga bilden i bildeditorn och den renderade videofilen i videogranskningen. Ingen manuell sparning krävs.
- Lightshots PrintScreen ändras inte. Knappar finns också om kortkommandot är upptaget.

Välj område, fönster eller skärm. Ett område måste rymmas på en skärm. Mikrofon och datorljud är på från början när enheterna finns och har separata reglage och enhetsval. Välj ljudunderlag för transkribering separat från videons exportljud.

## Transkribera och förbereda en prompt

Efter stopp öppnas promptgranskningen och kör lokal transkribering om modellen finns och efterstopp-valet är på. Du kan också öppna **Transkript och prompt…** från videogranskningen. Välj Automatiskt språk, Svenska eller English. Motorn behåller talets språk och använder aktuell trimning, borttagna avsnitt och dina transkriberingskällor.

Originaltranskriptet är skrivskyddat. Promptförslaget samlar din utskrift med en enkel inramning som du kan redigera. Det är ingen separat generativ språkmodell och lägger inte till egna mål eller lösningsförslag. Ett ändrat promptutkast finns kvar om du transkriberar igen. Efter ljud- eller tidslinjeändringar visas att utskriften kan vara inaktuell; transkribera igen när du vill uppdatera den.

Kryssa i de markerade bilder du vill bifoga och ordna dem med Flytta upp/ned. **Kopiera text**, **Kopiera bilder** och **Kopiera text + bilder** kräver ingen projektsparning. Det kombinerade urklippet innehåller aktuell prompttext och en lista med utplattade PNG-filer. Mottagarappen avgör vilka format den klistrar in; använd de separata knapparna om den bara tar emot ett format åt gången. Videon redigeras och kopieras separat. Appen skickar inga meddelanden till Claude eller Codex.

Livetext är ett avstängt tillval i inspelningsvalet. Den bearbetar lokala bitar på cirka 20 sekunder, en i taget. Om bearbetningen hamnar efter hoppar förhandsvisningen över äldre bitar med en upplysning. Full transkribering efter stopp använder hela den valda tidslinjen. Den första modellen behöver laddas ned om den saknas: cirka 8,2 MB motor och 59,7 MB modell, med fast version och SHA-256-kontroll. Sedan kräver lokal transkribering inget nätverk.

Extern transkribering är ett separat tillval för en egen HTTPS-tjänst med kompatibelt multipart-transkriptions-API. Ange endpoint, modell och API-nyckel via Inställningar för extern tjänst. Godkänn ljudöverföringen för varje jobb. Nyckeln skyddas med Windows användarkryptering och följer inte med projektet. Lokal transkribering byter inte automatiskt till en extern tjänst. Svenska och blandat språk behöver fortfarande kvalitetsprovas med ditt tal; se `docs/MANUELL-VERIFIERING-FAS-3.md`.

Snål kvalitet, högst 720p/20 bilder per sekund, är standard. Normal ger högst 1080p/30; Originalstorlek behåller större bildmått. Ritläge erbjuder penna, inringning, ruta, pil, text och täckning. Slå av ritläget för att klicka i programmen igen. Högst 48 ritändringar sparas per inspelning. Ta bild sparar en bild från videokällan; granska och markera bilder efter stopp. Inspelningen stannar efter fem minuter.

## Redigera och kopiera

Sök i originalvideon med tidslinjen. Behåll från/till trimmar ändarna. Det markerade tidsintervallet används för att ta bort ett mittavsnitt eller täcka en del av bilden med en svart ruta. Rita rektangeln i förhandsvisningen eller ange dess pixlar. Tiderna gäller originalvideon, även efter klippning.

Öppna valfri bildruta i bildeditorn för markering och kopiering. Manuella bildbokmärken från inspelningen finns i granskningen. Ljudval kan ändras när separata källor finns. Uppspelning förbereder den redigerade filen och öppnar den i din vanliga videospelare. Kopiera video och Spara video använder också den renderade versionen.

**Ett sparat projekt behåller redigerbart originalmaterial.** Det kan innehålla innehåll som du täckt över eller klippt bort i videoexporten. Projektfilen innehåller originalvideo, separata ljudfiler, markeringar, klipp och valda bilder. Öppna projekt återställer dessa. En kopierad/exporterad MP4 innehåller renderad video och valt ljud, utan projektets originalbilagor.

## Belastning och arbetsfiler

Tray-läget håller ingen inspelningsmotor, videodekoder eller AI-modell igång. Inspelningsprocessen avslutas efter stopp. Ljud skrivs till disk. Förhandsvisningen håller en bildruta och avbryter gamla sökjobb. Export körs vid behov med två FFmpeg-arbetstrådar. Samordnade ritlager behandlas som en bildsekvens.

Inspelning använder provad programvarukodning med liten kodningskö på den första måldatorn. Media Foundations hårdvarukodning gav bildfel på Radeon-konfigurationen och är därför avstängd som standard. Exportens separata FFmpeg-kodare använder grafikkort när det fungerar och visar eventuell CPU-reserv i status. Se `docs/VERIFIERING-FAS-2.md` för prov och mätgränser.

Arbetsfiler finns i den godkända Codex OUTPUTS-mappen under `ScreenPrompt/artifacts/user-data`. Detta är användarens OneDrive-skrivbordsmapp; eventuell synkning styrs av OneDrive-inställningarna. `SCREENPROMPT_DATA_ROOT` kan ange en annan datamapp.

Välj en kort sökväg om du anger en egen datamapp. Den lokala transkriptionsmotorns stöd för djupt nästlade sökvägar är inte verifierat. Rapporten för 1.0 redovisar ett motorfel vid långa provsökvägar och tidigare tidsgränser i provkörningen, följda av godkända omprov med samma produktfiler.

Inget permanent projektbibliotek sparas automatiskt. Temporära sessioner städas vid appstart och när en ny session skapas, efter sju dagar eller när arbetscachen överstiger 5 GiB. Aktiva sessioner skyddas av lås och kan tillfälligt överskrida utrymmesgränsen. Sparade användarprojekt städas inte. En separat kopierad fil överlever stängd granskning och avslutad app; aktuellt filurklipp undantas från sjudagarsstädningen.

## Bygga och verifiera

Kräver Windows x64 och .NET 10 SDK vid byggning. Appen kräver .NET 10 Windows Desktop Runtime, VC++ x64 Runtime och Media Foundation. Videobearbetning kräver lokalt installerade `ffmpeg` och `ffprobe` på PATH. De finns på måldatorn men ingår inte i ZIP och laddas inte ned av appen. ScreenRecorderLib 7.0.1 är versionslåst och MIT-texten följer med inspelningsmotorn. Se `docs/BEROENDEN.md`.

```powershell
rtk proxy powershell -NoProfile -File scripts/Build.ps1 -OutputDirectory artifacts/candidate-1.0/win-x64
```

Bygg en separat kandidat och verifiera dess exakta DLL-filer innan den används:

```powershell
rtk proxy powershell -NoProfile -File scripts/Verify-Release.ps1 -ApplicationDirectory artifacts/candidate-1.0/win-x64 -ReportDirectory artifacts/verification/v1.0/native
rtk proxy powershell -NoProfile -File scripts/Package.ps1 -ApplicationDirectory artifacts/candidate-1.0/win-x64
rtk proxy powershell -NoProfile -File scripts/Package-Web.ps1
```

Byggskriptet kräver en ny kandidatmapp. Det kopierar en redan hämtad, hashkontrollerad motor om den finns, men installerar ingen modell i användarmappen. Modellknappen i appen förbereder lokal transkribering när du väljer det. Befintliga projekt i format 1 och 2 kan öppnas; produktversion 1.0 ändrar inte projektformatet.

Verifieraren använder sex befintliga provsviter och binder resultaten till kandidatens DLL-filer. Du kan ange `-VideoSource`, `-SpeechSource`, `-RuntimeDirectory` och `-ModelPath` för egna syntetiska provfiler och redan hämtade beroenden. Standardfilerna ligger under `artifacts/verification/samples`, `artifacts/verification/phase3-research` och `artifacts/dependencies`; de ingår inte i Git. `-Preflight` kontrollerar indata utan att köra prov. Om urklippet inte kan bevaras redovisar kärnsviten berörda prov som ej körda. Resursprov får inte stoppa en körande användarsession.

Paketering kräver en ren källcommit, rätt produktversion och ett bygge från samma commit. Skripten vägrar ersätta tidigare paket. Bygg om i en ny kandidatmapp efter källändringar. Historiska bevis finns kvar i `docs/VERIFIERING-FAS-2.md` och `docs/VERIFIERING-FAS-3.md`.

Tester använder konstruerade filmer, ljudsignaler och ett eget täckt testfönster. Automatiska captureprov fångar endast detta HWND med ljud av. De spelar inte in användarskrivbord eller mikrofon. Faktiska ljudenheter, skärmlägen/DPI och mottagarinklistrning provas enligt `docs/MANUELL-VERIFIERING-FAS-2.md`.

Krav och fortsatta faser finns i `.planning/`. Binärer, inspelningar, projekt och rapportunderlag ligger i ignorerade `artifacts/` och publiceras inte med källkoden.
