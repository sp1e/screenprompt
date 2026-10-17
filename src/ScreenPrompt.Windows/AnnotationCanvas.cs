using System.ComponentModel;

namespace ScreenPrompt;

public sealed class AnnotationCanvas(AnnotationDocument document) : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AnnotationTool Tool { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color StrokeColor { get; set; } = Color.FromArgb(219, 47, 67);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float StrokeWidth { get; set; } = 4;
    public event Action? Changed;
    private readonly List<PointF> pending = [];

    public void Initialize()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = true;
        Cursor = Cursors.Cross;
        AccessibleName = "Bildyta för markeringar";
    }

    private (float Scale, PointF Offset) Transform()
    {
        var scale = Math.Min((ClientSize.Width - 32f) / document.Source.Width, (ClientSize.Height - 32f) / document.Source.Height);
        scale = Math.Max(0.01f, scale);
        return (scale, new PointF((Width - document.Source.Width * scale) / 2, (Height - document.Source.Height * scale) / 2));
    }

    private PointF ToImage(Point point)
    {
        var (scale, offset) = Transform();
        return new(Math.Clamp((point.X - offset.X) / scale, 0, document.Source.Width), Math.Clamp((point.Y - offset.Y) / scale, 0, document.Source.Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var (scale, offset) = Transform();
        e.Graphics.TranslateTransform(offset.X, offset.Y);
        e.Graphics.ScaleTransform(scale, scale);
        e.Graphics.SetClip(new Rectangle(0, 0, document.Source.Width, document.Source.Height));
        document.Draw(e.Graphics, pending.Count > 0 ? new Annotation(Tool, pending.ToArray(), StrokeColor, StrokeWidth) : null);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Focus();
        var (scale, offset) = Transform();
        if (!new RectangleF(offset, new SizeF(document.Source.Width * scale, document.Source.Height * scale)).Contains(e.Location)) return;
        var first = ToImage(e.Location);
        if (Tool == AnnotationTool.Text)
        {
            var text = TextDialog.Ask(FindForm(), "Lägg till text", "Text till bilden:");
            if (!string.IsNullOrWhiteSpace(text)) { document.Add(new(Tool, [first], StrokeColor, StrokeWidth, text)); Changed?.Invoke(); Invalidate(); }
            return;
        }
        pending.Clear();
        pending.Add(first);
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!Capture || pending.Count == 0) return;
        var point = ToImage(e.Location);
        if (Tool == AnnotationTool.Pen) pending.Add(point);
        else if (pending.Count == 1) pending.Add(point);
        else pending[1] = point;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!Capture || pending.Count == 0 || e.Button != MouseButtons.Left) return;
        OnMouseMove(e);
        var completed = new Annotation(Tool, pending.ToArray(), StrokeColor, StrokeWidth);
        pending.Clear();
        Capture = false;
        document.Add(completed);
        Changed?.Invoke();
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // Cancellation from outside must not leave a ghost preview behind.
        if (!Capture && pending.Count > 0) { pending.Clear(); Invalidate(); }
    }
}

public sealed class TextDialog : Form
{
    private readonly TextBox input = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, MaxLength = 24000, AccessibleName = "Text" };
    private TextDialog(string title, string description, string initial)
    {
        Text = title;
        ClientSize = new(620, 340);
        MinimumSize = new(420, 240);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new(18);
        input.Text = initial;
        var label = new Label { Text = description, Dock = DockStyle.Top, Height = 40 };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new(0, 8, 0, 0) };
        var ok = new Button { Text = "Använd text", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Avbryt", AutoSize = true, DialogResult = DialogResult.Cancel };
        bottom.Controls.AddRange([ok, cancel]);
        Controls.Add(input);
        Controls.Add(bottom);
        Controls.Add(label);
        AcceptButton = ok;
        CancelButton = cancel;
        Palette.Apply(this, AppSettings.Load().Theme);
    }
    public static string? Ask(IWin32Window? owner, string title, string description, string initial = "")
    {
        using var dialog = new TextDialog(title, description, initial);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.input.Text : null;
    }
}
