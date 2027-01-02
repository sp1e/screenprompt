using System.ComponentModel;

namespace ScreenPrompt;

public sealed partial class AnnotationCanvas(AnnotationDocument document) : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AnnotationTool Tool { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color StrokeColor { get; set; } = Color.FromArgb(219, 47, 67);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float StrokeWidth { get; set; } = 4;
    public event Action? Changed;
    // Two pixels of the mouse are mostly rounding. Three or more give the line its direction.
    internal const float Step = 2.5f;
    private readonly AnnotationPlate plate = new(document);
    private readonly PendingMarking pending = new();
    private readonly PointerTrail trail = new();

    public void Initialize()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.Opaque, true); // The plate fills the whole surface.
        ResizeRedraw = true;
        TabStop = true;
        Cursor = Cursors.Cross;
        AccessibleName = "Bildyta för markeringar";
    }

    private (float Scale, PointF Offset) Transform()
    {
        var margin = Ui.Scale(this, 16) * 2f;
        var scale = Math.Min((ClientSize.Width - margin) / document.Source.Width, (ClientSize.Height - margin) / document.Source.Height);
        scale = Math.Max(0.01f, scale);
        // Half a pixel would blur a picture that is shown at its real size.
        return (scale, new PointF(MathF.Floor((Width - document.Source.Width * scale) / 2), MathF.Floor((Height - document.Source.Height * scale) / 2)));
    }

    private PointF ToPicture(Point point)
    {
        var (scale, offset) = Transform();
        return new((point.X - offset.X) / scale, (point.Y - offset.Y) / scale);
    }
    private PointF ToImage(Point point)
    {
        var at = ToPicture(point);
        return new(Math.Clamp(at.X, 0, document.Source.Width), Math.Clamp(at.Y, 0, document.Source.Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var (scale, offset) = Transform();
        if (Width > 0 && Height > 0)
        {
            var copy = e.Graphics.CompositingMode;
            e.Graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            e.Graphics.DrawImage(plate.Get(ClientSize, scale, offset, BackColor, Shown), e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            e.Graphics.CompositingMode = copy;
        }
        if (pending.Current is { } marking)
        {
            AnnotationPlate.Enter(e.Graphics, scale, offset, document.Source.Size);
            AnnotationDocument.DrawAnnotation(e.Graphics, marking);
        }
        else DrawPointed(e.Graphics);
        base.OnPaint(e);
    }

    /// <summary>Draws only the part of the picture that changed.</summary>
    private void Redraw(RectangleF changed)
    {
        if (changed.IsEmpty) return;
        var (scale, offset) = Transform();
        var area = Rectangle.Ceiling(new RectangleF(offset.X + changed.X * scale, offset.Y + changed.Y * scale, changed.Width * scale, changed.Height * scale));
        Invalidate(Rectangle.Inflate(area, 2, 2));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (Erasing) { BeginErasing(e.Location); return; }
        var (scale, offset) = Transform();
        if (!new RectangleF(offset, new SizeF(document.Source.Width * scale, document.Source.Height * scale)).Contains(e.Location)) return;
        var first = ToImage(e.Location);
        if (Tool == AnnotationTool.Text)
        {
            var text = TextDialog.Ask(FindForm(), "Lägg till text", "Skriv texten som ska stå i bilden.", "Lägg till", maximumLength: 24000);
            if (!string.IsNullOrWhiteSpace(text)) { document.Add(new(Tool, [first], StrokeColor, StrokeWidth, text)); Changed?.Invoke(); Invalidate(); }
            return;
        }
        Redraw(pending.Begin(Tool, StrokeColor, StrokeWidth, first, Step / scale));
        trail.Start();
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Erasing || pressed is not null) { Erase(e.Location); return; }
        if (!Capture || !pending.Active) return;
        Redraw(pending.Move(trail.Follow(this, e.Location).Select(ToImage)));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (pressed is not null && e.Button == MouseButtons.Left) { EndErasing(e.Location); return; }
        if (!Capture || !pending.Active || e.Button != MouseButtons.Left) return;
        OnMouseMove(e);
        var covered = pending.Area;
        var completed = pending.End()!;
        Capture = false;
        document.Add(completed);
        Changed?.Invoke();
        Redraw(covered);
    }

    /// <summary>Drops a started marking, or shows again what a started drag would have erased. Returns false when neither was going on.</summary>
    public bool CancelPending()
    {
        if (pressed is not null) { Capture = false; DropErasing(); return true; }
        if (!pending.Active) return false;
        Redraw(pending.Cancel());
        Capture = false;
        return true;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // Cancellation from outside must not leave a ghost preview behind.
        if (!Capture && pending.Active) Redraw(pending.Cancel());
        if (!Capture) DropErasing();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) plate.Dispose();
        base.Dispose(disposing);
    }
}
