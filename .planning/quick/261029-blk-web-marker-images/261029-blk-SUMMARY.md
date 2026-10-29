# 261029-blk: bilder vid alla markerade tidpunkter

Datum: 2026-10-29. Fortsättning på [261029-frm](../261029-frm-web-timed-frames/261029-frm-SUMMARY.md).

## Ändrat

- Knappen **Ta bilder vid alla tidpunkter** under **Markerade tidpunkter**. Appen söker till varje tidpunkt i tur och ordning och lägger en omarkerad PNG i bildurvalet, tills tolv bilder är tagna.
- `stillImage()` i `app.mjs` ritar bilden som en exporterad bildruta, med beskärning, svarta rutor och ramar, och gör en miniatyr på 200 px.
- Uppspelning, ny källa, rensning eller ett jobb stoppar serien. Bilder som redan är tagna ligger kvar, och statusraden säger hur många tidpunkter som blev bilder.
- Produktversion 1.4.0.

## 1.4.1: uppspelning stoppar serien före nästa sökning

Codex-granskningen av sp1e/sp1e.se#393 visade att Spela under PNG-kodningen inte stoppade serien. Uppspelning byter inte `previewEpoch`, och `!video.paused` kontrollerades först efter nästa sökning, så videon hoppade till nästa tidpunkt. `captureMarkers()` kontrollerar nu avbrott före varje sökning och efter den. Bilden som kodades när Spela valdes behålls. Browserprovet håller kvar `toBlob`, väljer Spela och räknar `seeking`-händelser: den gamla koden gav en sökning och provet föll; 1.4.1 ger ingen.

Samma omgång provar musdragen i granskningsbilden: ett drag med **Dra i bilden för att välja beskärning** fyller beskärningsfälten, ett drag utan krysset fyller övertäckningens fält, och inget av dem ändrar den andra gruppen.

## Verifierat maskinellt

- 59/59 enhetstester och 21/21 browserprov. Markeringsprovet tar nu också bilder vid alla kvarvarande tidpunkter: bildräknaren går från 1 / 12 till 2 / 12 och sökningen står på markeringens tid.

- 1.4.1: 59/59 och 21/21. Första körningen föll i exportprovet med fördröjd uppspelning (3,607 s mot 3 ± 0,45 s); omkörningen med samma kod gav 21/21. Processorlasten var 91 % när omkörningen startade.

## Inte verifierat

- Serien med fler än tolv markeringar provas från 1.9.0 i redigeringsfilsprovet: 13 tidpunkter ger 12 bilder, statusen ”12 av 13 tidpunkter blev bilder. Du kan behålla högst tolv bilder.” och ett nytt klick ger ”Du har redan tolv bilder.”. Avbrott genom uppspelning är provat från 1.4.1.
- Handprov i en vanlig webbläsare på sp1e.se.
