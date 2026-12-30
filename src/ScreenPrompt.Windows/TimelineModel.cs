namespace ScreenPrompt;

/// <summary>What is selected on the timeline. Interval is the marked range (Från and Till), Kept is what trimming keeps.</summary>
public enum TimelinePart { None, Mark, Cut, Cover, Interval, Kept }

public readonly record struct TimelineRange(double Start, double End)
{
    public double Length => End - Start;
}

/// <summary>Numbered time. HasImage gives a filled flag, otherwise the flag is hollow.</summary>
public sealed record TimelineMark(double Time, bool HasImage = true);

/// <summary>Black box over part of the picture during a time, or a colored frame.</summary>
public sealed record TimelineCover(double Start, double End, bool Frame = false, string? Label = null)
{
    public string Text => Label ?? (Frame ? "Färgad ram" : "Svart ruta");
}

public readonly record struct TimelineSelection(TimelinePart Part, int Index = 0)
{
    public static readonly TimelineSelection None = new(TimelinePart.None);
}

public sealed class TimelineRangeEventArgs(TimelineSelection selection, TimelineRange range) : EventArgs
{
    public TimelineSelection Selection { get; } = selection;
    public TimelineRange Range { get; } = range;
}
