# Verifiering av Windows 0.3

Datum: 2026-10-18. Fas 3:s tekniska kärna omfattar lokal transkribering, en separat promptarbetsyta, valt bildurval och uttryckliga tillval för live och extern transkribering. Fasens fulla acceptans är fortfarande `human_needed`: svenska, naturligt blandat språk, faktiska ljudenheter och mottagarinklistrning återstår.

## Levererad funktion

Efter inspelningsstopp kan appen automatiskt transkribera lokalt. Användaren väljer mikrofon/datorljud för transkribering oberoende av videons exportmix. Det förberedda ljudet följer den behållna tidslinjen, inklusive trim, mittklipp, källförskjutningar och tystnadsutfyllnad. Saknat valt sidospår ger fel; appen ersätter det inte med en oönskad mix.

Originalutskriften visas skrivskyddad. Ett separat promptutkast innehåller hela originaltexten med en enkel inramning och kan redigeras. Förslaget använder ingen generativ språkmodell och hittar inte på uppgifter. Eget utkast bevaras vid ny transkribering. Ändrat ljudunderlag ger en upplysning om att originalutskriften kan vara inaktuell.

Användaren kryssar i och ordnar färdigmarkerade bilder. Kombinerad kopiering lägger aktuell prompttext och enbart valda utplattade PNG-filer i ett beständigt Windows-urklipp. En bild avkodas åt gången. Pixelrektanglar gör kopieringen oberoende av källbildens DPI. Inga dolda original, extra bilder, projektarkiv eller videofiler följer med. Separata knappar kopierar text respektive bilder; videon kopieras fortsatt från videogranskningen.

Projektformat 2 bevarar original, eget utkast, bildurval och ordning. Format 1 öppnas med tom promptarbetsyta. Projekt sparas på begäran. Temporära modelljobb använder låsta sessioner i `models/jobs` med sjudagarsstädning och en mjuk gräns på 5 GiB; en avslutad normal körning tar bort sin egen ljud-/JSON-katalog. Djupa inspelningssökvägar förs inte vidare som native motorns arbetskatalog.

Livetext är avstängd som standard. Den bearbetar lokala 20-sekundersbitar i följd och bygger ingen kö av äldre förhandsbitar. Vid eftersläpning visas att äldre bitar hoppades över. Slututskriften efter stopp använder hela det valda underlaget. Extern transkribering kräver egen HTTPS-konfiguration och godkännande för varje jobb. API-nyckeln skyddas med DPAPI för aktuell Windows-användare och ingår inte i projekt. Ingen automatisk molnreserv eller sändning till Claude/Codex finns.

## Teknisk omfattning

150 kontroller i sex sviter:

| Svit | Antal | Belägg |
|---|---:|---|
| Windows och integration | 26 | Ljudkälla och dekodade PCM-värden, verklig CLI, redigerat utkast, portabelt projekt, förälder/barn-stängning, livebitar, beständigt kombinerat urklipp och tidigare bild-/videokopiering |
| Media och projekt | 29 | Tidslinje/export, valda sidospår, offset/tystnad/16 kHz PCM, avbrott, fingerprint, format 1/2, text-/manifestgränser och cacheägarskap |
| Inspelningskontrakt och PCM | 9 | Separata källor, monotona paket, validering och avgränsade sökvägar |
| Videogranskningens stängning | 9 | Avbruten och accepterad stängning, aktiv session, normal stänglogik och inga kvarvarande granskningsfönster |
| Transkriptionsmotor | 51 | Faktisk lokal engelska, SHA/proveniens, tystnad, timeout, verkligt avbrott, en aktiv motor, installationsintegritet, extern protokolladapter och död native process även efter värdkrasch |
| Promptgranskning | 26 | Skrivskyddat original, eget utkast, dynamiskt projektägarskap, bildordning, godkännande, fel/avbrott, stängning och båda teman |

`Verify-Phase3.ps1` kopierar kandidatens exakta DLL-filer till testvärdarna och jämför identitet. Sammanställningen underkänner misslyckade eller överhoppade kontroller. Testverktyget säkerhetskopierar befintligt urklipp, inklusive Windows-bilder som kräver `GetImage`, och återställer det bara om det inte ändrats utifrån. Inga verkliga mikrofoner, datorloopback eller användarskrivbord ingår.

Det engelska talet genererades lokalt för provet. Motorn återgav förväntad text och metadata. Liveprovet använde syntetiskt PCM med inspelarens ännu ofinaliserade 44-byte-header, gav första bitens ord, hoppade till ett senare intervall med synlig upplysning och tog bort egna arbetsfiler vid avbrott. Det fastställer inte fysisk inspelning eller språkblandning med användarens röst.

Externa prov använder en injicerad transport i processen. De verifierar godkännande, HTTPS, valda WAV-byte, modell/språk, begränsade svar, avbrott och att fel inte återger nycklar eller tjänstens svarskropp. Ingen faktisk leverantör anropades och inget inspelat ljud laddades upp. Svensk röst saknades i den undersökta lokala TTS-uppsättningen; engelskt prov ersätter inte svensk kvalitetsbedömning.

