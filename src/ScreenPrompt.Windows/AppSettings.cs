using System.Text.Json;
using Microsoft.Win32;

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

public readonly record struct Palette(Color Background, Color Surface, Color Foreground, Color Muted, Color Accent)
{
    public static bool IsDark(ThemeChoice choice)
    {
        if (choice != ThemeChoice.System) return choice == ThemeChoice.Dark;
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }

    public static Palette For(ThemeChoice choice) => IsDark(choice)
        ? new(Color.FromArgb(28, 30, 34), Color.FromArgb(43, 46, 52), Color.FromArgb(241, 240, 235), Color.FromArgb(194, 194, 189), Color.FromArgb(151, 211, 198))
        : new(Color.FromArgb(247, 246, 242), Color.White, Color.FromArgb(30, 39, 43), Color.FromArgb(82, 91, 95), Color.FromArgb(24, 103, 90));

    public static void Apply(Control control, ThemeChoice choice)
    {
        var p = For(choice);
        ApplyControl(control, p);
        if (control is Form form)
        {
            int dark = IsDark(choice) ? 1 : 0;
            Native.DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
        }
    }

    private static void ApplyControl(Control control, Palette p)
    {
        control.BackColor = control is TextBoxBase or ComboBox or Button ? p.Surface : p.Background;
        control.ForeColor = p.Foreground;
        if (control is Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = p.Muted;
            button.FlatAppearance.MouseOverBackColor = p.Surface;
        }
        if (control is ToolStrip strip)
        {
            strip.Renderer = new ToolStripProfessionalRenderer(new ThemeColorTable(p));
            foreach (ToolStripItem item in strip.Items) { item.ForeColor = p.Foreground; item.BackColor = p.Background; }
        }
        foreach (Control child in control.Controls) ApplyControl(child, p);
    }

    private sealed class ThemeColorTable(Palette p) : ProfessionalColorTable
    {
        public override Color ToolStripGradientBegin => p.Background;
        public override Color ToolStripGradientMiddle => p.Background;
        public override Color ToolStripGradientEnd => p.Background;
        public override Color ToolStripDropDownBackground => p.Surface;
        public override Color MenuItemSelected => p.Surface;
        public override Color ButtonSelectedHighlight => p.Surface;
        public override Color ButtonSelectedGradientBegin => p.Surface;
        public override Color ButtonSelectedGradientMiddle => p.Surface;
        public override Color ButtonSelectedGradientEnd => p.Surface;
        public override Color ButtonCheckedGradientBegin => p.Surface;
        public override Color ButtonCheckedGradientMiddle => p.Surface;
        public override Color ButtonCheckedGradientEnd => p.Surface;
        public override Color ImageMarginGradientBegin => p.Background;
        public override Color ImageMarginGradientMiddle => p.Background;
        public override Color ImageMarginGradientEnd => p.Background;
    }
}
