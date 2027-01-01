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
    [DllImport("user32.dll")]
    internal static extern uint GetClipboardSequenceNumber();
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

/// <summary>Keeps the app's own windows out of a capture. Hiding a modal window ends its ShowDialog and discards what the
/// user has entered, so modal windows turn transparent instead.</summary>
internal sealed class ConcealedForms : IDisposable
{
    private readonly List<(Form Form, double? Opacity)> concealed = [];
    public ConcealedForms(IEnumerable<Form> forms)
    {
        foreach (var form in forms.Where(f => f.Visible).ToArray())
        {
            concealed.Add((form, form.Modal ? form.Opacity : null));
            if (form.Modal) form.Opacity = 0; else form.Hide();
        }
    }
    public void Dispose()
    {
        foreach (var (form, opacity) in concealed.Where(c => !c.Form.IsDisposed))
            if (opacity is { } value) form.Opacity = value; else form.Show();
        concealed.LastOrDefault(c => c.Opacity is not null && !c.Form.IsDisposed).Form?.Activate();
        concealed.Clear();
    }
}

public sealed class GlobalHotkey : NativeWindow, IDisposable
{
    private const int Id = 0x5301;
    public bool Registered { get; }
    public int ErrorCode { get; }
    public event Action? Pressed;

    public const Keys Capture = Keys.F1;
    public const Keys Record = Keys.Control | Keys.Alt | Keys.Shift | Keys.R;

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
