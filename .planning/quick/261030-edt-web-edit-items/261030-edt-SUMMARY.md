# 261030-edt: ändra klipp och övertäckningar

Datum: 2026-10-30. Fortsättning på [261030-kbd](../261030-kbd-web-review-keys/261030-kbd-SUMMARY.md).

## Ändrat

- Varje rad i klipplistan och övertäckningslistan har **Ändra** bredvid **Ta bort**. **Ändra** fyller i fälten med postens värden: tider för ett klipp, och typ, färg, tider och ruta för en övertäckning. Knappen under fälten blir **Spara klipp 1**, **Spara ram 1** eller **Spara svart ruta 1**.
- Att spara ersätter posten på samma plats. Gränsen på 64 poster gäller bara när en ny post läggs till.
- Medan en post ändras heter dess knapp **Avbryt**. Den lämnar posten som den var.
- Varje annan ändring av redigeringarna avbryter ändringen, eftersom numren kan flyttas: en annan post tas bort eller läggs till, trimning, beskärning eller en öppnad redigeringsfil. Det gör också **Rensa** och en ny import.
- Granskningsfynden i 1.11.1: dialogprovet trycker K och punkt var för sig, och anteckningen för 1.11.1 säger 3,8 s.
- Produktversion 1.12.0.

## Verifierat maskinellt

- 61/61 enhetstester och 26/26 browserprov. Det nya provet lägger till två klipp, ändrar det första och kontrollerar listan och knapptexten. Det provar **Avbryt**, att borttagning av en annan post avbryter, att en ram fylls i med typ, färg och ruta även när typväljaren står på svart ruta, att ändrade värden sparas, och att en ny import avbryter.
- RED: provet föll mot 1.11.1-koden i väntan på knappen **Ändra klipp 1**.
- Ett äldre prov jämförde klipplistans hela text och fick den nya knapptexten: "Klipp 1: 2,00–4,00 sÄndraTa bort".

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
