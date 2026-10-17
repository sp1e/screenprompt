---
phase: 02-inspelning-och-videoredigering
verified: 2026-10-17
status: human_needed
technical_checks: passed
score: 4/5 must_haves tekniskt verifierade; 1 kräver handprov
requirements: [REC-01, REC-02, REC-03, EDIT-01, SAVE-01, CLIP-01, CLIP-02, PERF-01, UI-01]
human_verification:
  - test: Verkliga mål, skärmar och DPI
    expected: Område, fönster och skärm fångar rätt innehåll och hanterar flyttning och storleksbyte.
    why_human: Captureprovet använde endast eget syntetiskt fönster med ljud av.
  - test: Fysiska ljudenheter och synk
    expected: Mikrofon, datorljud och ändrat källval ger rätt hörbart innehåll och användbar synk.
    why_human: PCM- och mixprov använder konstruerade signaler; callbacktid är inte native sampletimestamp.
  - test: Live-ritning, manuella bilder och fysisk användning
    expected: Markeringar visas en gång, bildkommandon fungerar och båda teman samt tangentbord fungerar i faktisk miljö.
    why_human: Renderingsprov och interna UI-prov ersätter inte fysisk overlay-, DPI- eller kortkommandoacceptans.
  - test: Mottagarinklistrning och ny Windows-inloggning
    expected: Renderad fil och bild fungerar i varje avsedd mottagare och ny inloggning startar en tray-instans.
    why_human: Beständigt Windows-urklipp och registrerad autostart bevisar inte mottagarnas beteende eller ny inloggning.
---

# Slutverifiering av fas 2

Fas 2 har en sammanhängande implementation och godkända tekniska underlag inom den provade omfattningen. Full användaracceptans har status **human_needed**. REC-01, REC-02 och REC-03 förblir öppna. EDIT-01 och SAVE-01 har tekniska belägg.

Granskningen utgår från fasplanens mål och must_haves, inte från att uppgifterna har markerats färdiga. Jag läste befintliga rårapporter, relevanta testassertioner och kopplingarna i produktkoden. Inga nya byggen, tester, inspelningar, installationer eller produktändringar ingår i denna slutgranskning.

## Must_haves och observerbara resultat

