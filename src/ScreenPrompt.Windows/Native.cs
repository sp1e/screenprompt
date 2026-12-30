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
    [DllImport("kernel32.dll")]
    internal static extern uint GetOEMCP();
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

    public GlobalHotkey(Keys key = Keys.S)
    {
        CreateHandle(new CreateParams { Caption = "ScreenPrompt.Hotkey", Parent = new IntPtr(-3) });
        // Separate from PrintScreen/Lightshot. MOD_NOREPEAT prevents repeated capture dialogs.
        Registered = Native.RegisterHotKey(Handle, Id, 0x4000 | 0x0001 | 0x0002 | 0x0004, (uint)key);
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
