# ScreenPrompt

Personligt verktyg för skärmbilder och inspelningar till Claude Desktop och Codex Desktop.

- Läs `.planning/STATE.md`, `PROJECT.md`, `REQUIREMENTS.md` och aktuell fasplan före ändringar.
- Arbeta genom GSD. Bevara skillnaden mellan krav, implementerat, maskinellt verifierat och provat av användaren.
- Windows: .NET 10, native Windows Forms. Bakgrundsläget får inte hålla en webbläsarmotor, inspelning eller AI-modell igång.
- Visa granskade och renderade markeringar i exporten. Kopiera aldrig dold originalinformation som reservformat.
- Spara projekt endast på användarens begäran. Tillfälliga filer för urklipp måste överleva stängd granskningsvy.
- Ändra aldrig andra programs autostart eller kortkommandon. Hantera registreringskonflikter synligt.
- Lägg genererade binärer och verifikationsrapporter i `artifacts/` i detta projekt.
- Publicera källkod i `sp1e/screenprompt`. Webbens arton produktfiler får publiceras till sp1e.se/screenprompt/ bakom Admin-inloggning (Simons ok 2026-10-29, typsnitten 2026-12-31, arton filer med Industri 2027-01-02) med `scripts/Publish-Sp1e.ps1`. Exkludera inspelningar, skärmbilder, transkript, modellvikter och hemligheter.
- För användartext: använd stop-slop. Använd slopmonster också vid engelsk copywriting. Kod, kommandon och data omfattas inte av stilreglerna.
- Nya HTML-leveranser ska ha synlig, tangentbordstillgänglig temaväxling, systemstandard och sparat explicit temaval. Verifiera båda teman.
