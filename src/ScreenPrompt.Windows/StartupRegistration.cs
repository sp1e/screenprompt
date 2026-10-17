using Microsoft.Win32;

namespace ScreenPrompt;

public static class StartupRegistration
{
    public const string ValueName = "ScreenPrompt.sp1e";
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
        using var key = Registry.CurrentUser.CreateSubKey(RunPath, true);
        if (enabled) key.SetValue(ValueName, CommandFor(executable), RegistryValueKind.String);
        else
        {
            // A stale build must not remove another installation's startup registration.
            if (string.Equals(key.GetValue(ValueName) as string, CommandFor(executable), StringComparison.OrdinalIgnoreCase))
                key.DeleteValue(ValueName, false);
        }
    }
}
