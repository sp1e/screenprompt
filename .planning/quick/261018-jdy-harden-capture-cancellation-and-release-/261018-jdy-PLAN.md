---
phase: quick-261018-jdy
plan: 01
type: execute
wave: 1
depends_on: []
autonomous: true
requirements: [WEB-01, PERF-01, UI-01]
files_modified:
  - web/lib/capture.mjs
  - web/lib/export.mjs
  - web/app.mjs
  - web/index.html
  - web/tests/capture.test.mjs
  - web/tests/synthetic-media.mjs
  - web/tests/browser-proof.mjs
must_haves:
  truths:
    - Avslutad skärmdelning avbryter uppstart även medan mikrofonbehörigheten väntar; sent ljud stoppas.
    - Avslutad skärmdelning under inspelning ger ett normalt färdigt resultat.
    - Tom arbetsyta behåller endast 1×1-buffertar i sina egna canvasytor; ny import återställer rätt granskningsstorlek.
    - Avslut och avbrott frigör appägda resurser utan att ändra källmediets eller testkällans canvasstorlek.
    - Tekniska syntetiska prov lämnar fysisk produktacceptans som human_needed.
  artifacts:
    - path: web/lib/capture.mjs
      provides: Omedelbar display-livscykel och frigjord egen normaliseringscanvas
    - path: web/tests/capture.test.mjs
      provides: Tidsbegränsad regression för display-ended under väntande mikrofon
    - path: web/tests/browser-proof.mjs
      provides: Native stoppresultat, reset/import och upprepade resurskontroller
  key_links:
    - from: web/lib/capture.mjs
      to: display video track
      via: ended-lyssnare före mikrofonväntan, borttagen i finally
    - from: web/app.mjs
      to: web/index.html
      via: 1×1 i tomt läge och befintlig fitSize vid import
---

<objective>
Härda webbversionens avbrott och frigöring av egna bildbuffertar efter Simons val ”Fortsätt med tekniska kontroller först”. Utgångspunkt: main 98c0a325c97460c643df5398de3d852e56a330ad. Behåll native Windows 0.3 och befintlig UI-utformning. Tillför inga runtimeberoenden. Ett uppmätt exportfel utökar uppgiften med task 4 nedan.
</objective>

<context>
@AGENTS.md
@.planning/PROJECT.md
@.planning/STATE.md
@.planning/REQUIREMENTS.md
@.planning/ROADMAP.md
@.planning/phases/04-frist-ende-webbversion-och-helhetsacceptans/04-CONTEXT.md
@.planning/phases/04-frist-ende-webbversion-och-helhetsacceptans/04-RESEARCH.md
@.planning/phases/04-frist-ende-webbversion-och-helhetsacceptans/04-01-PLAN.md
@.planning/phases/04-frist-ende-webbversion-och-helhetsacceptans/04-02-PLAN.md
@.planning/phases/04-frist-ende-webbversion-och-helhetsacceptans/04-03-PLAN.md
@web/lib/capture.mjs
@web/tests/capture.test.mjs
@web/tests/synthetic-media.mjs
@web/tests/browser-proof.mjs
</context>

<tasks>

<task type="auto" tdd="true">
  <name>1. Hantera display-ended från första ägda spåret</name>
  <files>web/lib/capture.mjs, web/tests/capture.test.mjs</files>
  <behavior>Display-ended medan mikrofonlöftet väntar ger AbortError inom en kort uttrycklig tidsgräns. Display och sent returnerad mikrofon stoppas; ingen inspelare startar. Aktiv inspelning avslutas normalt. Lyssnaren tas bort vid varje utgång.</behavior>
  <action>Per D-02, D-03 och D-07: gör mockspåret till EventTarget och lägg först till en regression som skickar ended under väntande getUserMedia. Använd en tidsbegränsad assertion och städa testets timer/globala mockar även vid fel. Registrera en namngiven ended-lyssnare direkt efter mottagen display och före mikrofon, play och sink-initiering; kontrollera även redan avslutat spår. Låt uppstartsstopp lösa avbrottsvägen så att start inte hänger eller fortsätter efter avslutad källa. Under pågående inspelning ska samma händelse anropa normalt stopp och bevara slutliga datapaket. Stoppa sent erhållna strömmar genom befintligt ägarskap. Ta bort lyssnaren i finally för både lyckat och misslyckat jobb. Bevara befintlig användaravbrytning och export.mjs.</action>
  <verify><automated>rtk node --test web/tests/capture.test.mjs</automated></verify>
  <done>Den nya regressionen faller före rättningen och passerar efteråt utan hängning. Befintliga chooser-/mikrofonavbrott passerar och lyssnaren lämnas inte kvar.</done>
</task>

<task type="auto">
  <name>2. Frigör endast appens egna tomma canvasbuffertar</name>
  <files>web/lib/capture.mjs, web/app.mjs, web/index.html, web/tests/browser-proof.mjs</files>
  <action>Per D-03 och D-06: sätt gransknings- och annoteringscanvas till 1×1 initialt och när deras innehåll saknas efter reset/stängning. Behåll samma tomma overlay, layout och temakontroll. Befintlig import ska återställa granskningsmåtten genom fitSize; bilduttag ska återställa annoteringsmåtten från aktuell granskning. Gör capture-sessionens egen normaliseringscanvas åtkomlig i finally och krymp den efter att dess spår/ritloop avslutats. Ändra aldrig källmediet eller en extern syntetisk källcanvas. Utöka browserassertioner för initialt läge, reset, stängd annotering, ny import och nytt bilduttag; verifiera dimensioner, synlig bild och fungerande export i båda teman.</action>
  <verify><automated>rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite review</automated></verify>
  <done>Egna tomma canvasytor mäter 1×1, nästa import/bilduttag får korrekta mått och bildinnehåll, och befintliga tema-, annoterings- och exportprov passerar.</done>
