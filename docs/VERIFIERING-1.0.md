# ScreenPrompt 1.0: teknisk verifiering

Datum: 2026-10-18. Windows 1.0.0 och fristående webb 1.0.0-web är tekniskt verifierade och paketerade lokalt. Simon valde att ta emot versionen med fysiska handprov kvar. Full användaracceptans är **human_needed** enligt [handproven](../.planning/phases/05-version-1-0-och-slutverifiering/05-HUMAN-UAT.md).

## Leverans och identitet

Produktkälla: `b0bb9be33a2fe3077dc85431fc64f65dd650d4e0`. Båda paket skapades från ren källa. Dokumentation kan få en senare commit utan att paketens källidentitet ändras. Befintlig Windows-installation och autostart har inte ersatts.

| Paket | Filer | ZIP SHA-256 |
|---|---:|---|
| ScreenPrompt-1.0.0-win-x64.zip | 36 | `16F9624978E220EC262355F7EF3E373207CF2F295AF0FDFADB40C726AA1328B1` |
| ScreenPrompt-1.0.0-web.zip | 14 + manifest | `3644F4FEFF48BD04EB9184F99BD4FD4AC1B9E8493A386115BF10215C5E3453A8` |

Paketen ligger i `artifacts/packages/`, med extraherade kopior bredvid. Alla arkivposter har standardiserade snedstreck, kontrollerat antal och SHA-256 som matchar de extraherade filerna. Egna Windowsassemblies har produktversion 1.0.0. Modellvikter, personliga medier, transkript och hemligheter ingår inte. Windows-paketet innehåller den låsta lokala motorn och dess licens. Projektformat 1 och 2 är oförändrade.

Paketeringen kräver ren källa, rätt version och för Windows ett hashbundet byggkvitto från samma commit. Den vägrar skriva över tidigare versioners arkiv. Byggning förbereder inte användarens modell eller autostart. Modellen var oförändrad före/efter kandidatbygget.

## Vad som rättades inför 1.0

Webbens import och export kan avbrytas medan ljudstart, cacheöppning, skrivning eller avslut väntar. Sena resultat städas utan att ersätta tidigare video. Disklås hålls tills skrivning och städning har avslutats; RAM-räknare minskas en gång.

De nya återhämtningstesterna hittade dessutom för tidiga bildtidsstämplar i export. Den köade första canvasbilden kunde föregå ljudstarten med ungefär en halv sekund. Bildströmmen skapas nu efter första sökning och uppspelningsstart. Pixel-, ljud- och längdtoleranser är oförändrade. Ursprungliga misslyckade prov finns kvar under `plan01/source-release/` och `plan01/source-release-rerun/`.

## Prov mot levererade filer

| Prov | Resultat |
|---|---|
| Windows | 150/150: kärna 26, media 29, capturekontrakt 9, UI-stängning 9, motor 51, prompt-UI 26 |
| Webbens enhetstester | 53/53 |
| Webbens fulla browserprov | 18/18 mot både källa och extraherat paket |
| Resurser | Ny femminutersinspelning och tre import/bild/export/reset-cykler; alla observerade appresurser frigjorda |
| Start/återanvändning/stopp | Extraherat webbpaket, samma PID vid återstart och identitetskontrollerat stopp |
| UI | Ljust/mörkt visuellt granskat; systemval, sparat explicit val, fokus, mobil ordning och dialog provade |

Webbproven använder syntetiska medier men riktiga MediaRecorder, AudioContext, OPFS och Web Locks. Exportproven avkodar bild/ljud och kontrollerar övertäckning, borttagna avsnitt, ordning och längd. Avbrottsproven jämför tidigare och efterföljande nedladdade bytes, kontrollerar sena filer/lås och kör nya jobb. Nativeproven bevarade och återställde urklippet; inga riktiga mottagarappar användes.

### Tidigare misslyckade körningar

Första extraherade Windowskörningen fick 149/150: livetextens lokala förprov gav ett motorfel. Den längre rapportroten gav CLI-ljudfilen 261 tecken och resultatfilen 267, mot 253/259 i kandidatprovet. Det talar för en sökvägsgräns i den externa motorn, men felorsaken är inte slutligt fastställd. Standardmodellkatalogen ger en längsta jobbsökväg på 193 tecken. Använd en kort datarot; godtyckligt långa sökvägar är inte verifierade.

