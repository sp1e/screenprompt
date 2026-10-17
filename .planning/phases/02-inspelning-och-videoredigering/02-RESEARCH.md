# Fas 2: teknisk forskning

Datum: 2026-10-17. Omfattning: REC-01, REC-02, REC-03, EDIT-01 och SAVE-01. Forskningen läste uppströmskällor och paketmetadata. Den spelade inte in skärm, mikrofon eller datorljud.

## Rekommenderad grund

Använd ScreenRecorderLib **7.0.1**, den stabila NuGet-versionen publicerad 2026-09-05, i en separat process som startar för inspelning och avslutas efter stopp. Behåll native Windows Forms i huvudprocessen. Biblioteket använder Direct3D och Media Foundation. Huvudprocessen behöver inte hålla dess native resurser eller inspelningstrådar vid liv i tray-läge.

Paketet kräver explicit `Platform=x64`; `RuntimeIdentifier=win-x64` uppfyller inte dess MSBuild-plattformskontroll. Det innehåller en blandad managed/native DLL under `build/x64`, ingen normal `lib/net...`-mapp. Uppströms har ett `net8.0`-exempel; **.NET 10-kompatibilitet måste visas med en lokal laddningskontroll före integration**. Paketets XML och public typer lästes med `ReflectionOnlyLoadFrom`, utan exekvering av paketkod.

Använd 30 fps, `IsHardwareEncodingEnabled=true`, `IsThrottlingDisabled=false`, `IsLowLatencyEnabled=false` och avstängd bitmap-preview. `IsFixedFramerate=false` är standard och sparar upprepade bildrutor. Ett prov måste visa vilken kodare som faktiskt används; flaggan är bara en begäran. Behåll programvarureserv synlig om hårdvarukodaren misslyckas. Skapa ingen råbildskö i C# och läs ingen frame-bitmap kontinuerligt i huvudprocessen.

## Verifierade API i NuGet 7.0.1

| Funktion | Public API |
|---|---|
| Lista skärmar | `Recorder.GetDisplays()`; `RecordableDisplay.DeviceName`, `FriendlyName` |
| Lista fönster | `Recorder.GetWindows()`; `RecordableWindow.Handle`, `Title`, `Pid` |
| Skärm | `new DisplayRecordingSource(deviceName)`; standard `RecorderApi.DesktopDuplication`, kan välja `WindowsGraphicsCapture` |
| Fönster | `new WindowRecordingSource(hwnd)`; använder `WindowsGraphicsCapture` |
| Område | `RecordingSourceBase.SourceRect = new ScreenRect(x, y, width, height)`; koordinater i den valda källans bild, inte direkt virtuell skrivbordsposition |
| Start/stopp | `Recorder.CreateRecorder(options)`, `Record(path)`, `Stop()`, `OnRecordingComplete`, `OnRecordingFailed` |
| Paus | `Pause()`, `Resume()`; native mediaklocka exkluderar pausen |
| Manuell bild | `bool TakeSnapshot(string path)` eller `TakeSnapshot(Stream)`; `OnSnapshotSaved` ger `SnapshotPath` |
| Kodning | `VideoEncoderOptions.Encoder = new H264VideoEncoder()`, `Framerate`, `Quality`, `Bitrate`, `IsHardwareEncodingEnabled` |
| Inbyggd ljudmix | `AudioOptions.IsAudioEnabled=true`, `AudioSources` innehåller `CaptureAudioSource` och `LoopbackAudioSource` |
| Ljudenheter | `GetSystemAudioCaptureDevices()`, `GetSystemAudioLoopbackDevices()`; `DeviceName`, `FriendlyName`, `IsDefaultDevice` |
| Separata reglage | Varje `AudioSourceBase` har `IsAudioCaptureEnabled` och `Volume`; uppdatera med `GetDynamicOptionsBuilder().SetUpdatedAudioSource(source).Apply()` |
| Bildöverlägg | `ImageOverlay(Stream/path)` med `Size`, `Offset`, `AnchorPoint`; `WindowOverlay(hwnd)` finns också |
| Dynamiska överlägg | `GetDynamicOptionsBuilder().SetUpdatedOverlay(overlay).Apply()`; behåll samma overlay-ID vid uppdatering |
| Framehändelse | `OnFrameRecorded`, `FrameRecordedEventArgs.FrameNumber`, `Timestamp` (`Int64`) |

