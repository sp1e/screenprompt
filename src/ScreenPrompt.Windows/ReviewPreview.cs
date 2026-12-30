using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace ScreenPrompt;

/// <summary>The video picture on its dark stage. A drag marks a rectangle in the video's own pixels. Without a picture the stage says why.</summary>
internal sealed class ReviewPreview : Control, IThemed
{
    private Bitmap? bitmap;
    private Point? dragStart;
    private Point dragEnd;
    private (UiIcon Icon, string Text) empty = Waiting;

    public static readonly (UiIcon Icon, string Text) Waiting = (UiIcon.Film, "Sök till en bildruta för att granska videon");
    public static readonly (UiIcon Icon, string Text) Clipped = (UiIcon.Scissors, "Den här tidpunkten är bortklippt. Sök till en del som finns kvar i exporten.");

    public event Action<Rectangle>? SelectionMade;
    public bool HasImage => bitmap is not null;
    /// <summary>What the stage says while it has no picture.</summary>
    public string EmptyText => empty.Text;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Size SourceSize { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public ReviewPreview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true; AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Videobild. Dra för att välja ett område att täcka över.";
        AccessibleDescription = empty.Text;
    }

    public void SetImage(Bitmap image) { var previous = bitmap; bitmap = image; previous?.Dispose(); AccessibleDescription = null; Invalidate(); }
    public void ClearImage() => ClearImage(Waiting);
    public void ClearImage((UiIcon Icon, string Text) reason)
    {
        bitmap?.Dispose(); bitmap = null; empty = reason; AccessibleDescription = reason.Text;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
        Invalidate();
    }

    private RectangleF Fit()
    {
        if (SourceSize.Width <= 0 || SourceSize.Height <= 0) return RectangleF.Empty;
        var scale = Math.Min((float)ClientSize.Width / SourceSize.Width, (float)ClientSize.Height / SourceSize.Height);
        return new((ClientSize.Width - SourceSize.Width * scale) / 2, (ClientSize.Height - SourceSize.Height * scale) / 2, SourceSize.Width * scale, SourceSize.Height * scale);
    }
    private Point ToSource(Point point)
    {
        var fit = Fit();
        return fit.Width <= 0 ? Point.Empty : new(Math.Clamp((int)Math.Round((point.X - fit.X) * SourceSize.Width / fit.Width), 0, SourceSize.Width), Math.Clamp((int)Math.Round((point.Y - fit.Y) * SourceSize.Height / fit.Height), 0, SourceSize.Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        int radius = Ui.Scale(this, 6), line = Ui.Scale(this, 1);
        Ui.Fill(g, ClientRectangle, p.Background);
        Ui.DrawBox(g, ClientRectangle, radius, p.Stage, p.Border, line);
        var inside = Rectangle.Inflate(ClientRectangle, -line, -line);
        if (inside.Width > 0 && inside.Height > 0)
        {
            var state = g.Save();
            using (var shape = Ui.Rounded(inside, radius - line)) g.SetClip(shape, CombineMode.Intersect);
            if (bitmap is not null) PaintImage(g, p, inside);
            else PaintEmpty(g, p, inside);
            g.Restore(state);
        }
        if (dragStart is { } start) PaintDrag(g, p, start);
        if (!Focused || !ShowFocusCues) return;
        using var outer = new Pen(p.Accent, Ui.Scale(this, 3)) { Alignment = PenAlignment.Inset };
        using var ring = Ui.Rounded(new(0, 0, Width - 1, Height - 1), radius);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawPath(outer, ring);
    }

    private void PaintImage(Graphics g, Palette p, Rectangle inside)
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(bitmap!, Fit());
        // The picture dims while a job runs.
        if (!Enabled) { using var veil = new SolidBrush(Color.FromArgb(150, p.Stage)); g.FillRectangle(veil, inside); }
    }

    private void PaintEmpty(Graphics g, Palette p, Rectangle inside)
    {
        var font = Ui.FontFor(this, TextStep.Body16); var size = Ui.Scale(this, 32); var gap = Ui.Scale(this, 8);
        var width = Math.Max(1, Math.Min(Ui.Scale(this, 340), inside.Width - Ui.Scale(this, 40)));
        var text = Ui.Measure(empty.Text, font, width);
        var top = inside.Top + (inside.Height - size - gap - text.Height) / 2;
        UiIcons.Draw(g, empty.Icon, new(inside.Left + (inside.Width - size) / 2f, top, size, size), p.StageText);
        TextRenderer.DrawText(g, empty.Text, font, new Rectangle(inside.Left + (inside.Width - width) / 2, top + size + gap, width, text.Height + gap), p.StageText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform);
    }

    private void PaintDrag(Graphics g, Palette p, Point start)
    {
        var box = Rectangle.FromLTRB(Math.Min(start.X, dragEnd.X), Math.Min(start.Y, dragEnd.Y), Math.Max(start.X, dragEnd.X), Math.Max(start.Y, dragEnd.Y));
        using var dark = new Pen(p.AccentText, Ui.Scale(this, 4)); using var yellow = new Pen(p.Accent, Ui.Scale(this, 2)) { DashStyle = DashStyle.Dash };
        g.DrawRectangle(dark, box); g.DrawRectangle(yellow, box);
    }

    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || bitmap is null || !Fit().Contains(e.Location)) return;
        Focus(); dragStart = e.Location; dragEnd = e.Location; Capture = true;
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragStart is not null) { dragEnd = e.Location; Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || dragStart is not { } first) return;
        var start = ToSource(first); var end = ToSource(e.Location);
        dragStart = null; Capture = false; Invalidate();
        var rectangle = Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
        if (rectangle.Width > 0 && rectangle.Height > 0) SelectionMade?.Invoke(rectangle);
    }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { dragStart = null; Invalidate(); } }
    protected override void Dispose(bool disposing) { if (disposing) { bitmap?.Dispose(); bitmap = null; } base.Dispose(disposing); }
}