Tre omprov i kortare kataloger (p, q, r) nådde testets oförändrade tvåminutersgräns under transkribering. Datorn hade samtidigt mycket hög total CPU-belastning. Belastningen är en möjlig förklaring, inte en fastställd felorsak. En separat körning av samma syntetiska ljud genom motorn slutförde transkriberingen på cirka 11 sekunder. Därefter passerade kärnsviten två gånger med paketets oförändrade DLL-filer: s/ med extra testdiagnostik och t/ efter att diagnostiken tagits bort. Båda gav 26/26 utan höjda tidsgränser. Slutantalet använder t/ och de 124 godkända kontrollerna från första paketkörningen. Alla tidigare felkvitton finns kvar. Om ett vanligt transkriptionsjobb fastnar behöver felet undersökas med dess arbetssteg och miljö; omproven bevisar inte att det aldrig kan återkomma.

## Resursmätning

Mätningen summerar CPU-tid för observerade egna processer, dividerat med verklig tid och antal logiska CPU:er. Vila har minst 15 s uppvärmning och 60 s mätning. Ingen tvingad GC används. Windows mål är under 0,5 % CPU och 100 000 000 byte för både working set och privata byte. Målet gäller Windows-appens processträd.

| Windows, extraherat paket | CPU % | Working set MiB | Privata MiB |
|---|---:|---:|---:|
| Ny tray-session | 0.0000 | 48.61 | 11.2 |
| Efter två slutförda och en avbruten transkribering | 0.0008 | 79.8 | 25.08 |

Båda Windows-viloproven klarade målen. Appen håller ingen browser eller AI-modell igång i vila. Mätningen ändrade inte installerad version eller autostart.

| Webb, separat Chromiumträd | CPU % | Working set MiB | Privata MiB |
|---|---:|---:|---:|
| Tom browser | 0.0000 | 234.19 | 73.55 |
| App i vila före | 0.0000 | 280.82 | 85.69 |
| Aktiv 720p-inspelning | 7.1448 | 627.40 | 377.11 |
| Aktiv export, kort prov | 0.7574 | 838.49 | 380.74 |
| Vila efter inspelning och tre cykler | 0.0000 | 874.95 | 137.66 |
| Statisk server separat | 0.0000 | 78.95 | 58.30 |

Webbläsaren kan behålla media-/GPU-buffertar efter avslut. Summerat working set kan dubbelräkna delade sidor. Noll aktiva appresurser bevisar inte att Chromium återlämnat allt minne. Webbens totala processträd påstås inte uppfylla Windows 100 MB-mål. Datorn körde andra program och delar av nativeverifieringen under webbprovet; detta är en mätning av de egna processerna på den aktuella datorn, ingen isolerad jämförande prestandastudie. Automatisk inspelningsgräns: Inspelning · 299.20 s · 1280 × 720 · 5.9 MiB · video/webm;codecs=vp8,opus; status: Videon är klar att granska. Välj en källtid, redigera eller ta en bild.

## Underlag och gränser

Råunderlaget ligger i ignorerade `artifacts/verification/v1.0/`: `release-binding.json`, `t/core.json`, `native-package/`, `web-package/browser-proof.json`, `web-resources/browser-proof.json`, `native-resources/` och `web-start-stop.json`. Hashbindningen kontrollerar alla 36 Windowsfiler och 14 webbfiler samt provens produktidentiteter. Tidigare fasrapporter är historik.

Windows kräver .NET 10 Desktop Runtime, VC++ x64 Runtime, Media Foundation och FFmpeg/FFprobe. Webbens lokala start använder Node.js. Modellen hämtas bara vid aktivt installationsval om den saknas. Webben saknar transkribering, liveritning, Windows filurklipp och redigerbara Windowsprojekt. Videon hålls separat från prompt och valda bilder.

Verkliga skärmkällor/DPI, mikrofon/datorljud/synk, svenska och blandat tal, live/tillvalsleverantör, ny inloggning och Claude/Codex-inklistrning är **återstående handprov**. Ingen offentlig driftsättning eller offentlig release ingår.
