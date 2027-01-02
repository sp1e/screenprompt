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
                CheckThemeNotRead(home, lists, All);
                CheckThemeForProof(home);
            }
            CheckReviewFrame(source, root);
            Record("A closed window no longer listens for the theme", ThemeListeners() == listeners);
        }
        finally { before.Save(); }
    }

    /// <summary>The three review windows have one frame, and the two that open on their own stand in the middle of the monitor.</summary>
    private static void CheckReviewFrame(string source, string root)
    {
        using var work = new WorkSession(Path.Combine(root, "frame"));
        using var editor = new EditorForm(Diagnostics.CreateSampleDocument()) { DiagnosticMode = true };
        using var video = new VideoReviewForm(NewProject(source), work) { DiagnosticMode = true };
        using var prompt = new PromptReviewForm(new EditedProject(EditedProject(source)), work.DirectoryPath) { DiagnosticMode = true, ShowInTaskbar = false, Opacity = 0 };
        static bool Middle(Form form, Rectangle area) => Math.Abs(form.Left + form.Width / 2 - (area.Left + area.Width / 2)) <= 1 && Math.Abs(form.Top + form.Height / 2 - (area.Top + area.Height / 2)) <= 1;
        Record("The image editor and the video review open in the middle of the monitor", Middle(editor, Screen.FromControl(editor).WorkingArea) && Middle(video, Screen.FromControl(video).WorkingArea));

        ReviewForm[] windows = [editor, video, prompt];
        foreach (var window in windows) { _ = window.Handle; Call(window, "Arrange"); }
        Record("The three review windows have the same band and the same footer", windows.All(window =>
            Field<WayBand>(window, "band") is { Quiet: true, Dock: DockStyle.Top } band && band.Height == Field<WayBand>(editor, "band").Height
            && Field<PromptFooter>(window, "footer") is { Dock: DockStyle.Bottom } footer && footer.Height == Field<PromptFooter>(editor, "footer").Height
            && band.TabIndex == 0 && footer.TabIndex == window.Controls.Count - 1));
        File.SetAttributes(AppPaths.Settings, FileAttributes.ReadOnly);
        try
        {
            foreach (var window in windows)
            {
                var list = Field<PromptAppearance>(window, "appearance").List;
                list.SelectedIndex = list.SelectedIndex == 2 ? 1 : 2;
                var said = Field<UiStatus>(window, "message");
                Record($"{window.GetType().Name} says in the footer that the theme was not saved", said.Kind == StatusKind.Error && said.Text == "Temat visas, men valet kunde inte sparas.");
            }
        }
        finally { File.SetAttributes(AppPaths.Settings, FileAttributes.Normal); }
        // A choice that could not be saved lasts until the next one that is.
        Field<PromptAppearance>(editor, "appearance").List.SelectedIndex = (int)ThemeChoice.System;
        Record("The choice after that is saved", AppSettings.Load().Theme == ThemeChoice.System);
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

    /// <summary>Another program can hold the settings for a moment. The lists then show what was read, but only the user changes what is saved.</summary>
    private static void CheckThemeNotRead(HomeForm home, ComboBox[] lists, Func<ThemeChoice, bool> all)
    {
        var held = File.Open(AppPaths.Settings, FileMode.Open, FileAccess.Read, FileShare.None);
        var followed = 0;
        void Release(object? sender, EventArgs e) { followed++; held.Dispose(); }
        foreach (var list in lists) list.TextChanged += Release;
        try { Call(home, "OnActivated", EventArgs.Empty); }
        finally { held.Dispose(); foreach (var list in lists) list.TextChanged -= Release; }
        Record("A theme that could not be read for a moment is not written over", followed > 0 && AppSettings.Load().Theme == ThemeChoice.Dark);
        Call(home, "OnActivated", EventArgs.Empty);
        Record("The saved theme is back the next time the window becomes active", all(ThemeChoice.Dark));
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
