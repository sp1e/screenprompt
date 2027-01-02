namespace ScreenPrompt.Media;

public sealed record TimeRange(double Start, double End);
public sealed record TimedRedaction(double Start, double End, int X, int Y, int Width, int Height);
public sealed record TimedOverlay(double Start, double End, string ImagePath, int X = 0, int Y = 0);
public sealed record AudioTrack(string Name, string Path, double OffsetSeconds = 0);
/// <summary>Width and Height describe the displayed picture, after any rotation stored in the file.</summary>
public sealed record MediaInfo(double DurationSeconds, int Width, int Height, int AudioStreamCount)
{
    public double? AudioDurationSeconds { get; init; }
}

public sealed class VideoProject
{
    public string SourcePath { get; set; } = "";
    public double DurationSeconds { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double TrimStart { get; set; }
    private double? trimEnd;
    public double TrimEnd { get => trimEnd ?? DurationSeconds; set => trimEnd = value; }
    public List<TimeRange> Cuts { get; set; } = [];
    public List<TimedRedaction> Redactions { get; set; } = [];
    public List<TimedOverlay> Overlays { get; set; } = [];
    public List<double> Bookmarks { get; set; } = [];
    public List<AudioTrack> AudioTracks { get; set; } = [];
    public bool TranscribeMicrophone { get; set; } = true;
    public bool TranscribeSystemAudio { get; set; } = true;
    public bool IncludeMicrophone { get; set; } = true;
    public bool IncludeSystemAudio { get; set; } = true;
    public List<string> SelectedImagePaths { get; set; } = [];
    /// <summary>How the pictures were taken. A picture without a description comes from an older project.</summary>
    public List<TakenPicture> TakenPictures { get; set; } = [];

    public PromptWorkspace Prompt { get; set; } = new();

    public VideoProject Snapshot() => new()
    {
        SourcePath = SourcePath, DurationSeconds = DurationSeconds, Width = Width, Height = Height,
        TrimStart = TrimStart, TrimEnd = TrimEnd, Cuts = [.. Cuts], Redactions = [.. Redactions],
        Overlays = [.. Overlays], Bookmarks = [.. Bookmarks], AudioTracks = [.. AudioTracks],
        TranscribeMicrophone = TranscribeMicrophone, TranscribeSystemAudio = TranscribeSystemAudio,
        IncludeMicrophone = IncludeMicrophone, IncludeSystemAudio = IncludeSystemAudio,
        SelectedImagePaths = [.. SelectedImagePaths], TakenPictures = [.. TakenPictures], Prompt = Prompt.Snapshot()
    };

    /// <summary>True for every file the project reads: video, sound, drawings and pictures. Such a file must never be replaced by an export.</summary>
    public bool UsesFile(string path)
    {
        var target = Path.GetFullPath(path);
        return new[] { SourcePath }.Concat(AudioTracks.Select(track => track.Path)).Concat(Overlays.Select(overlay => overlay.ImagePath)).Concat(SelectedImagePaths)
            .Any(source => string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase));
    }
}

