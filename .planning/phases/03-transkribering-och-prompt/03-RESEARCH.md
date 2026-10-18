# Fas 3: transkribering och prompt

Undersökt 2026-10-17. Säkerhet i motorval/API: HIGH. Taligenkänning på syntetisk engelska: HIGH inom provets omfattning. Svenskt och blandat verkligt tal: ej verifierat.

<user_constraints>
## User Constraints (from CONTEXT.md)

### Beslut från kravbilden

- Windows Forms fortsätter vara huvudprogrammet. Lokal efterstopp-transkribering är standard. Ingen AI-modell eller transkriberingsmotor hålls laddad i tray-vila.
- Svenska och engelska ska fungera utan automatisk översättning av originalet; blandat språk får redovisade kvalitetsgränser och handprov.
- Originaltranskriptet visas separat och skrivs inte över när användaren ändrar promptförslaget. Prompten och bildurvalet granskas före kopiering. Ingen automatisk sändning eller styrning av Claude/Codex.
- Transkriberingskällorna väljs oberoende av videoexportens ljudmix, utifrån mikrofon-/datorljudsvalen från fas 2. Den faktiska använda ljudkällan visas. En saknad sidofil får inte tyst ge mer ljud än användaren valt.
- Text och valda utplattade bilder är AI-underlaget. Videon fortsätter redigeras och kopieras separat. Urklippsfiler ska överleva stängd granskning/avslutad app.
- Valbar live-transkribering och extern tjänst ingår som aktiva tillval i kravbilden. De får inte vara standard eller tyst reserv vid lokalt fel. Om tillval saknar verifierad implementation ska fasstatus och STT-01 hållas öppna för dem.
- Projekt sparas endast på begäran. Transkript, separat prompt och bildurval ska kunna följa med ett portabelt projekt; äldre 0.2-projekt ska fortfarande kunna öppnas.

### Prestanda och verifiering

Undersök en liten flerspråkig whisper.cpp-modell och separat begränsad CPU-process. Lås versioner, SHA-256 och licenser för motor/modell; inga modellvikter eller personligt material får hamna i git. En första modellinstallation ska ha begriplig storleks-/nätverksstatus, avbryt och integritetskontroll. Själva lokala transkriberingen får inte skicka ljud eller kräva nätverk.

Automatiska röstprov använder lokalt syntetiserat testtal och tystnad, aldrig användarmikrofon eller generell loopback. Prova verklig motor, svenska/engelska där lokalt testtal finns, källval, tystnad, avbrott, processfrigöring, oförändrat originaltranskript, promptredigering, portabel projektrundresa och beständigt urklipp. Håll gränsen mot fysisk acceptans.

Mät aktiv transkribering separat med modell, trådar, ljudlängd, CPU och Working Set/Private Bytes. Mät hela egna processträdets vila före och efter flera jobb: minst 15 sekunders uppvärmning och 60 mätpunkter, CPU under 0,5 procent och både Working Set/Private Bytes under 100 000 000 byte. Ingen tvingad GC eller minnestrimning.

Bygg 0.3 till en ny kandidatplats. Den verifierade 0.2-installationen ska förbli användbar under arbetet. Uppdatering sker först efter tekniska kontroller; föregående version bevaras. Inga förändringar i det äldre sp1e-projektet.
</user_constraints>

## Summary

Använd den officiella Windows x64 CPU-versionen av whisper.cpp **v1.9.2**, den flerspråkiga **base-q5_1** och en kortlivad process med två beräkningstrådar. Kör greedy-avkodning som resurssnål standard. Alla fyra engelska prov gav exakt förväntad text efter trimning. Greedy minskade högsta observerade Working Set från 225 till 176 MB; aktivt privat minne var fortfarande cirka 690 MB. Detta är ett aktivt jobb, inte ett uppmätt vilotillstånd. [VERIFIED: `artifacts/verification/phase3-research/runtime-results*.json`, `transcript-comparisons.json`]

