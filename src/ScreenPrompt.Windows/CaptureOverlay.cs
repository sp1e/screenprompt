using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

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
        return desktop.Clone(local, PixelFormat.Format32bppArgb);
    }
}

public sealed class CaptureOverlay : Form
{
    // Dimming the whole screen takes longer than a movement of the mouse may take, so it is done once. Premultiplied pixels are
    // the only ones that Windows copies without converting the whole picture first.
    private readonly Bitmap desktop, dimmed, frame;
    private readonly Rectangle virtualScreen, all, hintScreen;
    private Rectangle shown;
    private Point start;
    private Point end;
    private bool dragging;
    private readonly bool regionOnly;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Bitmap? Selection { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Rectangle SelectionBounds { get; private set; }

    public CaptureOverlay(bool regionOnly = false) : this(CopyScreen(SystemInformation.VirtualScreen), SystemInformation.VirtualScreen, regionOnly) { }
    internal CaptureOverlay(Bitmap desktop, Rectangle virtualScreen, bool regionOnly)
    {
        this.desktop = desktop; this.virtualScreen = virtualScreen; this.regionOnly = regionOnly;
        AutoScaleMode = AutoScaleMode.None;
        all = new(Point.Empty, virtualScreen.Size);
        // The instruction stands on the screen where the mouse is, since that is where the user looks.
        hintScreen = Screen.FromPoint(Cursor.Position).Bounds;
        hintScreen.Offset(-virtualScreen.X, -virtualScreen.Y);
        dimmed = new(all.Width, all.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(dimmed)) { g.DrawImage(desktop, all, all, GraphicsUnit.Pixel); CaptureShade.Dim(g, all); }
        frame = new(all.Width, all.Height, PixelFormat.Format32bppPArgb);
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = virtualScreen;
        TopMost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        KeyPreview = true;
        AccessibleName = "Välj skärmområde. Dra med musen. Escape avbryter.";
    }
    /// <summary>Asks for an area. Windows conceals a window together with the one it belongs to, and the app's own windows are
    /// concealed by now, so the picker belongs to none of them.</summary>
    internal DialogResult Ask() => ShowDialog(new NoOwner());
    private sealed class NoOwner : IWin32Window { public IntPtr Handle => IntPtr.Zero; }

    private static Bitmap CopyScreen(Rectangle area)
    {
        var copy = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(copy);
        g.CopyFromScreen(area.Location, Point.Empty, area.Size, CopyPixelOperation.SourceCopy);
        return copy;
    }

    // The size of the text follows the screen that Windows places the window on.
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); DrawAll(); }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); DrawAll(); }
    private void DrawAll() { using var everything = new Region(all); Draw(everything); }
    protected override void OnShown(EventArgs e) { base.OnShown(e); Bounds = virtualScreen; Activate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        start = end = e.Location;
        dragging = true;
        Capture = true;
        ShowSelection();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging) return;
        end = e.Location;
        ShowSelection();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!dragging || e.Button != MouseButtons.Left) return;
        dragging = false;
        Capture = false;
        end = e.Location;
        var rectangle = CaptureGeometry.LocalSelectionToScreen(virtualScreen, start, end);
        if (rectangle.Width < 8 || rectangle.Height < 8) { ShowSelection(); return; }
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
    /// <summary>Moves the chosen area to where the mouse is. Only what differs from before is drawn again.</summary>
    private void ShowSelection()
    {
        var before = shown;
        shown = dragging ? CaptureGeometry.LocalSelectionToScreen(all, start, end) : Rectangle.Empty;
        if (shown == before) return;
        using var changed = new Region(before);
        changed.Xor(shown);
        using (var old = CaptureShade.Marked(this, all, before, hintScreen)) changed.Union(old);
        using (var marked = CaptureShade.Marked(this, all, shown, hintScreen)) changed.Union(marked);
        Draw(changed);
    }
    private void Draw(Region changed)
    {
        // Strips, since a copy through a region with holes takes as long as a copy of everything around it.
        using var still = new Matrix();
        var strips = changed.GetRegionScans(still).Select(Rectangle.Ceiling).ToArray();
        using (var g = Graphics.FromImage(frame))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            foreach (var strip in strips)
            {
                g.DrawImage(dimmed, strip, strip, GraphicsUnit.Pixel);
                if (Rectangle.Intersect(strip, shown) is { IsEmpty: false } chosen) g.DrawImage(desktop, chosen, chosen, GraphicsUnit.Pixel);
            }
            g.CompositingMode = CompositingMode.SourceOver;
            g.Clip = changed;
            CaptureShade.Mark(g, this, all, shown, hintScreen);
        }
        foreach (var strip in strips) { Invalidate(strip); Update(); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.CompositingMode = CompositingMode.SourceCopy;
        e.Graphics.DrawImage(frame, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { desktop.Dispose(); dimmed.Dispose(); frame.Dispose(); }
        base.Dispose(disposing);
    }
}
