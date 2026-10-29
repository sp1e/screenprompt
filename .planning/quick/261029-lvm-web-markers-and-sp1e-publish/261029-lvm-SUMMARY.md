# 261029-lvm: tidsmarkeringar i webben och publicering på sp1e.se

Datum: 2026-10-29. Uppdrag: Simon bad om fortsatt utveckling och driftsättning på sp1e.se ("Always deploy to sp1e.se when ready, you have my ok").

## Ändrat

- Webbens `index.html` laddar `styles.css` och `app.mjs` relativt. Samma filer fungerar bakom den lokala servern och under `/screenprompt/` på sp1e.se.
- `scripts/Publish-Sp1e.ps1` kopierar de tio produktfilerna med LF-radslut och vägrar absoluta URL:er. `-Check` jämför bara.
- Webb 1.1.0 (REC-03, webbdelen): **Markera tidpunkt** och tangenten M under inspelning, högst 24 tidpunkter, sorterade och minst 0,25 s isär. Efter stopp listas tidpunkterna under **Markerade tidpunkter**; **Öppna bild** söker dit och öppnar bildredigeringen.
- **Kontrollfönster** (Document Picture-in-Picture, Chrome/Edge): klocka, Markera och Stoppa i ett fönster som ligger över andra program. Stängs när inspelningen slutar.
- Produktversion 1.1.0 i `Directory.Build.props`. Windows-koden är oförändrad sedan 1.0.2.

## sp1e.se

Gren `feat/screenprompt-webb` i sp1e/sp1e.se: appen `screenprompt` i portalens allowlist (endast Admin), dold medalj på startsidan, egen CSP och `Permissions-Policy` med `microphone=(self)` och `display-capture=(self)` för dokumentet. Sajtens globala header nekar mikrofonen. Kontraktstest: `scripts/screenprompt-site-contract.test.mjs`.

## Verifierat maskinellt

- Webb: 55/55 enhetstester och 19/19 browserprov (`scripts/Verify-Web.ps1 -Suite release`), varav ett nytt prov för markeringar med knapp och M-tangent, sökning till tidpunkten, bild och städning.
- sp1e.se: portal-, Arkad- och ScreenPrompt-kontrakten 40/40. Hela `npm test`: `test:twi:structure` faller med 45 tester, identiska med samma svit på oförändrad `origin/main` på denna dator.

## Inte verifierat

- Kontrollfönstret är inte maskinellt provat. Knappen visas bara när webbläsaren har Document Picture-in-Picture.
- Riktig skärmdelning, mikrofon och M-tangent i en vanlig webbläsare på sp1e.se: handprov.
