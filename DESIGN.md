---
name: ScreenPrompt
description: Ett lokalt arbetsverktyg som leder från inspelning till granskad prompt i tre stopp.
colors:
  mark: "#F3F4F4"
  yta: "#FFFFFF"
  sjunk: "#E9EBEC"
  sjunk2: "#DDE0E2"
  text: "#1B1A17"
  damp: "#555B61"
  linje: "#D3D7DA"
  kant: "#858C92"
  sparr: "#666D73"
  gul: "#FFC61A"
  gul-h: "#F4B900"
  gul-n: "#DFA700"
  pa-gul: "#1B1A17"
  band: "#FFC61A"
  band-text: "#1B1A17"
  plats: "#1B1A17"
  plats-text: "#FFC61A"
  ring-i: "#FFC61A"
  ring-y: "#1B1A17"
  fara: "#B3261E"
  fara-h: "#971D16"
  fara-n: "#7D1B15"
  fara-yta: "#FBECEA"
  pa-fara: "#FFFFFF"
  spelar: "#FF5A4F"
  scen: "#26282A"
  scen-text: "#F2F2EF"
  spar: "#B9C0C5"
  ram: "#E5352B"
  fonsterkant: "#8D959B"
  dark-mark: "#16181A"
  dark-yta: "#1F2225"
  dark-sjunk: "#2B2F33"
  dark-sjunk2: "#393E43"
  dark-text: "#F2F2EF"
  dark-damp: "#B3B8BD"
  dark-linje: "#363B40"
  dark-kant: "#7B838A"
  dark-sparr: "#8E959B"
  dark-gul-h: "#FFD24D"
  dark-gul-n: "#E8B000"
  dark-band: "#0A0B0C"
  dark-band-text: "#FFC61A"
  dark-plats: "#FFC61A"
  dark-plats-text: "#1B1A17"
  dark-ring-i: "#16181A"
  dark-ring-y: "#FFC61A"
  dark-fara: "#FF9C93"
  dark-fara-h: "#FFB5AE"
  dark-fara-n: "#E68C84"
  dark-fara-yta: "#3A2422"
  dark-pa-fara: "#2A0F0C"
  dark-spelar: "#B3261E"
  dark-scen: "#0A0B0C"
  dark-spar: "#5A6269"
  dark-fonsterkant: "#4B5258"
typography:
  title:
    fontFamily: "Big Shoulders, Barlow, Segoe UI, sans-serif"
    fontSize: "35px"
    fontWeight: 700
    lineHeight: 1.15
  section:
    fontFamily: "Big Shoulders, Barlow, Segoe UI, sans-serif"
    fontSize: "28px"
    fontWeight: 700
    lineHeight: 1.2
  card:
    fontFamily: "Big Shoulders, Barlow, Segoe UI, sans-serif"
    fontSize: "25px"
    fontWeight: 700
  heading:
    fontFamily: "Big Shoulders, Barlow, Segoe UI, sans-serif"
    fontSize: "22px"
    fontWeight: 700
    lineHeight: 1.2
  subheading:
    fontFamily: "Big Shoulders, Barlow, Segoe UI, sans-serif"
    fontSize: "20px"
    fontWeight: 700
    lineHeight: 1.2
  lead:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "18px"
    fontWeight: 400
    lineHeight: 1.45
  prompt:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "17px"
    fontWeight: 400
    lineHeight: 1.55
  body:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "16px"
    fontWeight: 400
    lineHeight: 1.45
  status:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "15px"
    fontWeight: 400
    lineHeight: 1.4
  support:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: 1.45
  label:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "14px"
    fontWeight: 600
    lineHeight: 1.3
  smallest:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "13px"
    fontWeight: 400
    lineHeight: 1.45
  control:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "16px"
    fontWeight: 600
    lineHeight: 1.2
  control-primary:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "16px"
    fontWeight: 700
    lineHeight: 1.2
  control-large:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "18px"
    fontWeight: 700
    lineHeight: 1.2
  control-small:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "14px"
    fontWeight: 600
    lineHeight: 1.2
  key:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "13px"
    fontWeight: 600
    lineHeight: 1
  clock:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "44px"
    fontWeight: 700
    lineHeight: 1
  stop-here:
    fontFamily: "Big Shoulders, Barlow, Segoe UI, sans-serif"
    fontSize: "25px"
    fontWeight: 700
    lineHeight: 1.15
  stop:
    fontFamily: "Big Shoulders, Barlow, Segoe UI, sans-serif"
    fontSize: "22px"
    fontWeight: 600
    lineHeight: 1.15
  stop-state:
    fontFamily: "Barlow, Segoe UI, sans-serif"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: 1.25
rounded:
  band: "0px"
  timeline: "3px"
  small: "4px"
  control: "6px"
spacing:
  tight: "4px"
  row: "8px"
  inset: "12px"
  group: "16px"
  panel: "20px"
  page: "24px"
  block: "28px"
  section: "32px"
