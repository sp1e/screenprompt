# 261204-uix: ny layout för webb-UI:t

Datum: 2026-12-14. Plan: [PLAN.md](PLAN.md), godkänd av Simon samma dag. Produktversion 1.23.0.

## Ändrat

- **Överdelen är kompakt.** Sidhuvudet är 56 px. Rubriken och beskrivningen står på en rad. Källbandet har tre rader: åtgärderna med klockan till höger, statusraden och ljudvalen med länken till hjälptexten.
- **Statusraden ligger i källbandet** på nedsänkt yta. Vid fel får den en enpixelram i `danger`. Texten, `role="status"` och `aria-live` är oförändrade.
- **Avbryt jobb visas bara under ett jobb.** Förut syntes den inaktiv hela tiden.
- **Granskaren tar resten av skärmen.** Höjden är `max(220px, min(56.25cqi, 100vh - 370px))`. Källinformationen står i granskarens rubrikrad.
- **Promptinspektören börjar i höjd med källbandet** och spänner över båda raderna. Den är klistrad från 961 px bredd och 640 px höjd, och raden med **Kopiera prompt** och **Ladda ned promptpaket** sitter fast längst ned i panelen.
- **Knapparna har två storlekar:** 36 px och 30 px (listor, bildceller, Nu-knappar, tysta rubrikknappar). Vid grov pekare är alla knappar minst 44 px, även de kompakta.
- **Redigera video är en egen panel.** Exportraden står först efter rubriken och inledningen, på nedsänkt yta. Den är flyttad i DOM, så tabbordningen följer den visuella ordningen. Sekundfälten är 11 tecken breda och X/Y/Bredd/Höjd står i ett fyrkolumnsrutnät.
- **Kontaktarket:** en vald bild har 2 px ram i `accent`.
- **Mobil:** källbandets åtgärder är ett rutnät (Starta inspelning och klockan, sedan Stoppa och Markera tidpunkt, sedan Importera video). Tidpunktsraden har tiden överst och knapparna två och två.
- **Rörelse:** tryckåterkoppling med `translateY(1px)` på 120 ms och dialogen öppnas med `translateY(8px)` på 180 ms, båda under `prefers-reduced-motion: no-preference`. Inga övergångar på färg, bakgrund, kant eller opacitet.
- **Tokens:** `--on-stage`, `--on-stage-muted` och `--on-stage-icon` för texten på den mörka bildytan. DESIGN.md beskriver dem och den nya layouten.

Inga id, `aria-label`, knappetiketter eller statustexter är ändrade. `index.html` har tre flyttade element (`#status`, `#source-info`, `div.export-controls`) och en ny omslutande `div.capture-actions`.

## Avvikelser från planen

- **Brytpunkten för en kolumn flyttades från 820 till 960 px** i CSS och i `app.mjs` (`matchMedia`, raden som flyttar promptpanelen). Vid 900 × 700 fick granskaren annars bara 512 px bredd och Ta bild hamnade under skärmen. Ändringen i `app.mjs` gäller bara placeringen.
- **Bildcellerna står kvar på minst 280 px.** Planen sade 200 px. Browserprovet föll då på "The image actions stay on one row", och 260 px bröt knappraden vid 1280 × 720.
- **Statusraden ligger inne i källbandet** och inte under det, och felramen är 1 px i stället för 3 px till vänster. Det sparar en rad, och craft-floor förbjuder färgade vänsterkanter över 1 px.
- **Målet "bildytan börjar på y ≤ 260" nåddes inte.** Den börjar på y 296 vid 1280 × 720 och 1366 × 768. Ta bild ligger ändå inom första skärmen i alla desktopstorlekar.

## Granskning

En fristående granskare (code-reviewer) gick igenom diffen: 0 höga fynd, 2 medel, 3 låga. Kontrasten klarar AA för alla nya par i båda teman, och antalet id (101), aria-attribut (45) och textnoder (139) är oförändrat.

| Fynd | Nivå | Åtgärd |
|---|---|---|
| Kompakta knappar vann över 44 px-regeln vid grov pekare på specificitet | medel | Regeln täcker nu `button.quiet`, `.capture-actions button.quiet`, `.edit-list button`, `.image-actions button` och `.field-row .now` |
| Exportraden med `order:-1` gav en tabbordning som inte följde den visuella (WCAG 2.4.3, 1.3.2) | medel | Exportraden flyttad i DOM, `order`-reglerna borttagna |
| Den fasta promptraden kunde täcka ett fokuserat fält | låg | `scroll-padding-bottom: 76px` på den klistrade panelen |
| `#cancel-job:disabled{display:none}` tar bort fokus när jobbet slutar | låg | Känt, inte åtgärdat. Rättningen kräver logik i `app.mjs`, och mobilvyn betedde sig redan så |
| Planavvikelserna saknades i dokumentationen | låg | Avsnittet ovan |

En andra granskning av rättningarna gav två låga fynd. En ny granskare godkände rättningen av dem utan fynd.

| Fynd | Nivå | Åtgärd |
|---|---|---|
| `.theme-label select{min-height:32px}` vann över 44 px-regeln, så temaväljaren var 32 px vid grov pekare | låg | `.theme-label select` tillagd i 44 px-regeln |
| I fönster bredare än 960 px och lägre än 640 px rullar dokumentet, och den fasta promptraden kunde täcka ett fokuserat fält | låg | `@media(min-width:961px) and (max-height:639px){html{scroll-padding-bottom:76px}}` |

