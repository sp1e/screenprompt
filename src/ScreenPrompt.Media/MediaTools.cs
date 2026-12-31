using System.ComponentModel;
using System.Diagnostics;

namespace ScreenPrompt.Media;

/// <summary>Where ffmpeg and ffprobe are found: the tools folder beside the app, then PATH.</summary>
public static class MediaTools
{
    internal static string Resolve(string? requested, string name)
    {
        if (!string.IsNullOrWhiteSpace(requested)) return requested;
        var extension = OperatingSystem.IsWindows() ? ".exe" : "";
        var local = Path.Combine(AppContext.BaseDirectory, "tools", name + extension);
        return File.Exists(local) ? local : name + extension;
    }

    /// <summary>Starts both tools once. The review needs them, so a recording must not begin without them.</summary>
    public static async Task RequireAsync(CancellationToken cancellationToken = default)
    {
        foreach (var name in new[] { "ffmpeg", "ffprobe" })
            if (!await StartsAsync(Resolve(null, name), cancellationToken))
                throw new IOException($"Videoverktyget {name} kunde inte startas. Installera ffmpeg och starta om ScreenPrompt innan du spelar in.");
    }

    private static async Task<bool> StartsAsync(string tool, CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(tool, "-version") { UseShellExecute = false, CreateNoWindow = true });
            if (process is null) return false;
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode == 0;
        }
        catch (Win32Exception) { return false; }
    }
}