components:
  way-band:
    backgroundColor: "{colors.band}"
    textColor: "{colors.band-text}"
    rounded: "{rounded.band}"
    height: "80px"
  way-band-dark:
    backgroundColor: "{colors.dark-band}"
    textColor: "{colors.dark-band-text}"
    rounded: "{rounded.band}"
    height: "80px"
  way-stop-here:
    backgroundColor: "{colors.plats}"
    textColor: "{colors.plats-text}"
    typography: "{typography.stop-here}"
    rounded: "{rounded.band}"
    padding: "0 24px 0 20px"
  way-stop-here-dark:
    backgroundColor: "{colors.dark-plats}"
    textColor: "{colors.dark-plats-text}"
    typography: "{typography.stop-here}"
    rounded: "{rounded.band}"
    padding: "0 24px 0 20px"
  button-primary:
    backgroundColor: "{colors.gul}"
    textColor: "{colors.pa-gul}"
    typography: "{typography.control-primary}"
    rounded: "{rounded.control}"
    padding: "4px 16px"
    height: "44px"
  button-primary-hover:
    backgroundColor: "{colors.gul-h}"
    textColor: "{colors.pa-gul}"
  button-primary-active:
    backgroundColor: "{colors.gul-n}"
    textColor: "{colors.pa-gul}"
  button-primary-large:
    backgroundColor: "{colors.gul}"
    textColor: "{colors.pa-gul}"
    typography: "{typography.control-large}"
    rounded: "{rounded.control}"
    padding: "6px 26px"
    height: "56px"
  button-strong:
    backgroundColor: "{colors.yta}"
    textColor: "{colors.text}"
    typography: "{typography.control-primary}"
    rounded: "{rounded.control}"
    padding: "4px 16px"
    height: "44px"
  button-secondary:
    backgroundColor: "{colors.yta}"
    textColor: "{colors.text}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "4px 16px"
    height: "44px"
  button-secondary-hover:
    backgroundColor: "{colors.sjunk}"
    textColor: "{colors.text}"
  button-secondary-dark:
    backgroundColor: "{colors.dark-yta}"
    textColor: "{colors.dark-text}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "4px 16px"
    height: "44px"
  button-quiet:
    backgroundColor: "transparent"
    textColor: "{colors.text}"
    typography: "{typography.control}"
    rounded: "{rounded.control}"
    padding: "4px 16px"
    height: "44px"
  button-danger:
    backgroundColor: "{colors.fara}"
    textColor: "{colors.pa-fara}"
    typography: "{typography.control-primary}"
    rounded: "{rounded.control}"
    padding: "4px 16px"
    height: "44px"
  button-danger-dark:
    backgroundColor: "{colors.dark-fara}"
    textColor: "{colors.dark-pa-fara}"
    typography: "{typography.control-primary}"
    rounded: "{rounded.control}"
    padding: "4px 16px"
    height: "44px"
  button-disabled:
    backgroundColor: "{colors.sjunk}"
    textColor: "{colors.sparr}"
  button-small:
    backgroundColor: "{colors.yta}"
    textColor: "{colors.text}"
    typography: "{typography.control-small}"
    rounded: "{rounded.control}"
    padding: "2px 12px"
    height: "36px"
  field:
    backgroundColor: "{colors.yta}"
    textColor: "{colors.text}"
    typography: "{typography.body}"
    rounded: "{rounded.control}"
    padding: "2px 12px 0"
    height: "44px"
  field-dark:
    backgroundColor: "{colors.dark-yta}"
    textColor: "{colors.dark-text}"
    typography: "{typography.body}"
    rounded: "{rounded.control}"
    padding: "2px 12px 0"
    height: "44px"
  field-readonly:
    backgroundColor: "{colors.sjunk}"
    textColor: "{colors.text}"
  time-chip-selected:
    backgroundColor: "{colors.gul}"
    textColor: "{colors.pa-gul}"
    rounded: "{rounded.control}"
    padding: "6px 12px"
  panel:
    backgroundColor: "{colors.yta}"
    textColor: "{colors.text}"
    rounded: "{rounded.control}"
    padding: "20px"
  media-stage:
    backgroundColor: "{colors.scen}"
    textColor: "{colors.scen-text}"
    rounded: "{rounded.control}"
    width: "100%"
---

# Design System: ScreenPrompt

## Overview

**Creative North Star: "Vägvisaren"**

ScreenPrompt har tre stopp: Spela in, Granska och Lämna över. Ett ledband överst visar vilket stopp du står vid, vilka du har passerat och vad varje stopp innehåller just nu. En gul knapp visar nästa handling.

Färgen, typsnittet och de stora orden kommer från svensk vägvisning. Runt det gula ledbandet ligger neutrala ytor med mörk text. Kontrollerna är vanliga knappar, fält, flikar och listor. Big Shoulders bär rubriker och stoppens namn. Barlow bär resten av texten.

