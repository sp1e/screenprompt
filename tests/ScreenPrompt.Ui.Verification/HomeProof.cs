using System.Drawing.Imaging;
using ScreenPrompt;
using ScreenPrompt.Capture;

/// <summary>Draws the home window, the icon's menu and panel, and the recording windows in every state, with --home and a directory.
/// All content is made up. Nothing is recorded and nothing on the screen is read.</summary>
internal static class HomeProof
{
    public static void Write(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
        {
            new AppSettings { Theme = theme }.Save();
            var suffix = theme == ThemeChoice.Dark ? "-morkt.png" : "-ljust.png";
            void Save(Form form, string name) => Render(form, Path.Combine(directory, name + suffix));
            Home(Save); Panel(Save); Setup(Save); Recording(Save); Messages(directory, suffix);
            Menu(theme, Path.Combine(directory, "meny" + suffix), null);
            Menu(theme, Path.Combine(directory, "meny-sparrad" + suffix), StartupRegistration.BlockedMessage);
        }
        Overlay(Path.Combine(directory, "omrade-fore.png"), Rectangle.Empty);
        Overlay(Path.Combine(directory, "omrade-drag.png"), new(300, 170, 640, 360));
        foreach (var scale in new[] { 125, 150, 200 })
        {
            Ui.DpiOverride = 96 * scale / 100;
            try
            {
                // The window measured its texts before they got the scale of the proof.
                var home = new HomeForm(() => { }, true, true) { DiagnosticMode = true }; Scaled(home); home.Tell("");
                Render(home, Path.Combine(directory, $"hem-{scale}.png"));
                Render(Scaled(new QuickPanelForm(new(true, true, true, true, "Färdigställer…"), Point.Empty, () => { }, () => { }, () => { }, () => { }) { DiagnosticMode = true }), Path.Combine(directory, $"panel-{scale}.png"));
                Render(Scaled(new RecordingSetupForm(Catalog()) { DiagnosticMode = true }), Path.Combine(directory, $"val-{scale}.png"));
                using var ink = Ink();
                Render(Scaled(Bar(ink)), Path.Combine(directory, $"rad-{scale}.png"));
            }
            finally { Ui.DpiOverride = null; }
        }
    }

    /// <summary>Labels have their size in points, which Windows rescales on a real monitor. The scale of the proof has to do the same.</summary>
    private static Form Scaled(Form form)
    {
        foreach (var label in Descendants(form).OfType<Label>()) label.Font = new Font(label.Font.FontFamily, label.Font.Size * (Ui.DpiOverride ?? 96) / 96, label.Font.Style, label.Font.Unit);
        return form;
    }
    internal static CatalogResult Catalog() => new()
    {
        Displays = [new("display", "Skärm 1 (1920 × 1080)", X: 0, Y: 0, Width: 1920, Height: 1080)], Windows = [new("window", "Hamnkontoret – Ny bokning", 1)],
        Microphones = [new("test-mic", "Mikrofon (USB-headset)", true)], SystemAudio = [new("test-system", "Högtalare (Realtek Audio)", true)],
    };
    internal static RecordingInkOverlay Ink() => new(new(0, 0, 64, 64), Path.GetTempPath(), () => 0);
    internal static RecordingBarForm Bar(RecordingInkOverlay ink, double seconds = 27, bool stopShortcut = true) =>
        new(() => seconds, new() { Target = new("display", "Skärm 1"), Microphone = true, SystemAudio = true }, ink, stopShortcut);

    private static void Home(Action<Form, string> save)
    {
        HomeForm Form(bool capture = true, bool record = true, string? blocked = null) => new(() => { }, capture, record, startupBlocked: blocked) { DiagnosticMode = true };
        save(Form(), "hem");
        var told = Form(blocked: StartupRegistration.BlockedMessage); told.Tell("Texten är kopierad. Klistra in med Ctrl+V.", StatusKind.Done); save(told, "hem-sparrad-klart");
        var failed = Form(capture: false); failed.Tell("Bilden kunde inte öppnas. Prova en PNG- eller JPEG-bild.", StatusKind.Error); save(failed, "hem-upptaget-fel");
        save(Form(false, false), "hem-bada-upptagna");
        save(Form(record: false), "hem-inspelning-upptagen");
        foreach (var (free, name) in new[] { (true, "hem-spelar-in"), (false, "hem-spelar-in-upptagen") }) { var running = Form(capture: free); running.ShowRecording(true); save(running, name); }
    }

