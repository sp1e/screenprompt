---
phase: 05-version-1-0-och-slutverifiering
status: human_needed
technical_status: passed
---

# Verifiering av fas 5

Windows 1.0.0 och webb 1.0.0-web är lokalt paketerade och tekniskt verifierade. Produktcommit: b0bb9be33a2fe3077dc85431fc64f65dd650d4e0. Fysisk användaracceptans: **human_needed**, enligt Simons uttryckliga val att leverera med handproven kvar. Befintlig Windows 0.3-installation och autostart har inte ersatts.

| Krav i fasplanen | Belägg | Status |
|---|---|---|
| Avbrytbar webbimport/export och sen städning | 53 enhetsprov, 18 browserprov inklusive sex hållna API-steg, OPFS-lås och ny export | Passed |
| Exportens bild/ljud/tidslinje | Avkodade paketexporter; oförändrade toleranser | Passed |
| Ren källa och paketidentitet | Gemensam produktcommit, 36 Windowsfiler och 14 webbfiler med SHA-256, release-binding.json | Passed |
| Native regression | 150 kontroller från explicit angivna slutrapporter, inga skips | Passed efter omprov |
| Resurslivslängd och vila | Aktuella Windowsmätningar, femminuters webbprov och tre cykler, noll kvarvarande observerade appresurser | Passed inom angiven metod |
| Teman och tangentbord | Automatiska system/fokus/mobilprov, visuell granskning av ljust och mörkt paket | Passed |
| Fysisk användaracceptans | 05-HUMAN-UAT.md; uppskjuten enligt användarens val | Human needed |

Första nativepaketkörningen gav 149/150. Långa provsökvägar är en möjlig orsak till motorfelet. Tre omprov nådde tvåminutersgränsen; datorns höga belastning är en möjlig, inte fastställd, förklaring. Därefter passerade två kärnomprov med oförändrade produktfiler och tidsgränser. Slutantalet använder t/core.json och övriga fem sviter från native-package/. Misslyckade kvitton sparas och redovisas i slutrapporten.

Windows i färsk vila: 0 % CPU, 48,61 MiB working set och 11,20 MiB privata byte. Efter två slutförda och en avbruten transkribering: 0.0008 % CPU, 79.8 MiB working set och 25.08 MiB privata byte. Båda viloproven klarade målen utan tvingad GC. Chromium mäts separat och omfattas inte av Windows 100 MB-mål. Åtta registrerade webbtestprocesser kontrollerades avslutade.

Oberoende slutgranskning av produktdiffen fann ingen konkret kodblocker. Tidigare röda nativekvitton var då en öppen verifieringspunkt; huvudagenten kompletterade därefter med de två gröna omproven och aktuellt eftertranskriptionsprov. Rapporten redovisar denna ordning och påstår inte att granskaren körde de senare testen.

Inga riktiga skärmkällor, mikrofoner, mottagarappar eller externa leverantörer har provats av denna slutverifiering. Detaljer: docs/VERIFIERING-1.0.md.
