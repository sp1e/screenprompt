---
phase: quick-261019-wui
plan: 01
status: complete
implementation_commit: f3b59d8
physical_acceptance: human_needed
---

# Windows-appens UI/UX putsad

`Theme.cs` samlar paletten och fem kontrolltyper. Varje kontroll får en roll (Muted, Heading, Title, Surface, Sunken, Stage, Danger, Frame) och `Palette.Apply` färgar om fönstret vid temabyte. Knappar, listval, reglage, spinnknappar, rullister och titelrad följer nu mörkt tema; tidigare låg vita systemdelar kvar.

Alla nio fönster har fått samma uppbyggnad: rubrik, dämpad förklaring, ramade fält och en fot med leveransknappen till höger. Varje fönster har en huvudknapp: Ny skärmbild, Kopiera bild, Starta inspelning, Stoppa och granska, Kopiera video, Kopiera prompt och bilder respektive Spara inställningar. Promptgranskningen visar tjänstinställning, samtycke och Avbryt jobb först när de gäller. Videogranskningens verktyg ryms på en rad vid 1280 px.

`--status` skriver nu assemblyversionen i stället för hårdkodat 0.3.0. `--ui-proof` renderar även dialogen för extern tjänst.

## Verifiering

- Bygge: appen och alla sex verifieringsprojekt bygger. Appen har TreatWarningsAsErrors.
- Promptgranskning: 26/26. Temakontrollen förväntar nu Sunken för det skrivskyddade originalet.
- Videogranskningens stängning: 9/9.
- DrawToBitmap i ljust och mörkt: hem, bildeditor, tjänstinställningar, videogranskning och inspelningsval.
- Kontrast (WCAG): lägsta par är Muted mot Sunken i ljust tema, 5,28:1. Accenttext mot accent 6,10:1, Danger mot bakgrund 6,03:1.
- Svep: inga avskalade ord, ingen mojibake, inga icke-latinska bokstäver i ändrade filer.

Kärnverifieringen (`ScreenPrompt.Verification`) kördes inte. Den skriver till urklippet, och Simon hade en pågående session. Capture-, Media- och Transkriberingsverifieringen kördes inte heller; ändringen rör inte deras kod. Rådata och bilder ligger lokalt i `artifacts/ui-polish/`.

## Kvar

- Handprov på riktig skärm: DPI 125–200 %, blandade skärmar, tangentbordsfokus och skärmläsare.
- Installerad 1.0 i `artifacts/release/win-x64` är orörd. Ett nytt paket med putsningen är inte byggt.
- `.impeccable/design.json` beskriver fortfarande webbens komponenter.
- `scripts/Promote-Candidate.ps1` är fortfarande bundet till 0.3.0.
