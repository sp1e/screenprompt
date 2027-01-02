namespace ScreenPrompt;

/// <summary>Which markings lie under a point of the picture. A line is hit along its stroke, a text and a cover on their whole area.</summary>
internal static class AnnotationHit
{
    // So many that the corners between them stay inside the stroke, also around a whole screen.
    private const int EllipseParts = 128;

    /// <summary>The markings that can be seen at the point, the top one first. A cover ends the list, since it hides what lies under it, and a marking wholly under a cover is never hit.</summary>
    /// <param name="reach">How far beside its stroke a marking is still hit, in pixels of the picture.</param>
    public static IEnumerable<Annotation> At(IReadOnlyList<Annotation> markings, PointF point, float reach)
    {
        for (var i = markings.Count - 1; i >= 0; i--)
        {
            if (!Touches(markings[i], point, reach) || IsHidden(markings, i)) continue;
            yield return markings[i];
            if (markings[i].Tool == AnnotationTool.Cover) yield break;
        }
    }

    private static bool IsHidden(IReadOnlyList<Annotation> markings, int index)
    {
        var extent = Extent(markings[index]);
        for (var i = index + 1; i < markings.Count; i++) if (markings[i].Tool == AnnotationTool.Cover && Area(markings[i]).Contains(extent)) return true;
        return false;
    }

    /// <summary>The area that the marking is drawn in.</summary>
    public static RectangleF Extent(Annotation marking)
    {
        if (IsFilled(marking)) return Area(marking);
        var outline = Outline(marking);
        return RectangleF.Inflate(RectangleF.FromLTRB(outline.Min(p => p.X), outline.Min(p => p.Y), outline.Max(p => p.X), outline.Max(p => p.Y)), marking.Width / 2, marking.Width / 2);
    }

    private static bool IsFilled(Annotation marking) => marking.Tool is AnnotationTool.Text or AnnotationTool.Cover;

    private static bool Touches(Annotation marking, PointF point, float reach)
    {
        // A box without width or height is never drawn.
        if (marking.Tool is AnnotationTool.Ellipse or AnnotationTool.Rectangle or AnnotationTool.Cover && Area(marking) is { Width: <= 0 } or { Height: <= 0 }) return false;
        if (!IsFilled(marking)) return Distance(Outline(marking), point) <= marking.Width / 2 + reach;
        // Only an area thinner than the pointer is made larger: a cover must not take the click from a line beside it.
        var area = Area(marking);
        var more = Math.Max(0, reach - Math.Min(area.Width, area.Height) / 2);
        return RectangleF.Inflate(area, more, more).Contains(point);
    }

    private static RectangleF Area(Annotation marking)
    {
        if (marking.Tool != AnnotationTool.Text) return AnnotationDocument.Bounds(marking.Points[0], marking.Points[^1]);
        using var paper = new Bitmap(1, 1);
        using var g = Graphics.FromImage(paper);
        using var font = AnnotationDocument.TextFont(marking.Width);
        return new(marking.Points[0], g.MeasureString(marking.Text, font));
    }

    private static PointF[] Outline(Annotation marking)
    {
        PointF first = marking.Points[0], last = marking.Points[^1];
        var box = AnnotationDocument.Bounds(first, last);
        return marking.Tool switch
        {
            AnnotationTool.Rectangle => [new(box.Left, box.Top), new(box.Right, box.Top), new(box.Right, box.Bottom), new(box.Left, box.Bottom), new(box.Left, box.Top)],
            AnnotationTool.Ellipse => [.. Enumerable.Range(0, EllipseParts + 1).Select(i => OnEllipse(box, i * MathF.Tau / EllipseParts))],
            AnnotationTool.Arrow => Arrow(first, last, marking.Width),
            _ => marking.Points,
        };
    }

    private static PointF OnEllipse(RectangleF box, float angle) =>
        new(box.X + box.Width * (1 + MathF.Cos(angle)) / 2, box.Y + box.Height * (1 + MathF.Sin(angle)) / 2);

    // The head is 4 strokes wide and 5 long, as AnnotationDocument draws it.
    private static PointF[] Arrow(PointF tail, PointF tip, float width)
    {
        float x = tip.X - tail.X, y = tip.Y - tail.Y, length = MathF.Sqrt(x * x + y * y);
        if (length == 0) return [tail];
        x *= width / length; y *= width / length;
        return [tail, tip, new(tip.X - 5 * x - 2 * y, tip.Y - 5 * y + 2 * x), new(tip.X - 5 * x + 2 * y, tip.Y - 5 * y - 2 * x), tip];
    }

    private static float Distance(PointF[] line, PointF point)
    {
        var nearest = PenCurve.Distance(line[0], point);
        for (var i = 1; i < line.Length; i++) nearest = Math.Min(nearest, Distance(line[i - 1], line[i], point));
        return nearest;
    }

    private static float Distance(PointF from, PointF to, PointF point)
    {
        float x = to.X - from.X, y = to.Y - from.Y, square = x * x + y * y;
        var along = square == 0 ? 0 : Math.Clamp(((point.X - from.X) * x + (point.Y - from.Y) * y) / square, 0, 1);
        return PenCurve.Distance(new(from.X + along * x, from.Y + along * y), point);
    }
}
