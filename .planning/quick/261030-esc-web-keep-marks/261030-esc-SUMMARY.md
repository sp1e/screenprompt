# 261030-esc: fråga innan en bild med markeringar stängs

Datum: 2026-10-30. Fortsättning på [261030-uim](../261030-uim-web-undo-image/261030-uim-SUMMARY.md).

## Ändrat

- Har bilden synliga markeringar frågar **Stäng** och Esc först: "Stäng bilden utan att behålla den? 6 markeringar försvinner." Nej lämnar bilden och markeringarna kvar och sätter "Bilden är kvar. Välj Behåll bilden för att lägga den i ditt bildurval." i bilddialogens statusrad. Ja stänger och sätter "Bilden stängdes utan att behållas. Ditt bildurval är oförändrat.".
- Utan synliga markeringar stängs bilden direkt, som förut, även när allt är ångrat. **Behåll bilden**, **Rensa arbete** och `pagehide` stänger utan fråga.
- Esc fångas på `document` i capture-fasen medan dialogen är öppen. Chrome låter en sida stoppa `cancel` bara en gång per användaraktivering, och Esc ger ingen aktivering, så ett andra Esc efter nej skulle annars stänga. En `cancel`-lyssnare frågar för andra stängningsbegäran. Går en `cancel` inte att stoppa stängs bilden, och statusraden säger hur många markeringar som gick förlorade.
- Medan **Behåll bilden** sparar ignoreras Stäng, Esc och `cancel`, så att bilden inte stängs mitt i sparandet.
- `discardQuestion(marks)` i domain.mjs ger frågan i singular och plural. **Stäng** har `title` och `aria-keyshortcuts="Escape"`.
- Produktversion 1.16.0.

## Verifierat maskinellt

- 67/67 enhetstester och 26/26 browserprov. Provet trycker Esc tre gånger och **Stäng** en gång med sex markeringar och svarar nej: fyra frågor, dialogen öppen och sex markeringar kvar. Esc med en markering och ja stänger, lägger inte till någon bild och sätter statusraden. Esc utan markeringar stänger utan fråga.
- RED: enhetstestet föll på att `discardQuestion` saknades. Browserprovet föll mot 1.15.0 på "Escape 1 with marks asks before closing".

## Granskningen

En fristående granskning fann inget högt och tre medel, som alla är rättade:

- Provet tryckte bara Esc en gång, så det bevisade inte varför Esc fångas på keydown. Nu trycks Esc tre gånger i rad.
- Provet läste bildantalet innan den förra bilden var sparad och kunde flimra. Det väntar nu på att dialogen stängs.
- Esc med fokus på `body` nådde inte dialogens lyssnare. Lyssnaren ligger nu på `document`.

Av de låga fynden är sparandet och en `cancel` under sparandet rättade. Kvar: samma statustext vid upprepat nej läses inte upp igen av skärmläsare, en `confirm` som webbläsaren blockerar låser Stäng tills markeringarna ångras eller bilden behålls, och `title` upprepar etiketten.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- Esc under sparandet. Provet har inget steg för det.
- Bakåtgesten i Chrome på Android, som stänger dialogen utan tangenthändelse. Statusraden säger då hur många markeringar som gick förlorade.
- Esc med en öppen lista eller färgväljare i dialogen.
