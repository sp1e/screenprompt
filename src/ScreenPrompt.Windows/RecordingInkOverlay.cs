using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed class RecordingInkOverlay : Form
{
    /// <summary>A picture of the markings between two times. It is drawn when the recording is over, so a finished line costs nothing
    /// while the user draws the next one.</summary>
    private sealed record Layer(double Start, double End, Annotation[] Markings);
    private const double Open = 300;
    /// <summary>Each state becomes a picture of its own in the finished video.</summary>
    private const int MaxLayers = 48;
    // Tells the user that the mouse draws, and is thin enough to read through.
    private static readonly Color Veil = Color.FromArgb(56, 36, 40, 44);

    private readonly AnnotationDocument document;
    private readonly AnnotationPlate plate;
    private readonly Bitmap frame;
    private readonly RectangleF everything;
    private readonly PendingMarking pending = new();
    private readonly PointerTrail trail = new();
    private readonly Func<double> time;
    private readonly string directory;
    private readonly List<Layer> layers = [];
    private bool drawing;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AnnotationTool Tool { get; set; } = AnnotationTool.Pen;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color StrokeColor { get; set; } = Color.Crimson;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float StrokeWidth { get; set; } = 4;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanExcludeFromCapture { get; private set; }
    /// <summary>The user wants to draw, but the recording holds no more changes.</summary>
    public event Action? Full;
    protected override bool ShowWithoutActivation => true;
    /// <summary>Windows Forms writes the style from here again after the window is created, so the click-through flag must live here too.</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var created = base.CreateParams; created.ExStyle |= RecordingWindows.Layered | RecordingWindows.Topmost;
            if (!drawing) created.ExStyle |= RecordingWindows.ClickThrough;
            return created;
        }
    }

    public RecordingInkOverlay(Rectangle bounds, string directory, Func<double> time)
    {
        this.directory = directory; this.time = time;
        everything = new(PointF.Empty, bounds.Size);
        document = new(new Bitmap(bounds.Width, bounds.Height));
        plate = new(document); frame = new(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
        AutoScaleMode = AutoScaleMode.None; Bounds = bounds;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        AccessibleName = "Markeringar under inspelning";
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RecordingWindows.ShowOnlyPixels(Handle);
        CanExcludeFromCapture = RecordingWindows.ExcludeFromCapture(Handle);
        ApplyDrawingMode();
    }
    /// <summary>A click draws but never activates the ink. An activated ink would rise above the recording bar and hide its buttons.</summary>
    protected override void WndProc(ref Message m)
    {
        const int MouseActivate = 0x0021, NoActivate = 3;
        if (m.Msg == MouseActivate) { m.Result = NoActivate; return; }
        base.WndProc(ref m);
    }
    public void SetDrawing(bool enabled)
    {
        drawing = enabled; pending.Cancel(); Capture = false;
        ApplyDrawingMode();
    }
    private void ApplyDrawingMode()
    {
        if (!IsHandleCreated) return;
        RecordingWindows.SetClickThrough(Handle, !drawing);
        Cursor = drawing ? Cursors.Cross : Cursors.Default;
        Redraw(everything);
    }
    /// <summary>Draws one part of the frame again. The window cannot be drawn on directly, since it would lose its transparency.</summary>
    private void Redraw(RectangleF changed)
    {
        if (changed.IsEmpty) return;
        var part = Rectangle.Intersect(Rectangle.Inflate(Rectangle.Ceiling(changed), 2, 2), new(Point.Empty, frame.Size));
        using (var graphics = Graphics.FromImage(frame))
        {
            graphics.SetClip(part);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.DrawImage(plate.Get(frame.Size, 1, PointF.Empty, drawing ? Veil : Color.Transparent), part, part, GraphicsUnit.Pixel);
            graphics.CompositingMode = CompositingMode.SourceOver;
            if (pending.Current is { } marking) AnnotationDocument.DrawAnnotation(graphics, marking);
        }
        Invalidate(part);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.CompositingMode = CompositingMode.SourceCopy;
        e.Graphics.DrawImage(frame, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (!drawing || e.Button != MouseButtons.Left) return;
        if (layers.Count >= MaxLayers) { Full?.Invoke(); return; }
        if (Tool == AnnotationTool.Text)
        {
            using var excluded = RecordingWindows.ExcludeDialogs();
            var text = TextDialog.Ask(this, "Text i inspelningen", "Skriv texten som ska synas i inspelningen.", "Visa text", maximumLength: 24000);
            if (!string.IsNullOrWhiteSpace(text)) { document.Add(new(Tool, [e.Location], StrokeColor, StrokeWidth, text)); SaveState(); Redraw(everything); }
            return;
        }
        Redraw(pending.Begin(Tool, StrokeColor, StrokeWidth, e.Location, AnnotationCanvas.Step));
        trail.Start(); Capture = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!Capture || !pending.Active) return;
        Redraw(pending.Move(trail.Follow(this, e.Location).Select(point => new PointF(Math.Clamp(point.X, 0, Width), Math.Clamp(point.Y, 0, Height)))));
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!Capture || !pending.Active || e.Button != MouseButtons.Left) return;
        OnMouseMove(e); var covered = pending.Area; var completed = pending.End()!;
        Capture = false; document.Add(completed); SaveState(); Redraw(covered);
    }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) Redraw(pending.Cancel()); }
    private void EndLayer(double now)
    {
        if (layers.Count > 0 && layers[^1].End == Open) layers[^1] = layers[^1] with { End = Math.Max(layers[^1].Start + .001, now) };
    }
    private void SaveState()
    {
        var now = Math.Clamp(time(), 0, Open - .01); EndLayer(now);
        layers.Add(new(now, Open, [.. document.Markings]));
    }
    public void ClearInk()
    {
        EndLayer(time());
        while (document.Count > 0) document.Undo();
        Redraw(everything);
    }
    public Bitmap CurrentInk() => document.Render();
    /// <summary>Writes one picture per state of the drawing. Many large pictures take seconds, so the window stays free meanwhile.</summary>
    public Task<List<TimedOverlay>> SealAsync(double duration, Size outputSize)
    {
        EndLayer(duration);
        var shown = layers.Where(l => l.Start < duration && l.End > l.Start).ToArray();
        var drawn = frame.Size;
        return Task.Run(() => shown.Select(l => new TimedOverlay(l.Start, Math.Min(l.End, duration), Write(l, drawn, outputSize))).ToList());
    }
    private string Write(Layer layer, Size drawn, Size outputSize)
    {
        var destination = Path.Combine(directory, $"layer-{Guid.NewGuid():N}.png");
        using var source = new Bitmap(drawn.Width, drawn.Height);
        using (var graphics = Graphics.FromImage(source)) foreach (var marking in layer.Markings) AnnotationDocument.DrawAnnotation(graphics, marking);
        using var output = new Bitmap(outputSize.Width, outputSize.Height);
        using (var graphics = Graphics.FromImage(output)) graphics.DrawImage(source, new Rectangle(Point.Empty, outputSize));
        output.Save(destination, ImageFormat.Png);
        return destination;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { plate.Dispose(); frame.Dispose(); document.Dispose(); }
        base.Dispose(disposing);
    }
}