Promptvyn har granskats i ljust och mörkt tema vid minsta provade storlek. Texten för ett avstängt överföringsval ritas uttryckligt med temats textfärg, eftersom Windows annars kunde rita svart text på mörk bakgrund. De dolda UI-proven ändrar inte användarens fokus; stängningsprovet använder normal produktlogik och tillåter att användaren växlar mellan andra program.

## CPU och minne

Måldator: Windows x64, Ryzen AI 7 PRO 350, 16 logiska processorer, 64 GB RAM. CPU är summan av observerat eget processträds CPU-tid delat med väggtid och antalet logiska processorer. Minnet är summan av processernas Working Set respektive Private Bytes. MiB betyder 1 048 576 byte. Gränsen i vila är 100 000 000 byte för **båda** minnesmåtten och CPU under 0,5 procent.

| Prov | CPU i genomsnitt | Högst Working Set | Högst Private Bytes | Resultat |
|---|---:|---:|---:|---|
| Ren tray-start, 15 s uppvärmning + 60 s prov | 0,0000 % | 46,14 MiB | 10,62 MiB | Båda vilomålen klarade |
| Vila efter två slutförda jobb, ett avbrott och promptgranskning, 15 + 60 s | 0,0029 % | 83,68 MiB | 29,21 MiB | Båda vilomålen klarade |
| Aktivt syntetiskt filprov, cirka 23,07 s | 1,84 % observerat | 245,14 MiB | 680,53 MiB | Alla observerade processer avslutades |

Ingen tvingad GC, arbetsminnestrimning eller modellkörning ingår i vilofasen. Efterprovet kör tre cykler i en verklig tray-process och behåller den inför mätningen. Aktivprovet omfattar förberedelse, två lokala modelljobb, ett avbrott, dolda promptfönster och städning. Det läser bara syntetiskt filunderlag. Pollning med CIM och 100 ms paus kan missa mycket kortlivade hjälpprocesser; aktiv CPU redovisas därför som observerad, inte som en exakt övre gräns. Det är inget femminutersprov eller prov av samtidig verklig inspelning och livetext.

Modellen använder en separat CPU-process, två trådar, girig avkodning och BelowNormal-prioritet. Aktiv transkribering använder mer minne än tray-vila. Private Bytes och resident Working Set ska inte likställas. Modellen ligger inte kvar i tray-processen efter jobb. Se `BEROENDEN.md` för fast motorversion, modell, licenser och integritetskontroll.

## Identitet och lokala bevis

Produktkoden byggdes från `3a29f3e` (full revision finns i DLL-filens ProductVersion). Senare dokumentations-/paketeringscommit ändrar inte dessa produktbyte.

| Ämne | SHA-256 |
|---|---|
| ScreenPrompt.dll | `D946ED33882F0FCDABB37CFD3A9335CB82718B967A21A91B3262A662266C9319` |
| ScreenPrompt.Media.dll | `A627CA213C0B7829DB3BB5B593CC111EC0A296A1BD4669C267D3F8D706CFD0B3` |
| ScreenPrompt.Transcription.dll | `BBF04C53BF99F5CDA1F21320F680D77FA678C19CDC7C5326F8D55F73EDA86543` |
| capture/ScreenPrompt.CaptureWorker.dll | `B72DC900DBE8505590573494D8856D8640BB5328E7E05557ACD1E886E82B1FF1` |

Under `artifacts/verification/phase3/` ligger `suite.json`, de sex sviternas rapporter, `active-transcription.json`, `active-cycles.json`, `transcription-cycles.json` och de två `idle-*.json`. Paketets kompletta fil-/ZIP-hashar finns i `artifacts/packages/manifest-0.3.0.json`. `delivery.json` binder verifierad kandidat, installerad katalog och återgångskatalog. Binärer, modeller, testljud, utskrifter och lokala bevis ingår inte i Git.

Leverans: Windows 0.3.0, 36 filer verifierade både som ZIP-poster och i installerad katalog. ZIP SHA-256: `3C5B26C931E7938FC8FEE14FB7B8A612B7DFE0190E27B4560713A106C5EA4EBC`. Paketets källcommit är `842dc1eaabee6ead465e0f1b6befe67f1297e0ad`; `productVersion` i manifestet visar produktrevisionen ovan. Tidigare 0.2-installation finns i `artifacts/rollback/before-0.3-20261018-084324`.

`installed-status.json` i fas 3:s beviskatalog verifierar version 0.3.0, rätt DLL-hash, en tray-instans, extra start med avslutskod 0, noll egna barnprocesser i vila och exakt citerad autostartregistrering. En faktisk ny inloggning är inte provad.

## Återstående acceptans

Följ `MANUELL-VERIFIERING-FAS-3.md`: svenska, engelska/blandat tal, riktiga ljudkällor och synk, verklig livetext under inspelning, faktisk vald extern leverantör, båda mottagarapparnas inklistring och användarens skalning/tangentbord. Fas 2:s öppna prov för skärmmål, blandad DPI, ritläge och ny Windows-inloggning kvarstår. STT-01 och full fas 3 hålls öppna tills dessa obligatoriska kvalitets-/tillvalsprov är klara. Fas 4 har inte påbörjats.