Dokumentet beskriver webben (`web/styles.css`, `web/index.html`, `web/app.mjs`) och Windows-appen (`src/ScreenPrompt.Windows`, WinForms). Båda använder samma färgvärden. Måtten skiljer sig på några ställen, och skillnaderna står under Components. Alla mått i Windows gäller vid 100 % skalning och följer skärmens skalning.

**Key Characteristics:**

- Ett ledband med tre stopp och läget i ord, till exempel `42 s inspelat`, `3 bilder valda` och `Text klar`. Det lugna bandet skriver bara läget för stoppet här.
- En signalgul färg med mörk text, avgränsad till bandet, primärknappen, det valda och spelhuvudet.
- Big Shoulders i rubriker (600 och 700) och Barlow i övrig text (400, 600 och 700). Siffror i tidsvärden har tabellbredd på webben.
- Kontroller som är 44 px höga, med radien 6 px.
- Ljust och mörkt tema med samma roller.

Rubriker namnger funktionen eller ställer frågan. Knappar säger vad som händer: `Starta inspelning`, `Vidare till prompten`, `Stäng utan att spara`.

## Colors

Paletten består av neutrala grå ytor, varmsvart text och en signalgul färg. Frontmatter anger ljust tema utan prefix och mörkt tema med prefixet `dark-`. Namnen är webbens CSS-variabler. Windows har samma värden i `Palette` i `Theme.cs`. Roller utan `dark-` har samma värde i båda teman: `gul`, `pa-gul`, `scen-text` och `ram`.

### Primary

- **Signalgult** (`gul`): primärknappen, vald sak, spelhuvudet och bandet i ljust tema. Hover använder `gul-h` och nedtryckt `gul-n`.
- **Text på gult** (`pa-gul`): all text och alla ikoner på en gul yta, i båda teman.
- **Band** (`band`, `band-text`): gult band med mörk text i ljust tema, nästan svart band med gul text i mörkt.
- **Nuvarande stopp** (`plats`, `plats-text`): blocket för stoppet du står vid. Mörkt block med gul text i ljust tema, gult block med mörk text i mörkt.
- **Fokusring** (`ring-i`, `ring-y`): inre och yttre del av ringen.

### Neutral

- **Mark** (`mark`): sidans och fönstrets bakgrund.
- **Yta** (`yta`): paneler, fält, knappar och foten.
- **Nedsänkt** (`sjunk`, `sjunk2`): hover, skrivskyddat och spärrat på `sjunk`; nedtryckt och förloppets spår på `sjunk2`.
- **Text** (`text`) och **dämpad text** (`damp`): brödtext, respektive stödtext och platshållare.
- **Linje** (`linje`): avdelare och panelramar.
- **Kant** (`kant`): ramen på knappar, fält och rutor.
- **Spärrad text** (`sparr`): text och ikoner på kontroller som inte går att använda.
- **Videoscen** (`scen`, `scen-text`): ytan bakom video och bild.
- **Spår** (`spar`): videons spår i tidslinjen.
- **Fönsterkant** (`fonsterkant`): ramen runt fönstret i Windows 11.

### Fara och inspelning

- **Fara** (`fara`, `fara-h`, `fara-n`, `pa-fara`): fel, åtgärder som kastar arbete och pricken vid rubriken `Inspelning pågår`.
- **Fara, yta** (`fara-yta`): hover och nedtryckt på farliga knappar utan fyllning i Windows. Webben definierar variabeln och använder den inte.
- **Spelar in** (`spelar`): den röda noden i bandet medan inspelningen pågår.
- **Ram** (`ram`): den färgade ramen i tidslinjen och webbens förvalda ritfärg. Den hör till bildens innehåll.

### Uppmätt kontrast

Räknat med WCAG:s formel på värdena i frontmatter.

| Par | Ljust | Mörkt |
|---|---|---|
| `text` på `mark` | 15,79:1 | 15,87:1 |
| `text` på `yta` | 17,40:1 | 14,25:1 |
| `damp` på `mark` | 6,24:1 | 8,91:1 |
| `damp` på `yta` | 6,87:1 | 8,00:1 |
| `damp` på `sjunk` | 5,75:1 | 6,75:1 |
| `pa-gul` på `gul` | 11,06:1 | 11,06:1 |
| `pa-gul` på `gul-n` | 8,01:1 | 8,82:1 |
| `band-text` på `band` | 11,06:1 | 12,52:1 |
| `plats-text` på `plats` | 11,06:1 | 11,06:1 |
| `fara` på `yta` | 6,54:1 | 7,94:1 |
| `pa-fara` på `fara` | 6,54:1 | 8,90:1 |
| `scen-text` på `scen` | 13,19:1 | 17,56:1 |
| `kant` mot `yta` | 3,41:1 | 4,15:1 |
| `kant` mot `mark` | 3,09:1 | 4,62:1 |
| `sparr` på `sjunk` | 4,39:1 | 4,45:1 |

`sparr` på `sjunk` ligger under 4,5:1 och gäller bara spärrade kontroller. Signalgult mot `yta` ger 1,57:1 i ljust tema. Därför har gula markeringar i tidslinjen, reglaget och kryssrutan en mörk kant eller ett mörkt tecken i ljust tema.

