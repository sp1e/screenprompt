---
status: partial
phase: 02-inspelning-och-videoredigering
source: [02-VERIFICATION.md]
started: 2026-10-17
updated: 2026-10-17
---

## Current Test

[awaiting human testing]

Använd `docs/MANUELL-VERIFIERING-FAS-2.md` för stegen. Inget av följande handprov har markerats godkänt genom automatiska tester.

## Tests

### 1. Verkliga inspelningsmål och DPI
expected: Område, fönster och skärm fångar valt innehåll; flyttning och storleksbyte hanteras enligt checklistan, även på andra skärmar/DPI.
result: [pending]

### 2. Mikrofon och datorljud
expected: Rätt fysisk enhet och källa hörs när båda/en/ingen källa väljs. Tystnad och längre inspelning ger användbar ljud-/bildsynk.
result: [pending]

### 3. Ändrat ljudval efter stopp
expected: Exporten innehåller de valda källorna och begriplig synk även när WAV-sidofiler används. Transkriberingsval sparas utan att något transkript påstås finnas.
result: [pending]

### 4. Live-ritning
expected: Penna, pil, inringning, ruta, text och täckning syns en gång i rätt tidsintervall. Ritläge kan stängas av för normal användning av andra program.
result: [pending]

### 5. Manuella bilder och kortkommandon
expected: Ta bild och Ctrl+Alt+Shift+S ger inspelningskällan med aktuella markeringar. Bildbokmärken och valfri bildruta kan granskas och kopieras efter stopp. Ctrl+Alt+Shift+R startar/stoppar.
result: [pending]

### 6. Redigering och uppspelning
expected: Trimning, flera mittklipp, tidsatt täckning och ljudval stämmer i den renderade filen, även när skärminnehållet står still.
result: [pending]

### 7. Beständigt urklipp och mottagare
expected: Kopierad redigerad video kan klistras som fil efter stängd granskning. Markerade bilder fungerar i oskickade Claude Desktop- och Codex Desktop-utkast; varje mottagare bedöms separat.
result: [pending]

### 8. Projekt
expected: Ett sparat projekt med två ljudkällor, klipp, ritning och bilder öppnas för fortsatt redigering. Användaren ser att projektet behåller originalmaterial.
result: [pending]

### 9. Avbrott och avslut
expected: Avbruten start/export lämnar ingen fortsatt inspelning. Avbryt i spara-frågan behåller appen; Spara/Kasta avslutar enligt valet.
result: [pending]

### 10. Längre användning och ny inloggning
expected: Fem minuter med faktiska ljudenheter ger användbar synk och inga kvarvarande hjälpprocesser efter jobb. Ny Windows-inloggning startar en tray-instans.
result: [pending]

## Summary

total: 10
passed: 0
issues: 0
pending: 10
skipped: 0

## Gaps

Inga användarresultat finns ännu. Eventuella avvikelser ska registreras när handproven utförs.
