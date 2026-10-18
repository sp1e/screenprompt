# ScreenPrompt: teknisk verifiering av fas 4

Senaste uppföljning: [webb 0.4.1](VERIFIERING-FAS-4.1.md). Rapporten nedan bevarar 0.4.0-leveransens prov och identitet.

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

Slutpaketets alla produktfiler matchar resursprovets hashvärden. Windows-appens mål under 100 MB överförs inte till ett löfte om hela Chromium. Verkliga källor, ljudsynk, GPU-minne, mottagarinklistrning och personlig acceptans kräver handprov enligt fasens 04-HUMAN-UAT.md. Full fasstatus är human_needed.

Råunderlag ligger lokalt under artifacts/verification/phase4. Slutpaketet får manifest med SHA-256, extraheras och provas med samma webbläsarsvit. Medier, paket, skärmbilder, modellvikter och personliga data publiceras inte i Git.

## Slutkvitto

Paketets källcommit: c8835877c45b8e4f9b27bb4db3dba00c298c4f85. Arbetskatalog smutsig vid paketering: false. ZIP: artifacts/packages/ScreenPrompt-0.4.0-web.zip, 36040 byte. SHA-256: A662E0A52F5E3F47AFA0C468B37DE4F245F746BBA022AC658933580DC1CE4F6E. Manifestet omfattar 14 filer; extraherade byte matchar. Hela sviten passerade på extraherat paket: 18 enhetstester av paketidentisk kod och 11 webbläsarprov. Start, återanvändning av samma server-PID och identitetskontrollerat stopp passerade från extraherad mapp.

| Mätning | CPU % | Working Set MiB | Private Bytes MiB | Faktisk mättid s |
|---|---:|---:|---:|---:|
| Tom browser | 0.0000 | 386.11 | 76.57 | 60.34 |
| Webb före arbete | 0.0000 | 410.21 | 84.87 | 61.36 |
| Webb efter tre cykler | 0.0000 | 1010.70 | 119.35 | 60.99 |
| Statisk server i vila | 0.0000 | 72.95 | 58.81 | 60.89 |
| Aktiv export, kort prov | 2.5774 | 935.46 | 189.16 | 7.27 |
| Aktiv 720p-inspelning, separat motorprov | 0.8185 | 541.89 | 215.98 | 61.09 |

Renderer-heap: 1.79 MiB före, 2.43 MiB efter. Varje av tre cykler lämnade noll egna URL:er, rAF/video-callbacks, intervall och öppna ljudkontexter. Browserns högre kvarvarande Working Set betyder att frigjorda appobjekt inte är ett bevis för återlämnade GPU-/mediabuffertar. Summan av privata byte för browser och server efter arbete är 178.16 MiB. Inga browserprocesser lämnas efter testinstansens avslut.

Impeccable: full granskning och två korrigeringsomgångar; en ogiltig skärmfångst togs om. Slutdisposition ship gäller de fem bedömda korrigeringarna. Designsystemet dokumenteras i DESIGN.md och .impeccable/design.json. Kvalitetsreferensen saknade lokal catalog/comp-bild; ingen comp-godkännandefidelitet påstås. Funktion, exporterade byte och fokus verifierades separat efter korrigeringarna.

Reproducerbara kvitton: final-package-proof/browser-proof.json, final-resource-proof/browser-proof.json, resource-proof/browser-proof.json och package-start-stop.json under artifacts/verification/phase4. Paket-/resursprov binder samma tio webbfiler och tre server-/start-/stoppskript. Femminutersprovet binder oförändrade capture/media/storage-moduler; ingen senare exportrevision tillskrivs det provet.

Det första browserprovet på paketet stoppade den syntetiska inspelningen för tidigt. Provet väntade på bildkällans bildrutor, vilka kan produceras före inspelarens start. Harnessen väntar nu på aktiverad stoppknapp och minst tre sekunders faktisk inspelningstid. Produktens tomfilsfel var korrekt; paketets produktfiler ändrades inte. Den fullständiga omkörningen passerade. Det underkända kvittot finns kvar som failed-package-capture-proof.json. Enhetstesterna kördes mot källkod vars produktbyte matchar paketet; de 11 webbläsarproven kördes direkt mot den extraherade webbroten.
