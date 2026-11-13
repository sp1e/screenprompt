# 261113-rst: Rensa arbete frågar först, temat sätts före cachen

Datum: 2026-11-13. Fortsättning på [261113-pol](../261113-pol-web-audit-polish/261113-pol-SUMMARY.md). Rättar två av de tre fynd som 1.19.0 lämnade från revisionen.

## Ändrat

- **Rensa arbete** frågar "Rensa allt arbete? Videon, bilderna, redigeringarna och texten försvinner." när det finns en video, ett pågående jobb eller annat arbete. Nej lämnar allt kvar och sätter statusraden "Arbetsytan är oförändrad.". En tom arbetsyta rensas utan fråga.
- Temat sätts innan den tillfälliga cachen startar. Förut väntade temat på cachen, så mörkt tema kunde visas ljust tills den var klar.
- Produktversion 1.20.0.

## Verifierat maskinellt

- 71/71 enhetstester och 27/27 browserprov. Provet har en check mer än förut.
- Den nya checken laddar sidan med en cache som dröjer 2,5 s och kräver mörkt tema inom 1,5 s.
- Ett nytt steg svarar nej på frågan och kontrollerar att videon och de markerade tidpunkterna finns kvar.
- Alla tidigare klick på **Rensa arbete** i provet svarar ja via `Workspace.reset()`.

## RED

- Browserprovet föll mot 1.19.0 på temachecken (TimeoutError efter 1,5 s).
- En provkopia utan temachecken föll mot 1.19.0 på "Rensa arbete asks before it clears work".

## Granskningen

En fristående granskning godkände ändringen: inget högt, ett medel och två låga. Rättat: temachecken väntar inte längre på sidans `load` (`waitUntil: 'commit'`), och nej ger en statusrad.

Kvar: en `page.once('dialog')` i provets annoteringscheck kan bli kvar om checken redan har fallit.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
- Frågan under en pågående inspelning har inget eget provsteg.

## Kvar från revisionen

- Redigeringskontrollerna är aktiva under bildserien.
- En ny inspelning eller import ersätter den öppna videon och dess redigeringar utan fråga.
