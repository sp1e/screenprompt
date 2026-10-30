# 261030-uim: Ångra efter Ta bort bild

Datum: 2026-10-30. Fortsättning på [261030-und](../261030-und-web-undo-remove/261030-und-SUMMARY.md).

## Ändrat

- **Ta bort bild N** går att ångra med samma knapp och samma Ctrl+Z som klipp, övertäckningar och tidpunkter. Statusraden säger "Bild 2 togs bort. Tryck på Ångra eller Ctrl+Z om det var fel." och efter **Ångra** "Bild 2 är tillbaka.". Fokus går till **Ångra** och sedan till **Ta bort bild 2**.
- Bilden kommer tillbaka som samma objekt på samma plats: PNG, miniatyr, markeringar och kryss.
- `PromptModel` har en räknare, `revision`, som ökar när en bild läggs till, flyttas, tas bort eller läggs tillbaka. En flytt som inte sker och en borttagning av ett id som saknas ökar den inte. En kryssruta ändrar inte listan och avslutar inte ångra-läget.
- Ny metod `restore(image, index)`, som klämmer index och kastar samma fel som `addImage` vid tolv bilder.
- Miniatyrens blob-URL frigörs först när ångra-läget slutar: vid nästa ändring av listorna, vid **Rensa** och när sidan stängs.
- Produktversion 1.15.0.

## Verifierat maskinellt

- 66/66 enhetstester och 26/26 browserprov. Enhetstestet provar samma objekt på samma plats, kryss som följer med, en flytt som inte sker, borttagning av ett id som saknas, index förbi slutet och gränsen på tolv bilder.
- Browserprovet avkryssar bild 2, tar bort den och kräver 5 / 12, statusraden och fokus. **Ångra** ska ge samma etiketter, miniatyr-URL:er och kryss som före. Ctrl+Z gör samma sak. Miniatyrens URL lever kvar efter borttagningen och efter **Ångra**, och en kryssruta avslutar inte ångra-läget. Efter **Ta bort bild 1** och **Flytta bild 1 nedåt** är **Ångra** dold och miniatyrens URL frigjord. En ändrad trimning avslutar också ett bild-ångra. Efter en borttagning följd av en export är **Ångra** aktiv igen, vilket täcker luckan från 1.14.0. **Rensa** frigör alla URL:er, även den som ångra-läget höll.
- RED: enhetstestet föll på att `revision` saknades (`undefined !== 0`). Browserprovet föll mot 1.14.0 på "The removed thumbnail stays alive while it can come back", eftersom 1.14.0 frigör miniatyren direkt.

## Granskningen

En fristående granskning fann inget högt, ett medel och fyra låga fynd. Alla vägar som ändrar bildlistan ökar `revision`, och ingen blob-URL läcker eller frigörs medan bilden visas.

- Medel: en bild kan tas bort under en export eller inspelning, när **Ångra** är avstängd. Statusraden lovade ändå Ångra och fokus gick förlorat. Nu säger statusraden bara "Bild N togs bort." i det läget. Det har inget browserprov, eftersom exporten i provet är för kort för att klicka mitt i.
- Lågt: provet jämförde bara miniatyrens URL som text, provade inte kryssrutan och inte att en ändrad redigering avslutar ett bild-ångra. Alla tre är tillagda.
- Lågt, inte åtgärdat: `reset()` tömmer `model.images` utanför modellen utan att öka `revision`. `dropUndo()` körs strax före, så det ger inget fel i dag.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- Att sidans `pagehide` frigör miniatyren. Provet stänger inte sidan.
