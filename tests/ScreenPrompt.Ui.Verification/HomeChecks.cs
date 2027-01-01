using ScreenPrompt;

internal static partial class Program
{
    private static T Offscreen<T>(T form) where T : Form
    {
        form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new(-30000, -30000); form.Opacity = 0;
        form.Show(); Application.DoEvents();
        return form;
    }
    private static IEnumerable<Control> Inside(Control parent) => HomeProof.Descendants(parent);
    private static string VisibleText(Control parent) => string.Join("\n", Inside(parent).Where(c => c.Visible && c is Label or UiStatus && c.Visible).Select(c => c.Text));
    private static T Titled<T>(Control parent, string text) where T : Control => Inside(parent).OfType<T>().Single(c => c.Text == text);
    private static bool NamesShortcut(string? description) => description is not null && (description.EndsWith(" F1", StringComparison.Ordinal) || description.EndsWith(" Ctrl+Alt+Shift+R", StringComparison.Ordinal));
    private static void Settled() { for (var i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(5); } }
    private static bool OutOfVideo(nint window) => Native.GetWindowDisplayAffinity(window, out var affinity) && affinity == 0x11;

    private static void CheckHome()
    {
        var ran = new List<string>();
        HomeForm Home(bool capture = true, bool record = true, string? blocked = null) =>
            Offscreen(new HomeForm(() => ran.Add("bild"), capture, record, () => ran.Add("spela in"), () => ran.Add("video"), () => ran.Add("projekt"), blocked) { DiagnosticMode = true });
        using (var home = Home())
        {
            var cards = Inside(home).OfType<UiCardButton>().ToArray();
            foreach (var card in cards) card.PerformClick();
            foreach (var text in new[] { "Öppna video…", "Öppna projekt…" }) Titled<Button>(home, text).PerformClick();
            Record("The main window starts each action", string.Join("|", ran) == "bild|spela in|video|projekt");
            Record("The large buttons read their name, explanation and shortcut", cards.All(c => c.AccessibilityObject.Name is { Length: > 0 } && NamesShortcut(c.AccessibilityObject.Description)));
            Record("A free shortcut has no warning", !VisibleText(home).Contains("annat program"));
            var before = home.ClientSize.Height;
            home.Tell("Texten är kopierad.", StatusKind.Done); Settled();
            Record("A receipt is shown and makes room for itself", VisibleText(home).Contains("Texten är kopierad.") && home.ClientSize.Height > before);
            Record("The main window needs no horizontal scrolling", !Inside(home).OfType<UiScroll>().Single().HorizontalScroll.Visible);
            Record("Tab reaches everything in the main window from top to bottom", ReachableInOrder(home));
        }
        foreach (var (capture, record, wanted) in new[] { (false, true, "F1 används"), (true, false, "Ctrl+Alt+Shift+R används"), (false, false, "Ctrl+Alt+Shift+R används") })
            using (var home = Home(capture, record))
            {
                var shown = Inside(home).OfType<UiCardButton>().Count(c => NamesShortcut(c.AccessibilityObject.Description));
                Record($"Taken shortcuts are explained and not offered ({capture}, {record})", VisibleText(home).Contains(wanted) && shown == (capture ? 1 : 0) + (record ? 1 : 0));
            }
        using (var home = Home(blocked: StartupRegistration.BlockedMessage))
            Record("A blocked autostart is turned off and explained", !Titled<CheckBox>(home, "Starta med Windows i bakgrunden").Enabled && VisibleText(home).Contains("Autostart är spärrad"));
    }

    private static bool ReachableInOrder(Form form)
    {
        var order = new List<Control>();
        for (var next = form.GetNextControl(null, true); next is not null; next = form.GetNextControl(next, true))
            if (next is { TabStop: true, CanSelect: true } and (ButtonBase or ComboBox or UiItemControl)) order.Add(next);
        var tops = order.Select(c => c.PointToScreen(Point.Empty).Y).ToArray();
        return order.Count > 4 && order.All(c => c.AccessibilityObject.Name is { Length: > 0 }) && tops.Zip(tops.Skip(1)).All(pair => pair.First <= pair.Second);
    }

    private static void CheckTrayMenu()
    {
        var ran = new List<string>();
        TrayMenu Menu(string? blocked)
        {
            var menu = new TrayMenu(blocked, () => ran.Add("autostart"));
            menu.Add("Ny skärmbild", UiIcon.Region, () => ran.Add("bild"), "F1"); menu.Items.Add(menu.Startup);
            return menu;
        }
        using (var menu = Menu(null))
        {
            menu.Refresh(false, ThemeChoice.Light); var off = menu.Startup is { Checked: false, Enabled: true, Icon: UiIcon.Power };
            menu.Refresh(true, ThemeChoice.Dark);
            Record("The menu shows whether autostart is on", off && menu.Startup is { Checked: true, Enabled: true, Icon: UiIcon.Check } && menu.Colors.Dark);
            foreach (ToolStripItem item in menu.Items) item.PerformClick();
            Record("Menu rows run their action", string.Join("|", ran) == "bild|autostart");
            Record("A menu row reads its shortcut", ((ToolStripMenuItem)menu.Items[0]).ShortcutKeyDisplayString == "F1");
            _ = menu.Handle;
            RecordingWindows.SetExcluded(menu.Handle, true); var hidden = OutOfVideo(menu.Handle);
            RecordingWindows.SetExcluded(menu.Handle, false);
            Record("The menu is kept out of a recording and visible again after it", hidden && !OutOfVideo(menu.Handle));
        }
        using (var menu = Menu(StartupRegistration.BlockedMessage))
        {
            menu.Refresh(false, ThemeChoice.Light);
            var blocked = menu.Startup is { Enabled: false, Text: "Starta med Windows (spärrad i OneDrive)" } && menu.Startup.AccessibleDescription == StartupRegistration.BlockedMessage;
            menu.Refresh(true, ThemeChoice.Light);
            Record("A blocked autostart is explained in the menu, and an old one can still be turned off", blocked && menu.Startup.Enabled);
        }
    }

