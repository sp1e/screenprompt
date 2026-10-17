# Handprov för Windows 0.2

Automatiska prov använder konstruerat innehåll och eget täckt testfönster. Följande prov kräver Simons faktiska miljö. Spela in ofarligt testmaterial; skicka inget till AI-apparna om du inte själv vill det.

1. **Område, fönster och skärm:** gör en kort inspelning i varje läge. Prova andra skärmen och annan DPI om det finns. Jämför valt område med videon. Ett område ska rymmas inom en skärm. Flytta det inspelade fönstret; storleksbyte ska stoppa för att bevara markeringskoordinater.
2. **Ljud:** spela in ett eget kort tal och ett ofarligt datorljud. Prova båda källorna, en källa åt gången och inget ljud. Kontrollera att reglage och vald enhet stämmer. Spela upp den redigerade filen och lyssna på synk, början, mitten och slutet. Prova en tyst period mellan två talpartier.
3. **Ljudval efteråt:** när båda källorna spelats in, stäng av en av dem i videoexporten. Kontrollera att rätt källa återstår. Jämför tidssynk; separata WAV bygger på callbacktid och har inte native AAC-mixens exakta tidsbas. Transkriberingsvalet sparas men ger ännu inget transkript.
4. **Ritning:** välj Ritläge, rita penna, pil, inringning, ruta och text. Täck något med svart ruta. Slå av ritläge och klicka i det andra programmet. Rensa markeringar under inspelningen. Kontrollera efter stopp att de visas en gång och under rätt tider, även vid fönsterinspelning.
5. **Manuella bilder:** använd Ta bild och Ctrl+Alt+Shift+S under inspelning. Kontrollera att bilden kommer från inspelningskällan och innehåller aktuella markeringar. Efter stopp, öppna bokmärkt eller valfri bildruta i bildeditorn, markera den och tryck Ctrl+C.
6. **Klipp och täckning:** trimma början/slutet, ta bort minst två mittavsnitt och lägg en svart ruta under ett intervall som korsar ett klipp. Spela upp renderad export. Kontrollera att rätt avsnitt och ljud försvinner och att rutan visas före/under/efter rätt tid. Prova också en video där skärmen står still en stund.
7. **Kopiera utan sparning:** tryck Kopiera video/Ctrl+C, stäng granskningen och klistra in i en egen Utforskar-testmapp. Spela filen därifrån och kontrollera redigeringen. Kopiera markerad bild till oskickade utkast i Claude Desktop och Codex Desktop. Bedöm varje mottagare separat.
8. **Projekt:** spara ett projekt med klipp, ritning, två ljudkällor och markerade bilder. Stäng och öppna projektet igen. Kontrollera fortsatt redigering och export. Projektet behåller originalmaterial; använd färdig MP4 när du vill dela en övertäckt video.
9. **Avslut/avbrott:** avbryt export och kontrollera att redigeringen finns kvar. Välj Avsluta i tray och därefter Avbryt i spara-frågan; appen ska vara kvar. Prova sedan Spara och Kasta. Vid avbruten start ska ingen inspelning fortsätta i bakgrunden.
10. **Längre användning:** prova en femminutersinspelning med faktiska ljudenheter när det passar. Kontrollera ljudsynk och att processerna för inspelning/export försvinner efteråt. Ny Windows-inloggning och kortkommando återstår som separat autostartprov.

Anteckna läge, ljudenheter, kvalitet, tidpunkt och avvikelse. En registrerad autostart, intern FileDrop-kontroll eller syntetisk ljudfil bevisar inte dessa handprov.
