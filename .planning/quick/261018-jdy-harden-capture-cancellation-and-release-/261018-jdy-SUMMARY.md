---
phase: quick-261018-jdy
plan: 01
status: in_progress
source_commit: 98c0a325c97460c643df5398de3d852e56a330ad
implementation_commit: none
physical_acceptance: human_needed
---

# Integration och slutverifiering

Huvudagenten har rättat exportens startordning efter separat RED/GREEN: 450 ms fördröjd uppspelning per intervall gav först 3,805 s och sedan 2,918 s med samma gräns 3 s ±0,45 s. Nekad uppspelning före kodarstart reproducerade därefter en väntan på ett stop-event från en aldrig startad kodare. Exporten väntar nu avbrytbart på play och väntar bara på stop efter lyckad kodarstart. Verklig native kodning och avkodning, maskerade pixlar, segmentordning och ljudanalys ingår i regressionen.

Källkodens slutkörning passerade 20/20 enhetstester och 16/16 browserprov i `artifacts/verification/phase4/0.4.1-source-final/browser-proof.json`. Tre cykler i båda teman frigör alla observerade appresurser och återställer egna tomma canvasytor till 1 × 1. Separata RED-kvitton finns i `export-start-red/proof.json` och `export-start-rejected-red/browser-proof.json`. Processmätning, femminutersprov och extraherat 0.4.1-paket återstår vid denna källkodsfrysning. Fysisk acceptans är fortsatt human_needed.

## Historisk överlämning från exekveraren

Följande avsnitt bevarar exekverarens delresultat före huvudagentens integration ovan. Dess kvarstående uppgifter och fel beskriver överlämningstidpunkten.

Huvudagenten tar över samtliga sex ändrade produkt- och testfiler. Ändringarna ligger ocommittade i befintlig checkout på `main`, med HEAD `98c0a325c97460c643df5398de3d852e56a330ad`. Ingen fil har stagats av exekveraren. Planen och denna sammanfattning lämnas till huvudagentens dokumentationscommit.

## Genomfört

- `web/lib/capture.mjs`: namngiven display-ended-lyssnare registreras efter mottaget bildspår och före mikrofonväntan. Uppstart avbryts genom befintlig cancellation; aktiv inspelning stoppas normalt. Redan avslutat spår kontrolleras. `finally` tar bort lyssnaren och krymper endast sessionens egen normaliseringscanvas efter stopp av ritloop och spår.
- `web/tests/capture.test.mjs`: mockspår använder EventTarget. Ny regression kräver AbortError inom 200 ms vid ended under väntande mikrofon, kontrollerar sent ljud, ingen sinkstart och borttagen lyssnare. Testet städar timer, session och navigator även vid fel. Ytterligare regression kontrollerar ett redan avslutat bildspår.
- `web/index.html`: review- och annoteringscanvas börjar på 1×1. `web/app.mjs`: reset krymper granskningscanvas till 1×1. Befintlig import återställer mått med fitSize; befintligt bilduttag återställer annoteringsmått och close krymper dess canvas.
- `web/tests/synthetic-media.mjs`: styrd mikrofonväntan, explicit extern ended efter stopp av enbart originalkällans bildspår, registrering av appskapade canvas-/ljudspår och ljudkontexter samt URL-/callback-/timerkontroller. Efter verifierad reset kastar harnessen sina referenser till avslutade spår, kontexter och källcanvas. Ingen tvingad GC. För normaliseringsprovet simulerar en flagga en displaykälla som ignorerar storleksbegränsningar; MediaRecorder och medieexport är native.
- `web/tests/browser-proof.mjs`: separata prov för initiala 1×1-buffertar, avbruten mikrofonuppstart, extern stoppning med avkodbart resultat samt tre import/bilduttag/annotering/export/reset-cykler i båda teman. Resetkontrollen kräver noll aktiva spår, öppna ljudkontexter, URL:er, callbacks, intervall, timeouts och displaylyssnare samt 1×1 i båda tomma canvasytorna. Den kontrollerar också oförändrade testkällmått och släpper sedan avslutade testreferenser. Samma resetkontroll används i det befintliga mätflödets tre cykler.

