# Fas 4: Fristående webbversion och helhetsacceptans

Undersökt: 2026-10-18. Område: lokal webbinspelning, redigerad medieexport och resursgränser. Säkerhet i slutsatserna: hög för API-kontrakt, medel för faktisk browser-/codec-/ljudfunktion före körda prov.

<user_constraints>
## User Constraints (from CONTEXT.md)

### Locked Decisions

- **D-01: Lokal webbarkitektur.** Använd statisk HTML/CSS och vanilla JavaScript ES-moduler under `web/`: `app.mjs`, `lib/domain.mjs`, `lib/storage.mjs`, `lib/capture.mjs`, `lib/export.mjs` och `lib/annotations.mjs`. Inga runtimepaket, CDN-resurser, konton, server-API:er eller molnanrop. Kör via localhost eller HTTPS; leverera lokal start och paket.
- **D-02: Uttryckligt inspelningsval.** Startknappen anropar webbläsarens `getDisplayMedia()`-väljare. Mikrofon och begärt datorljud har separata reglage, på som standard. Visa vilka ljudspår webbläsaren faktiskt gav; ett begärt men saknat spår får inte beskrivas som inspelat. Använd inbyggd `MediaRecorder` och detektera fungerande format. Denna webbversion har ingen automatisk transkribering eller Windows FileDrop.
- **D-03: Begränsade resurser och cache.** Standard är högst fem minuter och utdata upp till 1280×720, 20 fps. Importvideo får vara högst 128 MiB och 300 sekunder. Använd OPFS när skrivning och Web Locks finns, med lås per aktiv fil, seriella FIFO-skrivningar, högst 16 MiB väntande data och 128 MiB per fil. RAM-reserv har 64 MiB gräns och fem minuters tidsgräns. Överskridande och kvotfel avslutar jobbet med begriplig status. Behåll högst tolv valda PNG-bilder, 64 annoteringsåtgärder per bild och 1024 punkter per frihandsåtgärd.
- **D-04: Granskad export.** Import och inspelning leder till samma arbetsyta: trimning, borttagna mittavsnitt, tidsstyrda ogenomskinliga övertäckningar och uttag av videobilder. Bildverktyg: penna, ellips, rektangel, pil, övertäckning och text. Rendera valda bilder till PNG. Exportera redigerad video i realtid genom `canvas.captureStream()` och `MediaRecorder`, med separat videoelement och `AudioContext` till `MediaStreamDestination`, utan högtalaranslutning. Kör ett jobb åt gången. Avbrott kastar endast jobbets egen partiella export. Ett exportfel får aldrig ge originalvideon som reserv.
- **D-05: Manuell prompt och avsiktligt bildurval.** Låt Simon klistra in ett originalunderlag och redigera en separat draft. Bevara originalet vid draftändring. Kopiera aktuell draft och en vald utplattad PNG med tillgängliga urklipps-API:er; erbjud markerbar text respektive PNG-nedladdning när API:t saknas eller nekas. Ett nedladdningsbart promptpaket får använda egen ZIP STORE-kod och innehålla aktuell draft samt enbart valda utplattade PNG-bilder. Video levereras separat. Import av Windows `.screenprompt`-projekt ingår inte.
- **D-06: Tema och ärlig prestanda.** Visa en tangentbordstillgänglig temaväxlare. Följ systemtemat tills Simon väljer; spara explicit val när lokal lagring fungerar. Prova text, kontroller, tabeller, canvas och dialoger i båda teman. Mät vila före och efter arbetscykler, aktivt arbete separat, renderer-heap och hela den isolerade testwebbläsarens processträd. Windowsgränsen 100 MB får inte utges för ett verifierat löfte om hela Chrome.
- **D-07: Bevis och acceptans.** Automatiska browserprov får endast använda egna syntetiska canvas-/oscillatorströmmar via injektion före sidladdning. Anropa aldrig värddatorns verkliga skärm- eller mikrofon-API i tester. Behåll native inspelning/export, faktisk filnedladdning, dekodade pixlar/ljud, avbrott och resursfrigöring i proven. Fysisk capture, ljudenheter, DPI, mottagarinklistrning och oprövade webbläsare förblir `human_needed`.
- **D-08: Leveransgräns.** Leverera källkod, lokal start, versionsbundet webbpaket och verifieringsrapport inom ScreenPrompt-roten. Genererade paket, mätningar, medier och bilder ligger i ignorerade `artifacts/`. Inget publikt deploymentsteg ingår. Huvudagenten hanterar eventuell privat källkodspush enligt befintligt mandat. Planeringsagenten ändrar varken gitläge eller produktkod.

