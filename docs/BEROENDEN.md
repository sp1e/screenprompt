# Beroenden för Windows 1.0

- .NET 10 Windows Desktop Runtime. SDK behövs vid byggning.
- ScreenRecorderLib 7.0.1, låst NuGet-version med `packages.lock.json`. Endast inspelningsprocessen laddar native biblioteket. MIT-texten följer med i `capture/LICENSE.ScreenRecorderLib.txt`. Källa: https://github.com/sskodje/ScreenRecorderLib och https://www.nuget.org/packages/ScreenRecorderLib/7.0.1.
- Microsoft Visual C++ x64 Runtime och Windows Media Foundation behövs för inspelning. Båda kontrollerades på måldatorn. Appen installerar inga Windows-komponenter. Uppströmskrav: https://github.com/sskodje/ScreenRecorderLib#readme.
- FFmpeg/ffprobe 8.1.2 från befintlig lokal installation på måldatorn. Binärerna kopieras inte till repo eller ZIP. Installationen har egen licens-/bygginformation. Dokumentation: https://ffmpeg.org/ och https://ffmpeg.org/legal.html.

FFmpeg och ffprobe får endast använda lokala fil-/pipeprotokoll. Ett syntetiskt playlistprov kontrollerar att probe och avkodning inte gör nätverksanslutning. Fas 2 använder ingen extern AI-tjänst. Fas 3 har en uttryckligt konfigurerad extern transkribering som tillval.

## Lokal transkribering

whisper.cpp 1.9.2, Windows x64 CPU-paket, kör som separat process med två trådar, en processorgrupp, girig avkodning och BelowNormal-prioritet. GPU används inte. Alla lokala jobb delar en kö med en aktiv motor. Modellen laddas bara i barnprocessen och frigörs när jobbet slutar. Windows Job Object avslutar den även om värdprocessen dör.

- Motorarkiv: `https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.2/whisper-bin-x64.zip`, 8 194 445 byte. SHA-256: `49dcc16de826f20bd53d44f947a1ae49dfa81f86cad67a64d80820cb192d674a`.
- Flerspråkig modell `ggml-base-q5_1.bin`, 59 707 625 byte. Fast revision `5359861c739e955e79d9a303bcbc70fb988958b1` i `ggerganov/whisper.cpp` på Hugging Face. SHA-256: `422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898`.
- `WhisperPins.cs` låser även namn, storlek och hash för de 13 tillåtna motorfilerna. SDL, server och andra uppströmsverktyg följer inte med. Motorlicensen ligger i `transcription/LICENSE-whisper.cpp.txt`; modellens MIT-text följer modellinstallationen.
- Modellfilen ligger i appens datamapp under `models`, utanför ZIP och Git. Knappen för modellinstallation hämtar och verifierar filerna på ditt initiativ. Därefter fungerar lokal transkribering utan nätverk. Byggskriptet kopierar endast redan hämtade, hashkontrollerade motorfiler till kandidaten. Det installerar eller uppdaterar ingen delad modell och hämtar inga transkriberingsberoenden.

Valet av 1.9.2 följer den faktiska Windows-utgåva som undersöktes och provades. Det är inte ett påstående om senaste källversion. Auto-läge upptäcker språk för jobbet; det garanterar inte korrekt igenkänning av varje språkbyte mitt i en mening. Tyst digitalt ljud ger tom utskrift utan motorstart. Brus kan fortfarande ge felaktiga ord och kräver granskning.

Windows Graphics Capture används för fönster och Desktop Duplication för skärm/område. Inspelningens provade standard är H.264 med CPU, låg latens, Baseline och CBR. En begärd hårdvaruflagga bevisar inte vilken transform som används. Bildrutor och resursprov avgör vad som godkänns. Se https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-encoder.

Native AAC-mix har inspelningens gemensamma ljud-/videotidslinje. Separata WAV-källor bevaras med monoton callbacktid och tystnadsutfyllnad. SRL:s publika callback saknar native sampletimestamp; precisionen begränsas av callbacklatens. När alla inspelade källor är valda behåller exporten native mix. Ändrat källval använder WAV-källorna.
