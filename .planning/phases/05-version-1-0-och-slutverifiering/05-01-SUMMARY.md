---
phase: 05-version-1-0-och-slutverifiering
plan: 01
subsystem: web
status: complete
tags: [cancellation, opfs, export, regression]
requires: [04-web, quick-261018-nrt]
provides: [signalstyrda-import-export-vantesteg, seriellt-cacheagarskap]
affects: [05-03]
tech-stack:
  added: []
  patterns: [AbortSignal-with-late-disposal, FIFO-terminal-cleanup]
key-files:
  created: [web/tests/export.test.mjs]
  modified: [web/lib/media.mjs, web/lib/export.mjs, web/lib/storage.mjs, web/app.mjs, web/tests/storage.test.mjs, web/tests/browser-proof.mjs]
completed: 2026-10-18
tasks-completed: 2
tasks-total: 2
---

# Fas 5, plan 01: avbrott vid import och export

Import och export kan återgå efter avbrott medan ljudstart eller cacheoperationer väntar. Sen städning behåller ansvaret för fil, lås och RAM-räknare tills operationen har avslutats. Båda uppgifter är genomförda. Main rättade tidsstämpelfelet som de nya upprepade exportproven upptäckte. Slutprovet passerar med 53/53 enhetstester och 18/18 browserkontroller.

## Commitar

- `373f918`: RED-tester för exportens väntesteg och storage close/abort.
- `7515b10`: rättade testets canvas-fixture och lade tidsgräns på väntan. Ingen produktkod ändrades mellan RED-körningarna.
- `2ffd1cd`: signalstyrda väntesteg, sent resultatägarskap och seriell städning.
- `fe00367a94f771ddee4fb497d7675e65b7b80013`: sex browserfall med avbrott, bytebevarande, OPFS-kontroll och efterföljande import/export.

## Ändringar

`abortable` i media-modulen avregistrerar signallyssnaren när väntan avslutas. En redan avbruten signal startar ingen operation. Ett sent värde får en särskild städningsfunktion; en sen rejection hanteras.

Export använder detta för ljudstart, uppspelning, createSink och close. Den kontrollerar signalen efter close och efter sista progress-callbacken. Import använder samma mönster för createSink, append och close. Webbappen kontrollerar signalen före publicering av en validerad export.

Storage väntar på FIFO-skrivningar och pågående close/getFile innan den tar bort filen och släpper låset. Abort under close skapar inget resultat. Upprepade abort/dispose delar städningspromise och minskar RAM-räknaren en gång. Gränssnittets återgång betyder därför inte att en fördröjd diskoperation redan har avslutats.

Inga kodningsinställningar, klippgränser, aktiva frame-loopar, cachegränser, dependencies, UI-texter eller native-filer ändrades. Inga originalbytes används som reservexport.

## Verifiering

Alla sökvägar nedan är relativt reporoten och ligger i ignorerade `artifacts/verification/v1.0/plan01/`.

| Prov | Resultat | Kvitto |
|---|---|---|
| Första RED | Fixturefel gav två tidsavbrutna tester; sparat som felsökningshistorik | `unit-red.txt` |
| Korrigerat RED på oförändrad produkt | 23 tester: 10 fel, 13 passerade, 0 avbrutna/skippade | `unit-red-confirmed.txt` |
| Fokuserat GREEN | 23/23 passerade | `unit-green.txt` |
| Full källsuite, första körning | 51/51 unit; 11 avslutade browserkontroller passerade, ny kontroll stannade vid längdavvikelse | `release-console.txt`, `source-release/browser-proof.json` |
| Full källsuite, en omkörning | 51/51 unit; samma 11 browserkontroller passerade; ny längdavvikelse i annat återhämtningsfall | `release-rerun-console.txt`, `source-release-rerun/browser-proof.json` |
| Git whitespace | `git diff --check` passerade före testcommit | Git-kommando i körningen |

De nya enhetstesterna täcker sen resolve/reject vid resume/createSink/close, redan avbruten export, avbrott före publicering, RAM close/abort samt OPFS write/close/getFile med bibehållet lås och en städning. Webbharnessen använder syntetiska medier, native MediaRecorder/AudioContext, riktig OPFS och Web Locks. Produkt-/startfilernas hashbindning finns kvar i rapporternas `subject`.