### Named Rules

**The Yellow Rule.** Använd gult för ledbandet, primärknappen, vald sak och spelhuvudet. Reglagets knopp, textmarkering och fokusringen använder samma gula. Rubriker, ikoner och ytor i vila är neutrala.

**The Dark On Yellow Rule.** Text och ikoner på gul yta har alltid `pa-gul`, även i mörkt tema. Gul text förekommer bara på bandets mörka ytor, i den valda tidpunktens siffra och i kryssrutan på en vald rad i Windows.

**The Theme Pair Rule.** Byt hela rollen när temat ändras: yta, text, kant och hover tillsammans.

## Typography

**Display Font:** Big Shoulders, snittet Text, med Barlow som reserv.  
**Body Font:** Barlow, med Segoe UI och sans-serif som reserv.  
**Label/Mono Font:** Barlow.

**Character:** Big Shoulders är högt och smalt, som texten på industriskyltar. Det är 1,25 gånger så stort som Barlow i samma steg och tar ändå mindre bredd. I Barlow skiljer vikten kontroller (600) från löptext (400).

Webben laddar fem filer från `web/fonts/` med `font-display: swap`: Barlow i Regular, SemiBold och Bold, och Big Shoulders Text i SemiBold och Bold. Windows läser samma fem snitt ur programfilen och installerar inget. Varje fil har en egen `PrivateFontCollection`, eftersom GDI+ annars kan blanda ihop snitten. Saknas en fil i Windows används Segoe UI i all text. Licensen är OFL och ligger bredvid filerna.

### Hierarchy

- **Title** (`title`, 35/700): stoppets rubrik och frågan i Windows hem.
- **Section** (`section`, 28/700): avsnitt och frågan i en dialog.
- **Card** (`card`, 25/700): namnen på hemmets tre rader i Windows.
- **Heading** (`heading`, 22/700): grupper i en panel.
- **Subheading** (`subheading`, 20/700): underrubriker. Starka ord i löptext är 16/700 i Barlow.
- **Lead** (`lead`, 18/400): meningen under rubriken på Spela in.
- **Prompt** (`prompt`, 17/400): promptutkastet på webben. Windows använder 16 px, och 15 px i smalt fönster.
- **Body** (`body`, 16/400): grundtext och fält.
- **Status** (`status`, 15/400): fotens besked på webben. Windows använder 14 px.
- **Support** (`support`, 14/400): stödtext. Fältetiketter har samma storlek i 600.
- **Smallest** (`smallest`, 13/400): tidslinjens axel, sidfot och version.
- **Control** (`control`, 16/600): knappar. Primärknappen och farliga fyllda knappar har 700. Stora knappar har 18 px och små 14 px.
- **Key** (`key`, 13/600): kortkommandot i sin ruta.
- **Clock** (`clock`, 44/700): inspelningstiden på webben.

De fem första stegen är Big Shoulders, resten Barlow. I koden för Windows heter stegen efter storleken före förstoringen: `Title28` ritas i 35 px.

Bandets text har egna steg, som står under Ledbandet. Texten i tidslinjens rutor är 12/600.

Versalernas mitt ligger i radens mitt. Webben flyttar raden med `ascent-override` och `descent-override` i `@font-face`, så kontrollerna behöver ingen egen justering. Windows mäter versalernas höjd i typsnittet och flyttar texten (`UiFonts.DropOf`). Big Shoulders begär en rad på 1,67 gånger storleken, och Windows sänker den till 1,26 i minnet (`UiFonts.TightenLine`).

### Named Rules

**The Two Family Rule.** Använd Big Shoulders i rubriker och stoppens namn. Använd Barlow i löptext, fält, knappar och alla siffror som ändras. Undantag: knapparna i granskningsfönstrens och bildeditorns fot i Windows har Big Shoulders.

**The Fixed Step Rule.** Välj ett steg ur skalan. I Windows finns stegen i `TextStep`, och ny egenritad text hämtar sitt typsnitt med `Ui.FontFor`.

## Layout

### Nästa handling

Nästa handling är gul och har en fast plats.

- **Webben:** foten ligger fast i fönstrets nederkant med beskedet till vänster och primärknappen längst till höger, 56 px hög. Den heter `Starta inspelning` eller `Stoppa` på Spela in, `Vidare till prompten` på Granska, `Kopiera prompt` på Lämna över och `Behåll bilden` i bildeditorn.
- **Windows, granskning:** foten har beskedet till vänster och primärknappen till höger: `Transkript och prompt…` i videogranskningen, `Kopiera prompt och bilder` i promptgranskningen och `Kopiera bild` i bildeditorn. Foten är 60 px hög, och de sekundära knapparna saknar kant. Beskedet i vila är dämpat. Kortkommandon och förklaringar står i verktygstipsen, utom `Esc` som syns på `Avbryt jobb`. Bildeditorns fot visar bildens mått i dämpad färg, för en bildruta ur videon även `Sparas när du stänger`.
- **Windows, hemmet och snabbpanelen:** primärknappen ligger överst, `Ny skärmbild`. Under inspelning är `Stoppa och granska` gul i båda.
- **Windows, inspelningsraden:** `Stoppa och granska` ligger först i raden, under bandet.

