# ScreenPrompt webb 1.0.0

Webbversionen fungerar fristående från Windows-appen. Du kan spela in, granska, markera bilder och exportera. Medier och text bearbetas i webbläsaren. Appen skickar inget till Claude, Codex eller någon transkriberingstjänst.

## Starta och avsluta

Du behöver Node.js och en webbläsare med stöd för skärminspelning. Node finns redan på den första måldatorn. Paketet innehåller statiska webbfiler och en lokal server, utan Windows-appen, modellvikter eller npm-paket. Den verifierade testwebbläsaren är Chromium 151.0.7922.34. Faktisk skärmdelning och ljud måste provas i den webbläsare du använder.

Kör från paketets mapp:

```powershell
powershell -NoProfile -File scripts/Start-Web.ps1
```

Startskriptet öppnar `http://127.0.0.1:42730` och startar den lokala servern dolt. `-NoOpen` startar utan att öppna en flik. Skriptet återanvänder en server för samma paketmapp och port. Det ersätter inte en annan server som använder porten. Du kan välja en annan port med `-Port 42731`.

När du är färdig, rensa arbetet och stäng fliken. Avsluta den lokala servern med:

```powershell
powershell -NoProfile -File scripts/Stop-Web.ps1
```

Använd samma `-Port` om du valde en annan port. Stoppskriptet kontrollerar paketmapp och process innan det avslutar servern.

## På sp1e.se

Webbversionen finns även på https://www.sp1e.se/screenprompt/. Logga in som Admin på https://www.sp1e.se/ först; Clique och gäster får ingen åtkomst. Medaljen **ScreenPrompt** på startsidan visas bara för Admin. Sidan använder samma CSP som den lokala servern, så appen kan inte skicka något till sajten eller någon annan tjänst. Mikrofon och skärmdelning är tillåtna endast på den här sidan.

Publicera en ny version från denna repo till en sp1e.se-checkout:

```powershell
powershell -NoProfile -File scripts/Publish-Sp1e.ps1 -Sp1eRoot C:\Claude\sp1e.se\.worktrees\<gren>
```

`-Check` jämför bara och avslutar med exitkod 1 om kopian skiljer sig. Sajten driftsätts när ändringen nått `main` i sp1e.se.

## Spela in och granska

