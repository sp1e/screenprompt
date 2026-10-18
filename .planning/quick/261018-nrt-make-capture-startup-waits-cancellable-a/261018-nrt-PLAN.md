---
phase: quick
plan: 261018-nrt
type: execute
wave: 1
depends_on: []
autonomous: true
requirements: [WEB-01, PERF-01]
files_modified:
  - web/tests/capture.test.mjs
  - web/lib/capture.mjs
  - web/tests/synthetic-media.mjs
  - web/tests/browser-proof.mjs
must_haves:
  truths:
    - Avbryt och display-ended under start avslutar startanropet med AbortError medan det väntande API-anropet fortfarande är olöst.
    - Sena resultat lämnar inga aktiva videospelare, ljudspår eller öppna sinks och ger inga ohanterade promise-rejections.
    - Display-ended under aktiv inspelning ger fortfarande en avslutad inspelning med slutpaket.
  artifacts:
    - path: web/tests/capture.test.mjs
      provides: Tidsbegränsade regressioner för fyra väntesteg och sena resultat
    - path: web/lib/capture.mjs
      provides: Avbrytbar start med uttryckligt resursägarskap
    - path: web/tests/browser-proof.mjs
      provides: Syntetiskt browserprov för väntande video/sink och återhämtning
  key_links:
    - from: CaptureSession.cancel/displayEnded
      to: Alla fyra väntesteg före recorder.start
      via: Befintlig cancellation-promise och gemensam AbortError-hantering
    - from: Sena play/createSink-resultat
      to: Resursstädning
      via: Pausa/frigör video respektive abortera sink med hanterade avvisningar
---

<objective>
Stäng luckan i capture-starten: `track.applyConstraints()`, den fristående videons `play()`, `AudioContext.resume()` och `store.createSink()` får inte hålla starten väntande efter avbrott eller avslutad displaykälla. Behåll tekniska kontroller först och använd enbart syntetiska medier.
</objective>

<context>
@AGENTS.md
@.planning/STATE.md
@.planning/PROJECT.md
@.planning/REQUIREMENTS.md
@.planning/phases/04-frist-ende-webbversion-och-helhetsacceptans/04-03-PLAN.md
@web/lib/capture.mjs
@web/tests/capture.test.mjs
@web/tests/synthetic-media.mjs
@web/tests/browser-proof.mjs
</context>

<tasks>

<task type="auto" tdd="true">
  <name>1. Visa vänteluckorna med avgränsade RED-tester</name>
  <files>web/tests/capture.test.mjs</files>
  <behavior>
    - För vart och ett av de fyra väntestegen: explicit cancel och display-ended ger AbortError inom en uttrycklig kort deadline, innan den uppskjutna operationen släpps.
    - Efter avbrott är sessionen idle, display-listenern borttagen och ägda spår stoppade. Destinationens ljudspår stoppas även medan resume fortfarande väntar.
    - Sent lyckad play kan inte återaktivera videon. Sent skapad sink aborteras. Sena avvisningar från operationer och sink.abort hanteras.
  </behavior>
  <action>
    Utöka befintliga fakes med kontrollerade deferred-operationer och återställbara globala mockar. Använd en uttrycklig Promise.race-deadline, exempelvis 200 ms, samt en yttre node:test-timeout. Samla inte bara ett timeoutfel: visa att respektive ny regression misslyckas av vänteluckan i oförändrad produktkod. Varje finally ska först släppa eller avvisa samtliga deferred-operationer, därefter invänta startens fångade resultat och återställa mockarna. Ett misslyckat RED-test får inte lämna testprocessen väntande. Kör och spara RED-kvittot innan capture.mjs ändras.
  </action>
  <verify><automated>rtk node --test web/tests/capture.test.mjs</automated></verify>
  <done>Nya tester visar förväntad RED med namngivna deadline-/ägarskapsfel; befintliga tester behåller sitt utfall och processen avslutas efter städning.</done>
</task>

<task type="auto" tdd="true">
  <name>2. Gör starten avbrytbar och verifiera sen städning i browsern</name>
  <files>web/lib/capture.mjs, web/tests/synthetic-media.mjs, web/tests/browser-proof.mjs</files>
  <action>
    Återanvänd cancellation-signalen för de fyra väntestegen. Bevara felpolicyn för applyConstraints men låt inte dess catch svälja AbortError. Registrera destinationens stream/spår som ägda före await resume så att cancel och finally stoppar dem. Frigör video vid avbrott och igen om en sen play-uppfyllelse kan återstarta den. Äg en skapad sink innan nästa kontroll; abortera en sink som anländer efter avbrott och hantera både operationens och abortens avvisningar. Avbrottet ska återvända utan att vänta på de uppskjutna operationerna.

    Lägg till ett fokuserat browser-check med två delscenarier: väntande detached-video.play och väntande verklig TemporaryStore-sink. Använd befintlig syntetisk harness och lokala återställbara wrappers, inga produkthakar eller verkliga enhetsanrop. Visa att avbrott återställer startkontrollen innan operationen släpps, att sena resultat städas, att recorder inte startar för det avbrutna jobbet och att nästa syntetiska inspelning kan slutföras. Släpp deferred-operationer och återställ wrappers i finally även vid testfel. Låt befintliga browserprov för aktiv display-ended, normalisering, slutpaket och ljudmix kontrollera bevarat beteende.

    Bevara inspelningsloopen och dess cutoff, normalisering, bufferstädning och stop-slop-gränssnittet. Ändra inte export, CSS, UI-text eller beroenden. Huvudagenten äger integration, hela browser-sviten, measure-ui, paket 0.4.3, sammanfattningar/status och privat push. Det oförändrade inspelningsförloppet kräver inget nytt femminutersprov. Fysisk UAT förblir human_needed.
  </action>
  <verify>
    <automated>rtk node --test web/tests/capture.test.mjs</automated>
    <automated>rtk proxy powershell -NoProfile -File scripts/Verify-Web.ps1 -Suite capture</automated>
  </verify>
  <done>Samtliga capture-enhetstester är GREEN. Browser-checket visar återställd start, städade sena video-/sink-resultat och fungerande nästa inspelning. Befintliga captureprov passerar utan verklig skärm-/mikrofonfångst.</done>
</task>

</tasks>

<verification>
Spara RED- och GREEN-kvitton under artifacts/verification/phase4/ i samma projekt. Huvudagentens slutkontroll kör befintlig release-svit och measure-ui samt verifierar de extraherade paketbytena. Skilj enhetsmockar, faktisk browser med syntetiska källor, paketering och fysisk acceptans i rapporteringen.
</verification>

<success_criteria>
Alla fyra startväntor avbryts inom testets deadline; sena resultat städas med hanterade avvisningar. Aktiv display-ended ger fortsatt komplett inspelning. Ingen ny funktion eller ändrad acceptansstatus ingår.
</success_criteria>

<source_audit>
GOAL/REQ: avgränsad livscykellucka inom fas 4, WEB-01/PERF-01. RESEARCH/CONTEXT: befintliga fasbeslut om syntetiska källor, resursstädning och separat human_needed gäller. Båda uppgifterna täcker den aktuella luckan; övrig fasomfattning och slutleverans ägs av huvudagenten.
</source_audit>

<output>
Huvudagenten skriver 261018-nrt-SUMMARY.md med ändringar, RED/GREEN, browserbevis och begränsningar efter genomförandet.
</output>
