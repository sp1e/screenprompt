---
name: ScreenPrompt
description: Ett lokalt arbetsverktyg för granskade bilder och redigerbara promptutkast.
colors:
  bg: "#f3f4f6"
  surface: "#fff"
  surface2: "#e9ecf0"
  text: "#20252e"
  muted: "#586170"
  border: "#cbd1da"
  accent: "#235bcc"
  accent-text: "#fff"
  focus: "#235bcc"
  danger: "#af263b"
  stage: "#171c25"
  on-stage: "#dce2ee"
  on-stage-muted: "#aeb9cc"
  on-stage-icon: "#9aa7bd"
  dark-bg: "#171a20"
  dark-surface: "#20242d"
  dark-surface2: "#292f3b"
  dark-text: "#edf0f7"
  dark-muted: "#b1bacb"
  dark-border: "#424b5b"
  dark-accent: "#a5bfff"
  dark-accent-text: "#102658"
  dark-focus: "#a5bfff"
  dark-danger: "#ffacb9"
  dark-stage: "#101319"
typography:
  headline:
    fontFamily: "Segoe UI, system-ui, sans-serif"
    fontSize: "1.25rem"
    fontWeight: 650
    lineHeight: 1.25
    letterSpacing: "-0.025em"
  title:
    fontFamily: "Segoe UI, system-ui, sans-serif"
    fontSize: "1.0625rem"
    fontWeight: 650
    lineHeight: 1.3
    letterSpacing: "-0.015em"
  subheading:
    fontFamily: "Segoe UI, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 650
    lineHeight: 1.5
  body:
    fontFamily: "Segoe UI, system-ui, sans-serif"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: 1.5
  field:
    fontFamily: "Segoe UI, system-ui, sans-serif"
    fontSize: "0.8125rem"
    fontWeight: 400
    lineHeight: 1.65
  label:
    fontFamily: "Segoe UI, system-ui, sans-serif"
    fontSize: "0.75rem"
    fontWeight: 400
    lineHeight: 1.5
  control:
    fontFamily: "Segoe UI, system-ui, sans-serif"
    fontSize: "14px"
    fontWeight: 600
    lineHeight: 1.35
  control-small:
    fontFamily: "Segoe UI, system-ui, sans-serif"
    fontSize: "0.8125rem"
    fontWeight: 600
    lineHeight: 1.35
rounded:
  badge: "4px"
  field: "5px"
  control: "6px"
  panel: "8px"
  dialog: "12px"
spacing:
  tight: "4px"
  row: "8px"
  inset-small: "12px"
  section: "16px"
  panel: "20px"
  column: "24px"
  stack: "28px"
  page: "32px"
components:
  button-primary:
    backgroundColor: "{colors.accent}"
    textColor: "{colors.accent-text}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "8px 13px"
  button-primary-dark:
    backgroundColor: "{colors.dark-accent}"
    textColor: "{colors.dark-accent-text}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "8px 13px"
  button-secondary:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "8px 13px"
  button-secondary-hover:
    backgroundColor: "{colors.surface2}"
    textColor: "{colors.text}"
  button-quiet:
    backgroundColor: "transparent"
    textColor: "{colors.text}"
    typography: "{typography.control-small}"
    rounded: "{rounded.control}"
    padding: "6px 9px"
  prompt-field:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    typography: "{typography.field}"
    rounded: "{rounded.field}"
    padding: "8px 10px"
    width: "100%"
  prompt-field-dark:
    backgroundColor: "{colors.dark-surface}"
    textColor: "{colors.dark-text}"
    typography: "{typography.field}"
    rounded: "{rounded.field}"
    padding: "8px 10px"
    width: "100%"
  capture-panel:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    rounded: "{rounded.panel}"
    padding: "16px 18px"
  prompt-panel:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    rounded: "{rounded.panel}"
    padding: "20px"
  image-cell:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    rounded: "{rounded.control}"
  media-stage:
    backgroundColor: "{colors.stage}"
    rounded: "{rounded.panel}"
    width: "100%"
---

# Design System: ScreenPrompt

## Overview

**Creative North Star: "Kontaktarket"**

ScreenPrompt använder redigeringsverktygets visuella språk: neutrala arbetsytor, tydliga separatorer och kontroller nära materialet. Du arbetar med en stor bildgranskare och ett sammanhängande bildurval. Promptutkastet har en egen panel, så att du kan läsa det som ska lämnas över medan du granskar bilderna.