Senaste stabila källtaggen var v1.9.5 men hade inga binärtillgångar; den hänvisade till b5454 som GitHub märker `prerelease=true`. v1.9.2 hade ett faktiskt Windows CPU-paket och `prerelease=false`. Lås därför v1.9.2 i denna implementation och uppdatera först genom ett separat verifierat beroendebyte. [VERIFIED: `github-release.json`, `github-releases.json`, `github-v1.9.2.json`; [release-API](https://api.github.com/repos/ggml-org/whisper.cpp/releases/tags/v1.9.2)]

## Architectural Responsibility Map

| Förmåga | Ägare | Ansvar |
|---|---|---|
| Ljudkälla och klippt tidslinje | Media | Skapa 16 kHz mono PCM från enbart valda sidofiler och behållna tidsintervall |
| Modellinstallation | Transcription | Hämta explicit begärd modell, visa byte/progress, avbryt, kontrollera hash, publicera fil atomiskt |
| Lokal STT | Transcription | Starta/begränsa/avsluta CLI, läs JSON, returnera oföränderligt resultat och status |
| Prompt och bildurval | Windows-granskning | Separat redigerbar prompt, manuell bildmarkering, förhandsvisning och explicit kopiering |
| Portabelt projekt | Befintligt projektformat | Spara transkript, prompt och urval vid användarens sparval; läs äldre projekt |

Tabellen anger föreslagna implementationansvar, inte färdig produktkod.

## Standard Stack

| Del | Låsning | Storlek | SHA-256 |
|---|---|---:|---|
| Windows CPU ZIP | whisper.cpp v1.9.2; commit `306c88f4d1286aec1bf96e544632897886af5501` | 8 194 445 byte | `49dcc16de826f20bd53d44f947a1ae49dfa81f86cad67a64d80820cb192d674a` |
| Modell | `ggml-base-q5_1.bin`; HF revision `5359861c739e955e79d9a303bcbc70fb988958b1` | 59 707 625 byte | `422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898` |
| CLI i ZIP | `Release/whisper-cli.exe` | 479 232 byte | `95e3c0b0e778ad9499eb0125f97c1dcf437dd9eb4ea77050b043574f93c2631d` |

ZIP-hash matchade GitHubs tillgångsdigest; modellhash matchade HF:s LFS SHA-256. CLI-hashen är lokalt beräknad efter verifierad ZIP-extraktion. [VERIFIED: `download-manifest.json`, `runtime-files-manifest.json`, [GitHub API](https://api.github.com/repos/ggml-org/whisper.cpp/releases/tags/v1.9.2), [HF API](https://huggingface.co/api/models/ggerganov/whisper.cpp?blobs=true)]

Låsta nedladdningar:

- [Officiellt CPU-paket](https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.2/whisper-bin-x64.zip).
- [Flerspråkig kvantiserad base-modell](https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-base-q5_1.bin).

Motorn och modellen har MIT-licens. Behåll fullständiga licenstexter för ggml-författarna respektive OpenAI i distributionen. Modellkortet anger MIT och att modellerna konverterats från OpenAI Whisper. [CITED: [motorlicens](https://github.com/ggml-org/whisper.cpp/blob/v1.9.2/LICENSE), [modellkort](https://huggingface.co/ggerganov/whisper.cpp/blob/5359861c739e955e79d9a303bcbc70fb988958b1/README.md), [OpenAI-licens](https://github.com/openai/whisper/blob/main/LICENSE)]

## Environment Availability

| Beroende | Aktuellt resultat |
|---|---|
| whisper-cli CPU | Nedladdad, hashkontrollerad och verkligt körd; `--version` visar 1.9.2 |
| Flerspråkig base-q5_1 | Nedladdad och hashkontrollerad; JSON rapporterar `model.multilingual=true` |
| System.Speech | Hazel en-GB, David en-US och Zira en-US finns; ingen svensk skrivbordsröst hittades |
| Svenskt och blandat testtal | Kräver handprov eller senare uttryckligt godkänt lokalt genererat tal; inget kvalitetsgodkännande här |

[VERIFIED: `cli-version.txt`, `transcript-comparisons.json`, lokalt `GetInstalledVoices()`-prov 2026-10-17]

Lokala beroenden finns i `artifacts/dependencies/whisper.cpp-v1.9.2/Release/` och `artifacts/dependencies/models/ggml-base-q5_1.bin`. Behåll CLI:ns syskon-DLL:er; CPU-backend väljs dynamiskt. På denna dator laddades `ggml-cpu-cascadelake.dll`. Full filmanifest finns i bevismappen. [VERIFIED: `runtime-files-manifest.json`, `english-auto-greedy.stderr.txt`]

## Architecture Patterns

Använd `ProcessStartInfo` med `UseShellExecute=false`, dold process och `ArgumentList`; töm stdout/stderr parallellt. Sätt `BelowNormal`, `OMP_NUM_THREADS=2` och `OPENBLAS_NUM_THREADS=2`, kör högst ett jobb åt gången och invänta processavslut efter avbrott. Ladda inte DLL:erna i WinForms-processen. Detta är rekommenderat kontrakt, och det fristående provet använde motsvarande begränsningar. [VERIFIED: `prove-whisper.ps1`]

Hämta modell till `.partial` med strömmad kopiering och avbrytning. Visa kända 59,7 MB före start och faktiska byte under hämtning; förlita dig inte enbart på `Content-Length` efter HF/CDN-omdirigering. Verifiera både storlek och låst SHA-256 före atomiskt namnbyte. Hashfel, nätfel eller avbrott får inte markera modellen som installerad. Lägg användarinstallerad modell i appens användarcache, inte i projektfilen eller git. Detta är rekommenderad installationdesign.

## Code Examples

Verifierad argumentföljd, med greedy-tillägg från resursprovet:

```text
whisper-cli.exe -m MODEL -f AUDIO.wav -l auto -t 2 -p 1 -ng -bs 1 -bo 1 -ojf -of OUTPUTBASE
```

`-l` måste anges: CLI:s standard är engelska. Tillåt `auto`, `sv` och `en`; utelämna `-tr` så att `translate=false` behålls. `-ng` stänger av GPU. `-t 2` begränsar beräkningstrådar, `-p 1` undviker parallell uppdelning, och `-bs 1 -bo 1` väljer greedy. `-ojf` skriver `OUTPUTBASE.json`; stdout är inte JSON. [VERIFIED: `cli-help.txt`, `upstream-cli-v1.9.2.cpp`, [pinnad CLI-källa](https://github.com/ggml-org/whisper.cpp/blob/v1.9.2/examples/cli/cli.cpp)]

```json
{
  "params": { "language": "auto", "translate": false },
  "result": { "language": "en" },
  "transcription": [
    { "offsets": { "from": 0, "to": 3040 }, "text": " This is a local test recording." }
  ]
}
```

Exemplet visar ett urval av faktiska fält. `offsets` anges i millisekunder. `-ojf` lägger till tokenmetadata, men CLI-JSON exponerar ingen segmentsannolikhet för `no_speech`. Segmentens text sammanfogas i ordning; behåll originaltexten separat från promptredigering. [VERIFIED: `english-auto.json`, CLI-källans `output_json`]

## Common Pitfalls

- `auto` identifierar språk en gång före avkodningen och ger ingen verifierad fortlöpande språkväxling. Svenska/engelska i samma tal kan därför behöva språkval och manuell rättning. Modellen är flerspråkig, men det bevisar inte kvalitet på svensk eller blandad diktamen. [VERIFIED: [pinnad motorkälla](https://github.com/ggml-org/whisper.cpp/blob/v1.9.2/src/whisper.cpp), språkdetektion kring rad 6832; `transcript-comparisons.json`]
- Tio sekunder digital tystnad gav ett segment med ` [BLANK_AUDIO]`, både med beam och greedy. Behandla ett sådant rent sentinelresultat som inget tal. Ett prov för exakt digital tystnad kan undvika motorstart. Använd inte detta som bevis att lågmält tal eller bakgrundsljud säkert kan sorteras bort. [VERIFIED: `silence-auto.json`, `silence-auto-greedy.json`]
- `--no-speech-thold` har standard 0,6; motorn kombinerar tröskeln med loggsannolikhet. Det är ingen garanti mot påhittad text. OpenAI beskriver hallucinationer och upprepningar i modellkortet. [VERIFIED: motorkällans `is_no_speech`; CITED: [officiellt modellkort](https://github.com/openai/whisper/blob/main/model-card.md)]
- Två beräkningstrådar gav fem observerade OS-trådar och cirka två kärnors CPU-tid. Rapportera faktisk process-CPU och maskinandel; hävda inte att processen har exakt två trådar. [VERIFIED: `runtime-results*.json` och CSV-prover]
- `whisper-stream` öppnar egen mikrofon via SDL2 och kör kontinuerligt. Den uppfyller inte direkt projektets val av redan inspelade mikrofon-/datorljudssidor. Prova inte den mot användarens mikrofon. [CITED: [officiell stream-dokumentation](https://github.com/ggml-org/whisper.cpp/blob/v1.9.2/examples/stream/README.md)]
- En livevariant som tar slutna PCM-snapshotar ur valda växande sidofiler är en möjlig separat implementation, men delad filläsning, WAV-huvuden, överlapp/dubbletter, samtidiga CPU-kostnader och slutlig omtranskribering är inte verifierade här. Extern tjänst saknar verifierad leverantör/integration. Behåll båda som synliga uttryckliga tillval med ärlig tillgänglighetsstatus och STT-01 öppet tills de har verifierats. [VERIFIED: avgränsningen i detta forskningsprov; rekommenderad planering]

## Don't Hand-Roll

Använd whisper.cpp för ASR och befintlig mediemotor för ljudrendering. Bygg inte en egen igenkänningsmotor, generisk synonymstädning av originaltranskript eller algoritm som gissar saknade ljudkällor. Skapa promptförslaget separat och behåll källtranskriptet som data. Detta är rekommenderad ansvarsfördelning enligt fasens låsta krav.

## Validation Architecture

Projektet har egna `*.Verification`-körprogram under `tests/`; fas 3 bör lägga till ett separat kontrakts-/integrationsprov i samma form. [VERIFIED: lokal kataloginventering]

| Kontroll | Nödvändigt bevis |
|---|---|
| STT-källval | Konstrukterade separata ljudsidor och bortklippt mittdel; dekoda färdig STT-WAV och verifiera endast valda källor/tider |
| Modellinstallation | Giltig/korrupt/ofullständig hämtning, avbrott och återförsök; ingen installerad flagga före hashkontroll |
| Riktig lokal motor | Syntetiskt engelskt tal och digital tystnad, auto/en, avbrott, process borta efter exit |
| PROMPT-01 | Ursprungligt resultat oförändrat efter promptredigering; enbart manuellt valda utplattade bilder i kopieringsunderlaget |
| SAVE-01 | Ny portabel rundresa och öppning av gammalt 0.2-projekt |
| PERF-01 | Nytt helt processträd före/efter flera jobb: 15 s uppvärmning + 60 mätpunkter, CPU/WS/private enligt CONTEXT |
| Handprov | Svenskt/blandat naturligt tal, faktiska ljudenheter och inklistring i Claude/Codex; användaracceptans separat |

Wave 0: nytt transkriberingsprov, kontrollerbar modellhämtare, JSON-fixtur från verklig CLI och syntetiska PCM-fixturer. Forskningsproven nedan ersätter inte appintegration eller nya viloprov.

## Faktiskt resursprov

System.Speech/Hazel producerade 14,045 sekunder 16 kHz mono PCM. CPU-procent = processens CPU-sekunder / väggtid / 16 logiska processorer × 100. Sampling var cirka 50 ms; topparna avser observerat Working Set och Private Bytes. Ingen GC eller trimning användes. [VERIFIED: `prove-whisper.ps1`, `runtime-results*.json`]

| Fall | Väggtid | CPU-tid | Maskin-CPU | Högsta WS | Högsta private |
|---|---:|---:|---:|---:|---:|
| Engelska auto, beam 5 | 5,594 s | 10,906 s | 12,18 % | 225 058 816 B | 737 517 568 B |
| Engelska en, beam 5 | 3,395 s | 6,516 s | 12,00 % | 225 517 568 B | 737 918 976 B |
| Engelska auto, greedy | 4,424 s | 8,547 s | 12,08 % | 176 345 088 B | 690 290 688 B |
| Engelska en, greedy | 3,180 s | 5,469 s | 10,75 % | 176 242 688 B | 690 278 400 B |
| Tystnad 10 s, greedy | 4,070 s | 7,703 s | 11,83 % | 175 636 480 B | 689 647 616 B |

Alla fulla jobb avslutades med kod 0. Alla engelska resultat matchade den syntetiserade texten exakt efter trimning. Avbrottsprovet dödade den egna processen efter cirka 250 ms och hade avslutats efter 268 ms; PID fanns inte efter exit. Inga modellprocesser lämnades igång av provskriptet. Greedy har endast denna begränsade kvalitetsverifiering; bedöm svenskt/blandat naturligt tal separat. [VERIFIED: `runtime-results.json`, `runtime-results-greedy.json`, `transcript-comparisons.json`]

Samtliga råbevis, syntetiskt ljud och licenskopior finns i `artifacts/verification/phase3-research/`. Inga användarljud har fångats eller laddats upp. Produktkod, installation 0.2, andra planfiler och git har inte ändrats av forskningsuppdraget. [VERIFIED: utförda forskningsåtgärder]
