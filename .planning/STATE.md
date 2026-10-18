# State

Fas: 4 av 4. Fristående webbversion 0.4 och Impeccable-UI är tekniskt verifierade och paketerade. Full fas- och produktacceptans: human_needed.

Status 2026-10-18: 18 enhetstester av paketidentisk kod och 11 fullständiga webbläsarprov passerade mot extraherat webbpaket i Chromium 151.0.7922.34. Paketets källcommit c8835877c45b8e4f9b27bb4db3dba00c298c4f85, ZIP SHA-256 A662E0A52F5E3F47AFA0C468B37DE4F245F746BBA022AC658933580DC1CE4F6E. Start, återanvändning och stopp av paketets egna server passerade. Källkod publiceras enbart i det privata sp1e/screenprompt; Git-push och remote-identitet kontrolleras separat vid leverans. Ingen publik webbdrift ingår.

UI: stor granskare, kontaktark och separat promptfält, mobil arbetsordning, ljust/mörkt/systemtema med sparat val, native bilddialog med separat scroll och synlig sparrad. Impeccable-fynden är korrigerade; slutligt ship gäller de fem bedömda korrigeringarna. DESIGN.md och .impeccable/design.json beskriver det byggda systemet.

Resurser: egen browser före 0.0000 % CPU, 410.21 MiB WS och 84.87 MiB Private Bytes; efter tre cykler 0.0000 %, 1010.70 / 119.35 MiB. Server separat 0.0000 %, 72.95 / 58.81 MiB. Alla vilofönster använder 15 s uppvärmning och minst 60 s faktisk mätning, utan tvingad GC. WS kan dubbelräkna delade sidor. Renderer-heap är separat; inga egna medieloopar eller ljudkontexter är kvar efter cykler. Hela browserns RAM når inte Windows-tray-appens 100 MB-mål.

Windows 0.3 är oförändrad och tidigare installerad. Dess 150 kontroller, 36 manifestmatchade filer, tray/autostart och egna vilomätningar redovisas i docs/VERIFIERING-FAS-3.md. Fas 2:s verkliga mål, enheter/synk, DPI, liveritning, ny inloggning och mottagarinklistrning kvarstår. Fas 3:s svenska/blandade tal, verklig ljud-/liveinspelning och externa leverantör kvarstår. Webbproven godkänner inte dessa.

Nästa säkra steg är användarproven i 04-HUMAN-UAT.md med verkliga källor och Claude/Codex. Webbens transkribering, Windows filurklipp och Windowsprojekt ingår inte; se docs/WEBBVERSION.md. Inga personliga medier, transkript eller modellvikter ingår i Git.
