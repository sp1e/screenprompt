using System.Drawing.Drawing2D;

namespace ScreenPrompt;

public enum AnnotationTool { Pen, Ellipse, Rectangle, Arrow, Text, Cover }

public sealed record Annotation(AnnotationTool Tool, PointF[] Points, Color Color, float Width = 4, string Text = "")
{
    /// <summary>How far the marking can be drawn outside its points. An arrow head is the widest part.</summary>
    internal float Reach => Width * (Tool == AnnotationTool.Arrow ? 5 : 1) + 2;
}

public sealed class AnnotationDocument(Bitmap source) : IDisposable
{
    public Bitmap Source { get; } = source;
    private readonly List<Annotation> actions = [];
    private readonly Stack<Annotation> undone = [];
    public int Count => actions.Count;
    public int RedoCount => undone.Count;
    internal IReadOnlyList<Annotation> Markings => actions;

    public void Add(Annotation annotation)
    {
        if (annotation.Points.Length == 0 || annotation.Width <= 0 || !float.IsFinite(annotation.Width))
            throw new ArgumentException("Ogiltig markering.");
        actions.Add(annotation with { Points = (PointF[])annotation.Points.Clone() });
        undone.Clear();
    }

    public bool Undo()
    {
        if (actions.Count == 0) return false;
        undone.Push(actions[^1]);
        actions.RemoveAt(actions.Count - 1);
        return true;
    }

    public bool Redo()
    {
        if (!undone.TryPop(out var action)) return false;
        actions.Add(action);
        return true;
    }

    public void Draw(Graphics graphics, Annotation? preview = null)
    {
        graphics.DrawImageUnscaled(Source, 0, 0);
        foreach (var annotation in actions) DrawAnnotation(graphics, annotation);
        if (preview is not null) DrawAnnotation(graphics, preview);
    }

    public Bitmap Render()
    {
        var result = new Bitmap(Source.Width, Source.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(result);
        Draw(graphics);
        return result;
    }

    public static RectangleF Bounds(PointF first, PointF last) => RectangleF.FromLTRB(
        Math.Min(first.X, last.X), Math.Min(first.Y, last.Y), Math.Max(first.X, last.X), Math.Max(first.Y, last.Y));

    public static void DrawAnnotation(Graphics g, Annotation action)
    {
        var points = action.Points;
        if (points.Length == 0) return;
        var bounds = Bounds(points[0], points[^1]);
        var state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(action.Color, action.Width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var brush = new SolidBrush(action.Color);
            switch (action.Tool)
            {
                case AnnotationTool.Pen:
                    if (points.Length > 1)
                    {
                        using var curve = PenCurve.Path(points, RectangleF.Inflate(g.VisibleClipBounds, action.Reach, action.Reach));
                        if (curve is not null) g.DrawPath(pen, curve);
                    }
                    else g.FillEllipse(brush, points[0].X - action.Width / 2, points[0].Y - action.Width / 2, action.Width, action.Width);
                    break;
                case AnnotationTool.Ellipse:
                    if (bounds.Width > 0 && bounds.Height > 0) g.DrawEllipse(pen, bounds);
                    break;
                case AnnotationTool.Rectangle:
                    if (bounds.Width > 0 && bounds.Height > 0) g.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width, bounds.Height);
                    break;
                case AnnotationTool.Arrow:
                    using (var cap = new AdjustableArrowCap(4, 5, true))
                    {
                        pen.CustomEndCap = cap;
                        g.DrawLine(pen, points[0], points[^1]);
                    }
                    break;
                case AnnotationTool.Text:
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; // ClearType needs to know the color behind the letters.
                    using (var font = new Font("Segoe UI", Math.Max(16, action.Width * 5), FontStyle.Bold, GraphicsUnit.Pixel))
                        g.DrawString(action.Text, font, brush, points[0]);
                    break;
                case AnnotationTool.Cover:
                    // Solid pixels in ALL copied formats, never blur or an original-image fallback.
                    g.SmoothingMode = SmoothingMode.None;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    using (var opaque = new SolidBrush(Color.FromArgb(255, action.Color))) g.FillRectangle(opaque, bounds);
                    break;
            }
        }
        finally { g.Restore(state); }
    }

    public void Dispose() { Source.Dispose(); GC.SuppressFinalize(this); }
}
