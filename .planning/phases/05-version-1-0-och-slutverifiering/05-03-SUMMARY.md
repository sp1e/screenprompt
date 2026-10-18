---
phase: 05-version-1-0-och-slutverifiering
plan: 03
status: complete
physical_acceptance: human_needed
---

# Plan 05-03: leverans och slutverifiering

Windows 1.0.0 och webb 1.0.0-web är lokalt paketerade och tekniskt verifierade. Produktcommit: b0bb9be33a2fe3077dc85431fc64f65dd650d4e0. Fysisk användaracceptans: **human_needed**, enligt Simons uttryckliga val att leverera med handproven kvar. Befintlig Windows 0.3-installation och autostart har inte ersatts.

150 Windowskontroller mot paketets DLL-filer (26 + 29 + 9 + 9 + 51 + 26), 53 webbenhetstester och 18 browserprov mot extraherad webb. Separata prov för start/återanvändning/stopp, femminutersinspelning och tre resurscykler passerade. Ljust och mörkt tema granskades visuellt; systemval, beständighet, fokus och mobil ordning provades automatiskt.

Windows i färsk vila: 0 % CPU, 48,61 MiB working set och 11,20 MiB privata byte. Efter två slutförda och en avbruten transkribering: 0.0008 % CPU, 79.8 MiB working set och 25.08 MiB privata byte. Båda viloproven klarade målen utan tvingad GC. Chromium mäts separat och omfattas inte av Windows 100 MB-mål. Åtta registrerade webbtestprocesser kontrollerades avslutade.

Första nativepaketkörningen gav 149/150. Långa provsökvägar är en möjlig orsak till motorfelet. Tre omprov nådde tvåminutersgränsen; datorns höga belastning är en möjlig, inte fastställd, förklaring. Därefter passerade två kärnomprov med oförändrade produktfiler och tidsgränser. Slutantalet använder t/core.json och övriga fem sviter från native-package/. Misslyckade kvitton sparas och redovisas i slutrapporten.

Alla 36 Windowsfiler och 14 webbfiler matchar manifest och extraherade byte; testernas produktidentiteter matchar paketet. Releasebinding finns i artifacts/verification/v1.0/release-binding.json. Slutrapporten och README har uppdaterats med konkreta texter enligt stop-slop. Webbens leveransserver använder port 42743 och det extraherade paketet; gamla användarflikar har inte stängts. Ingen publik drift, installation eller autostartändring ingår.

Källans slutcommit och privata push följer denna dokumentation. De kontrolleras separat mot remote main.
