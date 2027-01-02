# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Simon använder ScreenPrompt för att visa och förklara ändringar för Claude Desktop och Codex Desktop på Windows. Produkten har också en separat native Windows-app.

## Product Purpose

Spela in en förklaring, granska innehållet och lämna över ett redigerbart promptutkast med valda, markerade bilder. Videon redigeras och exporteras separat.

## Operating Context

Webbversionen körs fristående i webbläsaren via en lokal statisk server. Simon har bekräftat arbetsgången spela in → granska och markera → kopiera prompt och valda bilder, och delegerat UI-utformningen. Ingen publik driftsättning ingår.

## Capabilities and Constraints

- Lokal hantering som standard. Ingen extern tjänst anropas i webbversionen.
- Inspelning, mikrofon och begärt datorljud; faktiskt ljudstöd beror på webbläsare och vald källa.
- Import, uppspelning, trimning, borttagna mittavsnitt och tidsstyrda svarta övertäckningar.
- Stillbilder med penna, ellips, rektangel, pil, text och svart övertäckning; sudda, ångra och gör om.
- Separat originalunderlag och redigerbart promptutkast. Webbversionen transkriberar inte ljud.
- Promptpaket med aktuellt utkast och valda utplattade PNG-bilder; video exporteras separat.
- Låg CPU- och RAM-användning styr implementationen: inga ständiga renderingsloopar i vila, inga tunga ramverk, inga modeller eller fjärrresurser i webbversionen.
- Webbläsarens urklipp ersätter inte Windows filurklipp. Faktisk inklistring i mottagarappar kräver handprov.

## Brand Commitments

Arbetsnamnet är ScreenPrompt. Gränssnittet använder svenska och konkreta handlingsnamn. Simon har valt att bygga UI:t direkt i den fungerande appen och granska resultatet i webbläsaren.

## Evidence on Hand

Implementationen finns i web/. Krav och fasplaner finns i .planning/. Syntetiska funktionella prov och resursmätningar finns lokalt under artifacts/verification/phase4; de är inte bevis för verkliga ljudenheter eller användaracceptans.

## Product Principles

- Granska det som faktiskt lämnar appen.
- Bevara skillnaden mellan original, redigerat innehåll och export.
- Visa aktuell uppgift och nästa handling tydligt.
- Förbruka resurser när användaren arbetar, frigör dem efteråt.

## Accessibility & Inclusion

Synligt, tangentbordstillgängligt val av systemtema, ljust och mörkt. Spara uttryckligt temaval där webbläsaren tillåter det. Alla verktyg ska kunna användas med tangentbord; exakta positionsfält kompletterar dragning i bilden.