`ScreenRect` tar vänster, topp, bredd, höjd. För negativ skärmposition: översätt först det valda skrivbordsområdet till skärmens lokala pixelposition. Ett område över flera skärmar kräver flera displaykällor och komposition eller en uttrycklig användargräns. Testa blandad DPI med fysisk acceptans; paketmetadata bevisar inte koordinatöverensstämmelse.

Framehändelser kommer även med `OutputOptions.IsVideoFramePreviewEnabled=false`; då skickar biblioteket ingen frame-bitmap. `Timestamp` är **Unix-tid i millisekunder från systemklockan**, inte video-PTS eller en monoton klocka. Använd inte värdet som en exakt ljudtidslinje.

## Separata ljudkällor: stöd och begränsning

7.0.1 ger separata PCM-paket med följande public API:

```csharp
options.AudioOptions.IsAudioEnabled = true;
options.AudioOptions.Channels = AudioChannels.Stereo;
options.AudioOptions.IsAudioPacketPreviewEnabled = true;
options.AudioOptions.AudioSources = new List<AudioSourceBase> { microphone, loopback };
recorder.OnAudioPacketRecorded += (_, args) =>
{
    // args.AudioData.Data is mixed PCM.
    // args.AudioData.Sources contains AudioPacketSource.Id, Gain, Data.
    // Match source.Id with microphone.ID and loopback.ID.
};
```

Native kod använder 48 000 Hz, signed 16-bit PCM, little endian; `AudioChannels.Stereo` ger två kanaler och fyra byte per sample frame. `AudioPacketSource.Data` innehåller respektive källa efter dess volymreglage och före mastermixen. PCM-arrayen kopieras till managed minne. Skriv strömmande till disk eller till en begränsad kö; ackumulera inte hela inspelningen i RAM. Två okomprimerade stereospår tar cirka 115 MB totalt vid fem minuter men kan skrivas med en liten RAM-buffert.

Denna API exponerar **ingen ljudtimestamp, samplingsfrekvens eller `PaddedBytes`**. När native kod fyller ett helt tyst paket med nollor sker det efter att callbackens `Data` skapats. Ett tomt callbackpaket kan alltså motsvara tid i MP4-spåret. En implementation som bara konkatenerar source-arrayerna tar bort tyst tid och gör sidospåren felaktiga. Callbacken kan också anropas medan recorder är pausad, före native pausens `continue`.

För bevarade ljudfiler med exakt tidslinje rekommenderas därför separata WASAPI-strömmar med samplepositioner och monoton startoffset, exempelvis genom NAudio, medan SRL sköter videon. Ljudet kan mixas och läggas till efter stopp. Även WASAPI loopback kan sakna DataAvailable under tystnad, så tystnad måste få en egen tidsregel och ett verifierat synkprov. Ett möjligt lättare alternativ är SRL:s befintliga videomix plus tidsmärkta separata talblock för fas 3. Då måste dokumentationen redovisa att separata WAV-filer kräver rekonstruerad tidslinje och verifierad offset. Fatta detta val före lagringsformatet låses.

## Live-markeringar och redigering

En transparent separat ritvy kan fånga inmatning när användaren valt ritläge. För fönsterinspelning följer skrivbordsöverlägg inte automatiskt med; rita samma markeringar till ett SRL `ImageOverlay` eller spara dem med tidsintervall och rendera vid export. Begränsa överläggsuppdateringar till ändringar. Ett nytt `ImageOverlay` med nytt ID vid varje penselpunkt lägger till fler native överlägg; återanvänd ID och håll antal bitmappar begränsat.

