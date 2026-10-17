# Verifiering av ScreenPrompt 0.1

Datum: 2026-10-17. Miljö: Windows x64, .NET 10.0.12, AMD Ryzen AI 7 PRO 350 med 16 logiska processorer och Radeon 860M.

## Identitet

Produktkällkod: `42556d350700bf5f5fd9f8b7afb3db65ad44ecd7`.

SHA-256 för testad och publicerad `ScreenPrompt.dll`:
`17BAA968FC39F65F3C489758FFCA0FF7F092094449CA3F34CF0E7FC93197463C`.

ZIP-paketets SHA-256:
`444E05B5B92B3AB3ED39AB73CC16132AB8119001C747E566BABCAA2659BA7702`.

Paketeringen läste samtliga ZIP-poster och jämförde längd och hash med releasefilerna. Manifestet finns lokalt i `artifacts/packages/manifest.json`. Appen kräver .NET 10 Windows Desktop Runtime; den finns på måldatorn.

## Maskinella kontroller

Releasebygget gav noll varningar och noll fel. Samtliga 17 kontroller passerade utan överhoppade fall. De provar markeringsverktyg, opak övertäckning och platt PNG, ångra/gör om, negativt skärmursprung, validerade inställningar och temaval, citerad autostartsträng, kortkommandokonflikt, texturklipp och beständigt bild-/filurklipp efter avslutad producentprocess. Videoprovet använder en verklig MP4 och jämför byteinnehållet efter kopiering. Föregående urklipp återställdes.

Huvudfönster och editor renderades med syntetiska bilder i ljust och mörkt tema och granskades visuellt. Det fångar inte en fysisk skärm. Fyra lokala bilder finns i `artifacts/verification/ui/`.

Tolv dolda öppna–uppdatera–stäng-cykler gav samma antal GUI-resurser i varje cykel: 30 GDI och 19 USER. Ingen tvingad GC eller trimning av Working Set används i slutprovet. Avslutskod 0 ingår i verifieringsskriptets krav.

## Prestanda

Mätningen väntar 15 sekunder före 60 prov. CPU anger egen processfamiljs CPU-tid dividerad med väggtid och 16 logiska processorer. Minnet summerar Working Set respektive Private Bytes för appen och observerade egna barnprocesser. Inga sådana barnprocesser användes i denna grundversion. Mål: genomsnittlig CPU under 0,5 procent och båda minnesmåtten under 100 000 000 byte i vila.

| Tillstånd | CPU i genomsnitt | Högsta Working Set | Högsta Private Bytes |
|---|---:|---:|---:|
| Ny bakgrundsstart | 0,000 % | 46,02 MiB | 10,73 MiB |
| Vila efter 12 editorcykler | 0,000 % | 84,21 MiB | 32,73 MiB |

Båda proven klarade målen. Provperioderna var 60,81 respektive 60,88 sekunder. Noll betyder att provperioden inte gav någon registrerad CPU-tidsökning; appstart och aktiv redigering kostar CPU. Proven bevisar inte ett minnestak för godtyckligt stora bilder eller kommande videoinspelning. JSON-underlag: `artifacts/verification/idle-fresh-tray.json`, `idle-after-editor-cycles.json` och `editor-cycles.json`.

## Hårdvarukodning

FFmpeg kodade två sekunder syntetiskt material med AMD:s `h264_amf`. ffprobe och full avkodning bekräftade H.264, 1280 × 720, 30 bilder/sekund och 60 bildrutor. Filen var 2 824 635 byte. Detta visar kodartillgång; skärm-/ljudinsamling, synkronisering, inspelningsbelastning och videoredigering återstår.

## Acceptans som återstår

Autostart är registrerad för aktuellt Windows-konto och appen kör i bakgrunden. En andra start med `--tray` avslutades med kod 0 och behöll samma enda process utan huvudfönster. Uppgifterna finns i `artifacts/verification/installed-status.json` och `lifecycle.json`.

Se `MANUELL-VERIFIERING.md` för områdesval och kortkommando på den fysiska datorn, blandad DPI, oskickade inklistringsprov i Claude Desktop och Codex Desktop samt bakgrundsstart efter en ny Windows-inloggning. Interna urklippsformat bevisar inte att en viss mottagare tar emot dem.

Fas 2–4 återstår: inspelning och video-/ljudredigering, transkribering och promptförslag samt fristående webbversion. Denna leverans innehåller Windows-grunden och tekniska bevis för den.