Segoe UI bär hela gränssnittet. De blå handlingarna får uppmärksamhet genom kontrast mot ljusa neutrala eller mörka grafitytor. Bildytan förblir mörk i båda teman; innehållet i en video eller bild behåller sina egna färger.

Detta dokument beskriver webbimplementationen i `web/styles.css`, `web/index.html` och `web/app.mjs`. Det gäller inte den separata Windows-appens utseende. De sju granskade bilderna under `.impeccable/review/` visar syntetiskt provmaterial, märkt i mediet. De är granskningsunderlag, inte levererade bildtillgångar eller bevis för fysisk inspelning, ljudenheter, faktisk inklistring eller användaracceptans.

**Key Characteristics:**

- En stor granskare, ett kontaktark och en separat promptpanel.
- En blå handlingsfärg tillsammans med neutrala ytor.
- Fast typografisk skala, kompakta etiketter och tabellsiffror för tid.
- Synligt temaval, tydligt tangentbordsfokus och vanliga HTML-kontroller.

Rubriker ska namnge funktionen och instruktioner beskriva vad användaren ska göra. Undvik slogans. Använd den installerade stop-slop-skillen vid framtida arbete med gränssnittstext och annan prosa.

## Colors

Paletten skiljer arbetsytan, panelerna och formulärens tillstånd utan att konkurrera med bildinnehållet. Frontmatter anger ljusa standardvärden och motsvarande `dark-`-värden. Koden byter de underliggande CSS-variablerna med dokumentets tema. Sidofilens åttastegsramper är härledda OKLCH-förhandsvisningar, inte ytterligare färgtokens i appen.

### Primary

- **Handlingsblått** (`accent` / `dark-accent`): primär inspelning, kopiering av prompt, videoexport och dialogens sparhandling. Samma familj används på aktiva kryssrutor, tidsreglage, märket och textmarkering.
- **Text på handling** (`accent-text` / `dark-accent-text`): kontrastparet för fyllda blå kontroller.
- **Fokusblått** (`focus` / `dark-focus`): den synliga tangentbordsringen. I den byggda paletten delar fokus och handling färgvärde.

### Neutral

- **Arbetsbakgrund** (`bg` / `dark-bg`): sidans sammanhängande grund.
- **Panelyta** (`surface` / `dark-surface`): källband, promptpanel, dialog och standardkontroller.
- **Nedsänkt yta** (`surface2` / `dark-surface2`): bevarad skrivskyddad text, tomt bildurval och hover på neutrala kontroller.
- **Lästext** (`text` / `dark-text`): rubriker, kontrollnamn och redigerbar text.
- **Stödtext** (`muted` / `dark-muted`): metadata, instruktioner, platshållare och tid.
- **Separator** (`border` / `dark-border`): enpixelramar och linjer mellan verktygsgrupper.
- **Bildgrund** (`stage` / `dark-stage`): granskare, miniatyrernas fria yta och bildredigeringens arbetsyta.
- **Text på bildgrund** (`on-stage`, `on-stage-muted`, `on-stage-icon`): tomlägets rubrik, hjälptext och ikon i granskaren. Samma värden i båda teman, eftersom bildgrunden alltid är mörk.

### Named Rules

**The Action Color Rule.** Använd blått för handling, val och fokus enligt de befintliga komponenterna. Låt innehållets egna färger stanna i mediet.

**The Theme Pair Rule.** Byt hela den semantiska färgrollen när temat ändras. Behåll både stödtext, ram och kontrollens textpar.

Fel och pågående inspelningsjobb använder `danger` / `dark-danger`. Den färgen hör till tillstånd, inte till en andra dekorativ accent. Bildverktygets valbara ritfärg hör till bildinnehållet och ersätter inte UI-paletten.

## Typography

**Display Font:** Ingen separat displayfamilj.  
**Body Font:** Segoe UI med system-ui och sans-serif som reserv.  
**Label/Mono Font:** Samma familj. Tidsvärden och numeriska positionsfält använder tabellsiffror.

**Character:** Rubrikerna skiljer sig från kontrollerna genom vikt och storlek inom samma familj. Svenska etiketter använder vanlig meningsform.

### Hierarchy