| Must-have från 02-01-PLAN | Bedömning | Källkod och bevis |
|---|---|---|
| Simon kan spela in område, fönster och skärm samt styra mikrofon och datorljud separat. | **UNCERTAIN / WARNING:** implementerat och tekniskt delprovat; verkliga mål och enheter kräver handprov. | [RecordingSetupForm.cs](../../../src/ScreenPrompt.Windows/RecordingSetupForm.cs), [CaptureSession.cs](../../../src/ScreenPrompt.CaptureWorker/CaptureSession.cs) och [CaptureValidation.cs](../../../src/ScreenPrompt.CaptureWorker/CaptureValidation.cs) kopplar val och enheter till riktiga native-källor. [capture-tests.json](../../../artifacts/verification/capture-tests.json) har 9 godkända kontrakt-/PCM-kontroller. [Femminutersprovet](../../../artifacts/verification/capture-software-lowlatency-cddaec8ddf3e463bb9bcbc2e24d2bfbe/performance.json) verifierar eget fönster med ljud av, inte fysisk skärm eller ljudenhet. |
| Videons export innehåller valda klipp, övertäckningar och ljudkällor. | **VERIFIED**, för syntetiska medier och de provade exportfallen. | [Models.cs](../../../src/ScreenPrompt.Media/Models.cs) normaliserar originaltidslinjen. [MediaEngine.cs](../../../src/ScreenPrompt.Media/MediaEngine.cs) applicerar effekter, klipp och valt ljud före kodning. [Medierapporten](../../../artifacts/verification/phase2-media-tests.json) och [testassertionerna](../../../tests/ScreenPrompt.Media.Verification/Program.cs) kontrollerar dekodade pixlar före/under/efter täckning, klippordning, ljudfrekvenser, offset, tystnad och VFR. |
| Kopierad videofil överlever stängd granskning och avslutad app. | **VERIFIED**, för Windows FileDrop och filens livslängd. Mottagaracceptans återstår. | [VideoReviewForm.cs](../../../src/ScreenPrompt.Windows/VideoReviewForm.cs) kör EnsureExportAsync före CopyVideoAsync. [ClipboardService.cs](../../../src/ScreenPrompt.Windows/ClipboardService.cs) kopierar den färdiga filen till en fristående lease och flushar OLE-urklippet. [Windowsrapporten](../../../artifacts/verification/phase2-core-tests.json) har godkända video-/filprov efter producentavslut samt byteidentitet. |
| Inspelnings- och exportprocesser avslutas och huvudprocessen klarar vilomålen efter inspelning. | **VERIFIED**, inom de dokumenterade syntetiska cyklerna och mätperioderna. | [CaptureClient.cs](../../../src/ScreenPrompt.Windows/CaptureClient.cs) stänger kommandoströmmen och avslutar vid timeout; [worker Program.cs](../../../src/ScreenPrompt.CaptureWorker/Program.cs) stoppar vid EOF. [MediaEngine.cs](../../../src/ScreenPrompt.Media/MediaEngine.cs) avslutar egna processträd vid avbrott. [workflow-cycles.json](../../../artifacts/verification/workflow-cycles.json), båda vilorapporterna och [installerad livscykel](../../../artifacts/verification/phase2-installed-lifecycle.json) stöder resurs- och avslutspåståendena. |
| Projekt sparas på begäran och öppnas med redigeringar och separata ljudkällor kvar. | **VERIFIED**, tekniskt. Användarens projektflöde återstår i UAT. | [VideoReviewForm.cs](../../../src/ScreenPrompt.Windows/VideoReviewForm.cs) anropar ProjectStore från explicita spara-/öppnakommandon och spara-frågan. [ProjectStore.cs](../../../src/ScreenPrompt.Media/ProjectStore.cs) hanterar portabelt manifest, atomisk färdigställning och validering. Testet project.portable-roundtrip-keeps-edits-and-originals verifierar redigeringar, två ljudkällor, transkriberingsval, bildreferenser och originalets SHA-256. |

Fyra av fem must_haves har tekniska belägg inom redovisad omfattning. Den första sanningen kräver fysisk verifiering för att hela formuleringen ska kunna godkännas. Inget granskat must-have har en påvisad saknad implementation eller bruten koppling.

## Artefakter och kritiska kopplingar

| Artefakt eller koppling | Resultat |
|---|---|
| src/ScreenPrompt.CaptureWorker | Finns, innehåller inspelningsmotor, enhetskatalog, validering och PCM-skrivning. CaptureClient startar dess riktiga process med strukturerade argument och läser dess resultat. |
| src/ScreenPrompt.Media | Finns, innehåller tidslinje, renderad export, bilduttag, projektlagring och arbetscache. Videogranskningen använder dessa tjänster med det inspelade projektets data. |
| docs/VERIFIERING-FAS-2.md och 02-01-SUMMARY.md | Finns. Angivna testantal, hashidentiteter, mätvärden och begränsningar överensstämmer med lästa rårapporter. |
| Inspelningsdialog → jobbkontrakt → worker | Kopplad: RecordingSetupForm bygger CaptureRequest; TrayContext startar CaptureClient; worker deserialiserar och validerar jobbet före CaptureSession. |
| Inspelningsresultat → projekt → granskning/export | Kopplad: TrayContext använder CaptureResult för video, ljudspår och transkriberingsval samt för över ritlager och bokmärken till VideoProject. VideoReviewForm använder projektet för export och bilduttag. |
| Originaltidslinje → effekter → bilduttag/export | Kopplad: samma projekt och originaltid går till MediaEngine.ExtractFrameAsync och ExportAsync. Exporten mappar endast renderad video och valt ljud; den tar bort metadata, kapitel, text- och dataströmmar. |
| Renderad export → FileDrop-lease | Kopplad: EnsureExportAsync måste lyckas före ClipboardService.CopyFile. Urklippsfilen ligger utanför granskningssessionen. Cleanup skyddar aktuell urklippsreferens. |
| Stopp/avbryt/fel → resursfrigöring | Kopplad: TrayContext.ReleaseCaptureAsync frigör worker, panel och ritlager; VideoReviewForm avbryter jobb och frigör session/förhandsvisning. [UI-rapportens 9 kontroller](../../../artifacts/verification/ui-close-tests.json) verifierar avbruten och accepterad stängning samt sessionens livslängd. |

