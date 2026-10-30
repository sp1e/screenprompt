# 261029-mrk: markera tidpunkter i granskningen

Datum: 2026-10-30. Fortsättning på [261029-edf](../261029-edf-web-edits-file/261029-edf-SUMMARY.md).

## Ändrat

- Knappen **Markera** bredvid **−0,1 s** och **+0,1 s**, och tangenten M utanför inspelning, lägger spelhuvudets tid till **Markerade tidpunkter**. Det fungerar för en importerad video och under uppspelning.
- Samma regler som under inspelning: högst 24 tidpunkter, sorterade och minst 0,25 s isär. En tidpunkt inom 0,25 s från en befintlig ger "Det finns redan en tidpunkt inom 0,25 s." och ändrar inget.
- Tangenten M markerar inte medan du skriver i ett fält, under ett jobb eller i bildredigeringen. Under inspelning gör M samma sak som förut.
- De nya tidpunkterna följer med i **Ta bilder vid alla tidpunkter** och i redigeringsfilen.
- Produktversion 1.10.0.

## Verifierat maskinellt

- 61/61 enhetstester och 24/24 browserprov. Det nya provet importerar en video och markerar vid 1 s med knappen. Sedan provar det M vid 1,1 s (avvisas), M i ett tidsfält (markerar inte), M vid 2,5 s och M under uppspelning efter 3,2 s. Till sist tar det bilder och väntar på 3 av 12.
- RED: samma prov mot 1.9.2-koden godkände de 11 första checkarna och föll sedan med `TimeoutError` medan det väntade på knappen "Markera tidpunkt vid spelhuvudet". Produktionskoden skrevs före RED-körningen, som gjordes med 1.9.2-filerna ur `git archive HEAD web`.

## 1.10.1

En fristående granskning av 1.10.0 fann ett medelfynd och två låga. Webb 1.10.1 rättar dem:

- M gjorde ingenting med fokus på tidsreglaget, en kryssruta eller en knapp av typen `input`. Vakten gällde alla `input`-element. Nu blockerar den bara textfält, `textarea`, `select` och redigerbar text. Det gäller även M under inspelning.
- M och **Markera** markerar inte medan **Ta bilder vid alla tidpunkter** eller **Ta bild** arbetar. Under bildserien är knappen dessutom avstängd.
- Provet trycker nu M med fokus kvar på tidsreglaget, vid 4,5 s, och kontrollerar att **Markera** är avstängd när bildserien startar. Hjälptexten under "Ljud, stöd och gränser" nämner markering i granskningen.

Båda nya kontrollerna föll innan sin rättning. Fokus på reglaget gav `3 / 24` i stället för `4 / 24`. Med vakten rättad men utan spärren i `controls()` var knappen aktiv under bildserien. Efter rättningen: 61/61 enhetstester och 24/24 browserprov.

Granskaren kontrollerade för hand att M inte markerar under export eller i bildredigeringen, att den 25:e markeringen avvisas och att en markering vid videons slut hamnar 0,05 s före slutet. De fallen saknar maskinprov.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
