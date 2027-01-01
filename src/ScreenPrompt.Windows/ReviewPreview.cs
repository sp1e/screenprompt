using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ScreenPrompt;

/// <summary>The video picture on its dark stage. A drag marks a rectangle in the video's own pixels. Without a picture the stage says why.</summary>
internal sealed class ReviewPreview : Control, IThemed
{
    private Bitmap? bitmap;
    // The picture in the pixels that show it. Scaling takes many times longer than copying, so it is done once per picture and size
    // and not for every movement of the mouse.
    private Bitmap? scaled;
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

    public void SetImage(Bitmap image) { ReleaseImage(); bitmap = image; AccessibleDescription = null; Invalidate(); }
    public void ClearImage() => ClearImage(Waiting);
    public void ClearImage((UiIcon Icon, string Text) reason)
    {
        ReleaseImage(); empty = reason; AccessibleDescription = reason.Text;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
        Invalidate();
    }

    private void ReleaseImage() { bitmap?.Dispose(); scaled?.Dispose(); bitmap = scaled = null; }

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
        var place = Rectangle.Round(Fit());
        if (place.Width > 0 && place.Height > 0)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(Scaled(place.Size), place);
        }
        // The picture dims while a job runs.
        if (!Enabled) { using var veil = new SolidBrush(Color.FromArgb(150, p.Stage)); g.FillRectangle(veil, inside); }
    }

    private Bitmap Scaled(Size size)
    {
        if (scaled is { } ready && ready.Size == size) return ready;
        scaled?.Dispose(); scaled = null;
        var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
        // Mirrored edges keep the outermost pixels from fading into the stage.
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(bitmap!, new Rectangle(Point.Empty, size), 0, 0, bitmap!.Width, bitmap.Height, GraphicsUnit.Pixel, edges);
        return scaled = result;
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

    private static Rectangle Between(Point one, Point other) =>
        Rectangle.FromLTRB(Math.Min(one.X, other.X), Math.Min(one.Y, other.Y), Math.Max(one.X, other.X), Math.Max(one.Y, other.Y));

    private void PaintDrag(Graphics g, Palette p, Point start)
    {
        var box = Between(start, dragEnd);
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
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragStart is not { } start) return;
        // Only the old and the new rectangle are drawn again, with room for the line around them.
        var changed = Rectangle.Union(Between(start, dragEnd), Between(start, e.Location));
        dragEnd = e.Location;
        var line = Ui.Scale(this, 4);
        Invalidate(Rectangle.Inflate(changed, line, line));
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || dragStart is not { } first) return;
        var start = ToSource(first); var end = ToSource(e.Location);
        dragStart = null; Capture = false; Invalidate();
        var rectangle = Between(start, end);
        if (rectangle.Width > 0 && rectangle.Height > 0) SelectionMade?.Invoke(rectangle);
    }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { dragStart = null; Invalidate(); } }
    protected override void Dispose(bool disposing) { if (disposing) ReleaseImage(); base.Dispose(disposing); }
}
