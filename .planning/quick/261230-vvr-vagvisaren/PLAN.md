# Vägvisaren: ny design för webben och Windows

Simon valde utkast A den 2026-12-30. Gren: `feat/vagvisaren`. Merge, publicering på sp1e.se och byte av den installerade appen kräver Simons ja när resultatet är visat.

## Mål

- Arbetet delas i tre stopp: Spela in, Granska, Lämna över. Nästa steg ligger alltid nere till höger.
- Alla funktioner i 1.24.0 finns kvar, med samma kortkommandon och samma skydd av osparat arbete.
- Typsnittet Overpass (OFL 1.1) följer med webben och Windows-appen.

## Arbete

1. **Webben:** ny `index.html`, `styles.css` och de delar av `app.mjs` som bygger gränssnittet. Frågor ställs i sidan med namngivna svar. Tidslinje med markeringar, klipp och övertäckningar. CSP och fillistor får typsnitten.
2. **Windows, grunden:** tema, typsnitt, ledband, tidslinje, meddelandefönster och ikon (`feat/vagvisaren-windows`).
3. **Windows, fönstren:** hem, snabbpanel, inspelning, dialoger, bildeditor, videogranskning, promptgranskning.
4. **Prov:** webbens enhets- och browserprov, skriptproven och sex Windowssviter. Varje yta jämförs med utkastets bilder i ljust och mörkt.
5. **Dokument:** `DESIGN.md` ersätts, `STATE.md` uppdateras.

## Klart när

- Alla sviter är gröna och varje yta i utkastet finns i appen.
- Text har minst 4,5:1 i kontrast och alla kontroller nås med tangentbord i båda teman.
