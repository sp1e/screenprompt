---
phase: quick-261021-uxf
plan: 01
type: quick
---

# Fynd 2–5 från UX-granskningen och paket 1.0.2

Simon bad 2026-10-21 om att fortsätta utvecklingen och färdigställa projektet. Granskningen 2026-10-20 gav sex fynd; fynd 1 (autostart) är åtgärdat i 261020-asp.

## Uppgifter

1. **Fynd 2, bildlistan.** `PromptReviewForm` visar `annotated-<GUID>.png`. Raden ska visa plats och ursprung: "Bild 2 · bildruta med ritning". Numret följer raden även efter Flytta upp/ned.
2. **Fynd 3, inaktuellt transkript och interna namn.** Varningen får en egen rad i rollen Danger. Källor, språk och motor visas på svenska: mikrofon, datorljud, engelska, lokal eller extern tjänst.
3. **Fynd 4, decimalpunkt.** Tidsfälten och tidslistorna i videogranskningen visar decimalkomma även när Windows kör en-GB. Fältet läser både komma och punkt. Övriga kulturberoende anrop lämnas orörda.
4. **Fynd 5, tomma listor.** Mittavsnitt, övertäckningar och markerade bilder får en förklarande text när listan är tom. Knappen som verkar på en vald rad är grå tills en rad är vald.
5. **Fynd 6, temaväljaren i fyra fönster.** Ingen ändring. Valet fungerar i varje fönster och inget belägg visar att dubbleringen stör.
6. Version 1.0.2, kandidat i `artifacts/candidate-1.0.2/win-x64` och arkiv via `scripts/Package.ps1`. Inget installeras och ingen autostart registreras.

## Verifiering

- UI-sviterna (`ScreenPrompt.Ui.Verification`, `ScreenPrompt.Prompt.Ui.Verification`) får kontroller för varje fynd. Båda kör utan urklipp.
- `--video-ui-proof` och promptsvitens temabilder granskas visuellt.
- Kärnsviten använder urklippet och körs bara om Simon säger att det är fritt.