### Claude's Discretion

Huvudagenten väljer svenska etiketter, tillgänglig layout, native MIME-prioritet, bitrate, intervallkontroller och testskriptens mindre detaljer. Granska användartext med stop-slop; använd även slopmonster vid engelsk copywriting. Använd installerad Playwright för utvecklingsprov, utan runtimeberoende i webbpaketet.

### Deferred Ideas (OUT OF SCOPE)

Publik drift, konton, automatisk AI-sändning, webb-STT, extern transkriberingstjänst, WASM-modell, ffmpeg.wasm, Windows projektformat och Windows FileDrop ligger utanför fasens webbimplementation. En eventuell separat originalnedladdning måste märkas som original; den får inte ersätta redigerad export.
</user_constraints>

## Sammanfattning

Bygg ett statiskt webbpaket som använder browserns inbyggda mediehantering. Låt domänmodellen äga källtidslinje och redigeringsval; låt samma renderare platta ut bilder och videoövertäckningar. Använd ett separat videoelement vid export så att granskningens uppspelning och sökning inte kan störa jobbet. Export i realtid ger synlig väntetid och kräver ett avbrottsflöde som behåller det granskade källmaterialet.

Detekterat API-stöd räcker inte som leveransbevis. Browsern kan returnera video utan ljud, stödja en MIME-typ men misslyckas under kodning, eller ge fördröjda chunks. Prova de faktiska nedladdade byten i en isolerad testwebbläsare. Redovisa stödet per provad browser/version och behåll fysiska källprov som öppna.

**Rekommendation:** genomför tre sekventiella uppgifter: capture/cache/testgrund; granskning/export/prompt; verkliga browserartefakter, prestanda och paket.

## Architectural Responsibility Map

| Förmåga | Primärt ansvar | Sekundärt ansvar | Skäl |
|---|---|---|---|
| Kontroller, tema, capability-status | Browser/client `app.mjs` | Statisk HTML/CSS | Inga konton eller serverflöden behövs. |
| Intervall, redaktioner och prompturval | Browser/client `lib/domain.mjs` | `lib/annotations.mjs` | Samma val måste nå förhandsvisning och export. |
| Skärmval, mikrofon och native inspelare | Browser/client `lib/capture.mjs` | Browserns behörighetsväljare | Simon väljer källa vid varje start. |
| Temporära mediebyte och ägarskap | Browserstorage `lib/storage.mjs` | OPFS/Web Locks eller RAM | Cache ska ha tydliga bytegränser och frigöring. |
| Utplattad PNG/video samt ljudväg | Browser/client `lib/annotations.mjs`, `lib/export.mjs` | Native canvas, MediaRecorder och Web Audio | Exporten måste innehålla granskade pixlar och behållen tidslinje. |
| Lokal leverans och prov | Statisk server/startskript | Installerad Node/Playwright | Endast statiska filer serveras; inga produkt-API:er. |

## Standard Stack

| Del | Val/version | Användning |
|---|---|---|
| Produkt | HTML/CSS, JavaScript ES-moduler | Inga runtimepaket eller CDN-resurser. |
| Media | Webbläsarens `MediaRecorder`, canvas och Web Audio | MIME väljs med stödprov; filtyp följer faktisk `mimeType`. |
| Cache | OPFS + `FileSystemFileHandle.createWritable()` + Web Locks | Använd endast när alla nödvändiga funktioner fungerar. Annars begränsad RAM-reserv. |
| Lokal start | Befintlig Node.js, alternativt Python för statisk server | Bind enbart loopback; ingen installerad Windows-app krävs. |
| Prov | Installerad Playwright 1.62.1 och `node:test` | Testberoende ligger utanför det levererade webbpaketet. |

## API-fynd och följder

