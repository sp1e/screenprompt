using Microsoft.Win32;

namespace ScreenPrompt;

/// <summary>The theme of every window. A window joins once. From then on it follows the choice in the app, the theme in Windows and a contrast theme.</summary>
internal static class WindowTheme
{
    private const string NotSaved = "Temat visas, men valet kunde inte sparas.";
    private static ThemeChoice? shownForProof, unsaved;
    private static event Action? Changed;

    /// <summary>The choice that applies now. A choice that could not be saved lasts until the app is closed.</summary>
    public static ThemeChoice Choice => shownForProof ?? unsaved ?? AppSettings.Load().Theme;

    /// <summary>Gives the window its colors and keeps them current until it is disposed. Call this when the window has all its parts.</summary>
    public static void Join(Form form)
    {
        Palette.Apply(form, Choice);
        void Update() => Palette.Refresh(form, Choice);
        Listen(form, Update);
        // A new handle starts with the frame that Windows gives it.
        form.HandleCreated += (_, _) => Update();
        // Another window or another process may have saved a choice since this window was last active.
        form.Activated += (_, _) => Changed?.Invoke();
        // Windows tells the programs one by one, so the colors are read after the message has been handled.
        void WindowsChanged(object sender, UserPreferenceChangedEventArgs e) => Later(form, Update);
        SystemEvents.UserPreferenceChanged += WindowsChanged;
        form.Disposed += (_, _) => SystemEvents.UserPreferenceChanged -= WindowsChanged;
    }

    /// <summary>Fills the list with the themes, shows the current one and applies what the user picks. Failed gets a text for the user when the choice was not saved.</summary>
    public static void Follow(ComboBox list, Action<string> failed)
    {
        list.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]);
        list.SelectedIndex = (int)Choice;
        // Only what the user picks is saved. If the settings could not be read for a moment, the list must not write that back.
        var following = false;
        list.SelectedIndexChanged += (_, _) =>
        {
            if (following) return;
            var picked = (ThemeChoice)list.SelectedIndex;
            if (Enum.IsDefined(picked) && picked != Choice && !Choose(picked)) failed(NotSaved);
        };
        Listen(list, () =>
        {
            var current = (int)Choice;
            if (list.SelectedIndex == current) return;
            following = true;
            try { list.SelectedIndex = current; }
            finally { following = false; }
        });
    }

    /// <summary>For parts that have moved or changed role in a window that keeps its theme.</summary>
    public static void Repaint(Control part) => Palette.Apply(part, Choice);

    /// <summary>Shows this theme in every window until the result is disposed, without touching the saved choice.</summary>
    public static IDisposable Show(ThemeChoice choice)
    {
        var before = shownForProof;
        shownForProof = choice;
        Changed?.Invoke();
        return new Restore(before);
    }

    private static bool Choose(ThemeChoice choice)
    {
        try { new AppSettings { Theme = choice }.Save(); unsaved = null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { unsaved = choice; }
        Changed?.Invoke();
        return unsaved is null;
    }

    private static void Listen(Control control, Action update)
    {
        void Run() { if (control.InvokeRequired) Later(control, update); else if (!control.IsDisposed) update(); }
        Changed += Run;
        control.Disposed += (_, _) => Changed -= Run;
    }

    private static void Later(Control control, Action update)
    {
        try { if (control.IsHandleCreated) control.BeginInvoke(() => { if (!control.IsDisposed) update(); }); }
        catch (InvalidOperationException) when (control.IsDisposed || !control.IsHandleCreated) { } // The window closed in the meantime.
    }

    private sealed class Restore(ThemeChoice? before) : IDisposable
    {
        public void Dispose() { shownForProof = before; Changed?.Invoke(); }
    }
}
