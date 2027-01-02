# Ordlista

Orden som koden, texterna och granskningarna använder. Modulnamnen står på engelska, eftersom de är namn i koden.

## Arbetet

- **Granskning**: steget efter inspelning eller öppning av en video. Där klipper, täcker och beskär du, tar bilder och skriver prompten.
- **Redigeringar**: start, slut, mittklipp, övertäckningar och beskärning. Källvideon ändras aldrig.
- **Övertäckning**: en tidsstyrd ruta på videon. En **svart ruta** döljer innehållet, en **färgad ram** markerar det.
- **Tidpunkt**: en markerad tid i videon där du kan ta en bild.
- **Bild**: en färdig stillbild till prompten. En svart ruta som läggs på videon senare finns inte i bilden; då visas en varning.
- **Lägesord**: orden i bandet som säger hur långt arbetet har kommit, till exempel `42 s inspelat`, `3 bilder valda` och `Text klar`. Ett transkript som inte längre stämmer visas före allt annat om prompten.
- **Inaktuell export**: en exporterad video som gjordes före den senaste redigeringen. Webben lämnar inte ut den.
- **Lämna över**: steget där prompten och de valda bilderna kopieras eller laddas ned.

## Modulerna

- **`ReviewWork`** (`web/lib/review.mjs`): webbens granskningsarbete. Äger videon, redigeringarna, tidpunkterna, bilderna, texten och den senaste borttagningen. Varje ändring går genom en metod, och sidan får besked en gång om vad som ändrades. `showChange` i `web/app.mjs` är den enda plats som ritar om efter ett besked.
- **`EditedProject`** (`ScreenPrompt.Media`): Windows-appens öppna projekt med ångra, gör om och osparat arbete. Granskningsfönstret och promptfönstret delar samma projekt. Det svarar på om transkriptet stämmer, hur långt prompten har kommit och om en bild saknar en övertäckning (`CoverOf`).
- **`TakenPicture`** (`ScreenPrompt.Media`): hur en bild togs: från vilken tid i videon, med vilka övertäckningar och vad som har ritats på den. Bilder i äldre projekt saknar uppgiften, och då säger fönstret att läget är okänt.
- **`EditedVideo`** (`ScreenPrompt.Media`): den exporterade videon för ett projekt. Exporterar bara när något i videon har ändrats, så ändrad prompttext ger ingen ny export.
- **`MediaTools`** (`ScreenPrompt.Media`): hittar ffmpeg och ffprobe och säger till när de saknas.
- **`WindowTheme`** (`ScreenPrompt.Windows`): temat i appens alla fönster. Ett fönster går med en gång (`Join`) och målas sedan om när temat väljs i något fönster eller när Windows byter tema.
- **`ReviewForm`** (`ScreenPrompt.Windows`): ramen som bildeditorn, videogranskningen och promptgranskningen delar: bandet, bottenraden med statusraden och temalistan. Fönstret lägger bara in sitt innehåll och sina knappar.
- **`PromptWords.ShowProgress`** (`ScreenPrompt.Windows`): skriver lägesorden i bandet för både videogranskningen och promptgranskningen.
- **`RecordingRun`** (`ScreenPrompt.Windows`): en inspelning från val till färdig fil. Fasen är `Idle`, `Starting`, `Recording` eller `Stopping`.
- **`IRecordingHost`** (`ScreenPrompt.Windows`): det `RecordingRun` behöver av omgivningen, som frågor och felmeddelanden. `TrayContext` är adaptern i appen och `SilentHost` adaptern i proven.
