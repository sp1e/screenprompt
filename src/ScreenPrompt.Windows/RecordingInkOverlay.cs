using System.ComponentModel;
using System.Runtime.InteropServices;
using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed class RecordingInkOverlay : Form
{
    private readonly AnnotationDocument document;
    private readonly Func<double> time;
    private readonly string directory;
    private readonly List<TimedOverlay> layers = [];
    private readonly List<PointF> pending = [];
    private bool drawing;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AnnotationTool Tool { get; set; } = AnnotationTool.Pen;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color StrokeColor { get; set; } = Color.Crimson;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float StrokeWidth { get; set; } = 4;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanExcludeFromCapture { get; private set; }
    protected override bool ShowWithoutActivation => true;

    public RecordingInkOverlay(Rectangle bounds, string directory, Func<double> time)
    {
        this.directory = directory; this.time = time;
        document = new(new Bitmap(bounds.Width, bounds.Height));
        AutoScaleMode = AutoScaleMode.None; Bounds = bounds;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; BackColor = Color.Magenta; TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        AccessibleName = "Markeringar under inspelning";
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        CanExcludeFromCapture = RecordingWindows.ExcludeFromCapture(Handle);
        ApplyDrawingMode();
    }
    public void SetDrawing(bool enabled)
    {
        drawing = enabled; pending.Clear(); Capture = false;
        ApplyDrawingMode(); Invalidate();
    }
    private void ApplyDrawingMode()
    {
        if (!IsHandleCreated) return;
        RecordingWindows.SetClickThrough(Handle, !drawing);
        // A light tint supplies hit targets in draw mode; transparent pixels otherwise pass clicks.
        TransparencyKey = drawing ? Color.Empty : Color.Magenta;
        BackColor = drawing ? Color.FromArgb(36, 40, 44) : Color.Magenta;
        Opacity = drawing ? 0.45 : 1;
        Cursor = drawing ? Cursors.Cross : Cursors.Default;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        document.Draw(e.Graphics, pending.Count > 0 ? new Annotation(Tool, pending.ToArray(), StrokeColor, StrokeWidth) : null);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (!drawing || e.Button != MouseButtons.Left || layers.Count >= 48) return;
        if (Tool == AnnotationTool.Text)
        {
            using var excluded = RecordingWindows.ExcludeDialogs();
            var text = TextDialog.Ask(this, "Text i inspelningen", "Skriv texten som ska synas i inspelningen.", "Visa text", maximumLength: 24000);
            if (!string.IsNullOrWhiteSpace(text)) { document.Add(new(Tool, [e.Location], StrokeColor, StrokeWidth, text)); SaveState(); }
            return;
        }
        pending.Clear(); pending.Add(e.Location); Capture = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!Capture || pending.Count == 0) return;
        var point = new PointF(Math.Clamp(e.X, 0, Width), Math.Clamp(e.Y, 0, Height));
        if (Tool == AnnotationTool.Pen) pending.Add(point);
        else if (pending.Count == 1) pending.Add(point);
        else pending[1] = point;
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!Capture || pending.Count == 0 || e.Button != MouseButtons.Left) return;
        OnMouseMove(e); var completed = new Annotation(Tool, pending.ToArray(), StrokeColor, StrokeWidth);
        pending.Clear(); Capture = false; document.Add(completed); SaveState();
    }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { pending.Clear(); Invalidate(); } }
    private void EndLayer(double now)
    {
        if (layers.Count > 0 && layers[^1].End == 300) layers[^1] = layers[^1] with { End = Math.Max(layers[^1].Start + .001, now) };
    }
    private void SaveState()
    {
        var now = Math.Clamp(time(), 0, 299.99); EndLayer(now);
        var path = Path.Combine(directory, $"ink-{Guid.NewGuid():N}.png");
        using var image = document.Render(); image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        layers.Add(new(now, 300, path)); Invalidate();
    }
    public void ClearInk()
    {
        EndLayer(time());
        while (document.Count > 0) document.Undo();
        Invalidate();
    }
    public Bitmap CurrentInk() => document.Render();
    public List<TimedOverlay> Seal(double duration, Size outputSize)
    {
        EndLayer(duration);
        var result = new List<TimedOverlay>();
        foreach (var layer in layers.Where(l => l.Start < duration && l.End > l.Start))
        {
            var destination = Path.Combine(directory, $"layer-{Guid.NewGuid():N}.png");
            using var source = Image.FromFile(layer.ImagePath);
            using var output = new Bitmap(outputSize.Width, outputSize.Height);
            using (var graphics = Graphics.FromImage(output)) graphics.DrawImage(source, new Rectangle(Point.Empty, outputSize));
            output.Save(destination, System.Drawing.Imaging.ImageFormat.Png);
            result.Add(layer with { End = Math.Min(layer.End, duration), ImagePath = destination });
        }
        return result;
    }
    protected override void Dispose(bool disposing) { if (disposing) document.Dispose(); base.Dispose(disposing); }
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
    public static void SetClickThrough(IntPtr window, bool enabled)
    {
        var style = GetWindowLongPtr(window, -20).ToInt64();
        style = enabled ? style | 0x20 : style & ~0x20;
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