- **Headline:** `headline` används för arbetsytans enda huvudrubrik. Rubriken och beskrivningen står på samma rad.
- **Title:** `title` används för granskning, promptpanel och dialogrubrik.
- **Subheading:** `subheading` används för bildurval och videoredigering.
- **Body:** `body` anger grundtexten. Textfält ärver familjen.
- **Field:** `field` används för originalinmatning och promptutkast. Bevarat original har mindre text i samma familj.
- **Label:** `label` används för stödtext, metadata och formuläretiketter. Gruppnamn och vissa etiketter använder halvfet vikt.
- **Control:** knappar har två storlekar. Standard är 36 px hög med 0.8125rem text. Kompakt är 30 px med 0.75rem och används i tidpunkts-, klipp- och rutlistor, i bildcellerna, för Nu-knapparna och för tysta knappar i rubriker. Vid grov pekare (`pointer: coarse`) är knappar och fält minst 44 px höga.

**The Workhorse Type Rule.** Behåll samma sansfamilj i rubriker, data, fält och handlingar. Storlek och vikt beskriver hierarkin.

## Layout

Sidhuvudet har en fast höjd på 56 px. Huvudinnehållet centreras inom 1680 px och har 32 px sidmarginal och 16 px toppmarginal. `main` är ett rutnät med två kolumner: den vänstra får återstående utrymme och promptpanelen är 360 px bred, med 24 px kolumngap. `.workspace-grid` har `display: contents`, så granskaren och promptpanelen placeras direkt i det rutnätet. Källbandet och granskaren ligger i vänsterkolumnen; promptpanelen börjar i höjd med källbandet och spänner över båda raderna.

Källbandet har tre rader: åtgärderna med klockan till höger, statusraden och ljudvalen med länken till hjälptexten. Statusraden ligger på nedsänkt yta (`surface2`) med en enpixelram som blir `danger` vid fel. Avbryt jobb visas bara när det finns ett jobb att avbryta.

Granskaren, spelraden och kontaktarket hör ihop. Källinformationen står i granskarens rubrikrad. Kontaktarket använder ett automatiskt kolumnantal med minst 280 px breda bildceller, så att cellens fem kompakta handlingar får plats på en rad, och 12 px mellanrum. En vald bild har 2 px ram i `accent`. Redigera video är en egen panel; exportraden står först i panelen efter rubriken och inledningen, på nedsänkt yta, och ligger på samma plats i DOM så att tabbordningen följer det man ser. Sekundfälten är 11 tecken breda. Promptfältets minsta höjd är 220 px. På skärmar som är bredare än 960 px och minst 640 px höga följer promptpanelen med när sidan skrollas (16 px från överkanten, högst `100vh - 126px` hög, med egen skroll). Raden med Kopiera prompt och Ladda ned promptpaket sitter fast längst ned i panelen.

Responsiva ändringar är strukturella:

- Vid högst 1100 px blir promptkolumnen 320 px, kolumngapet 20 px och sidans padding 24 px. Vid högst 1000 px får spelraden radbrytas.
- Vid högst 960 px blir arbetsytan en kolumn. JavaScript flyttar samma promptpanel till platsen direkt efter bildurvalet och före videoredigeringen. Fälten och deras händelselyssnare följer med; det finns ingen kopia av formuläret. Promptfältets minsta höjd blir 220 px.
- Vid högst 540 px får sidan 16 px sidpadding. Källbandets åtgärder blir ett rutnät: Starta inspelning och klockan, sedan Stoppa och Markera tidpunkt, sedan Importera video i full bredd. Spelraden blir ett rutnät med Ta bild bredvid tiden. Tidpunktsraden får tiden överst och knapparna två och två. Bildcellen får miniatyr till vänster och kontroller till höger. Fältgruppers handlingar får egen rad.
- Över 540 px är granskarens höjd `max(220px, min(56.25cqi, 100vh - 370px))`, där `cqi` är granskningskolumnens bredd. Spelraden med Ta bild ligger då inom första skärmen från 1024 × 768 och 1280 × 720. Canvas fyller ytan med bibehållna proportioner. Vid högst 540 px används 16:9, med minst 200 px höjd.

Den byggda desktopvyn anpassar ytbeskrivningens ursprungliga 16:9-idé med en begränsad höjd, så att spelraden och början av bildurvalet får plats tidigare i dokumentet.

## Elevation & Depth

Arbetsytans paneler använder ytfärg och tunna ramar för djup. De har inga kortskuggor. Bara bildredigeringens dialog har en bred skugga och en mörk bakgrund över resten av arbetsytan.

### Shadow Vocabulary

- **Dialog:** `0 22px 80px #0006`. Används tillsammans med dialogens bakgrund `#0b111ccb`. Värdena finns även i sidofilens tillägg och dialogexempel.

