---
phase: quick-261019-wui
plan: 01
status: complete
owner: Claude Code
---

# Putsa Windows-appens UI/UX

Simon bad om en ordentlig UI/UX-putsning av Windows-appen 2026-10-19. Webben ingår inte.

## Ramar

- Lokal behandling, låg CPU/RAM och separata prompt-, bild- och videoexporter behålls.
- Befintligt ljust, mörkt och systemtema behålls. Paletten följer DESIGN.md.
- Kontrollnamn som verifieringen når via `Find` eller reflektion behålls.
- Ingen verklig skärm- eller mikrofoninspelning, ingen sändning till AI-appar, ingen ominstallation.

## Uppgifter

1. Samla tema och egenritade kontroller i `Theme.cs`: roller, `UiButton`, `UiComboBox`, `UiSlider`, ramade fält och mörk titelrad.
2. Ge varje fönster sektioner, en huvudknapp för leveransen och en fot på Surface: hem, bildeditor, inspelningsval, inspelningsrad, förberedelse, videogranskning, promptgranskning, textdialog och tjänstinställningar.
3. Låt `--status` läsa versionen ur assemblyn.
4. Verifiera med UI-testerna och DrawToBitmap-bevis i båda teman.
