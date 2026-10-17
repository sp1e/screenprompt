using System.Drawing.Drawing2D;

namespace ScreenPrompt;

public enum AnnotationTool { Pen, Ellipse, Rectangle, Arrow, Text, Cover }

public sealed record Annotation(AnnotationTool Tool, PointF[] Points, Color Color, float Width = 4, string Text = "");

public sealed class AnnotationDocument(Bitmap source) : IDisposable
{
    public Bitmap Source { get; } = source;
    private readonly List<Annotation> actions = [];
    private readonly Stack<Annotation> undone = [];
    public int Count => actions.Count;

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
                    if (points.Length > 1) g.DrawLines(pen, points);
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