## Körda prov och kvitton

Samtliga kvitton ligger under `artifacts/verification/phase4/quick-jdy-source/` och är ignorerade av Git. Browserproven använde separat headless Chromium och port **42745**. Användarens IAB/42730 berördes inte.

1. RED mot oförändrad produkt: `rtk node --test --test-name-pattern "external display ended" web/tests/capture.test.mjs` gav exit 1. Testet missade uttryckligen gränsen 200 ms och städade utan hängning. Råkvitto: `capture-red.txt`. Första körningen med båda nya testerna gav 2 tidigare godkända och 2 fel; redan avslutat spår fortsatte felaktigt till dokumentåtkomst.
2. GREEN: `rtk node --test web/tests/capture.test.mjs` gav 4/4 godkända. Råkvitto: `capture-green.txt`.
3. `rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite release`, med SCREENPROMPT_PROOF_OUTPUT och SCREENPROMPT_TEST_PORT satta, gav **20/20 enhetstester godkända**. Det första browserförsöket passerade fem kontroller och stannade därefter på tom inspelning i det nya stora källprovet. Kvitton: `release-console.txt` och `release/browser-proof.json`.
4. Fokuserat browserprov efter att testkällans ignorerade constraints gjorts uttryckliga och inspelningsklockan väntats till minst 3 s: `rtk node web/tests/browser-proof.mjs --suite capture` gav **7/7 godkända**, exit 0. Extern display-ended gav native media med avkodade synliga pixlar och ljud; den efterföljande vanliga native-inspelningen med båda syntetiska ljudkällorna, export och återimport passerade. Kvitton: `capture-diagnostic-console.txt`, `capture-diagnostic/browser-proof.json`, `capture-diagnostic/external-ended-native.webm` och `capture-diagnostic/native-capture.webm`.
5. Slutligt browserförsök: `rtk node web/tests/browser-proof.mjs --suite release` gav **8 passerade kontroller och exit 1**. Den befintliga kontrollen `decoded edited video preserves masks and excludes middle segment` stannade vid längdassertionen: förväntat **3 s ±0,45 s**, observerat **3,725 s**. Exportmotorn och toleransen är oförändrade. Kvitton: `release-final-console.txt`, `release-final/browser-proof.json`, `release-final/edited-video.webm` och `release-final/failure.png`.
6. `rtk git diff --check` gav exit 0. Den ljusa desktopbilden inspekterades visuellt: tom overlay och arbetslayout finns kvar. Båda temas tidigare browserkontroll passerade i slutkörningen, men resten av annoterings-/temapixelproven nåddes inte före längdfelet.

## Kvar för huvudagenten

Planen är inte färdigverifierad. De tre nya återanvändningscyklerna ligger efter det fallerande exportprovet och har ännu inte körts. Full browserregression, slutliga resursmätningar, paket 0.4.1-web, extraherade paketbyte, dokumentation och eventuell privat källkodspush återstår. Huvudagenten äger nu felsökning av exportens tidsavvikelse och samtliga sex ändrade filer. Exekveraren gör inga fler prov eller commits.

Första säkra steg är att granska `release-final/browser-proof.json` och `edited-video.webm`, behålla den strikta längdtoleransen och avgöra orsaken till tidsavvikelsen innan fortsatt verifiering. Ingen orsak är fastställd av exekveraren. Det tidigare tomma stora källprovet och det nuvarande exportlängdfelet är separata observationer.

Windowsfiler, exportmotorn, CSS, dependencies, processmätningar och paketering har inte ändrats eller körts. Automatiska källor var enbart syntetiska. Verklig skärm, mikrofon, ljudsynk, DPI och inklistring i Claude/Codex ligger kvar som **human_needed**. Canvas- och resurskontroller bevisar inte hela Chromiums minnesretention eller fysisk produktacceptans.