1. Behåll eller stäng av Mikrofon och Begär datorljud. Välj **Starta inspelning** och välj flik, fönster eller skärm i webbläsarens dialog. Webbläsaren bestämmer vilka källor den kan dela. Appen visar de ljudspår som faktiskt kom tillbaka. Datorljud kan saknas även när reglaget är på.
2. Under inspelningen markerar du ögonblick du vill visa med **Markera tidpunkt** eller tangenten M. Tangenten fungerar när ScreenPrompt-fliken har fokus och du inte skriver i ett fält. Du kan markera 24 tidpunkter per inspelning; två markeringar inom 0,25 s räknas som en. I Chrome och Edge öppnar **Kontrollfönster** ett litet fönster som ligger över andra program, med klocka, Markera och Stoppa. Fönstret stängs när inspelningen slutar.
3. Välj **Stoppa** när du är klar. Inspelningen avslutas automatiskt strax före fem minuter så att de sista paketen ryms inom filens tidsgräns. Du kan också importera en avkodningsbar video på högst fem minuter, 128 MiB och 3840 × 2160 bildpunkter.
4. Ange Behåll från/till och välj **Använd trimning**. **Nu** bredvid ett tidsfält fyller i spelhuvudets tid, även under uppspelning. **−0,1 s** och **+0,1 s** bredvid **Spela** pausar och flyttar spelhuvudet en tiondels sekund i källan. Tangenten K spelar och pausar, och komma och punkt gör samma sak som **−0,1 s** och **+0,1 s**. Tangenterna gör inget medan du skriver i ett fält. **Markera** bredvid dem, eller tangenten M, lägger spelhuvudets tid till de markerade tidpunkterna, även för en importerad video och under uppspelning. Tangenten fungerar också med fokus på tidsreglaget. Två markeringar inom 0,25 s räknas som en, och högst 24 får plats. Under **Markerade tidpunkter** pausar **Gå till** videon vid tidpunkten. **Flytta hit** flyttar tidpunkten till spelhuvudet, så att du kan finjustera den med **−0,1 s** och **+0,1 s** utan att markera på nytt. Ligger spelhuvudet inom 0,25 s från en annan tidpunkt ändras ingenting. Har du tagit bort ett klipp, en övertäckning, en tidpunkt eller en bild visas **Ångra** bredvid **Rensa arbete**. Knappen, eller Ctrl+Z (Cmd+Z på Mac) när du inte skriver i ett fält, lägger tillbaka posten på samma plats. Bara den senaste borttagningen går att ångra, och bara tills du ändrar något annat. Lägg till mittavsnitt som ska bort. Under listan står hur många sekunder och avsnitt exporten behåller. **Ändra** bredvid ett klipp eller en övertäckning fyller i fälten med dess värden, och knappen under fälten blir **Spara klipp 1** eller motsvarande. **Avbryt** lämnar posten som den var. Varje annan ändring av redigeringarna avbryter ändringen, eftersom numren kan flyttas. Det gör också **Rensa** och en ny import. För svarta övertäckningar anger du ett tidsintervall och en ruta, med musen eller de numeriska fälten. En ruta som du drar avrundas utåt till tre decimaler, så att den täcker hela det dragna området. En dragen beskärning avrundas inåt. Under **Typ** väljer du **Svart ruta** eller **Färgad ram**. En ram ritar en kantlinje i vald färg runt rutan och döljer ingenting; om en ram och en svart ruta överlappar ritas den svarta rutan överst. Tiderna följer originalvideon. Uppspelning hoppar över borttagna delar; vid paus kan du söka även i källmaterialet.
5. Under **Beskärning** väljer du vilken del av bilden som exporteras. Ange X, Y, Bredd och Höjd som andelar mellan 0 och 1, eller kryssa i **Dra i bilden för att välja beskärning** och dra en ruta. Välj sedan **Använd beskärning**. Granskningen visar fortfarande hela bilden, med en streckad ram och mörkare yta utanför området. Exporten och nya bilder innehåller bara området, och svarta övertäckningar följer med på samma plats i källan. Exportens storlek räknas från området, högst 1280 × 720. Bredd och Höjd måste vara minst 0,05. En dragen ruta avrundas inåt till tre decimaler, så en ruta som är knappt 0,05 bred kan visas som 0,049. Dra då en något större ruta. En öppnad redigeringsfil fyller i beskärningens exakta värden. **Visa hela bilden** tar bort beskärningen.
6. Välj **Exportera redigerad video** och därefter **Ladda ned video**. Exporten kör i realtid, upp till 720p/20 fps. Den innehåller de granskade övertäckningarna och vald ljudmix. Klippgränser får en liten säkerhetsmarginal, upp till 65 ms per behållet avsnitt. Filen kan därför bli något kortare. Ett exportfel använder aldrig originalvideon som reserv. **Ladda ned original** hämtar källvideon som den är, utan redigeringar och utan omkodning. En inspelning får namnet `ScreenPrompt-original-n`, och en importerad video behåller sitt filnamn.

Du kan avbryta ett pågående jobb, även under inspelningsstarten. Källan och det senaste färdiga exportresultatet finns kvar vid ett exportfel. Om webbläsaren pausar videon under exporten startar appen om den, och filen får då en kort stillbild utan ljud (cirka 0,1 s i provet). Avsluta eller neka en eventuell öppen behörighetsdialog också. Appen stoppar strömmar som kommer tillbaka efter ett avbrott.

Om skärmdelningen avslutas medan appen väntar på mikrofonen avbryts starten. Om du redan spelar in avslutas inspelningen normalt. Exporten väntar på videons uppspelning innan kodaren startar eller återupptas; väntetiden blir ingen extra stillbild i filen.

## Bilder och prompt

Välj en källtid och **Ta bild**, eller välj **Öppna bild** vid en markerad tidpunkt under **Markerade tidpunkter**. **Ta bilder vid alla tidpunkter** tar en omarkerad bild vid varje markerad tidpunkt, tills du har tolv bilder. Uppspelning, sökning eller en ny källa stoppar serien, och bilderna som redan är tagna finns kvar. Bilderna följer beskärning, svarta rutor och ramar. Markera med penna, ellips, rektangel, pil, text eller svart övertäckning. Verktygen har både musstyrning och positionsfält. Ångra/Gör om behåller högst 64 markeringar; ett penndrag har högst 1 024 punkter. **Behåll bilden** skapar en PNG med de synliga markeringarna. Har bilden markeringar frågar appen innan **Stäng** eller Esc stänger den utan att behålla den. Svarar du nej finns bilden och markeringarna kvar. Utan synliga markeringar stängs bilden direkt.