### Named Rules

**The Flat Workspace Rule.** Bygg panelhierarki med ytfärg, mellanrum och separatorer. Spara dialogdjupet till bildredigeringen.

Bildceller flyttas upp 5 px under ett tillägg på 180 ms, med `cubic-bezier(.16,1,.3,1)`. Rörelsen körs bara när användaren inte begär reducerad rörelse. Kontrollerna har ingen egen CSS-transition och sidan har ingen introduktionssekvens.

## Shapes

Små rundningar följer komponentens roll: fält, knappar, paneler och dialog har var sin radie i frontmatter. Bildytor och bildceller klipper innehållet vid kanten. Kontroller och panelytor använder enpixelramar; detaljer och verktygsgrupper använder linjer över hela den tillgängliga bredden.

Ikonerna består av inbäddad SVG med gemensamt streckuttryck. De hör ihop med ett synligt kontrollnamn eller ett tillgängligt namn. Textknapparna Upp och Ned anger bildordningen utan fristående piltecken.

## Components

### Buttons

Knapparna har samma grundform och ett vanligt HTML-knappbeteende.

- **Primary:** fylld handlingsfärg med dess textpar. Grundhöjden är minst 40 px. Källband och promptpanel använder mindre kontrolltext.
- **Secondary:** panelyta och separatorram. Hover byter till den nedsänkta ytan och stödtextens ramfärg.
- **Quiet:** genomskinlig knapp utan synlig ram i vila. Hover får den nedsänkta ytan.
- **Active:** en tryckt neutral knapp får den nedsänkta ytan, och en tryckt primärknapp sänker ljusstyrkan till 0.86.
- **Hover / Focus:** primärknappen sänker ljusstyrkan till 0.93 vid hover. Tangentbordsfokus får en 3 px ring med 3 px avstånd.
- **Disabled:** kontroller som inte kan användas har 0.46 opacitet och förbjuden muspekare. Koden låser relevanta handlingar när källa saknas eller ett jobb pågår. Kopiera prompt kräver text utöver blanktecken.
- **Compact:** bildcellers handlingar har minst 32 px höjd. Vissa liståtgärder har minst 30 px. Dessa mått är observerade kompakta varianter, inte en generell minsta målstorlek för nya ytor.

### Chips

Webb-märket vid produktnamnet är en statisk, inramad etikett med stödtextfärg. Det är inget filter eller val. Märket döljs vid högst 540 px.

### Cards / Containers

Källbandet samlar inspelning, import och ljudval i en sammanhängande panelyta. Promptpanelen har egen ram och inre padding. Bildcellen avgränsar en förhandsbild och dess ordnings-, kopierings- och nedladdningshandlingar. Tomt bildurval visar en instruktion på den nedsänkta ytan.

Det finns ingen generell funktionskortsstruktur. Granskarens omgivande sektion har sidans bakgrund och använder linjer för att skilja grupper.

### Inputs / Fields

Fälten använder panelyta, fältradie och en egen fältram (`--field-border`, `#7a8393` ljust och `#77839a` mörkt) med minst 3:1 mot panelytan. Platshållaren har stödtextens färg utan extra genomskinlighet. Textområden kan ändras i höjd av användaren. Bevarat original är skrivskyddat och använder den nedsänkta ytan.

Kryssrutor och tidsreglage använder webbläsarens kontroller med handlingsfärgen. Importhandlingen är en etikett med ett transparent filfält över samma klickyta. Fokus inom filhandlingen visar samma ring som andra kontroller.

Fel visas med röd statustext på arbetsytan. Koden har ingen egen röd fältram eller särskild CSS för tryckt knapp, laddningsskelett eller lyckad åtgärd. Dokumentationen förutsätter inte sådana tillstånd.

### Navigation

Sidhuvudet innehåller produktlänken, uppgiftens lokala kontext och ett etiketterat temaval. Det finns ingen separat sidnavigation.

Temavalet har System, Ljust och Mörkt. System är utgångsläget. Ett uttryckligt val sparas i `screenprompt-theme` när lokal lagring fungerar; systemvalet tar bort det sparade undantaget. Ändrad systempreferens påverkar sidan bara när System är valt. På mobil döljs den extra lokala kontexten, medan temaväljaren finns kvar.

### Granskare och kontaktark

Den mörka bildgrunden visar materialet utan omfärgning. Tomläget ger två konkreta vägar in: spela in eller importera. Ta bild sitter vid spelhuvudet. Bildurvalet ligger direkt under spelraden med antal, förhandsbild, valruta och handlingar per bild.

