# 261030-kbd: kortkommandon i granskningen

Datum: 2026-10-30. Fortsättning på [261029-mrk](../261029-mrk-web-review-marks/261029-mrk-SUMMARY.md).

## Ändrat

- Tangenten K trycker **Spela**/**Pausa**, komma trycker **−0,1 s** och punkt trycker **+0,1 s**. M markerar som förut.
- Tangenterna trycker samma knappar som musen, så en avstängd knapp stänger också av sin tangent. De gör inget under inspelning, under ett jobb, i bildredigeringen eller medan bilder tas.
- Samma vakt som för M: tangenterna gör inget i textfält, `textarea`, `select` eller redigerbar text, men fungerar med fokus på tidsreglaget, en kryssruta eller en knapp.
- Knapparnas `title` visar tangenten: "Spela eller pausa (K)", "Bakåt 0,1 s (,)" och "Framåt 0,1 s (.)". Hjälptexten under "Ljud, stöd och gränser" och webbguiden nämner tangenterna.
- Produktversion 1.11.0.

## Verifierat maskinellt

- 61/61 enhetstester och 25/25 browserprov. Det nya provet importerar en video och söker till 2 s. Punkt ger 2,1 s, och två komma ger 1,9 s. Punkt i ett tidsfält flyttar inte spelhuvudet. K startar uppspelningen, och K med fokus på tidsreglaget pausar den. K i ett tidsfält startar den inte. Till sist kontrollerar provet knapparnas `title`.
- RED: provet föll mot 1.10.2-koden med "Period did not step forward: 2".

## 1.11.1: granskningsfynden

En fristående granskning godkände koden i 1.11.0 och fann ett medelfynd och två låga, alla i provet eller i märkningen:

- Medel: kontrollen att K pausar med fokus på tidsreglaget väntade i 5 s. Videon når slutet 3,7 s efter 2,2 s och pausar då av sig själv, så kontrollen kunde gå igenom utan att K gjorde något. Provet väntar nu högst 1 s, kräver att videon stannat före 4 s och att tiden står still i 400 ms.
- Lågt: inget prov visade att tangenterna är avstängda i bilddialogen. Provet trycker nu K och punkt med fokus på **Stäng** i dialogen och kontrollerar att videon står still.
- Lågt: **Spela**, **−0,1 s**, **+0,1 s** och **Markera** saknade `aria-keyshortcuts`, som **Markera tid** redan har. De har det nu.

RED: med en mutant där K ignoreras på tidsreglaget föll provet med "K on the time slider did not pause". Mot 1.11.0-koden föll det på `aria-keyshortcuts`. Kontrollen i bilddialogen gick igenom direkt och fungerar som regressionsskydd.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- Tangentbord med annan layout än svensk och engelsk, där komma och punkt kan ge andra värden i `event.key`.