    private static void Panel(Action<Form, string> save)
    {
        void Save(QuickPanelState state, string name) => save(new QuickPanelForm(state, Point.Empty, () => { }, () => { }, () => { }, () => { }, _ => { }) { DiagnosticMode = true }, name);
        Save(new(false, false, true, true), "panel");
        Save(new(true, false, true, true, "00:27"), "panel-spelar-in");
        Save(new(false, true, true, true, "Startar"), "panel-upptagen");
        Save(new(true, true, true, true, "Färdigställer…"), "panel-fardigstaller");
        Save(new(false, false, false, false, ReviewOpen: true), "panel-utan-kortkommandon");
    }

    private static void Setup(Action<Form, string> save)
    {
        RecordingSetupForm Form(CatalogResult? catalog = null) => new(catalog ?? Catalog()) { DiagnosticMode = true };
        save(Form(), "val-tomt");
        var chosen = Form(); chosen.UseArea(new(100, 100, 1280, 720)); Descendants(chosen).OfType<SectionToggle>().Single().Open = true; save(chosen, "val-omrade");
        var window = Form(); Kind(window).SelectedIndex = 1; Descendants(window).OfType<UiSwitch>().Last().Checked = false; save(window, "val-fonster");
        var none = Form(new()); Kind(none).SelectedIndex = 2; save(none, "val-inget-hittat");
    }
    private static UiStrip Kind(Control form) => Descendants(form).OfType<UiStrip>().Single();
    internal static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => Descendants(c).Prepend(c));

    private static void Recording(Action<Form, string> save)
    {
        using var ink = Ink();
        save(Bar(ink), "rad");
        var full = Bar(ink, 48);
        full.ShowNotice("Bild 4 tagen. Du kan markera och kopiera bildrutor efter stopp.", StatusKind.Plain, UiIcon.Camera);
        full.ShowLiveText("Preliminär lokal livetext 20–40 s: Knappen Skicka hamnar långt ner, så på min skärm måste jag skrolla för att se den.");
        Descendants(full).OfType<UiButton>().Single(b => b.Text == "Ritläge").Toggled = true;
        save(full, "rad-livetext");
        var warned = Bar(ink, stopShortcut: false); warned.ShowNotice("Inspelningens kortkommando är upptaget. Använd knappen Stoppa och granska."); warned.ShowLiveText("Bearbetar lokal livetext… Ingen ljuduppladdning."); save(warned, "rad-varning");
        var last = Bar(ink); last.Finalizing(); save(last, "rad-fardigstaller");
        save(new RecordingPreparationForm(() => { }), "forbereder");
        var cancelled = new RecordingPreparationForm(() => { }); cancelled.RequestCancel(); save(cancelled, "avbryter");
    }

    /// <summary>The app's own messages, taken while they are open as the app opens them.</summary>
    private static void Messages(string directory, string suffix)
    {
        void Take(string name, Action show)
        {
            using var timer = new System.Windows.Forms.Timer { Interval = 60 };
            timer.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<MessageForm>().LastOrDefault(form => form.Visible) is not { } open) return;
                timer.Stop();
                using var picture = new Bitmap(open.Width, open.Height);
                open.DrawToBitmap(picture, new(Point.Empty, picture.Size));
                picture.Save(Path.Combine(directory, name + suffix), ImageFormat.Png);
                open.Close();
            };
            timer.Start(); show();
        }
        const string reason = "Fönstret som spelades in har stängts. Inspelningen har stoppats.", folder = @"C:\Users\demo\.screenprompt\work\session-3f9a1c7e5b2d4860a4c1d9e7f0b38a62";
        Take("besked-stoppad", () => TrayMessages.Tell(TrayMessages.Finished(reason, [reason, "Videon är sparad, men ljudet kan sluta tidigare än bilden. Kontrollera ledigt diskutrymme."]), true));
        Take("besked-kasta", () => TrayMessages.Discard(null));
        Take("besked-radda", () => TrayMessages.OfferCopy(folder + @"\recording.mp4", new IOException("Videon har ingen längd.")));
        Take("besked-kvar", () => TrayMessages.FilesRemain(null, folder));
        Take("besked-skarmbild", TrayMessages.CaptureFailed);
        Take("besked-autostart-av", () => TrayMessages.StartupDisabled());
        Take("besked-autostart-sparr", () => TrayMessages.StartupBlocked(StartupRegistration.BlockedMessage));
        Take("besked-autostart-fel", () => TrayMessages.StartupFailed());
        Take("besked-verktyg", () => TrayMessages.Failure(new IOException("Videoverktyget ffmpeg kunde inte startas. Installera ffmpeg och starta om ScreenPrompt innan du spelar in."), true));
        Take("besked-ovantat", () => TrayMessages.Failure(new NullReferenceException(), false));
        Take("besked-start", () => TrayMessages.StartFailed(true));
        Take("besked-start-disk", () => TrayMessages.StartFailed(false));
    }

    private static void Menu(ThemeChoice theme, string path, string? blocked)
    {
        using var menu = new TrayMenu(blocked, () => { });
        menu.Add("Öppna ScreenPrompt", UiIcon.Window, () => { }); menu.Add("Ny skärmbild", UiIcon.Region, () => { }, "F1");
        menu.AddRecording(() => { }, "F2"); menu.Add("Öppna video…", UiIcon.Film, () => { });
        menu.Add("Öppna projekt…", UiIcon.File, () => { }); menu.Items.Add(menu.Startup); menu.Items.Add(new ToolStripSeparator()); menu.Add("Avsluta", UiIcon.Close, () => { });
        _ = menu.Handle;
        menu.Refresh(blocked is null, theme);
        menu.Items[1].Select();
        menu.Size = menu.GetPreferredSize(Size.Empty); menu.PerformLayout();
        var tip = blocked is null ? Size.Empty : menu.TipSize();
        using var picture = new Bitmap(Math.Max(menu.Width, tip.Width), menu.Height + (blocked is null ? 0 : tip.Height + 8), PixelFormat.Format24bppRgb);
        menu.DrawToBitmap(picture, new(Point.Empty, menu.Size));
        if (blocked is not null) using (var g = Graphics.FromImage(picture)) 
            {
                // Drawn through a screen buffer like a real tooltip. Text drawn straight into a picture gets jagged edges.
                using var screen = menu.CreateGraphics();
                using var buffer = BufferedGraphicsManager.Current.Allocate(screen, new(new(0, menu.Height + 8), tip));
                menu.DrawTip(buffer.Graphics, new(new(0, menu.Height + 8), tip));
                buffer.Render(g);
            }
        picture.Save(path, ImageFormat.Png);
    }

    private static void Overlay(string path, Rectangle selected)
    {
        using var picture = new Bitmap(1280, 720);
        using var owner = new Control();
        using (var g = Graphics.FromImage(picture))
        {
            g.Clear(Color.WhiteSmoke);
            using (var brush = new SolidBrush(Color.SeaGreen)) g.FillRectangle(brush, 420, 260, 220, 90);
            CaptureShade.Paint(g, owner, new(Point.Empty, picture.Size), selected, new(Point.Empty, picture.Size));
        }
        picture.Save(path, ImageFormat.Png);
    }

    internal static void Render(Form form, string path)
    {
        using (form)
        {
            form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new(-30000, -30000); form.Opacity = 0;
            form.Show(); Application.DoEvents(); form.PerformLayout();
            using var picture = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(picture, new(Point.Empty, picture.Size));
            picture.Save(path, ImageFormat.Png);
            // A window that asks before it closes must not ask here.
            if (form is RecordingPreparationForm preparation) preparation.Complete(); else if (form is RecordingBarForm bar) bar.Finalizing();
        }
    }
}
