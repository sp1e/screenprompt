# ScreenPrompt

## What This Is
Ett personligt verktyg för Simon som fångar skärmbilder och korta skärminspelningar när han förklarar uppgifter för Claude Desktop och Codex Desktop. Windows-appen är huvudverktyget. Den fristående webbversionen 1.0 fungerar utan Windows-appen, med webbläsarens angivna funktionsgränser.

## Core Value
Granska en förklaring och kopiera korrekt prompttext och annoterade skärmbilder till AI:n utan att först spara manuellt.

## Requirements
### Validated
Inga levererade funktioner har ännu godkänts av användaren.
### Active
Se REQUIREMENTS.md. Hela den avtalade kravbilden finns kvar i roadmapen.
### Out of Scope
- Publika användarkonton, fleranvändardrift och publik lansering: verktyget är personligt.
- Direkt videoanalys i Claude/Codex som leveranskrav: användaren har valt text och manuella skärmbilder som AI-underlag. Videon ska fortfarande kunna redigeras och kopieras separat.
- Automatisk sändning av promptar: användaren granskar och skickar själv.

## Context
Kravintervjun genomfördes 2026-10-16 till 2026-10-17. Användaren gav därefter uttryckligt bygguppdrag och valde GitHub-kontot sp1e. Repo ska vara nytt och privat. Arbetsnamn: ScreenPrompt.
Datorn har Ryzen AI 7 PRO 350, cirka 64 GB RAM, Radeon 860M och .NET SDK 10.0.401. Lightshot är användarens referens för ritverktyg.

## Constraints
- Windowsappen ska starta med Windows, ligga vilande och använda lite CPU/RAM.
- Mål i vila: under 0,5 procent CPU och 100 MB RAM för samtliga egna processer. Mål måste mätas.
- Ingen permanent projektlagring utan explicit sparval. Arbetscache är tillåten och ska beskrivas ärligt.
- Lokal transkribering som standard; extern tjänst endast som aktivt tillval.
- Svenska och engelska, även blandat. Behåll originaltranskript och separat redigerbart promptförslag.
- Bevara sp1e-checkoutens befintliga filer. Projektet har en separat rot i Codex OUTPUTS.

## Key Decisions
| Beslut | Skäl | Status |
|---|---|---|
| Native Windows Forms och .NET 10 för Windows-grunden | Befintliga byggverktyg, Windows-urklipp, händelsestyrt bakgrundsläge | Vilomålen verifierade före/efter arbetsomgångar i 0.2 |
| Windows först, fristående webbfunktioner i senare fas | Användarens uttryckliga byggordning | Fastlagt |
| Prompt + manuella annoterade bilder är AI-underlag | Verifierbar överlämning utan krav på videostöd i AI-apparna | Fastlagt |
| Efterstopp-transkribering som standard, live som tillval | Begränsa samtidiga tunga arbetssteg | Fastlagt |
| Separat inspelningsprocess och FFmpeg vid behov | Frigör motor/ljudenheter efter jobb och håll förhandsvisningen till en bildruta | Implementerat i 0.2, tekniskt verifierat |
| Programvarukodning med låg latens för inspelning på måldatorn | Media Foundations hårdvaruväg gav bildfel; programvaruvägen klarade femminutersprov | Provad standard; FFmpeg-exportens AMD-väg verifierad separat |

Senast uppdaterad: 2026-10-18.

## Aktuell teknisk leverans

Windows 1.0.0 och webb 1.0.0-web är lokalt paketerade och tekniskt verifierade. Produktcommit: b0bb9be33a2fe3077dc85431fc64f65dd650d4e0. Fysisk användaracceptans: **human_needed**, enligt Simons uttryckliga val att leverera med handproven kvar. Befintlig Windows 0.3-installation och autostart har inte ersatts.

150 Windowskontroller mot paketets DLL-filer (26 + 29 + 9 + 9 + 51 + 26), 53 webbenhetstester och 18 browserprov mot extraherad webb. Separata prov för start/återanvändning/stopp, femminutersinspelning och tre resurscykler passerade. Ljust och mörkt tema granskades visuellt; systemval, beständighet, fokus och mobil ordning provades automatiskt. Se `docs/VERIFIERING-1.0.md` för resursmått, paketidentitet och provbegränsningar. Inga nya funktioner är markerade som användargodkända.
