# 261029-org: ladda ned originalet

Datum: 2026-10-29. Fortsättning på [261029-now](../261029-now-web-playhead-times/261029-now-SUMMARY.md).

## Varför

Före 1.6.0 kunde en inspelning bara sparas som redigerad export, i realtid och omkodad. Stängdes fliken utan export var inspelningen borta.

## Ändrat

- Knappen **Ladda ned original** bredvid **Ladda ned video**. Den laddar ned källans `Blob` som den är, utan trimning, övertäckningar, beskärning eller omkodning, via samma `download()` som exporten.
- `acceptSource()` ger källan ett filnamn: en inspelning får `ScreenPrompt-original-n` med filändelse från medietypen, och en import behåller sitt filnamn.
- Knappen har `data-source` och är avstängd utan källa och under jobb.
- Produktversion 1.6.0.

## Verifierat maskinellt

- 59/59 enhetstester och 22/22 browserprov. Inspelningsprovet laddar ned originalet efter en inspelning på minst tre sekunder: filnamnet följer mönstret, ffprobe visar mer än 2 s och ett ljudspår, och filen har samma antal byte som källans `Blob` (91 370 byte i körningen). Provet läser källans storlek genom att lyssna på `URL.createObjectURL`, eftersom CSP:n (`connect-src 'none'`) stoppar `fetch` mot blob-URL:en.
- Provets skärmbild i mobilbredd visar knappen på en egen rad under exportknapparna.

## Inte verifierat

- Byte för byte-jämförelse av innehållet; provet jämför storlek, längd och ljudspår.
- Handprov i en vanlig webbläsare på sp1e.se.
