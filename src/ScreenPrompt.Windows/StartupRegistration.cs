using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ScreenPrompt;

public static class StartupRegistration
{
    public const string ValueName = "ScreenPrompt.sp1e";
    public const string BlockedMessage = "Autostart är spärrad för osignerade kopior i OneDrive. Microsoft Defender tog bort ScreenPrompt när autostart slogs på för en sådan kopia. Autostart kräver en signerad installation eller ett undantag från IT.";
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static string CommandFor(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.Contains('"')) throw new ArgumentException("Ogiltig programsökväg.");
        return $"\"{executable}\" --tray";
    }
    public static bool IsEnabled(string executable)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunPath);
        return string.Equals(key?.GetValue(ValueName) as string, CommandFor(executable), StringComparison.OrdinalIgnoreCase);
    }
    public static void SetEnabled(string executable, bool enabled)
    {
        if (!File.Exists(executable)) throw new FileNotFoundException("Programfilen saknas.", executable);
        if (enabled && BlockReason(executable) is { } reason) throw new InvalidOperationException(reason);
        using var key = Registry.CurrentUser.CreateSubKey(RunPath, true);
        if (enabled) key.SetValue(ValueName, CommandFor(executable), RegistryValueKind.String);
        else
        {
            // A stale build must not remove another installation's startup registration.
            if (string.Equals(key.GetValue(ValueName) as string, CommandFor(executable), StringComparison.OrdinalIgnoreCase))
                key.DeleteValue(ValueName, false);
        }
    }

    // Defender removed an unsigned OneDrive copy and its Run value on 2026-10-19 (SuspiciousFileInRunKey).
    // Turning autostart off stays allowed; only turning it on is blocked.
    public static string? BlockReason(string executable) => BlockReason(executable, OneDriveRoots(), IsSigned(executable));
    public static string? BlockReason(string executable, IEnumerable<string?> oneDriveRoots, bool signed)
    {
        if (signed) return null;
        var path = Path.GetFullPath(executable);
        foreach (var root in oneDriveRoots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) continue;
            var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
            if (path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return BlockedMessage;
        }
        return null;
    }
    private static IEnumerable<string?> OneDriveRoots() =>
        new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" }.Select(Environment.GetEnvironmentVariable);

    private static bool IsSigned(string executable)
    {
        var path = Marshal.StringToHGlobalUni(executable);
        var file = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(new WinTrustFileInfo { Size = (uint)Marshal.SizeOf<WinTrustFileInfo>(), FilePath = path }, file, false);
            // No UI, no revocation lookup and no network retrieval: the check runs on every settings view.
            var data = new WinTrustData { Size = (uint)Marshal.SizeOf<WinTrustData>(), UiChoice = 2, UnionChoice = 1, File = file, ProviderFlags = 0x1000 };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            return WinVerifyTrust(IntPtr.Zero, ref action, ref data) == 0;
        }
        finally { Marshal.FreeHGlobal(file); Marshal.FreeHGlobal(path); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustFileInfo { public uint Size; public IntPtr FilePath; public IntPtr FileHandle; public IntPtr KnownSubject; }
    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint Size; public IntPtr PolicyCallbackData; public IntPtr SipClientData; public uint UiChoice; public uint RevocationChecks;
        public uint UnionChoice; public IntPtr File; public uint StateAction; public IntPtr StateData; public IntPtr UrlReference;
        public uint ProviderFlags; public uint UiContext; public IntPtr SignatureSettings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref WinTrustData data);
}