### Webben

Ett stopp visas i taget. Innehåll, band och fot delar en bredd på högst 1632 px med minst 24 px marginal. Bandet är minst 80 px högt och foten minst 88 px.

- **Spela in:** en flexibel kolumn och en hjälpkolumn på 460 px, med 56 px mellanrum.
- **Granska:** videon med spelrad, tidslinje och flikar till vänster, `Bilder till prompten` på 360 px till höger, med 24 px mellanrum. Videoscenens höjd är `clamp(300px, 100vh - 500px, 720px)`. Flikarna är Bild, Klipp, Täck över, Beskär och Exportera, och bara den valda flikens fält syns.
- **Lämna över:** prompten till vänster och `Vad följer med?` på 480 px till höger, med 32 px mellanrum.
- **Bildeditorn:** ligger i sidan under stoppet Granska, med en sidokolumn på 320 px.

Brytpunkter:

| Villkor | Ändring |
|---|---|
| högst 1300 px | Texten `Lokalt i din webbläsare` döljs. Högerkolumnen blir 380 px på Spela in och 420 px på Lämna över. Klippfälten får två kolumner och tidpunkterna tre. |
| högst 1000 px | Stoppen får en egen rad under märket. Alla stopp och bildeditorn får en kolumn. |
| högst 760 px | Bandet visar de tre namnen och lägena i tre fält bredvid varandra, utan noder och linjer. Kortkommandon döljs. Flikarnas ikon står över texten. Spelraden blir ett rutnät med tiden överst. Foten lägger beskedet på egen rad och knapparna under. |
| högst 520 px högt | Foten släpper fönstrets nederkant och ligger sist på sidan. |

### Windows

- **Fönster:** hemmet är 640 px brett och minst 560 × 480. Videogranskningen öppnas i 1280 × 983, promptgranskningen i 1180 × 788 och bildeditorn i 1190 × 760. Minsta innehåll är 640 × 480 för granskningarna och 640 × 500 för bildeditorn. Snabbpanelen är 412 px bred och inspelningsraden 640 px.
- **Videogranskningen:** två kolumner från 1190 px, med tidpunkterna på 312 px till höger. Under den bredden ligger de under flikarna. Flikarna är Klipp, Täck över, Ljud och Exportera.
- **Promptgranskningen:** två kolumner från 940 px, med bilderna på 336 px till höger. Under den bredden ligger bilderna i rad.
- **Utseendevalet:** sitter i bandet när bredden räcker, från 908 px i videogranskningen och 940 px i promptgranskningen. Annars ligger det sist i innehållet.

### Avstånd

Webbens steg är 4, 8, 12, 16, 20, 24, 28 och 32 px. Paneler har 20 px inre marginal och 16 px vid högst 760 px. Granskningsfönstren i Windows har 20 px sidmarginal, även i band och fot. Bildeditorn har 12 px i band och fot, och hemmet 32 px.

## Elevation & Depth

Arbetsytan är platt. Djup kommer av ytfärg, linjer och kanter. Skuggan hör till det som ligger ovanpå arbetet.

### Shadow Vocabulary

- **Fråga, ljust** (`0 14px 34px rgba(27,26,23,.22)`): webbens frågeruta.
- **Fråga, mörkt** (`0 14px 34px rgba(0,0,0,.5)`): samma ruta i mörkt tema.

Bakom frågan ligger `rgba(10,11,12,.6)`. Områdesvalet i Windows använder samma toning över skärmen och visar markeringens mått i en ruta bredvid den. Ritläget under en inspelning har en slöja på 22 % (`rgba(36,40,44,.22)`), så att skärmen går att läsa medan musen ritar. Snabbpanelen i Windows har systemets egen skugga, och övriga fönster får `fonsterkant` som ram i Windows 11.

Rörelse används för pågående arbete: ringen snurrar ett varv på 1 s på webben och pricken vid `Inspelning pågår` pulserar på 1,6 s. Båda står still när användaren begär mindre rörelse. I Windows står ringen still när systemets effekter är avstängda. Pilen i en utfällbar rubrik vrids på 0,15 s. Webbens band byter läge utan övergång. I Windows visar bandet bytet på 300 ms, se Ledbandet.

### Named Rules

**The Flat Surface Rule.** Skilj grupper med avstånd, `linje` och ytfärg. Ge skugga bara till en ruta som ligger över arbetet.

## Shapes

- **0 px:** ledbandet och blocket för nuvarande stopp.
- **3 px:** delar i tidslinjen och miniatyrernas ram på webben.
- **4 px:** kortkommandon, kryssrutor, tidpunkternas flaggor och färgprover.
- **6 px:** knappar, fält, paneler, videoscenen och frågerutan.
- **Runt:** noderna i bandet, radioknappar, reglagets knopp och växlar.

