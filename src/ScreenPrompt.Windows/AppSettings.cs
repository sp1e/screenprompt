using System.Text.Json;

namespace ScreenPrompt;

public enum ThemeChoice { System, Light, Dark }

public sealed record AppSettings
{
    public ThemeChoice Theme { get; init; } = ThemeChoice.System;
    public static AppSettings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.Settings)) ?? new();
            return Enum.IsDefined(settings.Theme) ? settings : settings with { Theme = ThemeChoice.System };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.Root);
        var temporary = AppPaths.Settings + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this));
        File.Move(temporary, AppPaths.Settings, true);
    }
}

public static class AppPaths
{
    public static string Root => Environment.GetEnvironmentVariable("SCREENPROMPT_DATA_ROOT")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "OneDrive", "Skrivbordet", "Claude C OUTPUTS", "Codex OUTPUTS",
            "ScreenPrompt", "artifacts", "user-data");
    public static string Settings => Path.Combine(Root, "settings.json");
    public static string ClipboardCache => Path.Combine(Root, "clipboard");
}
