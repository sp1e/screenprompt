# 261118-und: sparat ja släpps vid källbyte, provsteg för ångra-meningen

Datum: 2026-11-18. Fortsättning på [261115-rec](../261115-rec-web-record-guard/261115-rec-SUMMARY.md). Stänger det som 1.21.1 och 1.22.0 lämnade öppet.

## Ändrat

- Det sparade svaret från ett sent ja på **Starta inspelning** nollställs när en ny video tas emot och vid **Rensa arbete**. Förut höll appen kvar referenser till den frigjorda videon tills nästa inspelning. Beteendet för användaren ändras inte: en ny video är alltid ett nytt objekt, så ingen fråga hoppades över av misstag.
- Browserprovet tar bort en ram, svarar nej på importfrågan och kontrollerar att frågan slutar med "Den senaste borttagningen går inte längre att ångra." och att **Ångra** fortfarande återställer ramen. Tillägget i 1.21.1 hade förut bara enhetstest.
- Produktversion 1.22.1.

## RED

Ingen RED-körning. Provsteget beskriver beteende som redan finns i 1.22.0, och nollställningen går inte att observera i gränssnittet.

## Nedladdningen som avbröts

I 1.21.0 föll exportchecken "delayed playback export preserves duration, masks and excludes middle segment" en gång på `'canceled' !== null`. Playwright rapporterar varje avbruten nedladdning i Chromium som `canceled`. Appen återkallar nedladdningsadressen först efter 30 s, och cachen rensar bara filer som ingen håller lås på. Ingen av dem förklarar felet. Felet kom under hög processorlast från andra sessioner. Det kom inte tillbaka i tre körningar efter varandra med 1.22.1 (27/27 alla tre) eller i körningarna för 1.22.0. Orsaken är inte fastställd.

## Provkörningar

- 73/73 enhetstester och tre browserprov mot 1.22.1, alla 27/27.

## Inte verifierat

- Handprov i en vanlig webbläsare på sp1e.se.
