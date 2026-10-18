---
phase: quick-261018-kqh
plan: 01
type: execute
wave: 1
depends_on: []
autonomous: true
requirements: [WEB-01, UI-01]
files_modified:
  - web/index.html
  - .impeccable/design.json
  - DESIGN.md
must_haves:
  truths:
    - Rubrikerna namnger funktioner och instruktionerna beskriver användarens nästa steg.
    - Gränssnittets och designspecifikationens tomma läge använder samma text.
    - Textändringen bevarar funktioner, tillgänglighet och temastöd.
  artifacts:
    - path: web/index.html
      provides: Konkret svensk gränssnittstext
    - path: .impeccable/design.json
      provides: Samma exempeltext för tomt läge som gränssnittet
  key_links:
    - from: .impeccable/design.json
      to: web/index.html
      via: Gemensam text för tomt läge
---

<objective>
Ersätt de svenska slogans som Simon invänder mot med funktionsnamn och användbara instruktioner. Använd installerade stop-slop som redaktionell genomgång. Bevara sakuppgifter, begränsningar och tekniska termer.
</objective>

<context>
@AGENTS.md
@.planning/STATE.md
@.planning/PROJECT.md
@.planning/REQUIREMENTS.md
@web/index.html
@.impeccable/design.json
@DESIGN.md
@~/.codex/skills/stop-slop/SKILL.md
</context>

<tasks>

<task type="auto">
  <name>1. Skriv konkret svensk gränssnittstext</name>
  <files>web/index.html, .impeccable/design.json, DESIGN.md</files>
  <action>
    Sätt huvudrubriken till ”Skärminspelning” och dess underrad till ”Spela in eller importera en video och markera bilder till din prompt.” Sätt tomma arbetsytans rubrik till ”Ingen video inläst” och hjälpraden till ”Välj Starta inspelning eller Importera video.” Sätt promptrubriken till ”Prompt” och underraden till ”Skriv texten du vill klistra in i Claude eller Codex.” Sätt annoteringsrubriken till ”Markera bilden”. Granska övrig synlig text i web/index.html med stop-slop och ersätt liknande slogans med konkreta funktionsnamn eller instruktioner. Behåll nyttiga förklaringar och nödvändiga förbehåll. Synkronisera befintligt exempel för tomt läge i .impeccable/design.json. Lägg vid behov en kort svensk språkregel i DESIGN.md: namnge funktionen och beskriv handlingen; undvik slogans. Ändra enbart text inom dessa filer. Bevara CSS, elementstruktur, ID:n, ARIA, logik, motorer, beroenden och tester.
  </action>
  <verify>
    <automated>rtk git diff --check -- web/index.html .impeccable/design.json DESIGN.md</automated>
    Granska diffen mot de beslutade formuleringarna och kontrollera att ändringarna gäller text. Huvudagenten verifierar synlig text, radbrytning, läsbarhet och befintlig temaväxling i både ljust och mörkt tema. Ingen full media- eller resursregression behövs för denna textändring.
  </verify>
  <done>De beslutade texterna visas i rätt delar av gränssnittet, slogans har ersatts utan förlorade instruktioner, designspecifikationen stämmer och diffen innehåller bara tillåten textändring.</done>
</task>

</tasks>

<success_criteria>
Gränssnittet beskriver vad användaren kan göra och nästa steg. De gamla formuleringarna ”Visa det du menar”, ”Fånga förklaringen”, ”Markera det viktiga” och ”Lämna över” används inte som slogans. Huvudagenten har verifierat båda teman innan leverans.
</success_criteria>

<output>
Återrapportera ändrade texter och diffkontroll till huvudagenten. Huvudagenten äger visuell verifiering, eventuell paketering, quick-SUMMARY, STATE och privat push. Tidigare status human_needed för fysisk produktacceptans kvarstår.
</output>