Browserfallen håller resultat från verkliga API:er tills provet släpper dem. De kräver att UI återgår inom 1 s före release, att tidigare källinformation/export och nedladdade videobytes finns kvar, samt att sen OPFS-fil tas bort och låset åter kan tas. Varje fall följs av en ny import och redigerad export med oförändrade pixel-, ljud- och längdkrav.

## Tidigare återlämnat fel, nu rättat

Följande historik beskriver de två första körningarna. Main tog över efter andra felet och behöll toleransen.

- Första körningen: `source-release/next-after-import-append.webm` blev **3,455 s**. Kravet i `web/tests/probe-media.mjs:35` är **3 s ±0,45 s**. Fem avbrottsfall hann verifiera UI, bytebevarande och sen städning; femte efterföljande export stoppade kontrollen. Import-close nåddes inte.
- Omkörningen: `source-release-rerun/next-after-export-close.webm` blev **3,472 s**. Samma oförändrade gräns överskreds efter tredje avbrottsfallet. Båda misslyckade rapporter och videofiler finns kvar.
- Utgångspunkt: `web/tests/browser-proof.mjs:247` innehåller de sex fallen; `:306` kör efterföljande export och `verifyEditedFile`.
- Produktens tidslinje: `web/lib/export.mjs:32` startar uppspelning före recorder start/resume; `:43` beräknar klippgränsen; `:52` följer videons tid; `:63` uppdaterar färdig längd; `:65` stoppar recorder och stänger resultatet.
- Nuvarande hypotes är tidsavvikelse vid upprepade realtidsexporter. Orsaken är **inte fastställd**. Uppspelnings-/kodningsloopens logik är oförändrad av denna plan, men den behöver undersökas innan den nya browserkontrollen kan godkännas. Detta ska inte beskrivas som enbart en ofarlig testfluktuation.

Task 2:s browserregression tillkom efter unit-GREEN. Ingen separat browser-RED kördes mot äldre källkod. Ett ignorerat `prepare-red.mjs` och `red-web/` från `7515b10` förbereddes men användes inte. Unit-RED är den verifierade före/efter-kedjan.

Tre återanvändningscykler längre ned i releasesviten nåddes inte i dessa två körningar. Paketering, full resursmätning, native och extraherad 1.0-release hör till efterföljande planer och är inte utförda här. Verklig skärm/mikrofon/urklipp och användarens öppna browserflikar har inte använts. Fysisk acceptans förblir `human_needed`.

## Slutverifiering efter tidsstämpelrättning

FFprobe visade att första ljudpaketet började vid 0,536 s medan den första canvasbilden hade tidsstämpel 0. Bildströmmen skapades före cache, sökning och uppspelning; dess köade första bild kunde därför föregå ljudstarten. Export skapar nu canvasström och recorder först efter att den första sekvensens uppspelning har startat. Ljudströmmen ägs separat under förberedelsen och stoppas även vid tidigt avbrott. Kodningsinställningar, aktiv bildloop och toleranser är oförändrade.

Nya enhetskontroller kräver att ingen canvasström skapas under väntande resume, sink eller play. `source-timestamps-console.txt` och `source-timestamps/browser-proof.json` visar 53/53 enhetstester och 18/18 browserkontroller. Samtliga sex avbrott återgick inom 49–64 ms före API-svaret; efterföljande exportlängder var 2,883–3,077 s. Pixel-, ljud-, OPFS-/låskontroller och tre resetcykler passerade. Båda tidigare misslyckade körningar är bevarade.

Paketering, full resursmätning och nativeprov återstår i plan 05-02/03. Fysisk acceptans är fortsatt human_needed.

## Self-Check: PASSED

Produkt- och testcommitarna, slutrapporten, RED/GREEN-loggarna och de två tidigare avvikande videofilerna finns. Inga nya produktstubbar eller nätverksytor tillkom. STATE och ROADMAP uppdateras av main.
