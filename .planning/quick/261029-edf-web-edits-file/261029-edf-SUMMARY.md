# 261029-edf: spara och öppna redigeringar

Datum: 2026-10-29. Fortsättning på [261029-stp](../261029-stp-web-step-buttons/261029-stp-SUMMARY.md).

## Varför

Arbetsytan försvinner med fliken. Med originalet från 1.6.0 och en fil med redigeringarna kan arbetet fortsätta i en ny flik.

## Ändrat

- `lib/domain.mjs`: `editsDocument()` skriver formatet `screenprompt-web-edits`, version 1, med videons längd och bildstorlek, trimning, mittklipp, svarta rutor och ramar, beskärning och markerade tidpunkter. Ingen video, inga bilder och ingen text följer med.
- `readEditsDocument()` läser filen utan att lita på den: högst 256 KiB, rätt format och version, längd, bredd och höjd som tal, längden inom 0,1 s och samma bildstorlek som den öppnade videon, högst 64 mittklipp, 64 övertäckningar och 24 tidpunkter. Alla värden går genom `interval()`, `validateEdits()` och `markerTimes()`, så bara kända fält med giltiga tal och färger följer med.
- Knapparna **Spara redigeringar** och **Öppna redigeringar** mellan beskärningen och exporten. Filnamnet bygger på källans namn, till exempel `three-segments-redigeringar-1.json`. En fil för en annan video ger ett fel och ändrar ingenting.
- `.file-button` ser avstängd ut när fältet i den är avstängt.
- Produktversion 1.9.0.

## Verifierat maskinellt

- 60/60 enhetstester. Det nya testet sparar och läser tillbaka trimning, klipp, en ram och beskärning, och avvisar en annan längd eller bildstorlek, främmande JSON, version 2, text i bildstorleken, 65 mittklipp, en ogiltig färg, text som tid och en fil över 256 KiB.
- 23/23 browserprov. Det nya provet lägger trimning, klipp, en ram och beskärning, sparar filen, rensar arbetet och importerar samma video igen. En kopia med längden 9 s ger felet och lämnar listorna tomma. Den riktiga filen återställer klipplistan, rutlistan, raden om exportens längd, beskärningsraden och trimfälten exakt.

## 1.9.1

En säkerhetsgranskning av 1.9.0 fann inget som går att utnyttja men fyra låga fynd. En granskning av sp1e/sp1e.se#402 (1.8.0) fann tre. Webb 1.9.1 rättar alla sju.

- `readEditsDocument()` godtar bara JSON-tal. `"1"`, `null`, `true`, `[1]` och en lista nästlad 100 000 nivåer ger nu "Start måste vara ett ändligt tal." och liknande. Förut godtogs de fyra första som tal och den sista gav `RangeError`.
- En ramfärg som inte är text, till exempel `["#aabbcc"]`, ger "Ramens färg måste anges som #rrggbb." i stället för `TypeError`.
- **Öppna redigeringar** är avstängd medan bilder tas vid markerade tidpunkter.
- Har du redan klipp, övertäckningar, beskärning, trimning eller tidpunkter frågar appen "Ersätt dina nuvarande redigeringar med filens?". Avbryt ger "Redigeringarna är oförändrade."
- Byts videon, startar ett jobb eller tas bilder medan filen läses, säger statusraden det och inget ändras.
- **+0,1 s** vid videons slut flyttar inte längre spelhuvudet bakåt. Stegknapparna heter "Bakåt 0,1 s" och "Framåt 0,1 s" för skärmläsare.
- Ett steg medan **Spela** väntar på sökning eller `play()` lämnar videon pausad och knappen på **Spela**. Chromium löser `play()` även när `pause()` följer i samma uppgift, så handlaren kontrollerar epoken efter båda väntepunkterna.

Varje nytt prov föll innan sin rättning: enhetstestet med `TypeError` och "Missing expected exception". Browserproven föll med "Opening an edits file must wait for the image series", tillgängligt namn 0 av 1, "6 → 5.95", "A step during the Play pre-seek must leave the video paused", knappen "Pausa", "Declining the replacement" och "Late edits file: Arbetsytan är rensad." Efter rättningen: 61/61 enhetstester och 23/23 browserprov.

## 1.9.2

En ny granskning av 1.9.1 bekräftade de åtta rättningarna och fann fem låga fynd. Webb 1.9.2 rättar dem:

- `"start": null`, `"end": null`, `"crop": null` och `"edits": []` avvisas. Förut blev de 0, videons längd, hela bilden och tomma redigeringar. Fält som saknas får fortfarande sina standardvärden.
- Frågan före ersättningen nämner trimningen: "Ersätt dina nuvarande redigeringar med filens? Trimning, klipp, övertäckningar, beskärning och tidpunkter byts ut."
- En fil som inte går att läsa ger "Filen kunde inte läsas. Välj den igen." i stället för webbläsarens engelska felrad.
- Ett steg medan uppspelningen väntar på `play()` efter ett hoppat mittklipp ger inte längre "Jobbet avbröts".
- Stegknapparnas namn börjar med den synliga texten, "−0,1 s bakåt" och "+0,1 s framåt", så att röststyrning hittar dem (WCAG 2.5.3).

Varje nytt prov föll innan sin rättning: de fyra filfallen godtogs, namnet gav 0 av 1, steget gav "Jobbet avbröts. Det tidigare arbetet finns kvar.", frågan saknade trimningen och läsfelet visade "A requested file or directory could not be found …". Provet för uppspelningen efter mittklippet låter `play()` vänta tills `pause()` anropas, som när videon inte har data än. Efter rättningen: 61/61 enhetstester och 23/23 browserprov.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