internal static class RecordingWindows
{
    private delegate IntPtr HookCallback(int code, IntPtr window, IntPtr details);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int kind, HookCallback callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr window, IntPtr details);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint kind);
    [StructLayout(LayoutKind.Sequential)] private struct SENTMESSAGE { public IntPtr Second, First; public uint Message; public IntPtr Window; }
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rectangle);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, uint attribute, out RECT rectangle, int size);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(IntPtr window, ref COMBOBOXINFO info);
    [StructLayout(LayoutKind.Sequential)] private struct COMBOBOXINFO { public int Size; public RECT Item, Button; public int State; public IntPtr Combo, Edit, List; }
    /// <summary>Keeps the opened list of a combo box out of the video.</summary>
    public static bool ExcludeList(ComboBox combo) => ListOf(combo) is var list && list != 0 && ExcludeFromCapture(list);
    internal static IntPtr ListOf(ComboBox combo)
    {
        var info = new COMBOBOXINFO { Size = Marshal.SizeOf<COMBOBOXINFO>() };
        return GetComboBoxInfo(combo.Handle, ref info) ? info.List : 0;
    }
    /// <summary>For a window that lives on between recordings.</summary>
    public static void SetExcluded(IntPtr window, bool excluded) => SetWindowDisplayAffinity(window, excluded ? 0x11u : 0);
    internal static bool IsExcluded(IntPtr window) => GetWindowDisplayAffinity(window, out var affinity) && affinity == 0x11;
    public static bool ExcludeFromCapture(IntPtr window) => SetWindowDisplayAffinity(window, 0x11);
    /// <summary>Keeps dialogs that open before Dispose out of the video. The exclusion applies per window and is not
    /// inherited from the owner, and Windows' own dialogs offer no other moment before they are drawn.</summary>
    public static IDisposable ExcludeDialogs() => new DialogExclusion();
    /// <summary>Shows a dialog of Windows outside the video. It applies without a recording as well, because the shortcut can start
    /// one while the dialog is open, and a file picker shows the names of the user's files.</summary>
    public static DialogResult ShowOutsideVideo(this CommonDialog dialog, IWin32Window? owner = null)
    {
        using var excluded = ExcludeDialogs();
        return dialog.ShowDialog(owner);
    }
    private sealed class DialogExclusion : IDisposable
    {
        private readonly HashSet<IntPtr> opened = [], excluded = [];
        private readonly HookCallback callback, messageCallback;
        private readonly IntPtr hook, messageHook;
        public DialogExclusion()
        {
            callback = OnWindow; messageCallback = OnMessage;
            hook = SetWindowsHookEx(5, callback, IntPtr.Zero, GetCurrentThreadId());
            messageHook = SetWindowsHookEx(4, messageCallback, IntPtr.Zero, GetCurrentThreadId());
        }
        private IntPtr OnWindow(int code, IntPtr window, IntPtr details)
        {
            if (code == 3) opened.Add(window); // Created.
            else if (code == 5) Exclude(window); // About to be activated.
            return CallNextHookEx(hook, code, window, details);
        }
        // An opened list or menu in a dialog is a window of its own that is never activated.
        private IntPtr OnMessage(int code, IntPtr current, IntPtr details)
        {
            if (code == 0 && Marshal.PtrToStructure<SENTMESSAGE>(details) is { Message: 0x18 or 0x46 } sent // About to be shown or moved.
                && GetAncestor(sent.Window, 2) == sent.Window) Exclude(sent.Window);
            return CallNextHookEx(messageHook, code, current, details);
        }
        private void Exclude(IntPtr window)
        {
            if (opened.Contains(window) && GetWindowDisplayAffinity(window, out var affinity) && affinity == 0 && ExcludeFromCapture(window)) excluded.Add(window);
        }
        public void Dispose()
        {
            UnhookWindowsHookEx(hook); UnhookWindowsHookEx(messageHook); GC.KeepAlive(callback); GC.KeepAlive(messageCallback);
            // The dialogs are gone. Any other window that opened meanwhile must be possible to capture again.
            foreach (var window in excluded) SetWindowDisplayAffinity(window, 0);
        }
    }
    public const int Layered = 0x80000; // WS_EX_LAYERED. Without it, clicks cannot pass through to other programs.
    public const int Topmost = 0x8; // WS_EX_TOPMOST. Above every ordinary window.
    public const int ClickThrough = 0x20; // WS_EX_TRANSPARENT. Clicks go to the program below.
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, int key, byte strength, int flags);
    [StructLayout(LayoutKind.Sequential)] private struct BLURBEHIND { public int Flags, Enable; public IntPtr Region; public int OnMaximized; }
    [DllImport("dwmapi.dll", PreserveSig = false)] private static extern void DwmEnableBlurBehindWindow(IntPtr window, ref BLURBEHIND blur);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    /// <summary>Lets every pixel of a layered window have its own transparency, so lines keep soft edges above any program.
    /// UpdateLayeredWindow does the same, but Windows then refuses to keep the window out of a recording.</summary>
    public static void ShowOnlyPixels(IntPtr window)
    {
        SetLayeredWindowAttributes(window, 0, 255, 2);
        var nowhere = CreateRectRgn(0, 0, -1, -1); // Blur behind an empty area turns transparency on and blurs nothing.
        try
        {
            var blur = new BLURBEHIND { Flags = 3, Enable = 1, Region = nowhere };
            DwmEnableBlurBehindWindow(window, ref blur);
        }
        finally { DeleteObject(nowhere); }
    }
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, int relation);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);
    /// <summary>True when the other window lies above this one on the screen.</summary>
    public static bool IsBelow(IntPtr window, IntPtr other)
    {
        for (var above = GetWindow(window, 3); above != IntPtr.Zero; above = GetWindow(above, 3)) if (above == other) return true;
        return false;
    }
    /// <summary>Puts the window above all others without moving, resizing or activating it.</summary>
    public static void Raise(IntPtr window) => SetWindowPos(window, new(-1), 0, 0, 0, 0, 0x13);
    public static void SetClickThrough(IntPtr window, bool enabled)
    {
        var style = GetWindowLongPtr(window, -20).ToInt64();
        style = enabled ? style | ClickThrough : style & ~ClickThrough;
        SetWindowLongPtr(window, -20, new IntPtr(style));
    }
    public static Rectangle Bounds(long window)
    {
        // Match CaptureWorker's physical GetWindowRect source coordinate system.
        if (!GetWindowRect(new(window), out var rect))
            throw new IOException("Fönstret finns inte längre.");
        return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }
}