Kanter är 1 px. Lägets handling, kryssrutor, växlar och fel har 2 px. Ikonerna är konturer på 24 × 24 med strecket 1,7 och runda ändar, 18, 20 eller 24 px stora i knappar. De står bredvid ett ord eller har ett tillgängligt namn. Appikonen är en gul platta med hörn och pil i mörkt.

## Components

### Ledbandet

Bandet är navigering och lägesrad. Varje stopp visar en nod, namnet och läget i ord. I det lugna bandet står de andra stoppens läge i verktygstipset.

- **Här:** ett block i `plats` med fylld nod och fetare namn. Det går över bandets hela höjd.
- **Passerat:** fylld nod med bock. Det kompakta bandet saknar bocken. Linjen fram till stoppet är heldragen.
- **Kvar:** ihålig nod och streckad linje, 8 px streck och 8 px lucka. I Windows fördelas luckorna så att linjen börjar och slutar med ett helt streck.
- **Spelar in:** noden vid Spela in är röd (`spelar`) och läget visar tiden, `00:27 av 05:00`. Siffrorna har samma bredd i Windows, så texten efter klockan står still.
- **Hover:** namnet får en 2 px understrykning. I Windows får stoppet också en yta med 10 % av bandets textfärg, och 22 % när det är nedtryckt. Kontrasttema har bara understrykningen.
- **Spärrat, Windows:** stoppets färg blandas med 35 % av bandets färg och går inte att välja. Webbens stopp går alltid att välja.

| | Webben | Windows | Windows, kompakt |
|---|---|---|---|
| Höjd | minst 80 px | 64 px | 44 px |
| Nod | 28 px | 24 px | 14 px |
| Namn, här | 25/700 | 22/700 | 18/700 |
| Namn, övriga | 22/600 | 20/600 | 18/600 |
| Läge | 14/400, här 14/600 | 13/400, här 13/600 | 14/400, bara här |
| Linje | 4 px | 4 px | 3 px |

På webben räknas ett tidigare stopp som passerat när det har innehåll: en video, respektive minst en vald bild. Linjen fram till nuvarande stopp är streckad när stoppet före saknar innehåll. Windows följer ordningen mellan stoppen, och fönstret kan sätta ett eget läge.

Webbens band finns på alla sidor. Kontrollfönstret under inspelning visar ett band på 44 px med ett stopp. I Windows har videogranskningen, promptgranskningen och bildeditorn det lugna bandet. Det höga bandet finns kvar i kontrollen men används inte av något fönster. Snabbpanelen och inspelningsraden har det kompakta. Hemmet, inspelningsinställningarna, förberedelserutan och frågerutor saknar band.

Rörelse i Windows: blocket glider till det nya stoppet på 300 ms och bromsar in utan studs. Linjen fylls i på vägen, den ihåliga noden sluts och sedan ritas bocken. Ett nytt lägesord tonar in på 200 ms. Ett fönster med det höga eller det lugna bandet visar en gång, när det öppnas, vägen från stoppet före. Läget, skärmläsarens text och klickytorna är nya direkt. Under inspelning byts siffrorna utan rörelse, eftersom en puls varje sekund kostade över 3 % av en processorkärna. Timern finns bara medan övergången pågår. När animeringar är avstängda i Windows byter bandet läge direkt.

**Lugnt band, granskningsfönstren och bildeditorn i Windows:** det kompakta bandets mått på fönstrets egen bakgrund (`mark`), med dämpad text. Stoppet här är en tonad ruta, 36 px hög med radien 6 px. Linjen är 2 px med 40 % styrka. Bara stoppet här visar lägesord. Temalistan saknar etikett och har ingen ram i vila. Kontrasttema behåller systemets färger.

Tangentbord: webbens stopp är tre knappar i en lista, och det aktuella har `aria-current="step"`. I Windows är bandet ett tabbstopp med vänsterpil, högerpil, Home, End och Enter eller blanksteg. Saknar bandet plats i Windows försvinner namnen på övriga stopp först och därefter läget.

### Buttons

Alla knappar är 44 px höga med radien 6 px och 16 px sidmarginal. Den stora är 56 px med 26 px och den lilla 36 px med 12 px. Snabbpanelens knappar är minst 48 px.

| Roll | Webben | Windows | Utseende |
|---|---|---|---|
| Primär | `.kn.p` | `Primary` | Gul yta, mörk text i 700. |
| Lägets handling | `.kn.r` | `Strong` | `yta` med 2 px kant i `text`. |
| Sekundär | `.kn` | `Secondary` | `yta` med 1 px `kant`. |
| Tyst | `.kn.q` | `Quiet` | Utan yta och kant i vila. |
| Fara | `.kn.fa2` | `Danger` | Fylld med `fara`, text i `pa-fara`. |
| Fara, text | `.kn.fa1` | `DangerText`, `QuietDanger` | Text i `fara`, med eller utan kant. |

