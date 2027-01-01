using System.Runtime.InteropServices;

namespace ScreenPrompt;

internal static class Native
{
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")]
    internal static extern int DwmFlush();
    [DllImport("user32.dll")]
    internal static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr window, IntPtr area, IntPtr region, uint flags);

    /// <summary>Keeps a window out of sight while it is visible to Windows, so it can draw before anyone sees it.</summary>
    internal static void Cloak(Form form, bool hidden)
    {
        var value = hidden ? 1 : 0;
        DwmSetWindowAttribute(form.Handle, 13, ref value, sizeof(int)); // DWMWA_CLOAK
    }

    /// <summary>Draws the window and everything in it now, without waiting for the message loop.</summary>
    internal static void DrawNow(Form form) => RedrawWindow(form.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0080 | 0x0100); // INVALIDATE, ALLCHILDREN, UPDATENOW
}

/// <summary>Keeps the app's own windows out of a capture. They stay open in their place among the other windows, so none of them
/// comes to the front when it can be seen again, and a modal window keeps what the user has entered.</summary>
internal sealed class ConcealedForms : IDisposable
{
    private readonly Form[] concealed;
    public ConcealedForms(IEnumerable<Form> forms)
    {
        concealed = forms.Where(f => f.Visible).ToArray();
        foreach (var form in concealed) { CloseLists(form); Native.Cloak(form, true); }
    }
    // An open list is a window of its own, so it would stay on the screen without its form.
    private static void CloseLists(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            if (control is ComboBox { DroppedDown: true } list) list.DroppedDown = false;
            CloseLists(control);
        }
    }
    /// <summary>Waits until the screen has been drawn without the windows that were just closed or concealed.</summary>
    public static Task SettleAsync() => Task.Run(() =>
    {
        for (var frame = 0; frame < 2; frame++)
            if (Native.DwmFlush() != 0) Thread.Sleep(20);
    });
    public void Dispose()
    {
        foreach (var form in concealed.Where(f => !f.IsDisposed)) Native.Cloak(form, false);
    }
}

public sealed class GlobalHotkey : NativeWindow, IDisposable
{
    private const int Id = 0x5301;
    public bool Registered { get; }
    public int ErrorCode { get; }
    public event Action? Pressed;

    public const Keys Capture = Keys.F1;
    public const Keys Record = Keys.F2;
    /// <summary>The shortcuts as the windows write them.</summary>
    public const string CaptureText = "F1", RecordText = "F2";

    public GlobalHotkey(Keys keys = Capture)
    {
        CreateHandle(new CreateParams { Caption = "ScreenPrompt.Hotkey", Parent = new IntPtr(-3) });
        // Separate from PrintScreen/Lightshot. MOD_NOREPEAT prevents repeated capture dialogs.
        var modifiers = 0x4000u | (keys.HasFlag(Keys.Alt) ? 0x0001u : 0) | (keys.HasFlag(Keys.Control) ? 0x0002u : 0) | (keys.HasFlag(Keys.Shift) ? 0x0004u : 0);
        Registered = Native.RegisterHotKey(Handle, Id, modifiers, (uint)(keys & Keys.KeyCode));
        if (!Registered) ErrorCode = Marshal.GetLastWin32Error();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == Id) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Registered) Native.UnregisterHotKey(Handle, Id);
        DestroyHandle();
        GC.SuppressFinalize(this);
    }
}
