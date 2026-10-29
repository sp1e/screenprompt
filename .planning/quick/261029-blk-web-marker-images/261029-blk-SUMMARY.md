# 261029-blk: bilder vid alla markerade tidpunkter

Datum: 2026-10-29. Fortsättning på [261029-frm](../261029-frm-web-timed-frames/261029-frm-SUMMARY.md).

## Ändrat

- Knappen **Ta bilder vid alla tidpunkter** under **Markerade tidpunkter**. Appen söker till varje tidpunkt i tur och ordning och lägger en omarkerad PNG i bildurvalet, tills tolv bilder är tagna.
- `stillImage()` i `app.mjs` ritar bilden som en exporterad bildruta, med beskärning, svarta rutor och ramar, och gör en miniatyr på 200 px.
- Uppspelning, ny källa, rensning eller ett jobb stoppar serien. Bilder som redan är tagna ligger kvar, och statusraden säger hur många tidpunkter som blev bilder.
- Produktversion 1.4.0.

## Verifierat maskinellt

- 59/59 enhetstester och 21/21 browserprov. Markeringsprovet tar nu också bilder vid alla kvarvarande tidpunkter: bildräknaren går från 1 / 12 till 2 / 12 och sökningen står på markeringens tid.

## Inte verifierat

- Serien med fler än tolv markeringar och ett avbrott mitt i serien är inte maskinellt provade.
- Handprov i en vanlig webbläsare på sp1e.se.
