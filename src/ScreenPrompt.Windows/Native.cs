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
