# Beroenden för Windows 0.2

- .NET 10 Windows Desktop Runtime. SDK behövs vid byggning.
- ScreenRecorderLib 7.0.1, låst NuGet-version med `packages.lock.json`. Endast inspelningsprocessen laddar native biblioteket. MIT-texten följer med i `capture/LICENSE.ScreenRecorderLib.txt`. Källa: https://github.com/sskodje/ScreenRecorderLib och https://www.nuget.org/packages/ScreenRecorderLib/7.0.1.
- Microsoft Visual C++ x64 Runtime och Windows Media Foundation behövs för inspelning. Båda kontrollerades på måldatorn. Appen installerar inga Windows-komponenter. Uppströmskrav: https://github.com/sskodje/ScreenRecorderLib#readme.
- FFmpeg/ffprobe 8.1.2 från befintlig lokal installation på måldatorn. Binärerna kopieras inte till repo eller ZIP. Installationen har egen licens-/bygginformation. Dokumentation: https://ffmpeg.org/ och https://ffmpeg.org/legal.html.

FFmpeg och ffprobe får endast använda lokala fil-/pipeprotokoll. Ett syntetiskt playlistprov kontrollerar att probe och avkodning inte gör nätverksanslutning. Ingen extern AI-/transkriberingstjänst används i fas 2.

Windows Graphics Capture används för fönster och Desktop Duplication för skärm/område. Inspelningens provade standard är H.264 med CPU, låg latens, Baseline och CBR. En begärd hårdvaruflagga bevisar inte vilken transform som används. Bildrutor och resursprov avgör vad som godkänns. Se https://learn.microsoft.com/en-us/windows/win32/medfound/h-264-video-encoder.

Native AAC-mix har inspelningens gemensamma ljud-/videotidslinje. Separata WAV-källor bevaras med monoton callbacktid och tystnadsutfyllnad. SRL:s publika callback saknar native sampletimestamp; precisionen begränsas av callbacklatens. När alla inspelade källor är valda behåller exporten native mix. Ändrat källval använder WAV-källorna.
