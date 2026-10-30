# 261030-mov: flytta markerade tidpunkter

Datum: 2026-10-30. Fortsättning på [261030-edt](../261030-edt-web-edit-items/261030-edt-SUMMARY.md).

## Ändrat

- Varje rad under **Markerade tidpunkter** får **Gå till** och **Flytta hit** före **Öppna bild** och **Ta bort**.
- **Gå till** pausar videon och söker till tidpunkten. Statusraden säger "Spelhuvudet står vid tidpunkt 1, 1,00 s."
- **Flytta hit** ersätter tidpunkten med spelhuvudets tid. `moveMarkerTime` i `web/lib/domain.mjs` använder samma regler som **Markera**: listan sorteras, tiden klämms till videons slut minus 0,05 s, och en flytt som hamnar inom 0,25 s från en annan tidpunkt ändrar ingenting. Fokus hamnar på **Flytta hit** för den flyttade tidpunkten på dess nya plats.
- Knapparna är avstängda utan källa och under ett jobb, som **Öppna bild** och **Ta bort**.
- Raderna i redigeringslistorna radbryts när knapparna inte får plats, och texten står till vänster.
- Produktversion 1.13.0.

## Verifierat maskinellt

- 65/65 enhetstester och 26/26 browserprov. Enhetsprovet täcker flytt framåt och bakåt i tidsordningen, flytt till samma tid, en flytt inom 0,25 s, en flytt som skulle tränga ut en annan tidpunkt, klämning vid slutet och ett index utanför listan.
- Browserprovet markerar 1,00 s och 2,50 s. **Gå till** från 4 s pausar vid 1,00 s. **Flytta hit** vid 1,6 s ger 1,60 s, vid 2,4 s ändras ingenting, och vid 3 s blir tidpunkt 1 tidpunkt 2 med fokus på dess **Flytta hit**.
- **Gå till** provas under uppspelning och ska lämna videon pausad.
- RED: enhetsprovet föll på att `moveMarkerTime` saknades. Browserprovet föll mot 1.12.3 i väntan på knappen "Gå till tidpunkt 1, 1,00 s".

## Granskningen

En fristående granskning fann inget högt eller medel och fyra låga fynd. Alla är rättade före commit:

- **Gå till** saknade vakten `openingImage`, så ett klick medan en bild öppnades eller bildserien körde avbröt den. Nu gör knappen inget då.
- Etiketten "Flytta tidpunkt 1 till spelhuvudet" innehöll inte den synliga texten, vilket bryter WCAG 2.5.3. Den heter nu "Flytta hit: tidpunkt 1 till spelhuvudet".
- `space-between` spred radbrutna knappar över hela bredden. Raderna använder nu `flex-start`, och texten skjuter knapparna åt höger.
- Provet klickade **Gå till** med pausad video. Nu startar det uppspelningen först.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se, särskilt radbrytningen på en smal skärm.
