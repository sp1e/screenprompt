# ScreenPrompt

Ett personligt verktyg för att visa och förklara uppgifter för Claude Desktop och Codex Desktop. Windows-appen börjar med skärmbilder, annotering och kopiering utan manuell sparning.

**Version 0.1 är Windows-grunden.** Den kan ta områdesskärmbilder, öppna bilder, rita, ringa in, lägga till pilar och text, täcka över innehåll, ångra/göra om och kopiera den färdiga bilden. Text och befintliga videofiler kan kopieras separat. Videoinspelning, videoredigering, transkribering, promptförslag och webbversionen finns i roadmapen och är ännu inte implementerade.

**Användning**

1. Starta `artifacts/release/win-x64/ScreenPrompt.exe`.
2. Välj **Ny skärmbild** eller tryck **Ctrl+Alt+Shift+S**. Dra ett område; Escape avbryter. Lightshots PrintScreen ändras inte.
3. Markera i editorn. Verktyg 1–6 väljer penna, ellips, ruta, pil, text och opak täckning.
4. Tryck **Ctrl+C** och klistra in bilden i mottagaren. **Kopiera som PNG-fil** är ett separat filurklippsalternativ. **Spara PNG** sparar bara när du väljer det.
5. Stäng fönstret för att fortsätta i bakgrunden. Dubbelklicka på ikonen vid Windows-klockan för att öppna appen. Välj **Avsluta** i ikonens meny för att stänga programmet.

Autostart kan ändras i appen eller med `scripts/Install-Startup.ps1`. En andra start öppnar den befintliga instansen. Systemtema är standard; explicit ljust/mörkt val sparas.

**Bygga och verifiera**

Kräver Windows och .NET 10 SDK. Den färdiga appen kräver .NET 10 Desktop Runtime, som finns på den första måldatorn. För videokodarprovet krävs FFmpeg och ffprobe. Produktgrunden har inga NuGet-beroenden utöver Windows/.NET.

Från reporoten:

```powershell
rtk proxy powershell -NoProfile -File scripts/Build.ps1
rtk proxy powershell -NoProfile -File scripts/Verify-Windows.ps1
```

Verifieringen tar drygt två och en halv minut plus byggtid. Den använder syntetiskt innehåll, provar Windows-urklipp och återställer tidigare material när det fortfarande är säkert. Om urklippet ändras av användaren avstår den från fortsatt ändring och återställning. Gränssnittet renderas dolt med syntetiska bilder i båda teman. Verkligt regionval provas separat av användaren.

Prestandamålen är CPU under 0,5 procent och RAM under 100 MB i vila, inklusive observerade egna hjälpprocesser. Mätningen använder 15 sekunders uppvärmning och 60 prov under cirka en minut; både Working Set och Private Bytes redovisas. Den upprepas efter tolv editorcykler. Under aktiv bildredigering gäller andra arbetsmängder; inspelningsprestanda är ännu inte mätt.

**Arbetsdata**

Standardplatsen är den godkända Codex OUTPUTS-mappen, under `ScreenPrompt/artifacts/user-data`. Den ligger i användarens befintliga OneDrive-skrivbordsmapp; eventuell synkning styrs av OneDrive-inställningarna. Miljövariabeln `SCREENPROMPT_DATA_ROOT` kan ange en annan datamapp.

En kopierad fil får en egen tillfällig kopia som behålls när editorn eller programmet stängs. Filer äldre än sju dagar städas vid start eller kopiering; filer som urklippet fortfarande hänvisar till undantas. Ingen bild kopieras med det oredigerade originalet som reservformat. Projektbibliotek och sparbara redigeringsprojekt kommer i senare fas.

**Verifieringsgränser**

Interna urklippskontroller bevisar inte faktisk inklistring i Claude eller Codex. Videofiler är bara avsedda för mottagare som stöder dem. Fysiskt regionval, bildkvalitet vid blandad DPI och autostart efter ny Windows-inloggning behöver provas på datorn. Ett syntetiskt hårdvarukodarprov är inte bevis för en fungerande skärm-/ljudinspelare.

Krav och fortsatt arbete finns i `.planning/PROJECT.md`, `REQUIREMENTS.md`, `ROADMAP.md` och `STATE.md`. Mätdata och gränssnittsbilder genereras i `artifacts/verification/` och spåras inte i Git.
