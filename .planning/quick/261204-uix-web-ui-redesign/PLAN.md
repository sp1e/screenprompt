# 261204-uix: Ny layout för webb-UI:t (plan, väntar på godkännande)

**Underlag:** 20 skärmdumpar och mätningar i `artifacts/verification/ui-redesign/before/` (ljust och mörkt, 1280×720, 1366×768, 1024×768, 900×700, 375×812, tomläge och med importerad video), `matt.json`, `detect.json`. Skriptet `artifacts/verification/ui-redesign/shoot.mjs` tar samma bilder efteråt.

**Läge:** Operate. **Riktning:** jag förfinar Kontaktarket (DESIGN.md, seed 26ee7a90) och byter inte värld. Problemen nedan gäller ordning, avstånd och synlighet; färgerna, Segoe UI, de plana panelerna och den mörka bildytan fungerar. Ett nytt visuellt språk skulle kräva ny DESIGN.md och ge mindre vinst än att flytta upp granskaren.

## Vad granskningen visade

| # | Prio | Fynd | Mätt |
|---|---|---|---|
| 1 | P1 | Granskaren börjar halvvägs ned. Rubrikblocket och källpanelen tar 430 px före bildytan. **Ta bild** hamnar under första skärmen. | 1280×720: bildytan börjar på y 430, Ta bild på y 744 (skärmen slutar på 720). 1366×768: y 430 och 764. |
| 2 | P1 | **Kopiera prompt** ligger inne i promptpanelens egen rullning. Panelen är klistrad men högre än skärmen, så huvudhandlingen syns först när man rullar i panelen. | 1366×768: panelen börjar på y 354 och är 736 px hög. |
| 3 | P2 | Knapparna har fyra höjder (30, 32, 34, 40 px) och tre textstorlekar (12, 13, 14 px) utan regel. Samma sorts handling ser olika ut i olika zoner. | styles.css rad 42–55 |
| 4 | P2 | Statusraden svävar mellan källpanelen och granskaren utan yta. Ett fel ser ut som vanlig text bortsett från färgen. | "Den utplattade bilden är vald …" på y ≈ 330 |
| 5 | P2 | 900×700: klockan bryts till en egen rad och källpanelen blir tre rader hög. 375×812: **Ta bort** i tidpunktsraden och i bildcellen bryts ensam till en ny rad. | skärmdumparna 900x700-tom, 375x812-video-hel |
| 6 | P2 | Redigera video: sekundfälten är 350 px breda för ett värde som "1,20". Sektionen ser ut som ett formulär och inte som en egen verktygszon, och export ligger 1 900 px ned på sidan. | 1366×768-video-hel |
| 7 | P3 | Kontaktarket visar en ensam bildcell på 280 px i en bred tom yta. Cellerna kan vara mindre så att fler syns på en rad. | 1366×768-video-hel |
| 8 | P3 | Detektorn: en avvikelse, bildytans textfärger (#dce2ee, #9aa7bd, #aeb9cc) står som literaler utanför DESIGN.md. | detect.json, 1 advisory |

Inget horisontellt rullande i någon storlek (scrollWidth = clientWidth i alla 20 lägen). Kontrasterna i båda teman klarar AA för brödtext enligt tokenvärdena; inaktiva kontroller (opacity .46) är undantagna i WCAG.

## Ändringar

Alla ändringar sker i `web/styles.css` och, där det behövs för gruppering, i `web/index.html` (nya omslutande `div` med klass, inga nya id). `app.mjs` och `lib/` rörs inte.

1. **Kompakt överdel (fynd 1).** Rubrikblocket blir en rad: h1 på 1,125 rem med beskrivningen bredvid i dämpad text. "Inspelning · bilder · prompt" döljs i alla storlekar med CSS (texten finns kvar i HTML). Källpanelen blir ett band på en rad: inspelningsgruppen (Starta, Stoppa, Markera tidpunkt), sedan Importera video, sedan klockan längst till höger; Mikrofon, Begär datorljud och gränsen på en andra, lägre rad. Mål vid 1280×720: bildytan börjar senast på y 260 och Ta bild syns utan rullning.
2. **Bildytans höjd (fynd 1).** Höjden räknas från skärmen: `min(calc(100vh - <överdel + spelrad>), 56.25% av bredden)` så att spelraden alltid ligger inom första skärmen från 700 px höjd och uppåt.
3. **Promptinspektören (fynd 2).** Panelen blir en kolumn med flex. Utkastet växer och krymper; raden med Kopiera prompt och Ladda ned promptpaket sitter längst ned i panelen med `position: sticky; bottom: 0` och panelens bakgrund. Mål vid 1366×768: Kopiera prompt syns utan att panelen rullas.
4. **Ett knappsystem (fynd 3).** Två storlekar: standard 36 px / 13 px och kompakt 30 px / 12 px (listrader, bildceller, Nu-knapparna). Vid `pointer: coarse` minst 44 px. Primär, vanlig och tyst variant behåller sina färger. Tryckåterkoppling med `transform: translateY(1px)` under `prefers-reduced-motion: no-preference`, utan övergång på färg, bakgrund, kant eller opacitet.
5. **Statusraden (fynd 4).** Statusraden får en egen yta direkt under källbandet: `--surface2`, 3 px kant till vänster i `--border`, och vid `.error` kantfärg `--danger`. Texten och `role="status"` är oförändrade.
6. **Brytpunkter (fynd 5).** 900 px: klockan stannar på första raden (inspelningsgruppen får krympa, etiketterna står kvar). 375 px: tidpunktsraden blir ett rutnät med tiden överst och fyra lika breda knappar under; bildcellens knappar i två rader med Ta bort i full bredd.
7. **Verktygszonen Redigera video (fynd 6).** Sektionen får en egen panelyta som promptinspektören. Sekundfälten får fast bredd (11 ch) med Nu-knappen intill; X/Y/Bredd/Höjd i ett fyrkolumnsrutnät. Exportraden flyttas visuellt överst i zonen med CSS `order` så att Exportera redigerad video syns direkt när zonen nås; ordningen i DOM och tabbordningen ändras inte. *Fråga till dig nedan.*
8. **Kontaktarket (fynd 7).** Bildcellerna: `minmax(200px, 1fr)`, bildhöjd 112 px, vald cell med 2 px `--accent`-ram; ej vald cell behåller `opacity: .45` på bilden (provet kontrollerar värdet).
9. **Tokens (fynd 8).** Nya tokens `--on-stage` och `--on-stage-muted` för texten på den mörka bildytan; DESIGN.md får dem i paletten.
10. **Rörelse.** Befintlig 5 px / 180 ms för nya bildceller står kvar. Dialogen öppnas med `transform: translateY(8px)` → 0 på 180 ms med samma kurva. Inget annat rör sig. Allt ligger under `prefers-reduced-motion: no-preference`.

## Det som inte ändras

- Inga id, `aria-label`, knappetiketter eller statustexter byts eller tas bort. Inga filer raderas. Inga nya beroenden, typsnitt eller byggsteg.
- Arbetsordningen: källa → granska och markera → kontaktark → prompt; video redigeras i sin egen zon.
- Provets layoutvillkor: `elementFromPoint` på review-canvas, dialogens kropp och fot, `scrollWidth <= innerWidth + 1` vid 390×844 och 1440×1000, och opacitet 1 / 0.45 på bildcellerna.

## Kontroll

1. `node --test web/tests/*.test.mjs`: 73/73.
2. `scripts\Verify-Web.ps1 -Suite release`: 27/27.
3. `node artifacts/verification/ui-redesign/shoot.mjs web artifacts/verification/ui-redesign/after`: jämför `matt.json` före och efter. Godkänt när bildytan börjar på y ≤ 260 och Ta bild ligger inom skärmen vid 1280×720 och 1366×768, Kopiera prompt syns utan inre rullning vid 1366×768 och scrollWidth = clientWidth i alla 20 lägen.
4. `impeccable detect --json web/index.html` en gång efter ändringarna.
5. Version 1.23.0 i `Directory.Build.props`, SUMMARY.md, commit och push till main. Publicering till sp1e.se först efter ditt ja.
