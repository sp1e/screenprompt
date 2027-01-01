using System.Drawing.Drawing2D;

namespace ScreenPrompt;

/// <summary>Turns the positions of a hand-drawn line into a smooth curve. The mouse reports whole pixels, so straight lines between
/// the positions give a visible staircase.</summary>
internal static class PenCurve
{
    /// <summary>The part of the curve that can touch the visible area, or null when the line is elsewhere. Every other part is left
    /// out, which keeps a long line as quick to extend as a short one.</summary>
    public static GraphicsPath? Path(PointF[] points, RectangleF visible)
    {
        var even = Even(Even(points));
        // Segment i starts at the middle before point i and ends at the middle after it. The ends of the line replace the outer middles.
        int first = -1, last = -1;
        for (var i = 1; i < even.Length - 1 || i == 1; i++)
        {
            if (!visible.IntersectsWith(Around(even, i))) continue;
            if (first < 0) first = i;
            last = i;
        }
        if (first < 0) return null;
        var path = new GraphicsPath();
        if (even.Length == 2) { path.AddLine(even[0], even[1]); return path; }
        var curve = new PointF[(last - first + 1) * 3 + 1];
        var start = curve[0] = first == 1 ? even[0] : Middle(even[first - 1], even[first]);
        for (int i = first, at = 1; i <= last; i++, at += 3)
        {
            var end = i == even.Length - 2 ? even[^1] : Middle(even[i], even[i + 1]);
            curve[at] = Toward(start, even[i], 2 / 3f);
            curve[at + 1] = Toward(end, even[i], 2 / 3f);
            start = curve[at + 2] = end;
        }
        path.AddBeziers(curve);
        return path;
    }

    /// <summary>How many of the last positions a new position can still move.</summary>
    public const int Unsettled = 5;

    /// <summary>Weighs every position with its neighbours. The ends stay where the hand put them.</summary>
    private static PointF[] Even(PointF[] points)
    {
        if (points.Length < 3) return points;
        var even = new PointF[points.Length];
        even[0] = points[0]; even[^1] = points[^1];
        for (var i = 1; i < points.Length - 1; i++)
        {
            even[i] = Toward(points[i], Middle(points[i - 1], points[i + 1]), Share(points[i - 1], points[i], points[i + 1]));
        }
        return even;
    }
    /// <summary>How far a position moves toward its neighbours. Close together, a sharp turn comes from the rounding to whole pixels.
    /// Far apart, it is a corner that the hand meant.</summary>
    private static float Share(PointF a, PointF b, PointF c)
    {
        float before = Math.Max(.01f, Distance(a, b)), after = Math.Max(.01f, Distance(b, c));
        var ahead = ((b.X - a.X) * (c.X - b.X) + (b.Y - a.Y) * (c.Y - b.Y)) / (before * after); // 1 straight on, 0 a right angle
        return Math.Clamp(Math.Max(3 / (before + after), ahead - .5f), 0, .5f);
    }
    internal static float Distance(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static RectangleF Around(PointF[] points, int i)
    {
        PointF a = points[i - 1], b = points[i], c = points[Math.Min(i + 1, points.Length - 1)];
        float left = Math.Min(a.X, Math.Min(b.X, c.X)), top = Math.Min(a.Y, Math.Min(b.Y, c.Y));
        // A straight line has no height, and an empty rectangle never intersects.
        return new(left - 1, top - 1, Math.Max(a.X, Math.Max(b.X, c.X)) - left + 2, Math.Max(a.Y, Math.Max(b.Y, c.Y)) - top + 2);
    }
    private static PointF Middle(PointF a, PointF b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
    private static PointF Toward(PointF from, PointF to, float share) => new(from.X + (to.X - from.X) * share, from.Y + (to.Y - from.Y) * share);
}
