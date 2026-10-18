---
phase: 03-transkribering-och-prompt
plan: 01
status: implementation-complete
technical_core_checks: passed
acceptance: human_needed
phase_status: open
requirements: [STT-01, PROMPT-01, REC-02, SAVE-01, CLIP-01, CLIP-02, PERF-01, UI-01]
completed: 2026-10-18
---

# Genomfört

Windows 0.3 tillför lokal efterstopp-transkribering med fast whisper.cpp/base-q5_1, separat redigerbart promptutkast och manuellt bildurval. Transkribering följer aktuell behållen tidslinje och egna ljudval. Originalet är skrivskyddat; eget utkast och bilder ändrar det inte. Format 2 sparar arbetsytan på begäran och öppnar äldre format 1.

Lokal livetext är ett aktivt tillval med en bit åt gången och synlig upplysning vid hopp över äldre förhandsbitar. Extern transkribering kräver egen HTTPS-konfiguration, skyddad nyckel och nytt godkännande per jobb. Ingen molnreserv eller automatisk sändning till mottagarappar finns. Videon förblir separat.

150 kontroller passerade mot kandidatens exakta DLL-filer: 26 Windows/integration, 29 media, 9 capture/PCM, 9 stängning, 51 motor/protokoll och 26 prompt-UI. Faktisk lokal CLI, avbrott, timeout, värdkrasch, källa/tidslinje, portabelt projekt, granskade bildpixlar och beständigt kombinerat urklipp ingår. Båda teman granskades; DPI-oberoende bildkopiering och läsbar inaktiv godkännandetext rättades.

Ren tray: 0,0000 % CPU, högst 46,14 MiB Working Set och 10,62 MiB Private Bytes. Efter tre transkriptionscykler: 0,0029 %, 83,68 respektive 29,21 MiB. Båda proven använder 15 s uppvärmning och 60 s mätning, inga tvingade minnesåtgärder, och klarar båda minnesmåtten under 100 000 000 byte. Aktivt filprov: cirka 23,07 s, 1,84 % observerad CPU, 245,14 MiB Working Set och 680,53 MiB Private Bytes. Aktivt minne och vilominne har olika omfattning.

Produktrevision: `3a29f3e`. Exakta hashvärden, metoder och lokala råunderlag finns i `docs/VERIFIERING-FAS-3.md`. Paket-/leveransmanifest binder samma byte till ZIP och installation. Senare dokumentations- och testcommit ändrar inte produktkoden.

Version 0.3.0 är installerad och kör i en tray-instans. Samtliga 36 leveransfiler matchar ZIP-manifestet. Autostart registrerades och extra start avslutades med kod 0; verklig ny inloggning återstår. Tidigare 0.2-installation bevaras i den redovisade återgångskatalogen.

# Återstående

Fas 3 hålls öppen med `human_needed`. Svenska, naturligt blandat tal, verkliga ljudenheter/synk och livetext under faktisk inspelning, verklig vald extern leverantör och Claude/Codex-inklistrning är inte godkända genom de syntetiska proven. STT-01 förblir öppet; PROMPT-01 är tekniskt verifierat. Tidigare handprov från fas 2 kvarstår. Fas 4 har inte påbörjats.