- **Primär:** en per fönster eller stopp.
- **Lägets handling:** huvudsaken i den öppna fliken eller raden, till exempel `Ta bild` eller `Ta bort mittavsnitt`.
- **Hover och nedtryckt:** neutrala knappar går till `sjunk` och `sjunk2`, och kanten blir `text`. Primärknappen går till `gul-h` och `gul-n`, Fara till `fara-h` och `fara-n`.
- **Intryckt val:** gul yta, mörk text och kant i `text`.
- **Spärrad:** `sjunk`, `linje` och `sparr`. En tyst knapp behåller sin genomskinliga yta.
- **Upptagen, Windows:** en ring ersätter ikonen och klick ignoreras. Webben visar ringen i foten.
- **Kortkommando:** står efter texten i en ruta med 1 px kant och radien 4 px. Kanten är textens färg med 55 % täckning, så att knappens namn syns mest.

### Fokus

Fokusringen har två delar: 2 px `ring-i` närmast kontrollen och 3 px `ring-y` utanför. I ljust tema är den gul och mörk, i mörkt tema mörk och gul. Webben lägger ringen utanför kontrollen och Windows ritar den innanför kontrollens yta. Yttre delen har 15,79:1 mot `mark` i ljust tema och 11,31:1 i mörkt.

Segmentknappar på webben har en 3 px ring innanför kanten. Listrader i Windows har en 2 px ram innanför raden. Efter en fråga eller ett byte av stopp på webben hamnar fokus på en synlig kontroll eller stoppets rubrik.

### Inputs / Fields

- **Fält:** 44 px högt, `yta`, 1 px `kant`, radien 6 px. Etiketten står ovanför i 14/600.
- **Nu-knapp:** sitter ihop med tidsfältet och hämtar spelhuvudets tid.
- **Skrivskyddat:** `sjunk` med kant i `linje`. Texten behåller full färg.
- **Spärrat:** samma yta och kant, med text i `sparr`.
- **Fel:** 2 px kant i `fara`. En mening intill eller i foten säger vad som är fel.
- **Kryssruta och radioknapp:** 22 px, 2 px kant. Vald är gul med mörkt tecken. Webben använder kryssrutor, växlar och segment. Under pekaren i Windows får en tom ruta `sjunk` och kant i `text`, och en vald går till `gul-h`. Växeln svarar på samma sätt.
- **Växel:** 52 × 30 px med 20 px knopp. Används för mikrofon och datorljud.
- **Reglage:** 6 px spår och 22 px gul knopp med 3 px mörk kant.
- **Listruta:** 44 px hög, 40 px på bandet. I Windows är den valda raden gul med bock, och rutan får `sjunk` och kant i `text` under pekaren och medan listan är öppen. På bandet tonas ytan mot bandets textfärg. Webben använder webbläsarens lista.

### Flikar och segment

Flikar byter panel. Den valda har `yta`, full textfärg, 700 och en 4 px gul linje under. Antalet står i en liten rundad ruta. Fliken är 50 px hög på webben och 46 px i Windows. Segment väljer ett av få alternativ i en gemensam ram, och valt segment är gult med mörk text. Bildeditorns verktyg ligger i en rad med ett valt verktyg i gult. I Windows är raden 48 px hög och samlad från vänster, med ikonknappar på 36 px: sju verktyg, färgrutan, fyra linjebredder, ångra och gör om. Det sjunde verktyget är Sudda: ett klick tar den översta markeringen, och ett drag tar alla linjer på vägen men aldrig en övertäckning. Markeringen under pekaren får en gul ram med mörk kant. Namnet och siffertangenten står i verktygstipset och läses upp av skärmläsare.

### Tidslinjen

Tidslinjen visar tidpunkter, borttagna delar, rutor och spelhuvud på samma tidsaxel.

- **Spår:** 36 px högt i `spar`.
- **Tidpunkt:** numrerad flagga på 26 px. Fylld med `text` när den har en bild, gul när den är vald.
- **Borttaget:** 2 px streckad kant och ordet `Borttaget`.
- **Ruta:** svart fält, eller fält med 3 px röd ram, på en egen rad på 20 px.
- **Valt intervall:** 3 px gul ram med 1 px mörk linje och handtag i kanterna.
- **Spelhuvud:** 6 px brett, gult med 1 px mörk kant.

Tidsfälten ger samma val med exakta värden, så att allt går att göra med tangentbord.

### Chips

En tidpunkt på webben är en knapp på minst 52 px med siffra och tid. Vald tidpunkt är gul, och siffran får mörk platta med gul text.

### Cards / Containers

En panel har `yta`, 1 px `linje` och radien 6 px. Rader i en panel skiljs med linjer. En bild som inte följer med visas med 45 % opacitet på webben. I Windows visar kryssrutan om bilden följer med, och den valda raden är gul.

Hemmet i Windows har tre breda rader med ikon, namn i 25/700, förklaring i 14/400 och kortkommando till höger. Den första är gul.

