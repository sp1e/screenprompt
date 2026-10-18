# Låsta kontrakt och filägare, Windows 0.3

Inga produktfiler ändras innan fasplanens kontroll passerat. Följ befintlig kodstil och validera även importerade projekt. Huvudagenten samordnar integration och verifierar kandidaten.

## Media-kontrakt (namnrymden ScreenPrompt.Media)

```csharp
public sealed record TranscriptSegment(double Start, double End, string Text);
public sealed record TranscriptDocument(string Text, IReadOnlyList<TranscriptSegment> Segments,
    string Language, string Engine, string ModelSha256, string AudioSha256,
    IReadOnlyList<string> SourceNames, string SourceFingerprint, DateTimeOffset CreatedAtUtc);
public sealed record TranscriptionAudio(string Path, double DurationSeconds,
    IReadOnlyList<string> SourceNames, string SourceFingerprint);
public sealed class PromptWorkspace
{
    public TranscriptDocument? OriginalTranscript { get; set; }
    public string Draft { get; set; } = "";
    public List<string> SelectedImagePaths { get; set; } = [];
    public string Language { get; set; } = "auto"; // auto, sv, en; ingen översättning
    public bool AutoTranscribe { get; set; } = true;
    public string Provider { get; set; } = "local"; // external kräver samtycke per jobb
    public bool LiveTranscription { get; set; } // av från början, endast lokalt
    public PromptWorkspace Snapshot();
}
// VideoProject får PromptWorkspace Prompt { get; set; } = new();
// Snapshot() och Timeline.Validate täcker också Prompt med begränsade listor/text.
// OriginalTranscript är motorns oförändrade resultat. Textredigering gäller bara Draft.
public Task<TranscriptionAudio> MediaEngine.PrepareTranscriptionAudioAsync(
    VideoProject project, string outputWav, CancellationToken cancellationToken = default);
```

Ljudet är den hållna tidslinjen i 16 kHz mono PCM16. STT-källval är TranscribeMicrophone/SystemAudio, oberoende av IncludeMicrophone/SystemAudio. Spår som finns kan väljas; saknad vald sidofil får inte ge en annan källa som reserv. För importerad video utan sidofiler kan den blandade originalkällan användas endast när båda valen är på, med synligt SourceNames = ["mixed"]. SourceFingerprint identifierar projektets tids-/källval och ändras när dessa ändras. Utskriftens segmenttider gäller det förberedda ljudets tidslinje. Modellens ursprungliga text ska bevaras; ändrad Draft får inte ändra OriginalTranscript.

ProjectStore sparar formatversion 2 och öppnar 1 eller 2. Promptbilder måste vara en delmängd av projektets SelectedImagePaths och mappas genom arkivets säkra Register/Resolve. Äldre projekt får tom Prompt. Inga credentials, modellvikter eller motorbinärer lagras i projektet.

## Transkriberingskontrakt (ScreenPrompt.Transcription)

```csharp
public sealed class WhisperRuntime(string runtimeDirectory, string modelDirectory)
{
    public bool IsInstalled { get; }
    public string ExecutablePath { get; }
    public string ModelPath { get; }
    public Task InstallAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default);
}
public sealed class WhisperTranscriber(string executablePath, string modelPath)
{
    public Task<TranscriptDocument> TranscribeAsync(TranscriptionAudio audio, string language,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default);
}
public static class PromptBuilder
{
    public static string Build(TranscriptDocument? transcript, int selectedImageCount);
}
```

Motorn är en separat CPU-process, två arbetstrådar, BelowNormal, avbryt/timeout med avslutat eget processträd. En global transkriberingskö tillåter högst en modellprocess åt gången. Bounded stdout/stderr, JSON-/textstorleksgräns, validerade fil-/modellplatser, tystnad ska inte ge påhittad text. SHA-256/versionslåsning och licenser följer forskningsrapporten. Modell laddas bara under jobb. InstallAsync är ett uttryckligt kommando som laddar offentliga beroenden, aldrig användarljud.

PromptBuilder formaterar en redigerbar struktur med faktisk transkripttext och bildantal, utan att hitta på mål, tekniska slutsatser eller sammanfattningar. Tomt underlag ska ge tydlig tom arbetsyta. Ingen lokal LLM behövs för detta.

Extern transkribering implementeras separat med explicit samtycke per jobb, vald HTTPS-adress, begränsat svar och avstängda redirects. Ingen automatisk molnreserv. API-nyckel ska vara användarskyddad i appinställningar och aldrig följa med projekt/loggar.

## Filägare efter planpass

| Ägare | Filer |
|---|---|
| Mediearbetare | Media/Models.cs, ny PromptModels.cs, MediaEngine.cs, ProjectStore.cs, Media.Verification/Program.cs med nya ljud-/projekttester |
| Motorarbetare | Nytt src/ScreenPrompt.Transcription och tests/ScreenPrompt.Transcription.Verification; runtime/modell-installation, lokala processer, promptformattering, valfri extern adapter och dess isolerade transportprov |
| UI-arbetare | Ny PromptReviewForm.cs och eventuella egna rena UI-hjälpare samt tests/ScreenPrompt.Prompt.Ui.Verification. Inga ändringar i VideoReviewForm/Tray/Clipboard |
| Huvudagent | VideoReviewForm/Tray/RecordingSetup/Home/Clipboard, nya integrationshjälpare inklusive live, projektreferenser/lösning, bygg/paket/mätning, slutrapporter och GSD-status |

PromptReviewForm tar (Func<VideoProject> getProject, string workDirectory), exponerar EventHandler? Changed och intern DiagnosticMode. Projektleverantören behövs eftersom videoeditorns ångra/gör om kan ersätta VideoProject; huvudagenten bevarar Prompt-referensen vid dessa operationer. Den äger/avbryter/avvaktar sina jobb före stängning och disponering. Arbetssessionen ägs av VideoReviewForm, som ska invänta `Task CloseForParentAsync()` före sessionens slut. Original read-only, Draft redigerbar, bildurval med kryssrutor och högst en bildförhandsvisning. Automatiskt efterstoppjobb erbjuds genom `Task StartDefaultTranscriptionAsync()` när modellen finns; inga tester eller importer ska starta jobbet utan avsikt. `RefreshImages()` uppdaterar bildlistan utan att ändra användarens urval.

Root exponerar Windows-hjälparna:

```csharp
public static class TranscriptionServices
{
    public static WhisperRuntime Runtime { get; }
    public static bool ConfigureExternal(IWin32Window owner);
    public static Task<TranscriptDocument> TranscribeAsync(VideoProject project, string workDirectory,
        string language, string provider, bool externalConsent, IProgress<string>? progress,
        CancellationToken cancellationToken);
}
public static IReadOnlyList<string> ClipboardService.CopyPromptBundle(string? text, IReadOnlyList<string> pngPaths);
```

CopyPromptBundle ger fristående utplattade PNG-leases och endast text/valda bildfiler i urklipp. Formuläret ger separata Kopiera text, Kopiera bilder och Kopiera prompt och bilder. Det senare är Windows multiformaturklipp; faktisk mottagares prioritering kräver handprov. Externt samtycke ska vara en tydlig ruta som inte återställs automatiskt till på och inte följer med projektet.