1. **Capture, hög säkerhet:** `getDisplayMedia()` kräver säker kontext och användaraktivering. Browsern frågar vid varje start; appens constraints får inte förhandsbegränsa användarens källval. Ljudspår är valfria även när ljud begärs. Kör på localhost/HTTPS, anropa väljaren direkt från startåtgärden, rapportera faktiska spår och hantera nekad/avbruten väljare. [MDN: getDisplayMedia](https://developer.mozilla.org/en-US/docs/Web/API/MediaDevices/getDisplayMedia), [MDN: säkra kontexter](https://developer.mozilla.org/en-US/docs/Web/Security/Defenses/Secure_Contexts).
2. **Format och chunks, hög säkerhet:** `isTypeSupported()` anger förväntat stöd; kodningen kan ändå fallera vid resursbrist. `timeslice` är ingen exakt klocka och kan ge stora, sena chunks. Mät inspelningstid separat, serialisera skrivningar och räkna mottagna/väntande byte. På fel får UI:t inte visa en färdig export. [MDN: isTypeSupported](https://developer.mozilla.org/en-US/docs/Web/API/MediaRecorder/isTypeSupported_static), [MDN: dataavailable](https://developer.mozilla.org/en-US/docs/Web/API/MediaRecorder/dataavailable_event).
3. **Diskcache, hög säkerhet:** OPFS omfattas av originens kvot och raderas när webbplatsdata rensas. `createWritable()` färdigställer filändringar vid `close()`. Håll filen låst under hela aktiva ägarskapet, inte bara under öppning; Web Locks släpper låset när callbackens promise avslutas. Rensa bara egna eller bevisat övergivna appfiler. Lås saknas, kvotfel eller nekad storage ska ge RAM-reserv eller begripligt avslut. [MDN: OPFS](https://developer.mozilla.org/en-US/docs/Web/API/File_System_API/Origin_private_file_system), [MDN: createWritable](https://developer.mozilla.org/en-US/docs/Web/API/FileSystemFileHandle/createWritable), [MDN: Web Locks](https://developer.mozilla.org/en-US/docs/Web/API/Web_Locks_API).
4. **Export, hög säkerhet för API-vägen och medel för tidsnoggrannhet:** canvas `captureStream()` ger ett videospår av canvasens innehåll. Koppla ett separat videoelements ljud genom `createMediaElementSource()` till `createMediaStreamDestination()` och lägg dess spår i exportströmmen. Koppla inte till högtalarutgången. Rendera bara behållna källintervall, pausa/muta vid sökning och mät om filen faktiskt saknar bortklippt bild och ljud. Hantera origin-clean och codec-fel. [MDN: canvas.captureStream](https://developer.mozilla.org/en-US/docs/Web/API/HTMLCanvasElement/captureStream), [MDN: createMediaElementSource](https://developer.mozilla.org/en-US/docs/Web/API/AudioContext/createMediaElementSource), [MDN: createMediaStreamDestination](https://developer.mozilla.org/en-US/docs/Web/API/AudioContext/createMediaStreamDestination).
5. **Urklipp, hög säkerhet för gränsen:** browserstöd för text och PNG innebär inte Windows FileDrop eller bevisad inklistring i Claude/Codex. Prova tillgängliga API:er och erbjud textmarkering, PNG och separat videonedladdning. Bevara enbart aktuell draft och valda utplattade bilder i promptpaketet. [MDN: Clipboard.write](https://developer.mozilla.org/en-US/docs/Web/API/Clipboard/write).

Källorna kontrollerades denna dag. De beskriver API:er; de verifierar inte den kommande produktimplementationen eller alla installerade webbläsare.

## Mönster att följa

- `domain.mjs` validerar ändliga tal, källtid i sekunder och halvöppna intervall `[start,end)`. Trimning och mittklipp ger sorterade, icke överlappande behållna intervall. Export och bilduttag använder samma källtidsbas för övertäckningar.
- `storage.mjs` ger jobbägda sinks med FIFO, bytegräns, `close`/`abort` och frisläppning. En stor chunk kan redan ha allokerats av browsern innan appen ser den; 16 MiB är appens kögräns, inget löfte om browserns interna minne. Ett kvot-/gränsfel stoppar producenten och kastar ofärdigt resultat.
- Rendera källbild, annoteringar och helt ogenomskinliga aktiva övertäckningar till en ny canvas. Spara/kopiera endast utplattade byte. Begränsa bildantal och ritdata enligt D-03. Använd `textContent` för importerad text och filnamn.
- En gemensam jobblivscykel stoppar tracks, timers och bildloopar, stänger AudioContext/writers, tömmer `srcObject`/`src` och återkallar URL:er när konsumenterna är klara. En avbruten export får inte förstöra källan eller föregående färdiga resultat.
- Lokal server får bara servera den avsedda webbskatalogen på loopback, med korrekta MIME-typer och validerad sökväg. Logga inte utkast, transkript eller medieinnehåll. Ingen applikationsbegäran ska gå till extern host.

## Don't Hand-Roll

Använd native codec/muxer, browserns källväljare och filavkodning. Lägg inte till egen mediecodec, ffmpeg.wasm, alltid aktiv modell, SpeechRecognition-tjänst eller OS-urklippsbrygga. Egen liten domänmodell, canvasannotering och ZIP STORE med CRC32 är däremot avgränsade appfunktioner; prova ZIP:ens faktiska poster och byte.

## Vanliga fel och obligatoriska prov

| Risk | Bevis som behövs |
|---|---|
| UI visar redaktion men original når PNG/export | Dekoda nedladdat resultat och jämför pixlar inom/utanför aktiv tidsgräns. |
| Bortklippt ljud läcker eller export har bara tystnad | Egen färg-/tonsekvens med mittklipp: analysera behållna toner, bortklippt ton, längd och AV-synk. |
| Asynkrona dataavailable skriver i fel ordning | Sinkprov med fördröjda writes samt jämförda slutbyte; överstor chunk/kö ger kontrollerat fel. |
| Avbryt förstör källan eller lämnar arbetsmotorer | Verklig native export avbryts; källan kan granskas och ett nytt jobb lyckas efteråt. |
| Reset/ny flik rensar annan aktiv OPFS-fil | Två testflikar med Web Locks; endast olåst, appägd övergiven fil får rensas. |
| Snabbt minnesmått döljer läcka | Flera arbets-/resetcykler, post-work-vila och hela isolerade browserträdet, med heap separat. |

## Environment Availability

| Verktyg | Observerat 2026-10-18 | Följd |
|---|---|---|
| Node.js | 24.16.0 på PATH | Kör ren domänlogik och lokala skript. |
| Python | 3.13.14 på PATH | Tillgängligt alternativ för statisk lokal server. |
| Playwright | 1.62.1 i bundlad `node_modules` | Återanvänd via kontrollerad lokal sökväg; installera inget runtimepaket. |
| Chrome | 155.0.8059.84 | Kandidat för isolerad browserkörning, faktisk launch/API/media återstår. |
| Edge | 155.0.4283.45 | Tillgänglig andra browser, ännu inte provad för arbetsflödet. |

Bundlad paketrot: `~/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules`. Repo har .NET-verifikationsprojekt och PowerShell-skript, men ännu ingen webbtestgrund. Inga projektspecifika `.claude/skills` eller `.agents/skills` hittades. Inga externa tjänster behövs. Miljöinventeringen startade ingen verklig capture eller mikrofon.

<phase_requirements>
## Phase Requirements

| ID | Betydelse i denna fas | Forskningsstöd |
|---|---|---|
| WEB-01 | Fristående inspelning, granskning och export där browsern stöder det, med synliga begränsningar | API-fynd 1–5, cacheägarskap och artefaktprov. |
| UI-01 | Tangentbord och båda teman med systemstandard/sparat val | Browserkontroller, fokusprov och ljus/mörk browsergranskning. Windows handprov förblir öppna. |
| PERF-01 | Redovisa mätmetod och faktiska resurser | Bytegränser, avslutade jobb och mätt browserträd/heap. Windowsresultat överförs inte som webbläsarlöfte. |
</phase_requirements>

## Validation Architecture

Skapa testgrund i uppgift 1: `web/tests/domain.test.mjs`, `web/tests/storage.test.mjs`, `web/tests/browser-proof.mjs` och `scripts/Verify-Web.ps1`. Injektionen ersätter endast mediekällorna före sidans start; inspelare, export, avkodning och downloads använder browserns riktiga implementation. Vanliga delprov ska köras på under 60 s. Längre realtids- och viloprov körs med synliga steg och separata kvitton.

Kör rena domän-/storageprov med `rtk node --test web/tests/domain.test.mjs web/tests/storage.test.mjs`. Browserharnessen ska ha `--suite capture|review|release`, skriva råunderlag under `artifacts/verification/phase4` och lämna felkod vid uteblivet obligatoriskt belägg. Prestandaprovet använder 15 s uppvärmning och 60 s vila före/efter upprepade arbetscykler utan tvingad GC; CPU normaliseras mot antal logiska processorer. Mät WS/Private Bytes för hela isolerade browserträdet och renderer-heap separat, med metodens begränsningar.

## Öppna frågor

Faktisk desktop-/mikrofonkälla, delningsväljare, DPI och mottagarinklistrning kräver användarens miljö. Exakt codec-, seek- och ljudbeteende ska avgöras av körda browserprov. Ett misslyckat redigerat exportprov är ett implementationsfel eller en synlig funktionsgräns; det ger aldrig tillåtelse att kalla originalvideon redigerad export.