    private static void CheckPanelBand()
    {
        WayStop? chosen = null;
        string Stops(QuickPanelState state)
        {
            using var panel = new QuickPanelForm(state, Point.Empty, () => { }, () => { }, () => { }, () => { }, stop => chosen = stop) { DiagnosticMode = true };
            var band = Inside(panel).OfType<WayBand>().Single();
            return $"{band.IsStopEnabled(WayStop.Review)},{band.IsStopEnabled(WayStop.HandOver)},{band.StatusOf(WayStop.Record)}";
        }
        Record("Without a review the band leads nowhere", Stops(new(false, false, true, true)) == "False,False,");
        Record("An open review can be reached from the panel", Stops(new(false, false, true, true, ReviewOpen: true)) == "True,True,");
        Record("During a recording the next stop is the review", Stops(new(true, false, true, true, "00:27", ReviewOpen: true)) == "True,False,00:27");
        Record("A busy panel leads nowhere", Stops(new(true, true, true, true, "Startar", ReviewOpen: true)) == "False,False,Startar");
        using var open = Offscreen(new QuickPanelForm(new(false, false, true, true, ReviewOpen: true), Point.Empty, () => { }, () => { }, () => { }, () => { }, stop => chosen = stop) { DiagnosticMode = true });
        var way = Inside(open).OfType<WayBand>().Single();
        way.FocusedItem = (int)WayStop.HandOver; Press(way, Keys.Enter); Settled();
        Record("A stop on the band closes the panel and leads on", open.IsDisposed && chosen == WayStop.HandOver);
    }

    private static void CheckTrayMessages()
    {
        static string Parts(string text) { var parts = TrayMessages.Split(text); return parts.Question + "|" + parts.Explanation; }
        Record("The first sentence is the heading", Parts("Fönstret finns inte längre.") == "Fönstret finns inte längre|" && Parts("Bilden är för stor. Välj ett mindre utsnitt.") == "Bilden är för stor|Välj ett mindre utsnitt.");
        Record("A period in a file name does not end the heading", Parts("Filen video.mp4 kunde inte läsas. Försök igen.") == "Filen video.mp4 kunde inte läsas|Försök igen.");
        const string reason = "Fönstret som spelades in har stängts. Inspelningen har stoppats.";
        var ended = TrayMessages.Finished(reason, [reason, "Ljudet kan sluta tidigare än bilden."]);
        Record("A stopped recording names the reason once", ended.Question == "Inspelningen har stoppats" && ended.Explanation == "Fönstret som spelades in har stängts.\n\nLjudet kan sluta tidigare än bilden.");
        Record("An unexpected failure shows no technical detail", !TrayMessages.Explain(new NullReferenceException("hemlig detalj")).Contains("hemlig"));

        string text = "", focus = ""; var hidden = false;
        DialogResult Shown(Func<bool> ask, Action<MessageForm> act) => Modal(() => ask() ? DialogResult.Yes : DialogResult.No, form => { form.Opacity = 0; text = form.PlainText; focus = form.ActiveControl?.Text ?? ""; hidden = OutOfVideo(form.Handle); act(form); });
        var kept = Shown(() => TrayMessages.Discard(null), form => Press(form.ActiveControl!, Keys.Enter));
        Record("Enter keeps the recording, and the question stays out of the video", kept == DialogResult.No && focus == "Behåll inspelningen" && hidden);
        Record("The recording is thrown away only when that is chosen", Shown(() => TrayMessages.Discard(null), form => form.Buttons.Single(b => b.Text == "Kasta inspelningen").PerformClick()) == DialogResult.Yes);
        const string video = @"C:\data\work\session-1\recording.mp4";
        var saved = Shown(() => TrayMessages.OfferCopy(video, new IOException("Videon har ingen längd.")), form => Press(form.ActiveControl!, Keys.Enter));
        Record("A recording that cannot be opened is located and saved with Enter", saved == DialogResult.Yes && text.Contains(video) && text.Contains("Videon har ingen längd.") && focus == "Spara en kopia…");
        Record("Esc leaves the recording where it is", Shown(() => TrayMessages.OfferCopy(video, new IOException("x")), form => Press(form.ActiveControl!, Keys.Escape)) == DialogResult.No);
        Shown(() => { TrayMessages.FilesRemain(null, @"C:\data\work\session-1"); return true; }, form => form.Close());
        Record("Files that remain are located", text.Contains(@"C:\data\work\session-1") && text.Contains("rensas automatiskt"));
        Shown(() => { TrayMessages.Failure(new IOException("Fönstret finns inte längre."), hidden: true); return true; }, form => form.Close());
        Record("A failure during a recording stays out of the video", hidden && text.Contains("Fönstret finns inte längre"));
        bool StaysOut(Action<bool> tell, bool recording) { Shown(() => { tell(recording); return true; }, form => form.Close()); return hidden; }
        Action<bool>[] startup = [TrayMessages.StartupDisabled, value => TrayMessages.StartupBlocked(StartupRegistration.BlockedMessage, value), TrayMessages.StartupFailed];
        Record("Messages about autostart stay out of the video during a recording", startup.All(tell => StaysOut(tell, true)) && startup.All(tell => !StaysOut(tell, false)));
    }
}
