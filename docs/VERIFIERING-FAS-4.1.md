# ScreenPrompt 0.4.1: teknisk uppföljning av fas 4

Senaste uppföljning: [webb 0.4.3](VERIFIERING-FAS-4.3.md). Rapporten nedan bevarar 0.4.1:s prov och paketidentitet, inklusive dess femminutersinspelning.

Datum: 2026-10-18. Tekniska kontroller är godkända. Full produktacceptans är fortsatt **human_needed**. Simon valde att fortsätta med tekniska kontroller före verklig inspelning och inklistring. Windows 0.3 har inte ändrats eller installerats om.

## Rättningar

- Avslutad skärmdelning avbryter uppstart även under väntande mikrofonbehörighet. Sent returnerat ljud stoppas. Under aktiv inspelning avslutas jobbet normalt och slutpaketen bevaras. Displaylyssnaren tas bort i finally.
- Appens tomma gransknings- och annoteringsytor börjar och återgår till 1 × 1 bildpunkt. Capture-sessionens egen normaliseringscanvas krymps efter stopp. Källans canvas ändras inte. Nästa import och bilduttag återställer storlek och synliga pixlar.
- Exportkodaren startar eller återupptas först efter lyckad uppspelningsstart. Väntan på play kan avbrytas. Fel före första kodarstart väntar inte på ett stop-event som aldrig kommer. Källan och föregående färdiga export behålls vid fel och avbrott.

Den fulla regressionen fann först ett tresekunders exportprov på 3,725 s. Ett kontrollerat prov med 450 ms fördröjd uppspelning i båda behållna intervallen gav RED på 3,805 s och GREEN på 2,918 s. Toleransen behölls: 3 s ±0,45 s. Det extraherade paketets samma prov gav 2.861 s. Faktisk native export avkodades för mask, segmentordning, noll gröna bildrutor från borttaget mittavsnitt samt behållna och borttagna ljudtoner.

[MDN:s play-dokumentation](https://developer.mozilla.org/en-US/docs/Web/API/HTMLMediaElement/play) beskriver att löftet uppfylls när uppspelningen har startat och att väntan kan dröja. Orsaken i ScreenPrompt fastställdes med de lokala RED/GREEN-proven, inte enbart dokumentationen.

## Verifiering

20/20 enhetstester och 16/16 fullständiga browserprov passerade mot källkoden. Samma 16 browserprov passerade direkt mot det extraherade paketet med 151.0.7922.34. Enhetstesterna kördes mot källkod vars produktbyte matchar paketet.

Proven omfattar externa stopp, sent ljud, riktig MediaRecorder och avkodning med syntetiska källor, två fördröjda uppspelningsstarter, nekad och avbruten play inom 2 s, bevarad tidigare export, samtliga markeringsverktyg, utplattade PNG-bilder, valt promptpaket, separat utkast, OPFS/fliklås, RAM-reserv, fel, tema, fokus och mobil ordning. Ljust och mörkt läge har också inspekterats visuellt. Tre cykler i båda teman återställer synliga bilder och lämnar noll observerade aktiva spår, öppna ljudkontexter, URL:er, callbacks, timers och displaylyssnare. Tomma egna canvasytor mäter 1 × 1.

Det nya femminutersprovet avslutades automatiskt med: **Inspelning · 299.45 s · 1280 × 720 · 11.2 MiB · video/webm;codecs=vp8,opus**. Appens importvalidering accepterade den färdiga inspelningen. Efteråt följde tre import/bild/export/rensa-cykler och vilomätning.

## Resurser

Mätningen summerar en egen Chromium-instans och dess observerade barnprocesser. CPU normaliseras mot logiska processorer. Vilofönstren har 15 s uppvärmning och minst 60 s faktisk mätning. Aktiv capture har samma fönster; exportprovet är kortare. Ingen tvingad GC användes. Serverns eget processträd mättes separat.

Aktiv capture omfattar även den syntetiska bild- och ljudkällans arbete i samma browser. Resultatet är ett tekniskt prov av detta flöde och fastställer inte belastningen vid fysisk skärmdelning.

| Mätning | CPU % | Working Set MiB | Private Bytes MiB | Mättid s |
|---|---:|---:|---:|---:|
| Tom browser | 0.0000 | 361.88 | 77.15 | 61.45 |
| Webb före arbete | 0.0000 | 404.30 | 87.72 | 60.38 |
| Aktiv 720p-inspelning | 2.1372 | 605.39 | 220.13 | 61.41 |
| Aktiv export, kort prov | 1.8118 | 986.36 | 222.37 | 6.90 |
| Webb efter arbete | 0.0000 | 998.54 | 131.75 | 60.70 |
| Statisk server i vila | 0.0000 | 78.83 | 58.64 | 60.86 |

Renderer-heap före: 1.80 MiB; efter: 2.78 MiB. Browser och server efter arbete summerar till 190.39 MiB privata byte. Working Set kan dubbelräkna delade sidor och visar fortsatt retention i Chromium. Egna frigjorda canvasbuffertar bevisar inte återlämnat GPU-/medieminne. Webbversionen uppfyller inte ett verifierat mål på under 100 MB för hela browsern. Native Windows-appens mål och bevis är separata.

Detta är ingen jämförbar A/B-mätning mot 0.4.0: det nya provet innehåller lång inspelning och harnessen släpper nu referenser till avslutade syntetiska källor efter verifierad reset. Inga besparingsprocent hävdas.

## Leveransidentitet

Paket: artifacts/packages/ScreenPrompt-0.4.1-web.zip, 36467 byte. Källcommit: d1bcef7a3362ad0d4065db40aace16bd97d3882d. Arbetskatalogen var ren vid paketering. ZIP SHA-256: **BFC160968EAE60A6726C06619551721CFEDCEE6E95824ABCECFB1B11AA6EBE25**.

Manifestet har 14 filer; ZIP har exakt dessa plus manifestet, totalt 15 poster utan dubletter. Alla arkiv- och extraherade byte matchar. Källprov, paketprov och resursprov binder samma tio webbfiler och tre server-/start-/stoppskript. Paketets start, samma server-PID vid återanvändning och identitetskontrollerat stopp passerade på port 42750. Paketet kräver Node.js men inga npm-paket. Ingen publik drift har skapats.

Lokala råkvitton i artifacts/verification/phase4: 0.4.1-source-final/browser-proof.json, 0.4.1-package-proof/browser-proof.json, 0.4.1-resource-proof/browser-proof.json, 0.4.1-package-start-stop.json, 0.4.1-zip-proof.json och 0.4.1-delivery-binding.json. Tidigare RED-kvitton finns kvar i quick-jdy-source, export-start-red och export-start-rejected-red. Medier och kvitton under artifacts är ignorerade av Git; enbart källkod och sammanfattningar får pushas till det privata repot.

## Kvarstående handprov

Verklig skärm/fönster/flik, mikrofon och datorljud, ljudsynk, DPI och inklistring i Claude Desktop/Codex Desktop är inte provade av dessa syntetiska kontroller. De ligger kvar i fasens 04-HUMAN-UAT.md. Webbens tidigare dokumenterade funktionsgränser består: manuell prompttext, ingen transkribering, inget Windows filurklipp och inga redigerbara Windowsprojekt. Full fasstatus är human_needed.
