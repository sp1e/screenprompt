namespace ScreenPrompt.Media;

public enum PictureOrigin { Frame, Recording }

/// <summary>Whether a picture hides what the video hides at the same time. Unknown when nobody wrote down how the picture was taken.</summary>
public enum PictureCover { Complete, Missing, Unknown }

/// <summary>A black rectangle in the pixels of the video.</summary>
public sealed record CoverArea(int X, int Y, int Width, int Height);

/// <summary>How a picture was taken. Covers were black when the picture was taken; Drawn were added to the picture itself afterwards.</summary>
public sealed record TakenPicture(string Path, PictureOrigin Origin, double SourceSeconds, IReadOnlyList<CoverArea> Covers)
{
    // The recorder clock and the finished file can differ by a few pictures.
    private const double RecorderTolerance = .25;

    public IReadOnlyList<CoverArea> Drawn { get; init; } = [];
    /// <summary>True when the picture has been saved with markings from the image editor.</summary>
    public bool Marked { get; init; }

    /// <summary>Call before the frame is read, so that the covers are those that the picture gets.</summary>
    public static TakenPicture FromVideo(VideoProject project, double sourceSeconds, string path) =>
        new(path, PictureOrigin.Frame, sourceSeconds, [.. Timeline.CoversAt(project, sourceSeconds).Select(Area)]);

    /// <summary>A picture from a running recording shows the screen as it was: covers are added to the video later.</summary>
    public static TakenPicture FromRecording(double sourceSeconds, string path) => new(path, PictureOrigin.Recording, sourceSeconds, []);

    /// <summary>True when one of the covers hides something that this picture still shows.</summary>
    public bool Misses(IEnumerable<TimedRedaction> covers)
    {
        var margin = Origin == PictureOrigin.Recording ? RecorderTolerance : 0;
        return covers.Where(cover => cover.Start <= SourceSeconds + margin && SourceSeconds - margin < cover.End)
            .Any(cover => Covers.Concat(Drawn).Aggregate<CoverArea, IEnumerable<CoverArea>>([Area(cover)], (shown, black) => shown.SelectMany(part => Outside(part, black))).Any());
    }

    internal static void Validate(VideoProject project)
    {
        if (project.TakenPictures is null || project.TakenPictures.Count > project.SelectedImagePaths.Count) throw new ArgumentException("Projektets bilduppgifter är ogiltiga.");
        var pictures = project.SelectedImagePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Every path is taken out of the set, so a picture with two descriptions is refused as well.
        foreach (var taken in project.TakenPictures)
            if (taken is null || taken.Path is null || !pictures.Remove(taken.Path) || !Enum.IsDefined(taken.Origin) || !double.IsFinite(taken.SourceSeconds)
                || taken.SourceSeconds < 0 || taken.SourceSeconds > project.DurationSeconds || !Valid(taken.Covers) || !Valid(taken.Drawn))
                throw new ArgumentException("Projektets bilduppgifter är ogiltiga.");
    }

    private static bool Valid(IReadOnlyList<CoverArea>? areas) => areas is { Count: <= 1024 } && areas.All(area => area is { Width: > 0, Height: > 0 });
    private static CoverArea Area(TimedRedaction cover) => new(cover.X, cover.Y, cover.Width, cover.Height);

    /// <summary>The parts of a rectangle that stay visible around a black one.</summary>
    private static IEnumerable<CoverArea> Outside(CoverArea part, CoverArea black)
    {
        long right = (long)part.X + part.Width, bottom = (long)part.Y + part.Height;
        int left = Math.Max(part.X, black.X), top = Math.Max(part.Y, black.Y);
        int end = (int)Math.Min(right, (long)black.X + black.Width), low = (int)Math.Min(bottom, (long)black.Y + black.Height);
        if (end <= left || low <= top) { yield return part; yield break; }
        if (top > part.Y) yield return new(part.X, part.Y, part.Width, top - part.Y);
        if (bottom > low) yield return new(part.X, low, part.Width, (int)(bottom - low));
        if (left > part.X) yield return new(part.X, top, left - part.X, low - top);
        if (right > end) yield return new(end, top, (int)(right - end), low - top);
    }
}