### Besked och fel

Besked står i foten med en ikon före texten. Webben använder `role="status"` och `aria-live="polite"`.

| Läge | Webben | Windows |
|---|---|---|
| Vanligt | text utan ikon | text utan ikon |
| Klart | text utan ikon | bock |
| Pågår | ring | ring |
| Fel | varningsikon, `fara`, 600 | varningsikon, `fara`, 600 |
| Upplysning | text utan ikon | infoikon |

Förlopp med känd andel visas i en 12 px stapel i `text` på `sjunk2`. Varningsikonen används vid fel och vid en bild som saknar en övertäckning från videon. I webben står den varningen på egen rad vid bilden, i `fara` och 600, både under Granska och under Lämna över. I Windows står den i videogranskningens bottenrad och på egen rad i promptgranskningen.

### Frågor

Rubriken är frågan och knapparna är svaren, till exempel `Fortsätt redigera` och `Stäng utan att spara`. Svaret som behåller arbetet står först och har fokus på webben. I Windows står det först i en rad och sist när knapparna ligger under varandra. Esc och stängknappen ger det svaret. Svar som kastar arbete har rollen Fara. I en fråga med tre svar, där ett sparar, har svaret som kastar arbete rollen Fara, text. Webbens ruta är högst 520 px bred.

### Navigation

Ledbandet är navigeringen. Temat väljs i bandet på webben, där etiketten är `Tema` med System, Ljust och Mörkt. Windows visar `Utseende` med Följ systemet, Ljust och Mörkt i bandet eller i hemmet. Ett uttryckligt val sparas. Systemvalet på webben följer systemet medan sidan är öppen.

### Skillnader mellan webben och Windows

- Webben visar ett stopp i taget i samma sida. Windows har ett fönster för videogranskning och ett för promptgranskning, och bandet går mellan dem.
- Webbens band, flikar och primärknapp är högre. Måtten står i tabellerna ovan.
- Fotens primärknapp är 56 px på webben och 44 px i Windows.
- Farliga knappar utan fyllning får `fara-yta` vid hover i Windows och `sjunk` på webben.
- Mikrofon och datorljud har en enhetslista i Windows.
- Förvald ritfärg är `#E5352B` på webben, `#DB2F43` i bildeditorn i Windows och `#DC143C` vid ritning under inspelning.

### Hög kontrast

Är ett kontrasttema på i Windows går det före valet under Utseende. `Palette.FromContrast` bygger då paletten av systemfärgerna: `Window` för alla ytor, `WindowText` för text och linjer, `Highlight` med `HighlightText` för nuvarande stopp, primärknapp och vald sak, och `GrayText` för spärrad text. Fara skiljs ut med ord och ikon. Appen läser temat när ett fönster öppnas eller när Utseende ändras.

Webben låter webbläsaren byta färger och har inga regler för `forced-colors`. `:focus-visible` har en genomskinlig kontur som webbläsaren ritar i sin egen färg.

## Do's and Don'ts

### Do:

- **Do** visa läget i ord vid varje stopp i bandet, och i verktygstipset för de andra stoppen i det lugna bandet.
- **Do** ha en gul primärknapp per fönster eller stopp, och namnge den efter det som händer.
- **Do** använd `pa-gul` för text och ikoner på gul yta i båda teman.
- **Do** hämta färger från rollerna i `web/styles.css` och `Palette`, och ändra båda i samma ändring.
- **Do** ge vald sak ett andra tecken utöver det gula: fetare text, bock, mörk kant eller mörk siffra.
- **Do** visa fokusringens båda delar med fri yta runt kontrollen.
- **Do** skriv vad som är fel i en mening intill den röda kanten eller i foten.
- **Do** ge allt som dras i bilden eller tidslinjen ett fält med exakta värden.
- **Do** skriv frågan som rubrik och svaren som knappar.

### Don't:

- **Don't** använd skyltattrapper: stolpar, skyltramar, vägnummer eller knappar formade som skyltar.
- **Don't** bygg ett trafiktema med vägbilder, sneda ränder eller varningstrianglar som dekor.
- **Don't** sätt små ögonbrynsrubriker ovanför rubriker.
- **Don't** markera paneler, rader eller besked med en färgad kant längs sidan.
- **Don't** lägg kort i kort. Dela en panel med linjer och avstånd.
- **Don't** använd gult på rubriker, ikoner eller ytor i vila.
- **Don't** skriv ljus text på gul yta.
- **Don't** lägg skugga på paneler i arbetsytan.
- **Don't** använd ritfärgen eller bildens färger i kontrollerna.

Ej kanoniserat: raderna för klipp och rutor på webben (`.andringar li`) har egen ram inne i flikens panel. Videobilden i Windows visar fokus med en enkel gul linje på 3 px. Bandets streck på webben har luckan 6 px före nuvarande stopp och 8 px i övrigt. De tre är befintlig implementation och ingen förebild för nya ytor.
