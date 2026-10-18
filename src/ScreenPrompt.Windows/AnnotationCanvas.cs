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
            var text = TextDialog.Ask(FindForm(), "Lägg till text", "Skriv texten som ska stå i bilden.", "Lägg till");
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
    private readonly TextBox input = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, MaxLength = 24000, AccessibleName = "Text" };
    private TextDialog(string title, string description, string accept, string initial)
    {
        Text = title;
        ClientSize = new(620, 360);
        MinimumSize = new(440, 280);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        input.Text = initial;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new(20, 18, 20, 14) };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(Ui.Text(description, UiRole.Muted, 560), 0, 0);
        layout.Controls.Add(Ui.Framed(input), 0, 1);
        var footer = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new(0, 6, 0, 0) };
        var ok = Ui.Button(accept, () => { }, ButtonRole.Primary);
        ok.DialogResult = DialogResult.OK;
        var cancel = Ui.Button("Avbryt", () => { });
        cancel.DialogResult = DialogResult.Cancel;
        ok.Margin = new(0, 0, 0, 0);
        footer.Controls.AddRange([ok, cancel]);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;
        Palette.Apply(this, AppSettings.Load().Theme);
    }
    public static string? Ask(IWin32Window? owner, string title, string description, string accept = "Använd text", string initial = "")
    {
        using var dialog = new TextDialog(title, description, accept, initial);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.input.Text : null;
    }
}
