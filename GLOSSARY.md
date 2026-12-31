# Ordlista

Orden som koden, texterna och granskningarna använder. Modulnamnen står på engelska, eftersom de är namn i koden.

## Arbetet

- **Granskning**: steget efter inspelning eller öppning av en video. Där klipper, täcker och beskär du, tar bilder och skriver prompten.
- **Redigeringar**: start, slut, mittklipp, övertäckningar och beskärning. Källvideon ändras aldrig.
- **Övertäckning**: en tidsstyrd ruta på videon. En **svart ruta** döljer innehållet, en **färgad ram** markerar det.
- **Tidpunkt**: en markerad tid i videon där du kan ta en bild.
- **Bild**: en färdig stillbild till prompten. En svart ruta som läggs på videon senare finns inte i bilden; då visas en varning.
- **Inaktuell export**: en exporterad video som gjordes före den senaste redigeringen. Webben lämnar inte ut den.
- **Lämna över**: steget där prompten och de valda bilderna kopieras eller laddas ned.

## Modulerna

- **`ReviewWork`** (`web/lib/review.mjs`): webbens granskningsarbete. Äger videon, redigeringarna, tidpunkterna, bilderna, texten och den senaste borttagningen. Varje ändring går genom en metod, och sidan får besked en gång om vad som ändrades. `showChange` i `web/app.mjs` är den enda plats som ritar om efter ett besked.
- **`EditedProject`** (`ScreenPrompt.Media`): Windows-appens öppna projekt med ångra, gör om och osparat arbete. Granskningsfönstret och promptfönstret delar samma projekt.
- **`EditedVideo`** (`ScreenPrompt.Media`): den exporterade videon för ett projekt. Exporterar bara när något i videon har ändrats, så ändrad prompttext ger ingen ny export.
- **`MediaTools`** (`ScreenPrompt.Media`): hittar ffmpeg och ffprobe och säger till när de saknas.
- **`RecordingRun`** (`ScreenPrompt.Windows`): en inspelning från val till färdig fil. Fasen är `Idle`, `Starting`, `Recording` eller `Stopping`.
- **`IRecordingHost`** (`ScreenPrompt.Windows`): det `RecordingRun` behöver av omgivningen, som frågor och felmeddelanden. `TrayContext` är adaptern i appen och `SilentHost` adaptern i proven.