Spara redigeringar som datamodell: kvarvarande tidsintervall, tidsbegränsade opaka rektanglar och tidsbegränsade ritmarkeringar. Exporten måste tillämpa överlägg på originaltidslinjen före segmentkonkatenering, med samma klipp på ljud. För förhandsvisning och bilduttag behövs en lokal decoder, exempelvis en separat FFmpeg-process på begäran. FFmpeg kan även göra export efter stopp med hårdvarukodning där provad. Detta medför egen distribution/licenshantering och måste redovisas.

## Installation och licens

ScreenRecorderLib är MIT. Inkludera bibliotekets copyright- och licenstext i distributionen. README kräver Visual C++ Redistributable för vald arkitektur samt Media Foundation. N/KN-utgåvor av Windows kan behöva Media Feature Pack; Windows Server behöver motsvarande Windows-funktion. Kontrollera förutsättningarna och visa ett användbart fel. Installera inget maskinomfattande paket i smyg.

## Verifieringar som behövs

- Ladda exakt 7.0.1 på .NET 10 win-x64 och bekräfta paket-DLL:ns hash i den distribuerade appen.
- Spela in en egen syntetisk fönsteryta för fönster/skärm/område; testa crop, fullständig avkodning, paus/stopp, snapshot och stängt målfönster.
- Visa separata ljudkanaler med skilda syntetiska signaler, en inledande och en mittre tystnad samt paus. Kontrollera var signalerna hamnar efter fem minuter och efter klipp.
- Kontrollera att tidsbegränsad övertäckning finns i exporterade bildrutor och att borttagna mittsektioner saknas i både bild och ljud.
- Mät hela processträdet under inspelning, export och efter upprepade sessioner. Efter stopp ska captureworker vara avslutad och tray åter klara målen CPU <0,5 % och RAM <100 MB.
- Verifiera att projekt sparas endast på begäran och att urklippets kopierade export överlever stängd editor och worker.

## Källor och lokal evidens

- [NuGet ScreenRecorderLib 7.0.1](https://www.nuget.org/packages/ScreenRecorderLib/7.0.1): version, publiceringsdatum, releasefix för tysta WASAPI-källor, MIT.
- [Uppströms README](https://github.com/sskodje/ScreenRecorderLib): Media Foundation och VC++-förutsättningar.
- [Recorder.h](https://github.com/sskodje/ScreenRecorderLib/blob/646383234187efd3854e6b1069612b80c3ab9981/ScreenRecorderLib/Recorder.h), [Callback.h](https://github.com/sskodje/ScreenRecorderLib/blob/646383234187efd3854e6b1069612b80c3ab9981/ScreenRecorderLib/Callback.h): public händelser och metoder.
- [AudioManager.cpp](https://github.com/sskodje/ScreenRecorderLib/blob/646383234187efd3854e6b1069612b80c3ab9981/ScreenRecorderLibNative/AudioManager.cpp), [CommonTypes.h](https://github.com/sskodje/ScreenRecorderLib/blob/646383234187efd3854e6b1069612b80c3ab9981/ScreenRecorderLibNative/CommonTypes.h): mix, per-source PCM, tystnadspadding och 48 kHz/16 bit.
- [RecordingManager.cpp](https://github.com/sskodje/ScreenRecorderLib/blob/646383234187efd3854e6b1069612b80c3ab9981/ScreenRecorderLibNative/RecordingManager.cpp): callback före pausgren och Unix-ms i framehändelse.
- [NAudio WASAPI-källa](https://github.com/naudio/NAudio/blob/release/2.x/NAudio.Wasapi/WasapiCapture.cs), [loopback](https://github.com/naudio/NAudio/blob/release/2.x/NAudio.Wasapi/WasapiLoopbackCapture.cs): alternativ för separat ljudinhämtning. Version och faktisk implementation behöver låsas vid val.
- Lokala granskade filer och nedladdat NuGet-paket: `artifacts/research/screenrecorderlib/`. Uppströms master-SHA vid granskning: `646383234187efd3854e6b1069612b80c3ab9981`. Metadata från det publicerade 7.0.1-paketet verifierar nämnda public typer; masterkälla kan innehålla senare interna ändringar.
