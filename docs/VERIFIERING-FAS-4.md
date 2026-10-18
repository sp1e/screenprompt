# ScreenPrompt: teknisk verifiering av fas 4

Datum: 2026-10-18. Omfattning: fristående webbversion 0.4 och dess Impeccable-gränssnitt. Windows 0.3 har inte byggts om eller installerats om i denna fas.

## Funktion och gränser

Webbappen använder native getDisplayMedia, MediaRecorder, canvas och AudioContext. Den har inga runtime-paket, externa typsnitt, modeller eller WASM-videomotorer. En statisk Node-server lyssnar bara på 127.0.0.1 och serverar tio tillåtna produktfiler. CSP förbjuder utgående anslutningar. Servern behöver inte Windows-appen eller dess FFmpeg-installation; utvecklingsproven använder FFmpeg/ffprobe separat.

Inspelning begränsas till fem minuter med marginal för slutpaket. Import begränsas till 128 MiB, fem minuter och 3840 × 2160. Granskning och export använder samma källtid och ogenomskinliga svarta övertäckningar. Export går i realtid, upp till 720p/20 fps, med en liten säkerhetsmarginal vid klippgränser. Ingen export använder originalet som reserv vid fel.

Appen blandar faktiskt tillgänglig mikrofon och datorljud utan att ansluta ljudvägen till högtalarna. Den redovisar saknade spår. Bildverktygen omfattar penna, ellips, rektangel, pil, text och svart övertäckning. Promptpaketet innehåller aktuellt utkast och enbart valda, utplattade PNG-bilder. Videon lämnas separat.

Webben har manuell text, ingen transkribering. Windows filurklipp, områdesväljare, ritning under inspelning och redigerbara Windowsprojekt ingår inte i webbleveransen. Gränserna visas i gränssnittet och guiden.

## Maskinella belägg

- 18 node:test-kontroller för tidsintervall, renderade pixlar, prompt/ZIP, FIFO, delade bytebudgetar, OPFS-fel, fliklås, servergränser och sena medieströmmar efter avbrott.
- 11 fullständiga webbläsarprov med Chromium 151.0.7922.34: capture/import, faktisk native kodning och avkodning, ljudmix, redigerad fil, samtliga bildverktyg, PNG/ZIP, aktuellt utkast, urklippsnekande, OPFS mellan flikar, RAM-reserv, formatfel, avbrott, teman och tangentbord.
- Redigerat prov behåller rött och blått segment och tar bort det gröna mittsegmentet. Avkodade bildrutor kontrollerar ordning och svarta masker; frekvensanalys kontrollerar behållna toner och borttagen mittenton. Tolerans för målfilens längd: ±0,45 s runt 3 s.
- Automatisk femminutersgräns gav en granskningsbar inspelning på 299,40 s, 1280 × 720 och 11,2 MiB. Detta separata inspelningsprov binder capture-, media- och lagringsmotorns hashvärden; senare export- och UI-ändringar verifieras separat.
- Tre import/bild/export/rensa-cykler kontrollerar att objektlänkar, renderloopar, intervall och öppna AudioContext är noll efter varje cykel. Inga verkliga skärmar eller mikrofoner öppnas av proven.

Det första längre resursprovet på det nya UI:t fångade en alltför strikt exportgräns enligt väggklockan. Exporten följer nu avkodad medietid och felar efter utebliven framdrift. En samtidig testserver gav också ett ogiltigt prov; testharnessen kontrollerar nu serverns processidentitet och separata portar används. Underkända kvitton ersätts inte med godkända påståenden.

## UI och tillgänglighet

Impeccable används enligt användarens bekräftade val: bygg direkt och välj utformningen. Riktningen Kontaktarket finns i utvecklingsbriefen. Svenska texter, systemtypsnitt, samma ikonvikt, ljust/mörkt/systemtema och sparat uttryckligt val ingår. På mobil följer prompten direkt efter bildurvalet och videoredigering ligger separat efteråt. Native bilddialog har en synlig sparrad. Tomma promptar kan inte kopieras.

Desktop 1440 px, mobil 390 px och en mellanbredd på 1024 px har granskats. Ingen horisontell överströmning uppmättes. Båda teman och fokus i native dialog kontrolleras. Detektorn kördes en gång; dess 11 px-varning åtgärdades genom 12 px minsta etiketter. Oberoende finishgranskning och designkontrakt redovisas i fasens slutkvitton. Syntetiskt demonstrationsmaterial följer inte med produkten.

## Resursmetod och leverans

Resursmätning använder en egen Chromium-instans och dess observerade barnprocesser, med 15 s uppvärmning och minst 60 s faktisk mätning före och efter tre arbetscykler. CPU normaliseras mot logiska processorer. Working Set och Private Bytes summeras separat; Working Set kan räkna delade sidor flera gånger. Renderer-heap mäts separat och är inte hela appens RAM. Ingen tvingad GC används. Den statiska servern mäts som en egen process. Aktiv capture och export redovisas separat från vila.

Slutvärden och paketidentitet förs in från verifierade råkvitton före slutleverans. Windows-appens mål under 100 MB överförs inte till ett löfte om hela Chromium. Verkliga källor, ljudsynk, GPU-minne, mottagarinklistrning och personlig acceptans kräver handprov enligt fasens 04-HUMAN-UAT.md. Full fasstatus är human_needed.

Råunderlag ligger lokalt under artifacts/verification/phase4. Slutpaketet får manifest med SHA-256, extraheras och provas med samma webbläsarsvit. Medier, paket, skärmbilder, modellvikter och personliga data publiceras inte i Git.
