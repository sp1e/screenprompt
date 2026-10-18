# Teknisk upptäckt inför 1.0

Lokal kodgranskning 2026-10-18 från 53c265f. Inga tester eller externa researchanrop körda i planeringen. Discovery nivå 0: inga nya bibliotek eller externa integrationer behövs. Graft gav tom graf vid ett försök; fokuserade filreads och rg gav underlaget.

## Konkreta luckor

1. `web/lib/export.mjs`: `runExport` väntar direkt på `AudioContext.resume()` och `store.createSink()`. Avbrottslyssnaren stoppar tillgängliga resurser men avslutar inte dessa väntelägen. Inspelningsstart har redan löst motsvarande problem. `sink.close()` följs dessutom av publicering utan nytt signaltest; ett sent resultat efter avbrott måste disponeras och får inte bli ny export.
2. `web/app.mjs`: import väntar direkt på `createSink`, `append` och `close`. `reset()` väntar på jobbets promise. En fördröjd cacheoperation kan därför hålla gränssnittet låst. Importens sena resultat får inte ersätta tidigare källa. `TemporaryStore` har FIFO, lås och RAM-räknare som måste bevaras när avbrott inträffar under close. Att bara Promise.race:a en writer och glömma dess sena resultat räcker inte.
3. `scripts/Build.ps1`: bygger kandidat men kopierar också modell till delad användarmapp och kör `--install-local`. Det gör en byggning till installation. Skilj kandidatbygge från uttrycklig beroendeförberedelse och verifiera pin-identitet utan att mutera användarens aktiva installation.
4. Versions-/paketvägen är fasbunden: Windows csproj 0.3.0, worker 0.2.0, Package.ps1 0.3.0, web 0.4.3. `Verify-Phase3.ps1` skriver fas3-rapporter och använder lokala fixturepaths. `Package.ps1` kan ersätta befintlig ZIP och registrerar sourceDirty efteråt. `Package-Web.ps1` tillåter dirty paketering och ZIP-namn har Windowsseparatorer. 1.0 behöver ren källidentitet, versionskontroll och nya rapportmappar före arkivskapande.

## Befintliga skydd att återanvända

- `ProjectStore.OpenAsync` accepterar format 1 och 2; format 1 skapar tom Prompt. `TranscriptionAudioProof.cs` har legacy- och format2-rundresa. Produktversion 1.0 ska inte byta projektformat.
- Sex Windowsverifierare kontrollerar renderer, media, capturekontrakt, UI-stängning, lokal/extern transkriberingsadapter och prompt. Kopiering av kandidaters DLL till verifierare binds med hash. Bevara dessa samband.
- Coreverifieraren har ClipboardSnapshot och `--clipboard-readiness`; verifiering får inte orsaka att användarens nuvarande urklipp går förlorat. Om säker bevaring inte går ska det provet anges som ej kört, aldrig räknas som passed.
- Webbens 36 enhetstester, 17 browserprov, OPFS-låsprov, egna resursräknare, full browserprocessmätning och extraherade paketprov finns redan. Lägg bara till regressioner för ändrat beteende.
- `Measure-Idle.ps1` vägrar om ScreenPrompt redan kör. Stoppa inte en användarägd session för att komma runt detta; rapportera mätningen som väntande eller använd en befintlig säker isoleringsväg.

## Källaudit

| Källa | ID/område | Plan | Täckning |
|---|---|---|---|
| GOAL | Teknisk 1.0 för Windows och webb | 05-01–03 | Täckt |
| REQ | WEB-01, EDIT-01, SAVE-01 | 05-01, 05-03 | Avbrott, ägarskap och artefaktregression |
| REQ | WIN-01/02, CAP-01/02, CLIP-01/02, REC-01/02/03, STT-01, PROMPT-01 | 05-02, 05-03 | Befintliga funktioner/projekt verifieras; fysisk acceptans hålls öppen |
| REQ | PERF-01, UI-01 | 05-03 | Aktuella mätningar, teman och fokus; angivna gränser |
| RESEARCH | Luckor 1–2 | 05-01 | Avbrott och sen slutstädning |
| RESEARCH | Luckor 3–4 | 05-02 | Kandidatbygge, version, beviskedja |
| RESEARCH | Skydd och verifieringsgränser | 05-02, 05-03 | Kompatibilitet och verifiering |
| CONTEXT | D-01, D-05 | 05-02, 05-03 | Version, paket, privat källleverans |
| CONTEXT | D-02 | 05-01–03 | Bevarad omfattning och datahantering |
| CONTEXT | D-03, D-04 | 05-03 | Resurser och sann acceptansstatus |
| CONTEXT | D-06 | 05-02, 05-03 | Prosa och UI-regression |

Inga avtalade krav tas bort. Den tekniska leveransen och fysisk acceptans har skilda statusfält.
