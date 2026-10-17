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
- [ ] **EDIT-01**: Trimma, ta bort mittavsnitt och täck bildinnehåll under valda tidsintervall. Export ska spegla redigeringen.
- [ ] **STT-01**: Lokal transkribering efter stopp som standard; live och extern tjänst är aktiva tillval. Svenska och engelska, även blandat.
- [ ] **PROMPT-01**: Visa originaltranskript, separat redigerbart promptförslag och manuellt valda annoterade bilder före kopiering.
- [ ] **SAVE-01**: Spara redigerbara projekt endast på begäran; hantera tillfälliga filer och avbrott utan obegränsad cache.
- [ ] **WEB-01**: Fristående webbversion med inspelning, granskning och export där webbläsaren stöder det. Visa funktioner som saknas.
- [ ] **UI-01**: Tangentbordsstöd samt läsbart ljust och mörkt tema med systemstandard och sparat val.

## Traceability
| Krav | Fas | Status |
|---|---|---|
| WIN-02, CLIP-01, PERF-01 | 1 | Tekniskt verifierat i Windows-grund 0.1 |
| WIN-01, CAP-01, CAP-02, CLIP-02, UI-01 | 1 | Implementerat och internt provat; fysisk användaracceptans återstår |
| REC-01, REC-02, REC-03, EDIT-01, SAVE-01 | 2 | Planerad |
| STT-01, PROMPT-01 | 3 | Planerad |
| WEB-01 | 4 | Planerad |

Ingen full produktacceptans är ännu genomförd. En intern urklippskontroll bevisar inte inklistring i Claude/Codex.