Du kan behålla tolv bilder. En bild som inte är vald till promptpaketet visas nedtonad. **Ladda ned promptpaket** går att välja när utkastet har text eller minst en bild är vald. Textverktyget i bildredigeringen kräver en text. Kryssrutorna väljer vilka som ska ingå i promptpaketet; **Upp** och **Ned** ändrar ordningen. Fokus stannar på bilden du flyttar, så att du kan flytta den flera steg i rad, och statusraden säger vilken plats den fick. **Upp** går inte att välja på första bilden och **Ned** inte på sista. En bild som du tar bort går att få tillbaka med **Ångra** eller Ctrl+Z, med sina markeringar och sitt kryss, tills du lägger till, flyttar eller tar bort en annan bild. **Kopiera** kopierar en utplattad PNG när webbläsaren tillåter det. Om det nekas hämtar appen en PNG-fil. Kontrollera själv vilket format Claude eller Codex tar emot. **PNG** laddar ned bilden som en fil med bildens plats och tid i namnet, till exempel `ScreenPrompt-bild-02-2,50s.png`. Platsen är bildens plats i listan, också när en bild före den inte är vald; i promptpaketet numreras bara de valda bilderna. Statusraden säger vilken bild som laddas ned eller kopieras. Du kan ladda ned flera bilder i rad, även direkt efter att du har flyttat eller tagit bort en bild.

Skriv eller klistra in förklaringen i Originalunderlag och välj **Bevara originalunderlaget**. **Skapa från original** fyller det separata promptutkastet med det du har skrivit, också när du inte har valt **Bevara originalunderlaget** först; texten bevaras då samtidigt. Redigera texten där. Appen ber om ett uttryckligt ersättningsval om du försöker skriva över ett ändrat utkast. **Kopiera prompt** kopierar endast den aktuella utkasttexten. Vid nekad åtkomst markerar appen texten för Ctrl+C.

**Ladda ned promptpaket** skapar en ZIP med `prompt.txt` och enbart valda, utplattade PNG-bilder. Originalunderlaget och videon följer inte med som dolda bilagor. Videon exporteras separat. Webbläsarens urklipp motsvarar inte Windows filurklipp; videon hämtas som en fil.

## Lagring, resurser och funktionsgränser

Webbversionen har ingen automatisk transkribering, livetext, områdesväljare under inspelning eller ritning under inspelning. Beskärning efter stopp finns i webben. Dessa funktioner hör till Windows-appen. Redigerbara `.screenprompt`-projekt kan inte öppnas här. I webben använder du egen text och bilder efter stopp.

Arbetsytan sparar inget permanent projektbibliotek. Exportera det du vill behålla innan du lämnar fliken. En import eller **Starta inspelning** frågar innan den nya videon ersätter en inspelning som inte är nedladdad med **Ladda ned original**, eller en video som har redigeringar, markerade tidpunkter eller en exporterad video; bilderna och texten finns kvar. Svarar du ja efter mer än cirka 5 sekunder öppnar webbläsaren inte källväljaren; välj då **Starta inspelning** igen, så öppnas den utan ny fråga. Medan **Ta bilder vid alla tidpunkter** kör är redigeringsverktygen och exporten avstängda. **Rensa arbete** frågar först när du har en video, bilder eller text, och svarar du nej finns allt kvar. **Spara redigeringar** laddar ned en JSON-fil med tider, svarta rutor, ramar, beskärning och markerade tidpunkter. Filen innehåller ingen video, inga bilder och ingen text. Öppna samma video, till exempel filen från **Ladda ned original**, och välj sedan **Öppna redigeringar**. Appen jämför videons längd och bildstorlek med filen och ändrar ingenting om filen hör till en annan video. Har du redan trimning, klipp, övertäckningar, beskärning eller tidpunkter frågar appen innan filen ersätter dem. Medan bilder tas vid markerade tidpunkter går det inte att öppna en fil. **Rensa arbete** frigör tillfälliga medier. Vänta tills en nedladdning är färdig innan du rensar eller stänger fliken.

När det går använder appen webbläsarens tillfälliga diskcache, OPFS, med fillås som skyddar andra flikars aktiva filer. Varje videofil är begränsad till 128 MiB och skrivkön till 16 MiB. Äldre inaktiv cache städas efter sju dagar eller över en mjuk gräns på 256 MiB. Utan stöd använder appen en RAM-reserv på sammanlagt högst 64 MiB för sina videofiler. Större jobb ger ett synligt fel. Bildantal, ritdata och nedladdningslänkar har egna gränser.

Inspelaren använder källans videospår direkt när storlek och bildfrekvens passar. Den skalar ned större källor vid behov. Förhandsvisningen arbetar när du spelar upp, söker eller ändrar innehåll. Exporten startar först på begäran och frigör sin bildloop och ljudväg efteråt. Webbversionen laddar ingen AI-modell eller WASM-videomotor.

När du rensar arbetet krymper appens tomma canvasytor till 1 × 1 bildpunkt. Nästa import och bilduttag återställer rätt storlek. Webbläsaren kan ändå behålla minne i sina egna medie- och grafikprocesser.

Temaväljaren har System, Ljust och Mörkt. System följer datorns inställning. Ett uttryckligt val sparas lokalt när webbläsaren tillåter det; annars gäller det tills fliken laddas om.
