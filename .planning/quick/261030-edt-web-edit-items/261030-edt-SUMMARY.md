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

- 61/61 enhetstester och 26/26 browserprov. Det nya provet lägger till två klipp, ändrar det första och kontrollerar listan och knapptexten. Det provar **Avbryt** och att borttagning av en annan post avbryter. För en ram bevisar provet i 1.12.0 bara typen, eftersom de övriga värdena redan stod i fälten. Se 1.12.1.
- RED: provet föll mot 1.11.1-koden i väntan på knappen **Ändra klipp 1**.
- Ett äldre prov jämförde klipplistans hela text och fick den nya knapptexten: "Klipp 1: 2,00–4,00 sÄndraTa bort".

## 1.12.1: granskningsfynden

En fristående granskning godkände koden i 1.12.0 och fann ett medelfynd och fem låga:

- Medel: provet fyllde i ramens färg, tider och ruta och läste sedan samma fält, så bara typen bevisades. Provet ändrar nu alla fält före **Ändra** och kräver att ramens värden kommer tillbaka. Efter sparandet ändras x igen, och **Ändra** ska ge det sparade värdet.
- Lågt: provet laddar nu en svart ruta med typväljaren på ram, och byter typ medan en post ändras.
- Lågt: provet visade inte att en ny import avbryter, eftersom **Rensa** kördes först. Nu provas import och **Rensa** var för sig.
- Lågt: fokus föll till sidan när **Avbryt** ritade om listan. Fokus flyttas nu till **Ändra** för samma post.
- Lågt: **Rensa** nollställde ändringen före ett `await`. Nollställningen sker nu i samma sats som listorna töms.
- Lågt: webbguiden sa att bara en borttagning avbryter. Den säger nu att varje annan ändring, **Rensa** och en ny import avbryter.
- Codex (P2, #416): **Ändra** fyllde i rutan via `fieldRect`, som avrundar nedåt till tre decimaler. En svart ruta med x, y, bredd och höjd 0,1009 krympte då vid sparande, även om bara tiden ändrades, och pixlar vid högra och nedre kanten blev synliga. **Ändra** fyller nu i de lagrade värdena oavrundade. Provet lägger till en svart ruta med x 0,6009 och bredd 0,2009 och kräver samma värden i fälten.

RED: mot 1.12.0-koden föll provet på fokus efter **Avbryt** (`null` i stället för "Ändra ram 1"). De skärpta kontrollerna av ramens värden före den gick igenom mot korrekt kod. Med fokusrättningen men utan rättningen för Codex föll provet på de exakta rutvärdena. Kontrollerna av typbytet, importen och **Rensa** har bara körts mot rättad kod och gick igenom direkt.

Prov: 61/61 enhetstester och 26/26 browserprov.

## 1.12.2: dragna rutor avrundas utåt

Granskningen av 1.12.1 fann ett medelfynd som fanns före 1.12: en ruta som dras i bilden fylldes i via `fieldRect`, som avrundar x, y, bredd och höjd nedåt var för sig. En dragning med x 0,1009 och bredd 0,1999 gav x 0,1 och bredd 0,199, så högerkanten hamnade 0,0018 för kort. På en video som är 1 920 px bred är det cirka 3,5 px av maskeringen.

- `coverFieldRect` avrundar vänster- och överkant nedåt och höger- och nederkant uppåt, klämt mot 1. Den används för dragna övertäckningar.
- `cropFieldRect` avrundar inåt, så att en dragen beskärning aldrig visar mer än det dragna området. Den används för beskärningsfälten.
- `fieldRect` används inte längre i appen.
- Produktversion 1.12.2.

RED: enhetsprovet föll först på att `coverFieldRect` saknades. Den första implementeringen gav −0 för en beskärning som börjar i 0, och provet föll på det. Prov: 62/62 enhetstester och 26/26 browserprov.

## 1.12.3: granskningsfynden i 1.12.2

En fristående granskning körde 2 miljoner slumpdragningar mot 1.12.2. Ingen utåtavrundad ruta var mindre än den dragna, och ingen inåtavrundad beskärning gick utanför den. Granskningen fann fyra låga fynd och tre brister i dokumentationen:

- Lågt: ett klick med musen släppt vid höger- eller nederkanten gav bredd 0. `coverFieldRect` klämmer nu x och y till högst 0,999, så rutan blir minst 0,001.
- Lågt: ett klick i beskärningsläget gav en negativ bredd och felet "Rektangeln måste rymmas i bilden". `cropFieldRect` ger nu minst 0, och `cropRect` prövar storleken först, så felet säger "minst 0,05".
- Lågt: inåtavrundningen kan visa en dragen beskärning på 0,050–0,051 som 0,049. Gränsen ligger kvar. Inåtavrundning kan inte ge 0,05 inom en sådan ruta, och felmeddelandet stämmer med fältet. Webbguiden säger nu att man drar en något större ruta.
- Lågt: en öppnad redigeringsfil fyllde i beskärningen avrundad inåt, så **Använd beskärning** krympte den. `fillCrop` skriver nu exakta värden, och bara dragningen avrundar.
- Dokumentation: rubriken "Inte verifierat" saknades efter 1.12.2, och avsnittet om 1.12.2 nämnde inte browserprovet. `fieldRect` användes inte längre och är borttagen.
- Produktversion 1.12.3.

RED: enhetsprovet föll på `{ x: 1, width: 0 }` och slumpprovet på en ruta som `normalizedRect` avvisade. Granskarens slumpprov ingår som 20 000 dragningar med fast frö, och det kontrollerar också att funktionerna ger samma resultat en gång till. Browserprovet öppnar en redigeringsfil med beskärning x 0,3335 och kräver samma värde i fältet.

En andra granskning fann inga fel i koden. Att `fillCrop` skriver exakta värden bevisas bara av browserprovet, eftersom funktionen kräver DOM.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
