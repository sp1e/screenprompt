# 261029-len: exportens längd och decimalkomma i listorna

Datum: 2026-10-29. Fortsättning på [261029-org](../261029-org-web-original-download/261029-org-SUMMARY.md).

## Ändrat

- Under klipplistan i **Trimma och klipp** står `#keep-info`, till exempel "Exporten behåller 3,00 s av 6,00 s, i 2 avsnitt." `renderEditLists()` räknar summan från `keepIntervals()`, samma intervall som exporten använder. Exportens säkerhetsmarginal på upp till 65 ms per avsnitt ingår inte.
- Listorna för klipp, svarta rutor och ramar skrev tider med punkt ("Klipp 1: 2.00–4.00 s"). De skriver nu decimalkomma, som tidkoden och statusraden.
- Produktversion 1.7.0.

## Verifierat maskinellt

- 59/59 enhetstester och 22/22 browserprov. Exportprovet med trimning 0,5–5,5 s och klipp 2–4 s kontrollerar listraden "Klipp 1: 2,00–4,00 s" och raden "Exporten behåller 3,00 s av 6,0x s, i 2 avsnitt." Ramprovet kräver decimalkomma i ramlistan.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