public static class Timeline
{
    public static void Validate(VideoProject p)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (string.IsNullOrWhiteSpace(p.SourcePath) || !ValidNumber(p.DurationSeconds) || p.DurationSeconds <= 0 || p.DurationSeconds > 86400
            || p.Width < 1 || p.Width > 16384 || p.Height < 1 || p.Height > 16384 || (long)p.Width * p.Height > 80_000_000)
            throw new ArgumentException("Projektets video, längd eller bildstorlek är ogiltig.");
        if (!ValidNumber(p.TrimStart) || !ValidNumber(p.TrimEnd) || p.TrimStart < 0 || p.TrimEnd > p.DurationSeconds || p.TrimStart >= p.TrimEnd)
            throw new ArgumentException("Trimningens start och slut är ogiltiga.");
        if (p.Cuts is null || p.Redactions is null || p.Overlays is null || p.Bookmarks is null || p.AudioTracks is null || p.SelectedImagePaths is null)
            throw new ArgumentException("Projektet saknar redigeringsdata.");
        if (p.Cuts.Count > 1024 || p.Redactions.Count > 1024 || p.Overlays.Count > 48 || p.Bookmarks.Count > 4096 || p.AudioTracks.Count > 16 || p.SelectedImagePaths.Count > 4096)
            throw new ArgumentException("Projektet innehåller för många redigeringar eller filer.");
        foreach (var range in p.Cuts) { ArgumentNullException.ThrowIfNull(range); ValidateRange(range.Start, range.End, p.DurationSeconds); }
        foreach (var r in p.Redactions)
        {
            ArgumentNullException.ThrowIfNull(r); ValidateRange(r.Start, r.End, p.DurationSeconds);
            if (r.X < 0 || r.Y < 0 || r.Width < 1 || r.Height < 1 || (long)r.X + r.Width > p.Width || (long)r.Y + r.Height > p.Height)
                throw new ArgumentException("Övertäckningen ligger utanför videobilden.");
        }
        foreach (var o in p.Overlays)
        {
            ArgumentNullException.ThrowIfNull(o); ValidateRange(o.Start, o.End, p.DurationSeconds);
            if (string.IsNullOrWhiteSpace(o.ImagePath) || o.X < 0 || o.Y < 0 || o.X >= p.Width || o.Y >= p.Height)
                throw new ArgumentException("Ritlagret har ogiltig position eller filreferens.");
        }
        foreach (var t in p.Bookmarks) if (!ValidNumber(t) || t < 0 || t >= p.DurationSeconds) throw new ArgumentException("Bildbokmärket ligger utanför videon.");
        foreach (var a in p.AudioTracks)
        {
            ArgumentNullException.ThrowIfNull(a);
            if (string.IsNullOrWhiteSpace(a.Path) || !ValidNumber(a.OffsetSeconds) || Math.Abs(a.OffsetSeconds) > p.DurationSeconds
                || a.Name is not ("microphone" or "system")) throw new ArgumentException("Ljudkällan eller dess tidsförskjutning är ogiltig.");
        }
        if (p.AudioTracks.Select(a => a.Name).Distinct(StringComparer.Ordinal).Count() != p.AudioTracks.Count)
            throw new ArgumentException("En ljudkälla förekommer flera gånger.");
        foreach (var path in p.SelectedImagePaths) if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Ogiltig bildreferens.");
        TakenPicture.Validate(p);
        PromptWorkspace.Validate(p.Prompt, p.SelectedImagePaths);
    }

    /// <summary>The covers that hide something at one time of the original video.</summary>
    public static IEnumerable<TimedRedaction> CoversAt(VideoProject p, double sourceSeconds) => p.Redactions.Where(r => r.Start <= sourceSeconds && sourceSeconds < r.End);

    public static IReadOnlyList<TimeRange> KeepRanges(VideoProject p)
    {
        Validate(p);
        var cuts = p.Cuts.Select(c => new TimeRange(Math.Max(p.TrimStart, c.Start), Math.Min(p.TrimEnd, c.End)))
            .Where(c => c.Start < c.End).OrderBy(c => c.Start).ToArray();
        List<TimeRange> keep = [];
        var cursor = p.TrimStart;
        foreach (var cut in cuts)
        {
            if (cut.Start > cursor) keep.Add(new(cursor, cut.Start));
            cursor = Math.Max(cursor, cut.End);
        }
        if (cursor < p.TrimEnd) keep.Add(new(cursor, p.TrimEnd));
        if (keep.Count == 0) throw new ArgumentException("Hela videon är bortklippt. Behåll minst ett avsnitt.");
        return keep;
    }

    public static double OutputDuration(VideoProject p) => KeepRanges(p).Sum(r => r.End - r.Start);

    /// <summary>The length to show while times are being changed. Times outside the video are clamped, and the answer is 0 when nothing remains.
    /// OutputDuration is the strict counterpart for finished work.</summary>
    public static double KeptDuration(VideoProject p)
    {
        var start = Math.Clamp(p.TrimStart, 0, p.DurationSeconds);
        var end = Math.Clamp(p.TrimEnd, start, p.DurationSeconds);
        double removed = 0, previousEnd = start;
        foreach (var cut in p.Cuts.OrderBy(x => x.Start))
        {
            var cutStart = Math.Max(previousEnd, Math.Max(start, cut.Start));
            var cutEnd = Math.Min(end, cut.End);
            if (cutEnd <= cutStart) continue;
            removed += cutEnd - cutStart;
            previousEnd = cutEnd;
        }
        return Math.Max(0, end - start - removed);
    }
    public static double? SourceToOutput(VideoProject p, double sourceSeconds)
    {
        if (!ValidNumber(sourceSeconds)) throw new ArgumentException("Ogiltig tidpunkt.");
        double offset = 0;
        foreach (var range in KeepRanges(p))
        {
            if (sourceSeconds >= range.Start && sourceSeconds < range.End) return offset + sourceSeconds - range.Start;
            offset += range.End - range.Start;
        }
        return null;
    }

    private static bool ValidNumber(double value) => double.IsFinite(value);
    private static void ValidateRange(double start, double end, double duration)
    {
        if (!ValidNumber(start) || !ValidNumber(end) || start < 0 || end <= start || end > duration)
            throw new ArgumentException("Tidsintervallet ligger utanför originalvideon.");
    }
}
