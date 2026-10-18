# ScreenPrompt 0.4.3: avbrott under inspelningsstart

Datum: 2026-10-18. Tekniska prov i denna uppföljning är godkända. Fysisk produktacceptans är fortsatt human_needed.

## Fel och rättning

Avbryt kunde hålla appen väntande tills webbläsaren blev klar med bildanpassning, uppspelningsstart, ljudstart eller öppning av cachefilen. Chooser och mikrofon hade redan avbrytbar väntan. De fyra ytterligare stegen använder nu samma avbrottssignal.

Destinationsljudets spår ägs före väntan på ljudstart. Appen pausar och frigör videon även när play uppfylls efter avbrottet. En sent returnerad cachefil aborteras; avvisningar från den sena operationen eller dess städning ger inga ohanterade promise-fel i proven. Uppstarten behöver inte invänta dessa sena svar för att återgå till idle. En misslyckad sen städning hanteras som ett avvisat anrop; provet på verklig OPFS visar att den normala städvägen tar bort filen och släpper låset.

Normal inspelningsloop, automatisk tidsgräns, exportmotor och gränssnittstext är oförändrade. Inga nya runtimeberoenden tillkommer.

## Prov

16 nya fall täcker fyra väntesteg × Avbryt/extern display-ended × sent resolve/reject. Varje fall kräver AbortError inom 200 ms medan den uppskjutna operationen fortfarande väntar. RED mot oförändrad produkt gav 4 tidigare godkända och 16 namngivna deadlinefel. Testprocessen avslutades efter finally-städning. GREEN gav 20/20 capturetester. Hela enhetssviten gav 36/36.

Hela browser-sviten gav 17/17 mot källan och 17/17 direkt mot extraherat paket i Chromium 151.0.7922.34. Enhetstesterna kördes mot källkod med samma produktbyte som paketet. Native MediaRecorder, AudioContext, OPFS och Web Locks används med syntetiska bild- och ljudkällor.

Det nya browserprovet håller först verklig play och sedan en verkligt skapad TemporaryStore-sink väntande. Appen återställer startkontrollen innan respektive svar släpps. Ingen recorder startar för det avbrutna jobbet. Sent play lämnar videon pausad utan källa. Sen sink blir aborted, filen försvinner och ett exklusivt fillås kan återtas. Följande native inspelningar, ljudmix, normalisering, export och återimport passerar. Tidsgräns för browserns återställda startkontroll: 1 s. Observerade tider: play 70.3 ms, sink 13.1 ms.

Tidigare kontroller av exporterade masker, borttaget mittsegment, ljudtoner, bildverktyg, prompt/PNG/ZIP, fel, tema, tangentbord, mobil ordning och tre återanvändningscykler passerar. Inga verkliga skärmar eller mikrofoner öppnades. De omskrivna UI-texterna från 0.4.2 finns kvar; båda teman granskades även i denna browserkörning.

## Resurser

Egen Chromium-instans och observerade barnprocesser mäts före och efter tre import/bild/export/rensa-cykler. CPU normaliseras mot logiska processorer. Vilofönstren har 15 s uppvärmning och minst 60 s faktisk mätning. Ingen tvingad GC används. Serverns processträd mäts separat. Aktiv export är ett kort prov.

| Mätning | CPU % | Working Set MiB | Private Bytes MiB | Mättid s |
|---|---:|---:|---:|---:|
| Tom browser | 0.0000 | 395.02 | 73.98 | 61.60 |
| Webb före arbete | 0.0000 | 429.77 | 87.27 | 60.15 |
| Aktiv export, kort prov | 2.5685 | 926.41 | 197.32 | 7.30 |
| Webb efter tre cykler | 0.0000 | 1011.83 | 116.42 | 60.46 |
| Statisk server i vila | 0.0000 | 78.81 | 58.51 | 61.30 |

Renderer-heap: 1.80 → 2.45 MiB. Browser och server efter arbete summerar till 174.93 MiB privata byte. Efter varje cykel är observerade aktiva spår, ljudkontexter, URL:er, callbacks, timers och displaylyssnare noll; egna tomma canvasytor är 1 × 1.

Working Set kan dubbelräkna delade sidor. Frigjorda appresurser betyder inte att Chromium har återlämnat GPU- eller mediebuffertar. Webbversionen uppfyller inte ett verifierat mål under 100 MB för hela browsern.

Detta measure-ui-prov innehåller ingen femminutersinspelning. Den tidigare femminutersmätningen och aktiva capture-belastningen finns i docs/VERIFIERING-FAS-4.1.md och gäller den revisionen. Inspelningsloopen och cutoff är oförändrade i 0.4.3, men det äldre provet tillskrivs inte denna nya capture-fil. Resurskörningarnas olika omfattning ger inget jämförbart A/B-resultat.

## Paket och gränser

Paket: artifacts/packages/ScreenPrompt-0.4.3-web.zip, 36574 byte. Källcommit: 5103cfe8290e19921865c43f5c11545a553f0315. Ren katalog vid paketering. ZIP SHA-256: 7903401A2BCB510C3BC8AB9C8714C544F608119C93B3652A201C02CAA1AA619C.

Manifestets 14 filer och ZIP:s 15 poster matchar. Alla extraherade byte är verifierade. Källa, paket och resursprov binder samma 13 produkt-/startfiler. Paketets start, återanvändning med samma PID och identitetskontrollerat stopp passerade på port 42755. Bara källkod och sammanfattningar får pushas till det privata repot; paket, syntetiska medier och råkvitton ligger lokalt i ignorerade artifacts.

Råunderlag under artifacts/verification/phase4: quick-nrt-source/capture-unit-red.txt, quick-nrt-source/capture-unit-green.txt, quick-nrt-source/source-full-console.txt, quick-nrt-source/package-full-console.txt, 0.4.3-source-proof/browser-proof.json, 0.4.3-package-proof/browser-proof.json, 0.4.3-resource-proof/browser-proof.json, 0.4.3-package-start-stop.json, 0.4.3-zip-proof.json och 0.4.3-delivery-binding.json.

Verkliga källor, ljudsynk, DPI och Claude/Codex-inklistrning ligger kvar i fasens 04-HUMAN-UAT.md. Windows 0.3 har inte ändrats. Full fasstatus är human_needed.
