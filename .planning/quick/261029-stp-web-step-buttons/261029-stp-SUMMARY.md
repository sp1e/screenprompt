# 261029-stp: stegknappar vid Spela

Datum: 2026-10-29. Fortsättning på [261029-len](../261029-len-web-kept-length/261029-len-SUMMARY.md).

## Ändrat

- Knapparna **−0,1 s** och **+0,1 s** bredvid **Spela**. De pausar och söker 0,1 s bakåt eller framåt i källtid, mellan 0 och 0,05 s före filens slut, samma gräns som markeringarna. Tillsammans med **Nu** kan en start- eller sluttid väljas på tiondelen.
- `title` på knapparna: "Bakåt 0,1 s" och "Framåt 0,1 s". I mobilbredd ligger de på en egen rad under tidkoden.
- Produktversion 1.8.0.

## Verifierat maskinellt

- 59/59 enhetstester och 22/22 browserprov. Nu-provet söker till 2,5 s, väljer +0,1 s två gånger och −0,1 s en gång, och kräver 2,6 s ± 0,02 s och tidkoden "2,6x / …" innan Nu-knapparna provas.
- Provets skärmbilder visar spelraden i 1440 px och i mobilbredd.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
