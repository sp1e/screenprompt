# Handprov: ScreenPrompt 0.1

Maskinella kontroller och syntetisk rendering finns i `artifacts/verification`. Följande handprov återstår för att godkänna beteendet i Simons arbetsmiljö.

1. Öppna `artifacts/release/win-x64/ScreenPrompt.exe`. Kontrollera att temat följer Windows. Välj ett annat tema, stäng och öppna igen; kontrollera att valet finns kvar.
2. Tryck Ctrl+Alt+Shift+S. Markera ett område med både text och en knapp. Jämför den resulterande bilden med området. Prova också en andra skärm och annan DPI-skalning om det finns.
3. Rita en linje, ringa in knappen, lägg till pil och text. Täck över en del av texten med verktyget Täck över. Prova Ctrl+Z och Ctrl+Y.
4. Tryck Ctrl+C, stäng bildeditorn och klistra in i ett oskickat utkast i Claude Desktop. Kontrollera att markeringarna finns med och att täckt innehåll inte går att se. Gör motsvarande i Codex Desktop. Skicka bara om du själv vill använda bilden.
5. Prova Kopiera som PNG-fil om mottagaren använder filbilagor. Kontrollera att en verklig bild bifogas och att det inte bara blir en sökväg.
6. Kopiera en videofil och klistra in i exempelvis Utforskaren i en egen testmapp. Kontrollera att filen går att spela upp. AI-apparnas videoanalys ingår inte i kravet.
7. Öppna en andra instans. Den befintliga appens fönster ska öppnas. Stäng fönstret och kontrollera att kortkommandot fortfarande fungerar. Välj Avsluta i ikonen vid klockan och kontrollera att processen avslutas.
8. När det passar: logga ut och in i Windows. Kontrollera att appen finns i bakgrunden och att kortkommandot fungerar. Registrerad autostart eller manuell start räcker inte som bevis för detta steg.

Skriv gärna vilket steg och vilken mottagare som avviker. Verktyget registrerar inga tangenter utöver sitt registrerade kortkommando och skickar inga promptar automatiskt.
