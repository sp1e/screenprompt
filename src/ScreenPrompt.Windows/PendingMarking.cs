namespace ScreenPrompt;

/// <summary>A marking while the mouse draws it, for the picture editor and for the screen during a recording. Every change returns
/// the area that looks different, in the coordinates of the picture.</summary>
internal sealed class PendingMarking
{
    private readonly List<PointF> points = [];
    private Annotation look = new(AnnotationTool.Pen, [], Color.Empty);
    private float step;
    private bool loose;

    public bool Active => points.Count > 0;
    public Annotation? Current => Active ? look with { Points = [.. points] } : null;

    /// <summary>Everything the marking covers so far.</summary>
    public RectangleF Area => Active ? Extent(0) : RectangleF.Empty;

    /// <param name="step">Shortest distance between two kept positions of a pen line. Closer ones carry more rounding than direction.</param>
    public RectangleF Begin(AnnotationTool tool, Color color, float width, PointF first, float step)
    {
        points.Clear(); points.Add(first);
        look = new(tool, [], color, width); this.step = step; loose = false;
        return Extent(0);
    }

    public RectangleF Move(IEnumerable<PointF> trail)
    {
        if (!Active) return RectangleF.Empty;
        var from = look.Tool == AnnotationTool.Pen ? Math.Max(0, points.Count - PenCurve.Unsettled) : 0;
        var before = Extent(from);
        foreach (var point in trail)
            if (look.Tool == AnnotationTool.Pen) Extend(point);
            else if (points.Count == 1) points.Add(point);
            else points[1] = point;
        return RectangleF.Union(before, Extent(from));
    }

    // The newest position follows the mouse until it is far enough from the one before.
    private void Extend(PointF point)
    {
        // Releasing the button reports the last position once more.
        if (point == points[^1]) return;
        if (loose) points[^1] = point; else points.Add(point);
        loose = PenCurve.Distance(point, points[^2]) < step;
    }

    public Annotation? End()
    {
        // A click without movement is a dot.
        if (look.Tool == AnnotationTool.Pen && points.Count == 2 && loose) points.RemoveAt(1);
        var finished = Current;
        points.Clear();
        return finished;
    }

    /// <summary>Drops the marking and returns what it covered.</summary>
    public RectangleF Cancel()
    {
        var covered = Area;
        points.Clear();
        return covered;
    }

    private RectangleF Extent(int from)
    {
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        for (var i = from; i < points.Count; i++)
        {
            left = Math.Min(left, points[i].X); top = Math.Min(top, points[i].Y);
            right = Math.Max(right, points[i].X); bottom = Math.Max(bottom, points[i].Y);
        }
        return RectangleF.Inflate(RectangleF.FromLTRB(left, top, right, bottom), look.Reach, look.Reach);
    }
}