## Mätt före och efter (ljust tema, med importerad video)

| Storlek | Bildytans topp | Bildytans höjd | Ta bild, överkant | Promptpanelens topp |
|---|---|---|---|---|
| 1280 × 720 | 430 → 296 | 302 → 350 | 744 → 658 | 354 → 110 |
| 1366 × 768 | 430 → 296 | 323 → 398 | 764 → 706 | 354 → 110 |
| 1024 × 768 | 426 → 340 | 323 → 358 | 808 → 709 | 350 → 110 |
| 900 × 700 | 464 → 296 | 294 → 330 | 818 → 638 | 388 → under granskaren (en kolumn) |
| 375 × 812 | 544 → 551 | 200 → 200 | 806 → 809 | oförändrad placering |

Knappen är 36 px hög, så Ta bild ligger helt inom skärmen i de fyra desktopstorlekarna efteråt och i ingen av dem före. Mörkt tema ger samma mått. Ingen horisontell rullning i någon av de 24 lägena (sex storlekar, två teman, två tillstånd). Data: `artifacts/verification/ui-redesign/before/matt.json` och `after/matt.json`, skärmdumpar i samma mappar, skript `shoot.mjs`.

## Prov

- Enhetstester 73/73, senast 2026-12-30 med exporträttningen.
- `scripts\Verify-Web.ps1 -Suite release`: första körningen föll på bildcellens knapprad (13 av 27 innan felet, se ovan). Efter rättningen 27/27 (`artifacts/verification/ui-redesign/proof2`). Provet har sedan fått en kontroll till, och slutversionen gav 28/28 i två körningar i följd (`green-3`, `green-4`).
- `impeccable detect --json web/index.html`: 1 fynd före (bildytans textfärg utanför DESIGN.md), 0 efter båda granskningsomgångarna.
- `shoot.mjs` efter granskningsrättningarna: samma mått som i tabellen ovan, ingen horisontell rullning i de 24 lägena, bildcellens knappar på en rad på desktop.

### Exporten stannar ibland

Efter granskningsrättningarna föll browserprovet i 8 av 13 körningar på kontroll 8, 9, 21 eller 25 med "Videons uppspelning stannade under exporten" (`web/lib/export.mjs`). Med exportraden sist i DOM gick 5 av 5 körningar igenom.

En instrumenterad kopia visade orsaken. Chromium pausar exportens frikopplade `video`-element mitt i uppspelningen utan att något JavaScript anropar `pause()`. Den fångade körningen visade `pause@867 ms` utan anrop, `readyState` 4, hela filen buffrad, AudioContext `running` och sidan synlig. `watchProgress` startade inte om videon. Efter 10 sekunder utan framsteg avbröts exporten.

| Variant | Körningar | Godkända |
|---|---|---|
| Utan omstart, exportraden först i DOM | 13 | 5 |
| Utan omstart, exportraden sist i DOM med CSS `order` | 5 | 5 |
| Med omstart, exportraden först i DOM (kopia) | 6 | 6 |
| Med omstart, exportraden först i DOM (repot) | 4 | 4 |

CPU-lasten förklarar inte felen. Proof10 föll när lasten låg på högst 56 %, och proof9 gick igenom med toppar på 100 %. Varför exportradens plats i DOM påverkar hur ofta Chromium pausar är inte utrett. Loggar: `proof3`–`proof10`, `red-pause`, `ab-*`, `instr-*`, `resume-*` och `green-*` i `artifacts/verification/ui-redesign/`.

**Rättning, godkänd av Simon:** `watchProgress` anropar `video.play()` när videon är pausad före avsnittets slut. Gränsen på 10 sekunder finns kvar och räknas från senaste framsteg i mediatid. Filen får en kort stillbild utan ljud medan videon står: kontrollen sker minst var 250:e millisekund, och de fyra körningarna gav filer på 3,09–3,12 s mot väntade 3 s.

**Regressionstest:** kontrollen "an export video the browser pauses mid-interval is restarted and the export completes" pausar det andra behållna avsnittet med webbläsarens egen `pause()`. Utan omstartsraden faller den på "The export must restart the paused video" (`red-pause-b`, `red-2`). Den röda körningen gjordes mot kopian med exportraden sist i DOM, eftersom repots ordning ofta stannade på en tidigare kontroll.

En fristående granskare godkände raden och testet med två låga fynd:

| Fynd | Nivå | Åtgärd |
|---|---|---|
| Testet hittade avsnitt 2 genom att räkna `play()`-anrop, och en naturlig paus i avsnitt 1 kunde flytta räkningen | låg | Avsnittet väljs på mediatid. En ny granskare godkände rättningen utan fynd |
| Stillbilden vid en paus mitt i ett avsnitt saknas i `docs/WEBBVERSION.md` | låg | Beskriven här, inte i användardokumentet |

## Inte verifierat

- Fysisk pekskärm och tangentbordsgenomgång i en vanlig webbläsare.
- Publicering till sp1e.se; den väntar på Simons ja.
