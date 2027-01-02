using System.Diagnostics;
using System.Reflection;
using ScreenPrompt;
using ScreenPrompt.Media;

internal static partial class Program
{
    /// <summary>Every open window follows a theme that is chosen in one of them, also when Windows never makes the others active.</summary>
    private static void CheckWindowTheme(string source, string root)
    {
        var before = AppSettings.Load(); var listeners = ThemeListeners();
        try
        {
            new AppSettings { Theme = ThemeChoice.Light }.Save();
            using (var work = new WorkSession(Path.Combine(root, "theme")))
            using (var home = Offscreen(new HomeForm(() => { }, true, true) { DiagnosticMode = true }))
            using (var editor = Offscreen(new EditorForm(Diagnostics.CreateSampleDocument()) { DiagnosticMode = true }))
            using (var prompt = Offscreen(new PromptReviewForm(new EditedProject(EditedProject(source)), work.DirectoryPath)))
            using (var question = new MessageForm(new("Syntetisk fråga?"), new("OK", DialogResult.OK)))
            {
                Form[] windows = [home, editor, prompt, question];
                var lists = windows.SelectMany(Inside).OfType<ComboBox>().Where(list => list.AccessibleName?.StartsWith("Utseende", StringComparison.Ordinal) == true).ToArray();
                bool All(ThemeChoice theme) => windows.All(window => Inside(window).OfType<IThemed>().All(part => part.Colors == Palette.For(theme) || part.Colors == Palette.For(theme).Quiet))
                    && lists.All(list => list.SelectedIndex == (int)theme);
                Record("Three windows have a list with the theme", lists.Length == 3 && All(ThemeChoice.Light));

                var clock = Stopwatch.StartNew(); lists[0].SelectedIndex = (int)ThemeChoice.Dark; clock.Stop();
                Record($"A theme chosen in one window reaches every open window ({clock.ElapsedMilliseconds} ms)", All(ThemeChoice.Dark) && AppSettings.Load().Theme == ThemeChoice.Dark);

                CheckThemeNotSaved(home, lists, All);
                CheckThemeForProof(home);
            }
            Record("A closed window no longer listens for the theme", ThemeListeners() == listeners);
        }
        finally { before.Save(); }
    }

    private static void CheckThemeNotSaved(HomeForm home, ComboBox[] lists, Func<ThemeChoice, bool> all)
    {
        File.SetAttributes(AppPaths.Settings, FileAttributes.ReadOnly);
        try
        {
            lists[0].SelectedIndex = (int)ThemeChoice.Light;
            Record("A theme that cannot be saved is shown in every window and the user is told", all(ThemeChoice.Light) && AppSettings.Load().Theme == ThemeChoice.Dark
                && Inside(home).OfType<UiStatus>().Any(status => status.Text == "Temat visas, men valet kunde inte sparas."));
            Call(home, "OnActivated", EventArgs.Empty);
            Record("A theme that was not saved stays when a window becomes active", all(ThemeChoice.Light));
        }
        finally { File.SetAttributes(AppPaths.Settings, FileAttributes.Normal); }
        lists[1].SelectedIndex = (int)ThemeChoice.Dark;
        Record("The next choice is saved again", all(ThemeChoice.Dark) && AppSettings.Load().Theme == ThemeChoice.Dark);
    }

    private static void CheckThemeForProof(HomeForm home)
    {
        var saved = File.ReadAllBytes(AppPaths.Settings); var written = File.GetLastWriteTimeUtc(AppPaths.Settings);
        using (WindowTheme.Show(ThemeChoice.Light))
        {
            using var panel = new QuickPanelForm(new(false, false, true, true), Point.Empty, () => { }, () => { }, () => { }, () => { }) { DiagnosticMode = true };
            Record("A proof can show a theme without touching the saved choice", panel.BackColor == Palette.For(ThemeChoice.Light).Background && home.BackColor == panel.BackColor
                && File.ReadAllBytes(AppPaths.Settings).SequenceEqual(saved) && File.GetLastWriteTimeUtc(AppPaths.Settings) == written);
        }
        Record("After the proof the saved choice applies again", WindowTheme.Choice == ThemeChoice.Dark && home.BackColor == Palette.For(ThemeChoice.Dark).Background);
    }

    private static int ThemeListeners() => (typeof(WindowTheme).GetField("Changed", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null) as Delegate)?.GetInvocationList().Length ?? 0;
}