Valrutan avgör om en bild ingår i promptpaketet. Den byggda bilden har ingen särskild blå ytterram för valt tillstånd; en bild som inte är vald visas med 45 % opacitet. Koden skapar förhandsbilden från det utplattade bildinnehållet.

### Bildredigeringens dialog

En native `dialog` öppnas med `showModal()` och ett namngivet rubrikfält. Bredden är högst 1120 px och 96 vw. Den öppna dialogen använder höjden `min(900px, 94vh)` och en vertikal flexlayout.

Rubrikrad och sparrad ligger utanför den separata skrollande innehållsdelen. Innehållet har 12 px skrollpadding och motsvarande fokusmarginal. Behåll bilden förblir synlig när verktyg och positionsfält skrollas. De sista CSS-reglerna anger denna layout och ersätter en äldre sticky-regel.

Verktygsfältet använder vanliga select-, färg- och nummerfält. Exakta positionsfält kompletterar dragning i bilden. Dialogens Tab-hantering omsluter de synliga aktiva kontrollerna; stängningen frigör redigeringsmodellen. På smal skärm får sparhandlingen hela bredden.

### Status och tillgänglighet

Arbetsytans statustext använder `role="status"` och `aria-live="polite"`. Separata statusfält finns för urklipp och bildredigering. Exportens verkliga förlopp visas med `progress`; andra jobb använder text och låsta kontroller.

En synlig fokuslänk leder till arbetsytan. Namngivna sektioner, fältetiketter, kontrollnamn och bilders alttexter finns i HTML och genererad DOM. Canvas har beskrivande namn; numeriska positionsfält ger en tangentbordsväg för markeringar. De granskade dialogbilderna visar en fri fokusring runt Slut Y i båda teman. Full tillgänglighetscertifiering ingår inte i detta dokument.

### Windows-appen

Windows-appen använder samma färgvärden via `Palette` i `src/ScreenPrompt.Windows/Theme.cs`. Varje kontroll får en roll (`UiRole`): Muted, Heading, Title, Surface, Sunken, Stage, Danger eller Frame. `Palette.Apply` färgar om hela fönstret vid temabyte.

- **Knappar.** `UiButton` har rollerna Primary, Secondary och Quiet. Ett fönster har en Primary-knapp, den som levererar resultatet. Kortkommandot står i knappen som dämpad text, till exempel Ctrl+C.
- **Fält.** Textrutor och listor sitter i `Ui.Framed`, en ram på 1 px i Border. Skrivskyddad text ligger på Sunken.
- **Listval och reglage.** `UiComboBox` ritar egen pil och ram, med accentram vid fokus. `UiSlider` ersätter TrackBar.
- **Fot.** Granskningsfönster och dialoger har en fot på Surface: status till vänster, knappar högerställda.
- **Mörkt tema.** Titelrad, rullister och listor följer temat via DWM och `SetWindowTheme`.
- **Bevis.** `--ui-proof <mapp>` och `--video-ui-proof <video> <mapp>` renderar fönstren i båda teman.

## Do's and Don'ts

### Do:

- **Do** behåll samma semantiska färgroll i ljust och mörkt tema.
- **Do** håll granskare, spelrad och bildurval nära varandra.
- **Do** placera prompt och överlämning före de separata videoverktygen på smal skärm.
- **Do** använd samma sansfamilj och befintliga fasta typografiska steg.
- **Do** visa tangentbordsfokus med luft runt ringen och fri yta vid dialogens sparrad.
- **Do** ge dragbara bildverktyg en väg via etiketterade positionsfält.
- **Do** använd verkliga statusmeddelanden och förloppsvärden för den pågående uppgiften.

### Don't:

- **Don't** använd mediets färger eller ritfärg som extra dekorativa UI-accenter.
- **Don't** lägg kortskuggor på arbetsytans befintliga plana paneler.
- **Don't** ersätt ett uttryckligt temaval när systempreferensen ändras.
- **Don't** lägg en fast sparrad ovanpå fokuserbara positionsfält.
- **Don't** behandla provbilderna som bevis för verkligt ljudstöd eller färdig mottagarinklistring.

Ej kanoniserat: grund-CSS anger tunn, färgad scrollbar. Det är befintlig implementation och ingen regel för nya ytor. Inga kodändringar eller reparationer ingår i dokumentationspasset.