Koden transporterar verkliga filreferenser och redigeringsdata genom kedjan. Inga placeholder- eller NotImplemented-träffar framkom i den avgränsade sökningen i Windows-, CaptureWorker- och Media-källorna.

## Kravtäckning

Alla nio krav-ID:n i fasplanens frontmatter finns i .planning/REQUIREMENTS.md och har följande belägg:

| Krav | Status | Belägg och återstående gräns |
|---|---|---|
| REC-01 | **NEEDS HUMAN**, fortsatt öppet | Riktiga inspelningskällor finns. Fem minuter av eget täckt testfönster gav 299,966633 sekunder, 8 999 ramar och godkänd full avkodning/pixelkontroll. Faktiska område/skärm, andra skärmar och DPI återstår. |
| REC-02 | **NEEDS HUMAN**, fortsatt öppet | Separata standardreglage/enhetsval, WAV-filer och oberoende transkriberingsmetadata finns. PCM-/mixproven passerade. Verklig mikrofon, loopback och synk återstår; callbacklatens begränsar WAV-tidsbasen. Transkribering hör till fas 3. |
| REC-03 | **NEEDS HUMAN**, fortsatt öppet | Ritlager, snapshots/bokmärken och bilduttag är kopplade. Dekodade exportpixlar och bilduttag har tekniska belägg. Fysisk live-overlay, faktisk exkludering från capture och manuella kortkommandon återstår. |
| EDIT-01 | **SATISFIED tekniskt** | Mediesvitens 19 kontroller omfattar klippordning, opak täckning, original-/exporttid, ljudval, glesa/oregelbundna ramar och avbrott. Det längre exportprovet gav 267,966666 sekunder med godkänd avkodning och pixelkontroll. |
| SAVE-01 | **SATISFIED tekniskt** | Portabel rundresa, separata ljudkällor, versions-/referens-/traversal-/expansionskontroller och avbruten sparning finns i medieproven. WorkSession skyddar aktiva sessioner; 5 GiB är en mjuk gräns. Sparade användarprojekt ingår inte i arbetscachen. |
| CLIP-01 | **SATISFIED tekniskt** | Windowsproven kontrollerar opak och utplattad bild samt att filen endast innehåller renderat material. Bilduttag använder samma effekter. Fysisk mottagaracceptans är separat. |
| CLIP-02 | **NEEDS HUMAN**, fortsatt öppet | Textprov och beständigt FileDrop-/videofilprov passerade. Claude/Codex-inklistrning per mottagare återstår. |
| PERF-01 | **SATISFIED tekniskt** | [Ren tray-start](../../../artifacts/verification/idle-fresh-tray.json): 46,36 MiB högsta Working Set och 0,000 % genomsnittlig CPU. [Efter tre arbetsomgångar](../../../artifacts/verification/idle-after-workflow-cycles.json): 75,46 MiB och 0,0031 %. Båda omfattar egna observerade processträd och klarar angivna vilogränser. |
| UI-01 | **NEEDS HUMAN**, fortsatt öppet | Temaval och beständighet har regressionstest; bildbevis för fyra vyer i båda teman finns i [phase2-ui-final](../../../artifacts/verification/phase2-ui-final/). Fysisk tangentbords-, fokus- och DPI-acceptans återstår. |