</task>

<task type="auto">
  <name>3. Bevisa återhämtning och resursfrigöring med syntetiska browserprov</name>
  <files>web/tests/synthetic-media.mjs, web/tests/browser-proof.mjs</files>
  <action>Per D-06 och D-07: ge testinjektionen kontrollerad väntande mikrofon och extern display-ended; anropa inga verkliga skärm-/mikrofon-API:er. Ett vanligt track.stop skickar inte ended: simulera den externa händelsen uttryckligt efter stopp i harnessen. Prova dels prompt avbruten uppstart med stopp av sent mikrofonspår, dels extern stoppning under native MediaRecorder-inspelning med ett icke tomt, avkodbart resultat och lyckat efterföljande jobb. Kör minst tre import → bilduttag/annotering → export → reset-cykler och kontrollera efter varje att egna tracks, ljudkontexter, URL:er och render-/timerresurser har avslutats samt att tomma canvasytor är 1×1. Bevara de befintliga 18 enhets- och 11 browserkontrollernas omfattning; nya kontroller ska ge separata belägg och felkod vid fel. Spara råkvitton i ignorerade artifacts/verification/phase4. Huvudagenten gör därefter processmätningar, paket 0.4.1-web, prov av extraherade byte, dokumentation och eventuell privat källkodspush.</action>
  <verify><automated>rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite release</automated></verify>
  <done>Samtliga tidigare och nya automatiska kontroller passerar. Kvittona skiljer avbruten uppstart, normalt externt stopp och tre rena återanvändningscykler. Ingen fysisk användaracceptans markeras godkänd.</done>
</task>

<task type="auto" tdd="true">
  <name>4. Uteslut väntan på uppspelning från exportens tidslinje</name>
  <files>web/lib/export.mjs, web/tests/browser-proof.mjs</files>
  <action>Avvikelse upptäckt i task 3: ett tresekunders klipp blev 3,725 s och föll på befintlig tolerans ±0,45 s. Ett isolerat prov med 450 ms fördröjd play per behållet intervall reproducerade 3,805 s. Vänta på lyckad play före recorder.start/resume, med ljudet tyst under uppstart. Bevara källstyrda gränser, masker och separata ljudvägen. Lägg samma fördröjning i ordinarie browserprov för båda intervallen. Ändra inga godkännandegränser. Avkoda verklig export och kontrollera längd, pixelordning, mask och borttaget ljud.</action>
  <verify><automated>rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite release</automated></verify>
  <done>Kontrollerad RED finns sparad; GREEN och full browserkörning passerar med oförändrade toleranser, även efter återanvändning. Nekad play och avbrott under väntande play lämnar färdigt exportresultat oförändrat och återställer appen inom 2 s; ingen väntan på stop-event sker för en aldrig startad kodare.</done>
</task>

</tasks>

<verification>
Kör uppgifterna sekventiellt i befintlig checkout. Alla shellkommandon börjar med rtk. Använd en egen isolerad testbrowser och bevara användarens öppna IAB-arbete. Testresultat om frigjorda resurser beskriver de observerade appresurserna. Tidigare cirka 1 GiB Working Set, 119 MiB Private Bytes och 2,43 MiB JS-heap är skilda mått; krympta canvasbuffertar förklarar inte hela Chromiums retention. Huvudagenten äger slutlig mätning och leveransidentitet. Fysisk skärm, mikrofon, ljudsynk, DPI och Claude/Codex-inklistrning ligger kvar som human_needed utan ny användargrind.
</verification>

<source_audit>
GOAL: fas 4:s tekniska capture/granskning och återanvändning täcks av uppgift 1–3. REQ: WEB-01 täcks av alla uppgifter; PERF-01 av ägd frigöring och resurskvitton, med slutmätning hos huvudagenten; UI-01 av tema-/bildregressioner med fysisk acceptans fortsatt öppen. RESEARCH: gemensam jobblivscykel, native artefaktprov och upprepade resetcykler täcks. CONTEXT: D-01–D-08 bevaras; ändringarna genomför D-02/D-03/D-06/D-07. D-04:s exportmotor och D-05:s promptflöde behåller regressionstäckning. D-08:s paket/privata push ligger hos huvudagenten. Deferred Ideas tillförs inte.
</source_audit>

<success_criteria>
Display-ended kan varken lämna mikrofonuppstart hängande eller förstöra en färdig inspelning. Appen frigör egna tomma bildbuffertar och kan importera igen. Enhets- och browserprov ger reproducerbara tekniska belägg med human_needed kvar för fysiska prov.
</success_criteria>

<output>
Återrapportera ändrade filer, körda kommandon, resultat och kvittosökvägar till huvudagenten. Huvudagenten ansvarar för quick-SUMMARY, slutmätningar, 0.4.1-web-paket och extraherad verifiering, dokumentation och Git-leverans.
</output>
