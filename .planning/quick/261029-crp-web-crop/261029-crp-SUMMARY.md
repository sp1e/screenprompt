# 261029-crp: beskärning i webben

Datum: 2026-10-29. Fortsättning på [261029-lvm](../261029-lvm-web-markers-and-sp1e-publish/261029-lvm-SUMMARY.md), inom Simons uppdrag att fortsätta utveckla och driftsätta på sp1e.se.

## Ändrat

- `lib/domain.mjs`: `FULL_FRAME`, `cropRect` (normaliserad rektangel, minst 0,05 per sida), `isFullFrame` och `cropSize` (exportstorlek från området, högst 1280 × 720). `validateEdits` returnerar `crop`.
- `renderFrame(ctx, video, time, covers, crop)` ritar bara källområdet. Övertäckningar ligger kvar i källans koordinater och mappas in i området med utåtavrundning.
- Exporten storleksätter sin canvas med `cropSize` och skickar beskärningen till varje bildruta.
- Granskningen visar hela bilden med streckad ram och dämpad yta utanför. **Ta bild** och **Öppna bild** ritar en ny beskuren bild i stället för att kopiera granskningsytan.
- Gruppen **Beskärning**: X, Y, Bredd, Höjd, **Dra i bilden för att välja beskärning**, **Använd beskärning** och **Visa hela bilden**. En ny import återställer till hela bilden.
- Produktversion 1.2.0.

## Verifierat maskinellt

- 56/56 enhetstester, varav ett nytt för beskärning: standardvärde, ogiltiga områden, exportstorlek, källrektangel i `drawImage` och mappad övertäckning.
- 20/20 browserprov. Det nya provet beskär 1280 × 720 till övre vänstra fjärdedelen med en övertäckning på 0,1–0,3. Exporten avkodas till 640 × 360, punkten 0,4/0,4 är svart och 0,8/0,8 samt 0,1/0,1 har källans färg. Granskningen behåller 1280 × 720 med dämpad yta utanför, och en ny bild blir 640 × 360.

## Inte verifierat

- Att dra en beskärningsruta med musen är inte maskinellt provat; provet använder de numeriska fälten.
- Handprov i en vanlig webbläsare på sp1e.se.
