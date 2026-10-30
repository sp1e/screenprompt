# 261030-png: PNG får plats och tid i namnet och går att ladda ned i rad

Datum: 2026-10-30. Fortsättning på [261030-imv](../261030-imv-web-image-list/261030-imv-SUMMARY.md).

## Ändrat

- **PNG** och reservvägen i **Kopiera** ger filnamn med bildens plats i listan och källtiden, till exempel `ScreenPrompt-bild-02-2,50s.png`. Platsen har två siffror, så att en mapp sorterar filerna som listan. Tiden skrivs som i bildetiketten.
- Statusraden säger vilken bild det gällde: "Bild 2 laddas ned som ScreenPrompt-bild-02-2,50s.png.", "Bild 2 är kopierad som PNG. Kontrollera inklistringen i mottagarappen." och "PNG-urklipp kunde inte användas. Bild 2 laddas ned i stället.". Förut gav **PNG** ingen statustext.
- `download()` matchar en pågående nedladdning på både namn och blob. Förut gav **PNG** på en annan bild med samma namn inom 30 sekunder, till exempel efter **Upp** eller **Ta bort**, felet "En tidigare nedladdning med samma namn pågår" och ingen fil. Gränserna på 16 nedladdningar och `LIMITS.fileBytes` gäller som förut, och promptpaketet har kvar sin egen kontroll.
- `imageFilename(position, time)` i domain.mjs.
- Produktversion 1.18.0.

## Verifierat maskinellt

- 69/69 enhetstester och 26/26 browserprov.
- Browserprovet laddar ned bild 1 som PNG, flyttar den nedåt och laddar ned den nya bild 1. Båda filerna har samma namn, och den andra filen innehåller den andra bilden. Därefter kontrolleras statustexterna för Kopiera och reservvägen samt reservfilens namn.

## RED

- Enhetstestet föll på att `imageFilename` saknades i domain.mjs.
- Browserprovet föll mot 1.17.0 på "The PNG name carries the place and time of the image".
- En kopia med det nya namnet men den gamla `download()` föll på "A second image with the same name must download: En tidigare nedladdning med samma namn pågår. Vänta högst 30 sekunder och försök igen.".
- Nollan i platsen kom till efter granskningen. Testerna ändrades samtidigt som koden, så den har ingen egen RED.

## Granskningen

En fristående granskning fann inget högt och inget medel. Av de tre låga fynden är alla åtgärdade:

- En kommentar som hörde till `discardQuestion` stod ovanför `imageFilename`.
- Summeringen saknades. Det är den här filen.
- Plats 10–12 sorterades före plats 2, och platsen följer inte promptpaketets numrering. Platsen har nu två siffror, och `docs/WEBBVERSION.md` säger att paketet bara numrerar de valda bilderna.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- Hur skärmläsare läser statusraden med filnamnet.
- Filnamn med komma i andra webbläsare än Chromium.
