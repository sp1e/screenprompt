# 261029-stp: stegknappar vid Spela

Datum: 2026-10-29. Fortsättning på [261029-len](../261029-len-web-kept-length/261029-len-SUMMARY.md).

## Ändrat

- Knapparna **−0,1 s** och **+0,1 s** bredvid **Spela**. De pausar och söker 0,1 s bakåt eller framåt i källtid, mellan 0 och 0,05 s före filens slut, samma gräns som markeringarna. Tillsammans med **Nu** kan en start- eller sluttid väljas på tiondelen.
- `title` på knapparna: "Bakåt 0,1 s" och "Framåt 0,1 s". I mobilbredd ligger de på en egen rad under tidkoden.
- Produktversion 1.8.0.

## Verifierat maskinellt

- 59/59 enhetstester och 22/22 browserprov. Nu-provet söker till 2,5 s, väljer +0,1 s två gånger och −0,1 s en gång, och kräver 2,6 s ± 0,02 s och tidkoden "2,6x / …" innan Nu-knapparna provas.
- Provets skärmbilder visar spelraden i 1440 px och i mobilbredd.

## 1.9.1

En fristående granskning av sp1e/sp1e.se#402 fann tre låga fynd. Webb 1.9.1 rättar dem, se [261029-edf](../261029-edf-web-edits-file/261029-edf-SUMMARY.md): **+0,1 s** vid videons slut flyttade spelhuvudet 0,05 s bakåt, knapparna saknade tillgängligt namn, och ett steg medan **Spela** väntade kunde låta videon spela vidare eller lämna knappen på **Pausa**.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
