# 261113-pol: revisionens fynd och UI-polish

Datum: 2026-11-13. Fortsättning på [261030-png](../261030-png-web-image-filename/261030-png-SUMMARY.md).

En fristående revision av hela webbappen gav 14 fynd: 1 högt, 6 medel och 7 låga. 1.19.0 rättar 11 av dem och polerar gränssnittet.

## Rättat

- **Högt: svart ruta på sista bildrutan.** En övertäckning slutar före sin sluttid, och sluttiden får högst vara videons längd. **Ta bild** vid videons slut gav därför en bild utan rutan. `frameTime(time, duration)` håller nu tiden 1 ms innanför slutet i granskaren, i bilder och i bildserien. Exporten slutade redan före slutet och är oförändrad.
- **Skapa från original** läser det som står i Originalunderlag, också utan **Bevara originalunderlaget**, och bevarar texten samtidigt. Förut gav knappen ett tomt utkast och statusraden "Utkastet innehåller originalunderlaget.". Tomt original ger nu "Skriv eller klistra in originalunderlaget först.".
- En avbruten källväljare visar "Åtkomsten nekades eller valet avbröts. Det tidigare arbetet finns kvar." utan röd felfärg. Förut visades webbläsarens engelska text som ett fel.
- Inspelningsklockan och tidkoden har `aria-live="off"`. Som `output` lästes de annars upp 10 till 20 gånger per sekund.
- Fältramarna har en egen färg (`--field-border`) med 3,8:1 mot panelytan i ljust tema och 4,1:1 i mörkt. Förut 1,5:1 och 1,8:1.
- **Ta bild** är avstängd medan bildserien körs.
- Textverktyget kräver en text. Förut räknades en osynlig markering.
- Statusraden säger varför **Starta inspelning** är avstängd när webbläsaren saknar stöd eller adressen inte är säker.
- **Rensa arbete** återställer exporttexten.
- PNG-knappens tillgängliga namn börjar med den synliga texten ("PNG: ladda ned bild 1"), och räknarna har namn.
- **Ladda ned promptpaket** är avstängd utan text och utan vald bild.
- Överskrivna `.dialog-footer`-regler är borttagna.

## UI-polish

- Bildkortens fem handlingar ligger på en rad (minst 280 px breda celler), med **Ta bort** till höger.
- En bild som inte är vald till promptpaketet visas med 45 % opacitet.
- Listorna för klipp, övertäckningar och tidpunkter har radavskiljare och tabellsiffror.
- Statusraden har större text i lästextens färg.
- Knappar har ett tryckt läge.
- Promptpanelen följer med när sidan skrollas, på skärmar bredare än 820 px och minst 760 px höga.

## Verifierat maskinellt

- 71/71 enhetstester och 26/26 browserprov.
- Browserprovet kontrollerar `aria-live` på klockorna, nedtoningen av en ovald bild och att bildkortets handlingar ligger på en rad.
- Skärmbilderna i ljust, mörkt och mobil vy är granskade.

## RED

- Enhetstestet föll på att `frameTime` saknades.
- Browserprovet föll mot 1.18.0 på "The clocks are not read out at every tick".
- Två egna polish-fel fångades före commit: en opacitetsövergång fick provet att läsa ett mellanvärde, och en färgövergång på knappar hängde kvar vid temabyte. Båda övergångarna är borttagna.

## Granskningen

En fristående granskning godkände ändringen: inget högt, två medel och fem låga. Rättat: en onödig fråga i **Skapa från original** när bara originalfältet hade ändrats, statusraden som skyllde på webbläsaren vid osäker adress, cellbredden (272 till 280 px) och tre saknade meningar i `docs/WEBBVERSION.md`.

Kvar: `report()` behandlar alla `NotAllowedError` lika, också en nekad uppspelning.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- **Ta bild** vid videons slut med en övertäckning har enhetstest men inget steg i browserprovet.
- **Skapa från original** utan Bevara, den avbrutna källväljaren och statusraden utan inspelningsstöd har inga egna provsteg.
- Skärmläsare.

## Kvar från revisionen

- **Rensa arbete** och en ny källa kastar arbete utan fråga.
- Temat sätts först när cachen har startat, så mörkt tema kan blinka vitt.
- Redigeringskontrollerna är aktiva under bildserien.
