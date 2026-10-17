using System.ComponentModel;

namespace ScreenPrompt;

public static class CaptureGeometry
{
    public static Rectangle LocalSelectionToScreen(Rectangle virtualScreen, Point first, Point last)
    {
        var local = Rectangle.FromLTRB(Math.Min(first.X, last.X), Math.Min(first.Y, last.Y), Math.Max(first.X, last.X), Math.Max(first.Y, last.Y));
        local.Intersect(new Rectangle(Point.Empty, virtualScreen.Size));
        local.Offset(virtualScreen.Location);
        return local;
    }

    public static Bitmap Crop(Bitmap desktop, Rectangle virtualScreen, Rectangle screenSelection)
    {
        if (desktop.Size != virtualScreen.Size || !virtualScreen.Contains(screenSelection)
            || screenSelection.Width < 1 || screenSelection.Height < 1)
            throw new ArgumentException("Markeringen ligger utanför skärmbilden.");
        var local = screenSelection;
        local.Offset(-virtualScreen.X, -virtualScreen.Y);
        return desktop.Clone(local, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    }
}

public sealed class CaptureOverlay : Form
{
    private readonly Bitmap desktop;
    private readonly Rectangle virtualScreen;
    private Point start;
    private Point end;
    private bool dragging;
    private readonly bool regionOnly;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Bitmap? Selection { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Rectangle SelectionBounds { get; private set; }

    public CaptureOverlay(bool regionOnly = false)
    {
        this.regionOnly = regionOnly;
        AutoScaleMode = AutoScaleMode.None;
        virtualScreen = SystemInformation.VirtualScreen;
        desktop = new Bitmap(virtualScreen.Width, virtualScreen.Height);
        using (var g = Graphics.FromImage(desktop))
            g.CopyFromScreen(virtualScreen.Location, Point.Empty, virtualScreen.Size, CopyPixelOperation.SourceCopy);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = virtualScreen;
        TopMost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        DoubleBuffered = true;
        KeyPreview = true;
        AccessibleName = "Välj skärmområde. Dra med musen. Escape avbryter.";
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Bounds = virtualScreen; Activate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        start = end = e.Location;
        dragging = true;
        Capture = true;
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging) return;
        end = e.Location;
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!dragging || e.Button != MouseButtons.Left) return;
        dragging = false;
        Capture = false;
        end = e.Location;
        var rectangle = CaptureGeometry.LocalSelectionToScreen(virtualScreen, start, end);
        if (rectangle.Width < 8 || rectangle.Height < 8) { Invalidate(); return; }
        SelectionBounds = rectangle;
        if (!regionOnly) Selection = CaptureGeometry.Crop(desktop, virtualScreen, rectangle);
        DialogResult = DialogResult.OK;
        Close();
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawImageUnscaled(desktop, 0, 0);
        var selected = CaptureGeometry.LocalSelectionToScreen(virtualScreen, start, end);
        selected.Offset(-virtualScreen.X, -virtualScreen.Y);
        using var shade = new SolidBrush(Color.FromArgb(125, 0, 0, 0));
        if (dragging && selected.Width > 0 && selected.Height > 0)
        {
            e.Graphics.FillRectangle(shade, 0, 0, Width, selected.Top);
            e.Graphics.FillRectangle(shade, 0, selected.Bottom, Width, Height - selected.Bottom);
            e.Graphics.FillRectangle(shade, 0, selected.Top, selected.Left, selected.Height);
            e.Graphics.FillRectangle(shade, selected.Right, selected.Top, Width - selected.Right, selected.Height);
            using var pen = new Pen(Color.White, 2);
            e.Graphics.DrawRectangle(pen, selected);
        }
        else e.Graphics.FillRectangle(shade, ClientRectangle);
        var primary = Screen.PrimaryScreen?.Bounds ?? virtualScreen;
        var hint = new Rectangle(primary.Left - virtualScreen.Left + 25, primary.Top - virtualScreen.Top + 25, 600, 42);
        using var backdrop = new SolidBrush(Color.FromArgb(235, 25, 28, 32));
        e.Graphics.FillRectangle(backdrop, hint);
        TextRenderer.DrawText(e.Graphics, "Dra för att välja område  ·  Esc avbryter", Font, hint, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) desktop.Dispose();
        base.Dispose(disposing);
    }
}
