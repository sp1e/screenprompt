# Requirements: ScreenPrompt

Definierade: 2026-10-17. Avtalade krav från intervjun.

## v1 Requirements
- [ ] **WIN-01**: Windows-appen startar i lätt bakgrundsläge, har en instans och kortkommandon med konflikthantering.
- [x] **WIN-02**: Autostart kan aktiveras och avaktiveras för aktuell användare.
- [ ] **CAP-01**: Ta fristående skärmbild av valt område och kopiera den utan spara-dialog.
- [ ] **CAP-02**: Rita frihand, ringa in och komplettera skärmbilder med Lightshot som förebild.
- [x] **CLIP-01**: Kopierad bild innehåller granskade markeringar och övertäckningar.
- [ ] **CLIP-02**: Kopiera text och verklig videofil separat. Videofilen överlever stängd granskningsvy. Inklistring måste verifieras separat per mottagare.
- [x] **PERF-01**: Mät CPU och RAM för hela egna processträdet. Mål i vila: CPU <0,5 %, RAM <100 MB. Redovisa mätmetod.
- [ ] **REC-01**: Spela in område, valt fönster eller vald skärm, normalt 30 sekunder till 5 minuter.
- [ ] **REC-02**: Mikrofon och datorljud på som standard med separata reglage. Välj ljudkällor för transkribering per inspelning.
- [ ] **REC-03**: Rita under inspelningen och ta manuella skärmbilder med knapp/kortkommando. Hämta även valfri videobild vid granskning.
- [x] **EDIT-01**: Trimma, ta bort mittavsnitt och täck bildinnehåll under valda tidsintervall. Export ska spegla redigeringen.
- [ ] **STT-01**: Lokal transkribering efter stopp som standard; live och extern tjänst är aktiva tillval. Svenska och engelska, även blandat.
- [x] **PROMPT-01**: Visa originaltranskript, separat redigerbart promptförslag och manuellt valda annoterade bilder före kopiering.
- [x] **SAVE-01**: Spara redigerbara projekt endast på begäran; hantera tillfälliga filer och avbrott utan obegränsad cache.
- [x] **WEB-01**: Fristående webbversion med inspelning, granskning och export där webbläsaren stöder det. Visa funktioner som saknas.
- [ ] **UI-01**: Tangentbordsstöd samt läsbart ljust och mörkt tema med systemstandard och sparat val.

## Traceability
| Krav | Fas | Status |
|---|---|---|
| WIN-02, CLIP-01 | 1–2 | Tekniskt verifierat och regressionstestat i 0.2; mottagar-/inloggningsprov separat |
| PERF-01 | 1–3 | Hela observerade egna processträdet klarade båda vilomålen även efter transkribering; aktiv inspelning/export/transkribering redovisas separat |
| WIN-01, CAP-01, CAP-02, CLIP-02, UI-01 | 1–2 | Implementerat och internt provat; båda teman granskade och FileDrop beständigt, fysisk användaracceptans återstår |
| REC-01 | 2 | Implementerat; femminutersprov av eget fönster passerade med ljud av. Faktiska område/skärm/DPI återstår |
| REC-02 | 2 | Implementerat med separata ljudfiler och transkriberingsval som metadata; konstruerade PCM-/mixprov passerade. Faktiska ljudenheter och synk återstår |
| REC-03 | 2 | Implementerat; ritlager, bilduttag och exportpixlar internt provade. Live-overlay och manuella bilder i faktisk miljö återstår |
| EDIT-01 | 2 | Tekniskt verifierat med dekodade pixlar/ljud, VFR, klippordning, längd och längre redigerad export |
| SAVE-01 | 2 | Tekniskt verifierat: portabel projektrundresa, validering, avbrott och cacheägarskap. 5 GiB är en mjuk gräns som skyddar aktiva sessioner |
| STT-01 | 3 | Lokal kärna, riktig engelsk CLI och syntetisk livetext tekniskt verifierade. Extern adapter provad med lokal transport. Svenska/blandat tal, verklig ljud-/liveinspelning och egen leverantör kvarstår; kravet hålls öppet |
| PROMPT-01 | 3 | Tekniskt verifierat: skrivskyddat original, separat eget utkast, avsiktligt bildurval/ordning, format 2 och beständigt kombinerat urklipp. Faktisk mottagarinklistrning återstår under CLIP-02/UI-01 |
| WEB-01 | 4 | Tekniskt verifierad fristående webb 0.4: capture/import, granskning, video/PNG/ZIP, gränser och fel. 18 enhetstester + 11 browserprov av extraherat paket. Fysiska enheter och mottagarappar kräver handprov. |

Kryss betyder tekniskt verifierat inom den redovisade omfattningen. Ingen full produktacceptans är ännu genomförd. REC-01/02/03 lämnas öppna tills handproven för faktiska mål, ljud och live-ritning genomförts. En intern urklippskontroll bevisar inte inklistring i Claude/Codex. Se `docs/VERIFIERING-FAS-2.md` och fasens `02-HUMAN-UAT.md`.

Fas 4: webben har separat resursrapport med hela isolerade browserträdet och statisk server. Chromium omfattas inte av Windows-tray-appens verifierade 100 MB-mål. UI-01 och produktens fulla acceptans hålls öppna för användarprov.

## Regression inför 1.0

150 Windowskontroller mot paketets DLL-filer (26 + 29 + 9 + 9 + 51 + 26), 53 webbenhetstester och 18 browserprov mot extraherad webb. Separata prov för start/återanvändning/stopp, femminutersinspelning och tre resurscykler passerade. Ljust och mörkt tema granskades visuellt; systemval, beständighet, fokus och mobil ordning provades automatiskt. Windows i färsk vila: 0 % CPU, 48,61 MiB working set och 11,20 MiB privata byte. Efter två slutförda och en avbruten transkribering: 0.0008 % CPU, 79.8 MiB working set och 25.08 MiB privata byte. Båda viloproven klarade målen utan tvingad GC. Chromium mäts separat och omfattas inte av Windows 100 MB-mål. Åtta registrerade webbtestprocesser kontrollerades avslutade.

Första nativepaketkörningen gav 149/150. Långa provsökvägar är en möjlig orsak till motorfelet. Tre omprov nådde tvåminutersgränsen; datorns höga belastning är en möjlig, inte fastställd, förklaring. Därefter passerade två kärnomprov med oförändrade produktfiler och tidsgränser. Slutantalet använder t/core.json och övriga fem sviter från native-package/. Misslyckade kvitton sparas och redovisas i slutrapporten.

Kryss och öppna krav ovan behåller sin omfattning. Leverans med handprov kvar är godkänd av Simon, men ersätter inte handprovens acceptans. Aktuella bevis: `docs/VERIFIERING-1.0.md`. Samlad UAT: fas 5:s `05-HUMAN-UAT.md`.
