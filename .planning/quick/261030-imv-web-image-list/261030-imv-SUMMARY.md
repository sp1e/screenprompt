# 261030-imv: bildlistan beter sig som de andra listorna

Datum: 2026-10-30. Fortsättning på [261030-esc](../261030-esc-web-keep-marks/261030-esc-SUMMARY.md).

## Ändrat

- **Upp** och **Ned** behåller fokus på bilden som flyttas, så att den går att flytta flera steg med Enter. Hamnar bilden först går fokus till **Ned**, hamnar den sist till **Upp**. Statusraden säger till exempel "Bild 1 flyttad till plats 2.".
- **Upp** är avstängd på första bilden och **Ned** på sista.
- Bildetiketten och alt-texten skriver tiden med decimalkomma, som markörlistan: "Bild 1 · 0,40 s" och "Bild 1 vid 0,40 s". Alt-texten börjar inte längre med "Utvald".
- Bildräknaren läser taket från `LIMITS.images` i stället för en fast 12:a.
- `PromptModel.move` returnerar bildens nya plats, eller -1 när inget flyttas: okänt id, steg förbi första eller sista platsen och ett steg som inte är ett heltal. Bara en flytt som sker ökar `revision`.
- Produktversion 1.17.0.

## Verifierat maskinellt

- 68/68 enhetstester och 26/26 browserprov.
- Browserprovet kontrollerar etiketterna och alt-texterna, fokus och statusrad efter Ned och Upp, att Upp och Ned är avstängda på kanterna, och att Enter på den fokuserade knappen flyttar bilden till sista platsen (fokus på Upp), ett steg upp (fokus kvar på Upp) och tillbaka till första platsen i ursprunglig ordning.

## RED

- Enhetstestet föll på `undefined !== -1`, eftersom `move` inte returnerade något.
- Browserprovet föll mot 1.16.0 på "Image labels use a decimal comma: ["Bild 1 · 0.40 s",…]".
- En provkopia utan etikettsteget föll mot 1.16.0 på "Focus stays on the moved image".
- Granskningens skydd mot ett steg som inte är ett heltal föll först på `NaN !== -1`.
- Provstegen med Enter till sista platsen och tillbaka lades till efter granskningen och täcker beteende som redan fanns. De har ingen egen RED.

## Granskningen

En fristående granskning fann inget högt och inget medel. Av de tre låga fynden är två rättade:

- `move` hade tappat skyddet mot `direction = NaN`, som skulle ha bytt in `undefined` i listan. Det går inte att nå från gränssnittet, men skyddet finns nu igen och är provat.
- Provet täckte inte Ned till sista platsen eller Upp mitt i listan. Det gör det nu.

Kvar: alt-texten upprepar etiketten bredvid, och skärmläsare kan läsa "s" som en bokstav. Markörlistan använder samma form. Granskningen av rättningarna fann inget högt eller medel; `move(id, 0)` räknas fortfarande som en flytt, men gränssnittet anropar bara med -1 och 1.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- Upp och Ned med skärmläsare.

Utanför 1.17.0: `source-info` och `export-info` skriver fortfarande tider med `toFixed` och decimalpunkt, statustexterna för PNG och Kopiera, och filnamnen.
