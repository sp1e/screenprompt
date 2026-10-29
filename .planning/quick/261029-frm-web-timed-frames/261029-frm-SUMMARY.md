# 261029-frm: tidsstyrda färgade ramar i webben

Datum: 2026-10-29. Fortsättning på [261029-crp](../261029-crp-web-crop/261029-crp-SUMMARY.md), inom Simons uppdrag att fortsätta utveckla och driftsätta på sp1e.se.

## Ändrat

- `lib/domain.mjs`: `coverStyle` ger varje post i `edits.covers` en `kind` (`cover` eller `frame`) och en färg. Svarta rutor får alltid `#000000`; en ram kräver `#rrggbb`.
- `renderFrame` ritar först ramarna som kantlinjer inuti rutan, linjebredd minst 3 px (6 px vid 720p), och därefter de svarta rutorna. En ram kan därför aldrig synas genom en maskering.
- Gruppen **Tidsstyrda övertäckningar** har fälten **Typ** (Svart ruta, Färgad ram) och **Färg**. Färgfältet visas bara för ramar, och knappen heter **Lägg till ram** eller **Lägg till svart ruta**. Listan visar "Ram n" eller "Svart ruta n".
- Ramarna följer med i granskningen, i nya bilder och i exporten, även med beskärning.
- `tests/probe-media.mjs`: `frame()` tar en valfri avkodningsstorlek.
- Produktversion 1.3.0.

## 1.3.1: förifyllda fält avrundas nedåt

Codex-granskningen av sp1e/sp1e.se#388 visade att `toFixed(3)` avrundade förifyllda sluttider uppåt. En video på 10,1236 s fick sluttiden 10,124, som `interval()` avvisar, så trimning och övertäckning med standardvärdet föll. Samma avrundning kunde ge X + Bredd över 1 efter ett musdrag. `floorDecimals` och `fieldRect` i `lib/domain.mjs` avrundar nu nedåt och håller rutan inom bilden. Nytt enhetstest; 59/59.

## Verifierat maskinellt

- 58/58 enhetstester. Nya: typ och färg valideras, ramens linje hamnar inuti den mappade rutan, och en svart ruta målas efter varje ram.
- 21/21 browserprov. Det nya provet lägger en cyan ram på 0,5–0,8 i en röd 1280 × 720-video och avkodar exporten i full storlek: linjen vid x = 643 är cyan, och punkterna innanför och utanför ramen är röda.

## Inte verifierat

- Överlappet mellan ram och svart ruta är provat i enhetstestet, inte i en avkodad export.
- Handprov i en vanlig webbläsare på sp1e.se.
