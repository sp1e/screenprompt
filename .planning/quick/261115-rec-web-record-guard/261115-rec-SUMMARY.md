# 261115-rec: Starta inspelning frågar före källbyte

Datum: 2026-11-15. Fortsättning på [261113-src](../261113-src-web-source-guard/261113-src-SUMMARY.md). Rättar de två punkter som granskningen av 1.21.0 lämnade kvar.

## Ändrat

- **Starta inspelning** ställer samma fråga som importen innan en ny inspelning ersätter en video med arbete: en inspelning som inte är nedladdad, en borttagning som går att ångra, redigeringar, markerade tidpunkter eller en exporterad video. Nej ger statusraden "Den öppna videon är kvar." och källväljaren öppnas inte.
- Webbläsaren öppnar källväljaren bara inom cirka 5 sekunder efter klicket. Uppmätt i Chromium: aktiveringen fanns kvar efter ett svar på 3 s men inte efter 6 s, även medan dialogen var öppen. Ett senare ja ger statusraden "Välj Starta inspelning igen för att välja vad som ska spelas in.", och nästa klick öppnar källväljaren utan fråga. Ändras videon, redigeringarna, tidpunkterna, exporten eller ångra-läget innan dess frågar appen igen.
- En trimning som sparas oförändrad räknas inte längre som en redigering. Slutfältet visar längden avrundad nedåt till millisekunder, så `hasSourceWork` och frågan i **Öppna redigeringar** jämför nu mot `floorDecimals(duration)`.
- Produktversion 1.22.0.

## RED

- Enhetstestet föll på att ett oförändrat slutvärde (`floorDecimals(6,0437)`) räknades som arbete.
- Browserprovet föll mot 1.21.1 (`git archive HEAD web`) på "Starta inspelning asks before a new recording replaces a video with work" efter 9 godkända checkar.

## Granskningen

En fristående granskning gav inget högt fynd, ett medel och två låga. Alla tre är rättade:
- Medel: ett sparat ja gällde så länge samma video var öppen, även om arbete lades till. Nu sparas en ögonblicksbild av video, redigeringar, tidpunkter, export och ångra-läge, och frågan hoppas bara över när alla fem är oförändrade.
- Lågt: **Öppna redigeringar** jämförde slutet mot den oavrundade längden.
- Lågt: provet saknade ett steg för ett ja som inte längre gäller. Provet lägger nu till ett klipp efter ett sent ja och kontrollerar att frågan kommer igen.

Codex kunde inte granska sp1e/sp1e.se#535, eftersom kvoten för kodgranskning var slut. En andra fristående granskning av den slutliga diffen godkände ändringen. Den hittade inga muteringar på plats som jämförelsen med `===` missar. Ett lågt fynd står kvar: ögonblicksbilden nollställs inte vid Rensa arbete eller import. Den håller då kvar referenser, men eftersom en ny video alltid är ett nytt objekt hoppas ingen fråga över av misstag.

## Provkörningar

- 73/73 enhetstester och 27/27 browserprov mot 1.22.0. Paket 1.22.0: SHA-256 B4A43791…A152, 51 866 byte; paketprovet gav 27/27.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se, med en riktig källväljare.
- Provets sena svar väntar 6 s mot Chromiums gräns på cirka 5 s. Ändrar Chromium gränsen faller steget.
