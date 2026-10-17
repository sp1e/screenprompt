# Fas 2: inspelning och videoredigering

Datum: 2026-10-17. Simon har gett uppdraget att genomföra fas 2 enligt den befintliga kravbilden och behålla låg CPU- och RAM-användning.

## Avtalad omfattning

- Spela in ett valt område, ett fönster eller en bildskärm i Windows. Normal användning är 30 sekunder till fem minuter.
- Ha mikrofon och datorljud på som standard, med separata reglage och val av tillgänglig enhet. Visa om en källa saknas eller inte går att starta.
- Behåll mikrofon och datorljud separat i arbetsmaterialet. Simon ska kunna välja vilka ljudkällor en senare transkribering använder per inspelning. Spara detta som separat metadata från vilka källor som spelas in och exportmixen. Fas 2 ger val/reglage och lagring; fas 3 utför transkriberingen.
- Visa att inspelning pågår, med förfluten tid, stopp och avbryt. Låt Simon rita under inspelningen och ta manuella skärmbilder. Ingen automatisk bildsamling behövs.
- Granska videon, sök till en tidpunkt och hämta en bild för den befintliga bildeditorn. Trimma början/slutet, ta bort mittavsnitt och täck rektangulära bildområden under valda tidsintervall.
- Kopiera den färdigredigerade videon som en verklig fil utan att först välja Spara. Den temporära filen ska fortsätta fungera efter att granskningen eller appen stängs. Bild, prompttext och video kopieras separat.
- Spara och öppna ett redigerbart projekt endast på begäran. Osparat arbetsmaterial använder en begränsad temporär cache. Förklara att ett sparat redigerbart projekt innehåller originalmaterial, även när en videoexport har övertäckningar.
- Bevara tangentbordsstöd, system/ljus/mörkt tema, Lightshots kortkommando, autostart och den lätta tray-appen från fas 1.

Transkribering och promptförslag hör till fas 3. Webbversionen hör till fas 4. Fas 2 ska lämna separata ljudkällor och redigeringsdata som fas 3 kan använda.

## Tekniska beslut

Huvudprocessen fortsätter använda native Windows Forms. En separat CaptureWorker laddar ScreenRecorderLib 7.0.1 för GPU-baserad Windows Graphics Capture/DXGI samt mikrofon och datorljud. Bibliotekets offentliga `OnAudioPacketRecorded` bevarar PCM per ljudkälla via paketets `source.ID`. PCM-formatet är 48 kHz, Int16, stereo enligt den verifierade API-ytan. Arbetaren strömmar råvideo med bibliotekets AAC-ljudmix och separata WAV-filer till disk och avslutas efter stopp eller fel. Huvudprocessens viloläge ska inte behålla inspelningsmotor, GPU-ytor eller ljudenheter. Lägg inte till NAudio om det befintliga biblioteket uppfyller källkravet.

Råvideons native AAC-mix är den auktoritativa ljud-/videotidslinjen för förhandsvisning och export. PCM-sidofiler använder monoton paketklocka och tyst utfyllnad av tidsluckor. Sidofilernas offsetprecision begränsas av callbacklatens; påstå inte exakt enhetssynk innan fysisk verifiering. Dokumentera mätt/tillgänglig precision för att en senare transkribering ska kunna välja källor utan att anta bättre tidsnoggrannhet än motorn ger.

Live-ritningen visas i en transparent desktop-overlay som undantas från bildskärmsinspelningen med `WDA_EXCLUDEFROMCAPTURE`. Appen lagrar transparenta PNG-lager och tidsintervall och renderar samma lager i exporter och bilduttag. Det gör ritningen oberoende av om ett fönster eller hela skärmen spelas in. Knappen Ta bild lagrar en manuell tidsbokmarkering under inspelningen; appen hämtar den exakta bildrutan vid granskning efter stopp och låter Simon annotera den. UI:t ska visa att bilderna blir klara efter stopp.

FFmpeg körs vid behov för sammanfogning, ljudmix, bilduttag och redigerad export. Använd strukturerade processargument, begränsade köer, avbrytbara jobb och tydlig processägare. Förhandsvisningen ska inte samla dekodade videoramar i minnet. Lås paketversioner efter käll- och licensgranskning; dokumentera vilka binärer den levererade appen behöver.

Behåll redigeringarna som beslut i originalets tidslinje. Normalisera och validera intervall innan renderingen. Videokopiering använder bara en färdigrenderad export med rätt tidsklipp, övertäckningar och valda ljudkällor. Editorns original är arbetsmaterial för fortsatt redigering.

Version 0.2 byggs och provas i en separat kandidatplats. Ändra inte den körande 0.1-installationen medan verifieringen pågår.

## Resurser och verifiering

Målet i vila är fortfarande CPU under 0,5 procent och RAM under 100 000 000 byte för hela egna processträdet. Mät ren start och vila efter upprepade inspelnings-/redigeringscykler med samma metod som fas 1. Kontrollera att CaptureWorker och FFmpeg har avslutats, att ljudenheterna har släppts och att GDI/USER-resurser inte växer över cyklerna.

Mät aktiv inspelning och export separat: CPU, Working Set, Private Bytes, GPU-kodare, köer, tappade ramar och diskstorlek där dessa värden går att få fram. Redovisa faktisk maskin, upplösning, bildfrekvens, ljudkällor och tidslängd. Ett vilomål är inte ett bevis på aktiv inspelningsprestanda. Utgå från 30 bilder/sekund och en måttlig kvalitetsprofil; ge användaren synliga val för tyngre kvalitet.

Automatisk pixelinspelning använder endast ett eget syntetiskt testfönster som valt fönstermål. Område/skärm provas med syntetisk geometri och stubbade mål i automation; fysisk områdes-/skärminspelning får ett handprov. Spela inte in Simons vanliga skrivbord, mikrofon eller generell loopback i automatiseringen. Ljudproven använder konstruerade signaler och paket. Verifiera den färdiga filens dekodade pixlar, längd och ljud, utöver processens returkod. Faktisk mikrofon, blandad DPI, fysisk skärm-/fönstermarkering och inklistring i Claude/Codex får en separat handchecklista.

## Arbetsfördelning

Huvudagenten äger inspelningsmotorn, processlivslängden, paketeringen och integrationen. En avgränsad arbetare äger delade mediemodeller, FFmpeg, projektformat och deras syntetiska tester. En annan avgränsad arbetare äger `VideoReviewForm` mot det delade API:t. Huvudagenten fastställer kontrakten innan parallella ändringar, granskar resultat och verifierar den sammanfogade kandidaten. Varje fil har en ägare åt gången.

## Återstående handprov från fas 1

Fas 1 har maskinella belägg och fysisk användaracceptans kvar. Behåll den gränsen i fas 2-rapporten: autostartregistrering bevisar inte start efter ny inloggning, och Windows-urklipp bevisar inte mottagarens inklistring.
