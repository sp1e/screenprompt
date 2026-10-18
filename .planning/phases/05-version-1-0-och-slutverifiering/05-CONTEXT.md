# Fas 5: Version 1.0 och slutverifiering

Datum: 2026-10-18. Underlag: Simons uttryckliga uppdrag ”forts dev tills vi når version 1.0”. Fortsätt inom den avtalade kravbilden utan ny kravintervju.

## Decisions

- D-01: Leverera version 1.0.0 för Windows och 1.0.0-web för den fristående webben. Windows är huvudverktyget. Behåll befintliga funktioner och dokumenterade webbgränser.
- D-02: Lokal hantering är standard. Extern transkribering kräver aktivt val. Prompt, valda utplattade bilder och redigerad video behåller sina separata flöden.
- D-03: Håll CPU och RAM nere. Native tray får inte hålla motor, browser eller modell aktiv. Webbens hela browserträd och server redovisas separat från Windowsmålet under 100 MB.
- D-04: Gör tekniska prov först. Använd syntetiska medier och befintliga isolerade prov. Verklig skärm/mikrofon, ljudsynk, DPI, ny inloggning och faktisk Claude/Codex-inklistrning är fortsatt human_needed. Ett versionsnummer är inte användaracceptans.
- D-05: Paketen ska kunna spåras till ren källcommit och testade byte. Källkod till privata sp1e/screenprompt; binärer, modeller, medier och råkvitton under ignorerade artifacts. Ingen publik drift.
- D-06: Svensk UI-text ska ange funktioner och handlingar. Kör stop-slop på ändrad prosa; bevara nuvarande design, tema, tangentbordsstöd och dokumenterade beslut.

## Discretion

Åtgärda konkreta releaseluckor, samordna versionsmetadata, gör byggning och verifiering reproducerbara. Lägg inte till nya produktfunktioner för att fylla en version. Build får inte ersätta körande installation, ändra autostart eller installera delade modeller som dold sidoeffekt. Befintliga start-/promoteringsskript får finnas kvar som historiska fasverktyg, men 1.0-guiden ska visa den verifierade vägen.

## Deferred Ideas

Inga nya produktidéer ingår. Publik drift, konton, automatisk sändning till AI-appar och utökad webbfunktionalitet ligger utanför befintlig omfattning.

## Success boundary

Fas 5 kan avsluta den tekniska 1.0-leveransen efter aktuella paketprov. Full produktacceptans och öppna krav för fysisk miljö förblir human_needed. Kvarstående handprov ska ha en samlad lista som länkar till fas 2–4, inte döljas genom nya kryss.
