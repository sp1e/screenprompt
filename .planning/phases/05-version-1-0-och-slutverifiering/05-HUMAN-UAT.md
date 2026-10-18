---
phase: 05
status: human_needed
---

# Återstående handprov för 1.0

Simon valde 2026-10-18 att ta emot 1.0 med dessa handprov kvar. Tekniska kontroller och paketverifiering redovisas i `docs/VERIFIERING-1.0.md`. Tabellen är ingen lista över konstaterade fel; den visar vad som ännu inte har provats med verkliga enheter och mottagarappar.

| Prov | Gör så här | Godkänt när | Status |
|---|---|---|---|
| Skärm, fönster och område | Spela in 10–20 sekunder med varje källtyp. Prova dina skärmars skalning och flytta ett fönster mellan skärmar. | Rätt område följer med, bild och markeringar sitter rätt. | Återstår |
| Mikrofon och datorljud | Säg en mening och spela ett ljud, först separat och sedan tillsammans. Spela upp exporterad video. | Rätt källor hörs och ljud/bild är synkade. | Återstår |
| Lightshot-liknande markering | Rita, ringa in, skriv och täck över. Prova även ritning och manuell bild under Windows-inspelning. | Granskade markeringar finns i kopierad bild/video och täckt innehåll syns inte där. | Återstår |
| Tal och tillval | Transkribera svenskt, engelskt och blandat tal. Prova livetext om du vill använda det. Extern tjänst provas bara med eget aktivt val. | Texten är användbar för ditt tal; original och ändrat promptutkast hålls isär. | Återstår |
| Claude Desktop och Codex Desktop | Kopiera ett ändrat promptutkast och valda markerade bilder till båda apparna. Prova videon separat och efter stängd granskning. | Avsett innehåll kan granskas i mottagaren före sändning. Vid blandade urklippsformat fungerar de separata knapparna. | Återstår |
| Inloggning och kortkommandon | Aktivera autostart när du vill, logga in på nytt och prova appens kortkommandon tillsammans med Lightshot. | Tray-appen startar och konflikter visas utan att ändra andra program. | Återstår |
| Personlig användbarhet | Prova tangentbord och båda teman på dina vanliga skärmar. | Du kan hitta, granska och kopiera materialet utan oklarheter. | Återstår |

Webben saknar lokal transkribering, liveritning, Windows filurklipp och redigerbara Windowsprojekt. Prova webbens inspelning med det käll- och ljudstöd din webbläsare erbjuder. Ett sparat Windowsprojekt innehåller redigerbart originalmaterial; kopierade/exporterade medier innehåller renderade redigeringar.

Anteckna version, källa, enheter, skalning och observerat resultat när du provar. Tidigare detaljer finns i fas 2:s, 3:s och 4:s HUMAN-UAT-filer. Inga öppna krav markeras som användargodkända av att version 1.0 levereras.
