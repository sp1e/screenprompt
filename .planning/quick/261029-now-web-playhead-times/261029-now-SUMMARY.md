# 261029-now: tidsfält från spelhuvudet

Datum: 2026-10-29. Fortsättning på [261029-blk](../261029-blk-web-marker-images/261029-blk-SUMMARY.md).

## Ändrat

- Knappen **Nu** står bredvid de sex tidsfälten: Behåll från/till, Ta bort från/till och övertäckningens Från/Till. Den fyller i `video.currentTime` avrundat nedåt till tre decimaler med `floorDecimals`, samma källtid som alla redigeringar använder. Uppspelningen fortsätter.
- Knappen ligger bredvid etiketten i en `span.time-field`, inte inuti `<label>`, så etiketten pekar fortfarande på fältet. Tillgängligt namn: "Nu: Behåll från" och så vidare. Statusraden säger vilket fält som fick vilken tid.
- Produktversion 1.5.0.

## Verifierat maskinellt

- 59/59 enhetstester och 22/22 browserprov. Det nya provet söker till 2,5 s, väljer tre Nu-knappar via sitt tillgängliga namn och kontrollerar att just de fälten fick spelhuvudets tid, att Behåll från står kvar på 0 och att trimningen godtar den ifyllda sluttiden.
- Skärmbilderna från provet visar knapparna i linje med fälten i 1440 px och i mobilbredd.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
