# Fas 4: Fristående webbversion och helhetsacceptans

Datum: 2026-10-18. Underlag för huvudagentens implementation och oberoende plankontroll.

## Mandat och utgångsläge

Simon har gett bygguppdrag för en fristående webbversion med inspelning, granskning och export, med låg CPU- och RAM-användning. Webbpaketet ska fungera utan Windows-appen. Windows 0.3.0 är installerad och tekniskt verifierad. Fas 2 och 3 har kvarstående handprov med status `human_needed`; webbtester godkänner inte dessa prov.

Besluten nedan fastställer huvudagentens tekniska upplägg inom bygguppdraget. De är inte nya ordagranna användarbeslut. Huvudagenten äger arkitektur, produktkod, integration och leverans. Planeringsarbetet ändrar endast denna fasmapp.

## Decisions

- **D-01: Lokal webbarkitektur.** Använd statisk HTML/CSS och vanilla JavaScript ES-moduler under `web/`: `app.mjs`, `lib/domain.mjs`, `lib/storage.mjs`, `lib/capture.mjs`, `lib/export.mjs` och `lib/annotations.mjs`. Inga runtimepaket, CDN-resurser, konton, server-API:er eller molnanrop. Kör via localhost eller HTTPS; leverera lokal start och paket.
- **D-02: Uttryckligt inspelningsval.** Startknappen anropar webbläsarens `getDisplayMedia()`-väljare. Mikrofon och begärt datorljud har separata reglage, på som standard. Visa vilka ljudspår webbläsaren faktiskt gav; ett begärt men saknat spår får inte beskrivas som inspelat. Använd inbyggd `MediaRecorder` och detektera fungerande format. Denna webbversion har ingen automatisk transkribering eller Windows FileDrop.
- **D-03: Begränsade resurser och cache.** Standard är högst fem minuter och utdata upp till 1280×720, 20 fps. Importvideo får vara högst 128 MiB och 300 sekunder. Använd OPFS när skrivning och Web Locks finns, med lås per aktiv fil, seriella FIFO-skrivningar, högst 16 MiB väntande data och 128 MiB per fil. RAM-reserv har 64 MiB gräns och fem minuters tidsgräns. Överskridande och kvotfel avslutar jobbet med begriplig status. Behåll högst tolv valda PNG-bilder, 64 annoteringsåtgärder per bild och 1024 punkter per frihandsåtgärd.
- **D-04: Granskad export.** Import och inspelning leder till samma arbetsyta: trimning, borttagna mittavsnitt, tidsstyrda ogenomskinliga övertäckningar och uttag av videobilder. Bildverktyg: penna, ellips, rektangel, pil, övertäckning och text. Rendera valda bilder till PNG. Exportera redigerad video i realtid genom `canvas.captureStream()` och `MediaRecorder`, med separat videoelement och `AudioContext` till `MediaStreamDestination`, utan högtalaranslutning. Kör ett jobb åt gången. Avbrott kastar endast jobbets egen partiella export. Ett exportfel får aldrig ge originalvideon som reserv.
- **D-05: Manuell prompt och avsiktligt bildurval.** Låt Simon klistra in ett originalunderlag och redigera en separat draft. Bevara originalet vid draftändring. Kopiera aktuell draft och en vald utplattad PNG med tillgängliga urklipps-API:er; erbjud markerbar text respektive PNG-nedladdning när API:t saknas eller nekas. Ett nedladdningsbart promptpaket får använda egen ZIP STORE-kod och innehålla aktuell draft samt enbart valda utplattade PNG-bilder. Video levereras separat. Import av Windows `.screenprompt`-projekt ingår inte.
- **D-06: Tema och ärlig prestanda.** Visa en tangentbordstillgänglig temaväxlare. Följ systemtemat tills Simon väljer; spara explicit val när lokal lagring fungerar. Prova text, kontroller, tabeller, canvas och dialoger i båda teman. Mät vila före och efter arbetscykler, aktivt arbete separat, renderer-heap och hela den isolerade testwebbläsarens processträd. Windowsgränsen 100 MB får inte utges för ett verifierat löfte om hela Chrome.
- **D-07: Bevis och acceptans.** Automatiska browserprov får endast använda egna syntetiska canvas-/oscillatorströmmar via injektion före sidladdning. Anropa aldrig värddatorns verkliga skärm- eller mikrofon-API i tester. Behåll native inspelning/export, faktisk filnedladdning, dekodade pixlar/ljud, avbrott och resursfrigöring i proven. Fysisk capture, ljudenheter, DPI, mottagarinklistrning och oprövade webbläsare förblir `human_needed`.
- **D-08: Leveransgräns.** Leverera källkod, lokal start, versionsbundet webbpaket och verifieringsrapport inom ScreenPrompt-roten. Genererade paket, mätningar, medier och bilder ligger i ignorerade `artifacts/`. Inget publikt deploymentsteg ingår. Huvudagenten hanterar eventuell privat källkodspush enligt befintligt mandat. Planeringsagenten ändrar varken gitläge eller produktkod.

## Claude's Discretion

Huvudagenten väljer svenska etiketter, tillgänglig layout, native MIME-prioritet, bitrate, intervallkontroller och testskriptens mindre detaljer. Granska användartext med stop-slop; använd även slopmonster vid engelsk copywriting. Använd installerad Playwright för utvecklingsprov, utan runtimeberoende i webbpaketet.

## Deferred Ideas

Publik drift, konton, automatisk AI-sändning, webb-STT, extern transkriberingstjänst, WASM-modell, ffmpeg.wasm, Windows projektformat och Windows FileDrop ligger utanför fasens webbimplementation. En eventuell separat originalnedladdning måste märkas som original; den får inte ersätta redigerad export.

## Acceptansgräns

Maskinella prov kan verifiera webbpaketet och de syntetiska arbetsflödena. Helhetsacceptans kräver de kvarstående handproven från fas 2 och 3 samt fas 4:s faktiska webbläsarprov. Dokumentera dem utan en ny obligatorisk användargrind före det redan beställda bygget.