Traceability nämner även WIN-01, WIN-02, CAP-01 och CAP-02 som delade mellan fas 1 och 2. De ligger utanför denna plans nio-ID-lista och hör till fas 1:s grund, vars 17 kontroller har körts som regressioner. De är inte bortglömda nya fas-2-krav. WIN-01/CAP-01/CAP-02 behåller fysisk acceptans som öppen. STT-01/PROMPT-01 och WEB-01 ligger kvar i fas 3 respektive 4.

## Rapporternas omfattning och leveransidentitet

[phase2-suite.json](../../../artifacts/verification/phase2-suite.json) redovisar 17 + 19 + 9 + 9 = **54** godkända kontroller. De lästa detaljrapporterna har inga rapporterade fel eller överhoppade fall. Mediesviten kördes om senare med samma Media-DLL och gav 19 godkända kontroller.

Testvärdarnas produkt-DLL-hashar matchar sammanställningen och [leveransrapporten](../../../artifacts/verification/phase2-delivery.json):

- ScreenPrompt.dll: 392095B9D797C7AFE45A7D55C07E9893A00DA83634247B9280D9CFAF8DD06EAA.
- ScreenPrompt.Media.dll: 5DA1E184776DEBCD6071E93D4259FEF9997A8BCCF06E472739A4919AA8C0DE4F.
- capture/ScreenPrompt.CaptureWorker.dll: A035741B3B3AF13C08327BF02126BAF16844E885F3AE101B3F5502700DB6125D.

[manifest.json](../../../artifacts/packages/manifest.json) och leveransrapporten identifierar paketets 20 filer. Huvudagentens separata slutkontroll jämförde samtliga ZIP-poster, kandidat och installerade filer mot manifestet och bekräftade identitet. Produktkodens bascommit är 4859044ef3a693534de8e3b3c64d7ac9ce2728ce; huvudagenten bekräftade att src/ inte har ändrats därifrån. Denna verifiering gör inget nytt installations- eller publiceringspåstående. Slutcommit och push verifieras av huvudagenten separat.

Viloproven använder 15 sekunders uppvärmning och 60 provpunkter. Faktiska mätperioder var 71,84 respektive 61,74 sekunder eftersom processinventeringen tog tid. Inga tvingade GC-anrop ingår. Aktiv inspelning/export har annan omfattning: 1,79 % CPU/259,65 MiB för den syntetiska inspelningsmotorn och 12,54 %/142,67 MiB för exportvärden med observerade hjälpprocesser. Dessa värden är inte vilomätningar och omfattar inte tray-processen. Mycket kortlivade exportbarn kan ha undgått inventering.

Media Foundations hårdvaruväg gav bildfel på måldatorn. Rapporten redovisar provad programvarukodning som inspelningsstandard; FFmpegs h264_amf-export passerade separat. Detta är en dokumenterad begränsning, inte belägg för fungerande hårdvaruinspelning. Uppspelning använder den vanliga videospelaren efter rendering; appens granskning använder sökbara stillbilder.

## Återstående mänsklig verifiering

[02-HUMAN-UAT.md](02-HUMAN-UAT.md) har **10 pending, 0 passed, 0 skipped**. Följ [MANUELL-VERIFIERING-FAS-2.md](../../../docs/MANUELL-VERIFIERING-FAS-2.md) för verkliga mål/DPI, ljud och synk, ändrat ljudval, live-ritning, manuella bilder/kortkommandon, redigering/uppspelning, beständigt urklipp/mottagare, projekt, avbrott/avslut samt längre användning/ny inloggning.

Ingen blockerande motsägelse framkom i den fokuserade slutgranskningen. Status human_needed kvarstår tills användaren har genomfört handproven. Tekniskt godkända rapporter och installerad kandidat innebär inte full produktacceptans.

Verifierare: Codex, GSD-verifiering med stop-slop-granskad svensk rapport.
