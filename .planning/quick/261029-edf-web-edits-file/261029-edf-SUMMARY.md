# 261029-edf: spara och öppna redigeringar

Datum: 2026-10-29. Fortsättning på [261029-stp](../261029-stp-web-step-buttons/261029-stp-SUMMARY.md).

## Varför

Arbetsytan försvinner med fliken. Med originalet från 1.6.0 och en fil med redigeringarna kan arbetet fortsätta i en ny flik.

## Ändrat

- `lib/domain.mjs`: `editsDocument()` skriver formatet `screenprompt-web-edits`, version 1, med videons längd och bildstorlek, trimning, mittklipp, svarta rutor och ramar, beskärning och markerade tidpunkter. Ingen video, inga bilder och ingen text följer med.
- `readEditsDocument()` läser filen utan att lita på den: högst 256 KiB, rätt format och version, längd, bredd och höjd som tal, längden inom 0,1 s och samma bildstorlek som den öppnade videon, högst 64 mittklipp, 64 övertäckningar och 24 tidpunkter. Alla värden går genom `interval()`, `validateEdits()` och `markerTimes()`, så bara kända fält med giltiga tal och färger följer med.
- Knapparna **Spara redigeringar** och **Öppna redigeringar** mellan beskärningen och exporten. Filnamnet bygger på källans namn, till exempel `three-segments-redigeringar-1.json`. En fil för en annan video ger ett fel och ändrar ingenting.
- `.file-button` ser avstängd ut när fältet i den är avstängt.
- Produktversion 1.9.0.

## Verifierat maskinellt

- 60/60 enhetstester. Det nya testet sparar och läser tillbaka trimning, klipp, en ram och beskärning, och avvisar en annan längd eller bildstorlek, främmande JSON, version 2, text i bildstorleken, 65 mittklipp, en ogiltig färg, text som tid och en fil över 256 KiB.
- 23/23 browserprov. Det nya provet lägger trimning, klipp, en ram och beskärning, sparar filen, rensar arbetet och importerar samma video igen. En kopia med längden 9 s ger felet och lämnar listorna tomma. Den riktiga filen återställer klipplistan, rutlistan, raden om exportens längd, beskärningsraden och trimfälten exakt.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
