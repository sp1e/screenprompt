# 261030-und: Ångra efter Ta bort

Datum: 2026-10-30. Fortsättning på [261030-mov](../261030-mov-web-move-markers/261030-mov-SUMMARY.md).

## Ändrat

- **Ta bort** på ett klipp, en svart ruta, en ram eller en markerad tidpunkt visar knappen **Ångra** bredvid **Rensa arbete** och flyttar fokus dit. Statusraden säger till exempel "Klipp 1 togs bort. Tryck på Ångra eller Ctrl+Z om det var fel."
- **Ångra** lägger tillbaka listorna som de var före borttagningen. Fokus hamnar på **Ta bort** för den återställda posten, och statusraden säger "Klipp 1 är tillbaka."
- Ctrl+Z, eller Cmd+Z på Mac, trycker **Ångra** när fokus inte står i ett textfält. I ett fält gäller fältets egen ångra. Tangenten gör inget medan bildredigeringen är öppen.
- Ångra gäller ett steg. `undo` sparar referenserna till `edits` och `markers` före och efter borttagningen. Varje annan ändring ersätter objekten, så `renderUndo` döljer knappen så snart de skiljer sig. Det gäller **Rensa**, en ny import, **Markera**, **Flytta hit** och en öppnad redigeringsfil. Provet bevisar det bara för **Markera**; för de andra följer det av koden.
- En återställd tidpunkt avbryter inte en pågående **Ändra** av ett klipp eller en övertäckning.
- Produktversion 1.14.0.

## Verifierat maskinellt

- 65/65 enhetstester och 26/26 browserprov. Provet tar bort tidpunkt 1, kräver statusraden och fokus på **Ångra**, ångrar och kräver båda tidpunkterna och fokus på **Ta bort tidpunkt 1**. Ctrl+Z i ett tidsfält ångrar inte, men Ctrl+Z utanför fält gör det. Efter en ny borttagning försvinner **Ångra** när M markerar en tidpunkt. För klipp provas **Ångra** efter **Ta bort klipp 1**.
- RED: provet föll mot 1.13.0 på statusraden, som stod kvar på "Tidpunkt 1 flyttad till 1,00 s." efter borttagningen.

## Granskningen

En fristående granskning fann inget högt eller medel och tre låga fynd. Ingen väg muterar `edits` eller `markers`, och alla vägar som ersätter dem ritar om listorna och därmed **Ångra**.

- CSS-regeln för `.title-actions` hamnade under `.prompt-panel`, så den träffade aldrig, och `.prompt-panel .section-title p` tappade sitt prefix. Båda är rättade.
- **Ångra** stängdes inte av under ett jobb eller medan en bild öppnades, och Ctrl+Z gjorde då tyst ingenting. `controls()` ritar nu om knappen, den är avstängd i de lägena, och Ctrl+Z lämnas då åt webbläsaren.
- En designgenomgång för 1.15.0 fann följden av samma fel: efter en export förblev **Ångra** avstängd tills något annat ritades om, eftersom bara `renderEditLists` i exportens början rörde knappen. `renderUndo()` i `controls()` rättar också det. Det har inget eget browserprov än; 1.15.0 lägger till ett.
- Provet täcker inte **Ångra** för svarta rutor och ramar, eller att knappen försvinner vid **Rensa**, import och öppnad redigeringsfil. Det står ovan.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- Cmd+Z på Mac. Provet trycker bara Ctrl+Z.
