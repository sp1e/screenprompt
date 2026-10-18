namespace ScreenPrompt.Media;

public sealed record TranscriptSegment(double Start, double End, string Text);
public sealed record TranscriptDocument(string Text, IReadOnlyList<TranscriptSegment> Segments,
    string Language, string Engine, string ModelSha256, string AudioSha256,
    IReadOnlyList<string> SourceNames, string SourceFingerprint, DateTimeOffset CreatedAtUtc);
public sealed record TranscriptionAudio(string Path, double DurationSeconds,
    IReadOnlyList<string> SourceNames, string SourceFingerprint);

public sealed class PromptWorkspace
{
    public const int MaximumTextCharacters = 131072;
    public const int MaximumSegments = 4096;
    private TranscriptDocument? originalTranscript;
    public TranscriptDocument? OriginalTranscript
    {
        get => originalTranscript;
        set
        {
            if (value is null) { originalTranscript = null; return; }
            if (value.Segments?.Count > MaximumSegments || value.SourceNames?.Count > 2)
                throw new ArgumentException("Originaltranskriptet innehåller för mycket metadata.");
            // Freeze caller-owned collections before they become the preserved original.
            originalTranscript = value with
            {
                Segments = value.Segments is null ? null! : Array.AsReadOnly(value.Segments.ToArray()),
                SourceNames = value.SourceNames is null ? null! : Array.AsReadOnly(value.SourceNames.ToArray()),
            };
        }
    }
    public string Draft { get; set; } = "";
    public List<string> SelectedImagePaths { get; set; } = [];
    public string Language { get; set; } = "auto";
    public bool AutoTranscribe { get; set; } = true;
    public string Provider { get; set; } = "local";
    public bool LiveTranscription { get; set; }

    public PromptWorkspace Snapshot() => new()
    {
        OriginalTranscript = OriginalTranscript,
        Draft = Draft, SelectedImagePaths = [.. SelectedImagePaths], Language = Language,
        AutoTranscribe = AutoTranscribe, Provider = Provider, LiveTranscription = LiveTranscription,
    };

    internal static void Validate(PromptWorkspace workspace, IReadOnlyList<string> projectImages)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (workspace.Draft is null || workspace.Draft.Length > MaximumTextCharacters
            || workspace.Language is not ("auto" or "sv" or "en") || workspace.Provider is not ("local" or "external")
            || workspace.SelectedImagePaths is null || workspace.SelectedImagePaths.Count > 4096)
            throw new ArgumentException("Promptens text, språk, källa eller bildurval är ogiltigt.");
        var available = projectImages.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var image in workspace.SelectedImagePaths)
            if (string.IsNullOrWhiteSpace(image) || !available.Contains(image) || !selected.Add(image))
                throw new ArgumentException("Promptens bilder måste vara ett unikt urval av projektets granskade bilder.");
        if (workspace.OriginalTranscript is not { } transcript) return;
        if (transcript.Text is null || transcript.Text.Length > MaximumTextCharacters
            || transcript.Segments is null || transcript.Segments.Count > MaximumSegments
            || transcript.SourceNames is null || transcript.SourceNames.Count is < 1 or > 2
            || transcript.SourceNames.Any(n => n is not ("microphone" or "system" or "mixed"))
            || transcript.SourceNames.Distinct(StringComparer.Ordinal).Count() != transcript.SourceNames.Count
            || transcript.SourceNames.Contains("mixed") && transcript.SourceNames.Count != 1
            || string.IsNullOrWhiteSpace(transcript.Language) || transcript.Language.Length > 32
            || string.IsNullOrWhiteSpace(transcript.Engine) || transcript.Engine.Length > 256
            || !(IsSha256(transcript.ModelSha256) || transcript.ModelSha256 == "" && transcript.Engine.StartsWith("external:", StringComparison.Ordinal)) || !IsSha256(transcript.AudioSha256) || !IsSha256(transcript.SourceFingerprint))
            throw new ArgumentException("Originaltranskriptets metadata eller text är ogiltig.");
        long characters = 0;
        double previousStart = 0;
        foreach (var segment in transcript.Segments)
        {
            if (segment is null || segment.Text is null || !double.IsFinite(segment.Start) || !double.IsFinite(segment.End)
                || segment.Start < previousStart || segment.Start < 0 || segment.End < segment.Start || segment.End > 86400)
                throw new ArgumentException("Originaltranskriptet har ogiltiga segment.");
            characters += segment.Text.Length; previousStart = segment.Start;
            if (characters > MaximumTextCharacters) throw new ArgumentException("Originaltranskriptet har för mycket segmenttext.");
        }
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
}
