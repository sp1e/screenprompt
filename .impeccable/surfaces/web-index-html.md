---
version: 1
slug: "web-index-html"
primary_target: "web/index.html"
related_targets: ["web/styles.css","web/app.mjs"]
---

# ScreenPrompt: UI-riktning

## Bekräftad brief

Simon vill ha ett dundersnyggt UI med Impeccable, byggt direkt i den fungerande appen. Han har delegerat utformningen och bekräftat arbetsgången spela in → granska och markera → kopiera prompt och valda bilder. Funktion, lokal hantering och låg resursanvändning ska bevaras.

## Mekanism och användningsscen

En granskad bild och ett redigerat promptutkast gör en inspelad förklaring användbar i Claude Desktop och Codex Desktop. Användaren sitter vid en Windows-dator, växlar mellan kod och visuella detaljer och behöver läsa verktyg i både dagsljus och kvällsljus. Läget är Operate.

Kategorins rutin är en stor inledande säljrubrik ovanför likstora funktionskort; dess förutsägbara motsats är en neonfärgad kontrollpanel. Ingen av dem används som kandidat.

## Sju genomförbara riktningar

1. Klipprummet: bildytan dominerar, kontroller sitter nära materialet och prompten är en intilliggande inspektör. Neutral UI-typografi och en avgränsad handlingsfärg. Familj: redigeringsprogram.
2. Korrekturbordet: granskad bild till vänster, anteckning och bildurval till höger; pappersljusa ytor, tydlig marginal och textens korrigeringshierarki. Familj: korrektur och dokument.
3. Ljudmixerns kanalremsor: källa, granskning och överlämning får sammanhängande vertikala zoner med täta, konsekventa kontrollrader. Familj: fysiska studiokontroller.
4. Kontaktarket: bildurvalet är en sammanhängande remsa under en stor granskare; prompten knyter ihop urvalet. Familj: fotografiska arbetsblad.
5. Ingenjörens mätinstrument: stor avläsningsyta med samlade tids- och positionskontroller i en nedre instrumentpanel. Familj: mätutrustning.
6. Redaktörens arbetsbänk: en bred visuell huvudkolumn, underordnade verktygssektioner och ett tydligt separat leveransfält. Familj: publikationssystem.
7. Filjämförelsen: material och utkast sida vid sida med en gemensam verktygsrad och tydlig uppdelning mellan original och resultat. Familj: utvecklarverktyg.

## Beslut

Concept-seed 26ee7a90 tilldelade kandidat 4, Kontaktarket. Den byggs. Simons uttryckliga delegering av utformningen ersätter ett ytterligare val i decision page. Kod först är bekräftat separat.

Utmanarna prövades som kompletta system med ScreenPrompts verkliga innehåll. Ingen vinner över kontaktarket på både igenkänning och tydlighet:

- Flygplatsskyltning: declined; mindre igenkänning som redigerare och för få samtidiga beslut synliga. Höjning från givaren: varje verktygsgrupp får en tydlig destination och ett handlingsnamn.
- Referensmanualens acetatblad: declined; boknavigation känns mindre direkt och lagerhierarkin försvårar videons tidslinje. Höjning: original och utkast får en konsekvent, synlig hierarki.
- Orienteringskarta: declined; kartnotationen hör inte till användningsscenen och döljer kontrollernas betydelse. Höjning: bildens koordinater hålls åtskilda från redigeringens tillstånd.
- Konsumentapp med kort: competitive i igenkänning men svagare i tydlighet för täta redigeringsverktyg. Behåll tillgängliga mål och konkreta etiketter; välj inte kort som arbetsytans struktur.
- Karaktärskatalog: declined; karaktärernas identiteter och rangordning motsvarar varken bilderna eller arbetsgången. Höjning: kontaktarket får hela, sammanhållna bildceller med tydlig ordning.
- Avgångstavla: declined; statiska kolumner för avgångar passar inte bildgranskning eller textredigering. Höjning: tidsvärden får tabellsiffror och stabil bredd.

## Direction contract

THESIS: En stor granskare och ett kontaktark gör bildurvalet till arbetets centrum. Ingen landningssida med funktionskort.

OWN-WORLD: Neutrala ljusa och grafitmörka ytor, lugna blå handlingskontroller, skarpa separatorer och små radier. Segoe UI används som arbetsverktygets typografi, inte displaydekor. Bara bildytan är alltid mörk.

STORY: Välj källa, granska en tidpunkt, markera en bild och lägg den i kontaktarket. Skriv och kopiera utkastet i en separat inspektör. Videon exporteras från sin egen verktygszon.

FIRST VIEWPORT: Kompakt verktygsrad överst, källa i ett horisontellt band, sedan en bred 16:9-granskare till vänster och en smal promptinspektör till höger. Primär inspelning står först i källbandet; Ta bild sitter vid spelhuvudet. Kontaktarket följer direkt under spelhuvudet. På mobil staplas zonerna i arbetsordning. Signaturinteraktionen är att en markerad videobild hamnar i kontaktarket; ingen dekorativ rörelse i vila.

FORM: Kontaktarket, kandidat 4, seed 26ee7a90. Färgstrategi Restrained. Systemtema följer arbetsplatsens ljus; användarens uttryckliga val gäller.

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
