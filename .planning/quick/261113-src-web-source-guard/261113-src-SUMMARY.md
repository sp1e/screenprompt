# 261113-src: import frågar före källbyte, redigering väntar på bildserien

Datum: 2026-11-13. Fortsättning på [261113-rst](../261113-rst-web-reset-theme/261113-rst-SUMMARY.md). Rättar de två sista fynden från revisionen.

## Ändrat

- En import frågar innan den ersätter en video som har redigeringar, markerade tidpunkter eller en exporterad video: "Ersätt den öppna videon? Redigeringarna, de markerade tidpunkterna och den exporterade videon försvinner. Bilderna och texten finns kvar." Nej ger statusraden "Den öppna videon är kvar.".
- Samma fråga kommer för en inspelning som inte är nedladdad med **Ladda ned original**, med meningen "Inspelningen är inte nedladdad och försvinner." först. Inspelningen finns bara i appens cache.
- Medan bildserien eller öppningen av en bild pågår är redigeringsverktygen, redigeringsfilen och exporten avstängda. Bilderna ritas från de aktuella redigeringarna, så en ändring mitt i serien gav bilder med olika rutor. Uppspelning, sökning och stegknappar är aktiva och avbryter serien som förut.
- `hasSourceWork(edits, duration, markers, exported)` i domain.mjs.
- Produktversion 1.21.0.

## Verifierat maskinellt

- 72/72 enhetstester och 27/27 browserprov.
- Provet svarar nej på importfrågan och kontrollerar frågan, statusraden och att klippet finns kvar. Under bildserien kontrollerar det att fem redigeringskontroller är avstängda och att Spela och sökreglaget är aktiva.

## RED

- Enhetstestet föll på att `hasSourceWork` saknades.
- Browserprovet föll mot 1.20.0 på "Markera and the edit controls are off while the image series runs; playback can still interrupt it".
- Importfrågan har ingen egen RED-körning i webbläsaren. Steget ligger efter bildseriens steg i provet, som föll först.

## Provkörningar

Första GREEN-körningen föll i exportchecken på en avbruten nedladdning (`'canceled' !== null`). Checken rör inte de ändrade delarna, och omkörningen gav 27/27. Orsaken är inte utredd.

## Granskningen

En fristående granskning godkände ändringen: inget högt, två medel och tre låga. Rättat: en inspelning som inte är nedladdad räknas nu som arbete.

Kvar:
- **Starta inspelning** frågar inte innan den nya inspelningen ersätter den öppna videon. En fråga före källväljaren riskerar att webbläsaren nekar skärmdelningen.
- En trimning som sparas utan ändring kan räknas som en redigering, eftersom fältet visar längden avrundad nedåt.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- Frågan för en inspelning som inte är nedladdad har inget eget provsteg med nej-svar.

## 1.21.1

Codex fann samma sak som granskningens andra medelfynd: en ny video nollställer ångra-läget för en borttagen bild utan att frågan nämner det. Importen frågar nu också när en borttagning går att ångra, och frågan slutar då med "Den senaste borttagningen går inte längre att ångra.". `replaceQuestion(unsavedRecording, pendingUndo)` i domain.mjs bygger frågan.

RED: enhetstestet föll på att `replaceQuestion` saknades. Prov: 73/73 och 27/27. Tillägget med ångra-läget har enhetstest men inget eget steg i browserprovet.
