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
    private static bool NamesShortcut(string? description) => description is not null && (description.EndsWith(" F1", StringComparison.Ordinal) || description.EndsWith(" F2", StringComparison.Ordinal));
    private static void Settled() { for (var i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(5); } }
    private static bool OutOfVideo(nint window) => Native.GetWindowDisplayAffinity(window, out var affinity) && affinity == 0x11;

    private static void CheckHome()
    {
        var ran = new List<string>();
        HomeForm Home(bool capture = true, bool record = true, string? blocked = null) =>
            Offscreen(new HomeForm(() => ran.Add("bild"), capture, record, () => ran.Add("spela in"), () => ran.Add("video"), () => ran.Add("projekt"), blocked) { DiagnosticMode = true });
        using (var home = Home())
        {
            var cards = Cards(home);
            foreach (var card in cards) card.PerformClick();
            foreach (var text in new[] { "Öppna video…", "Öppna projekt…" }) Titled<Button>(home, text).PerformClick();
            Record("The main window starts each action", string.Join("|", ran) == "bild|spela in|video|projekt");
            Record("The large buttons read their name, explanation and shortcut", cards.All(c => c.AccessibilityObject.Name is { Length: > 0 } && NamesShortcut(c.AccessibilityObject.Description)));
            Record("A free shortcut has no warning", !VisibleText(home).Contains("annat program"));
            var before = home.ClientSize;
            home.Tell("Texten är kopierad.", StatusKind.Done); Settled();
            Record("A receipt on one line is shown without moving the window", VisibleText(home).Contains("Texten är kopierad.") && home.ClientSize == before);
            home.Tell("Videofilen är kopierad. Klistra in i ett program som tar emot videofiler. En tillfällig fil behålls för inklistringen.", StatusKind.Done); Settled();
            var taller = home.ClientSize.Height; home.Tell(""); Settled();
            Record("A longer receipt makes room for itself, and the row then says what it says at rest", taller > before.Height && home.ClientSize == before && VisibleText(home).Contains("Avsluta via ikonen vid klockan."));
            Record("The main window needs no horizontal scrolling", !Inside(home).OfType<UiScroll>().Single().HorizontalScroll.Visible);
            Record("Tab reaches everything in the main window from top to bottom", ReachableInOrder(home));
        }
        foreach (var (capture, record, wanted) in new[] { (false, true, "F1 används"), (true, false, "F2 används"), (false, false, "F2 används") })
            using (var home = Home(capture, record))
            {
                var shown = Cards(home).Count(c => NamesShortcut(c.AccessibilityObject.Description));
                Record($"Taken shortcuts are explained and not offered ({capture}, {record})", VisibleText(home).Contains(wanted) && shown == (capture ? 1 : 0) + (record ? 1 : 0));
            }
        using (var home = Home(blocked: StartupRegistration.BlockedMessage))
            Record("A blocked autostart is turned off and explained", !Titled<CheckBox>(home, "Starta med Windows i bakgrunden").Enabled && VisibleText(home).Contains("Autostart är spärrad"));
        CheckHomeRecording(); CheckHomeLayout(); CheckInstructionScreen();
    }
    private static UiCardButton[] Cards(HomeForm home) => [.. Inside(home).OfType<UiCardButton>().Where(card => card.Visible)];
    private static string Names(HomeForm home) => string.Join("|", Cards(home).Select(card => card.Text));

    /// <summary>The large buttons say what they do while a recording runs, also in a window that was open when it started.</summary>
    private static void CheckHomeRecording()
    {
        const string atRest = "Ny skärmbild|Spela in…", running = "Ta bild|Stoppa och granska";
        var ran = new List<string>();
        using var home = Offscreen(new HomeForm(() => ran.Add("bild"), false, true, () => ran.Add("spela in")) { DiagnosticMode = true });
        bool Yellow(string name) { using var picture = Shot(Titled<UiCardButton>(home, name)); return picture.GetPixel(10, picture.Height / 2).ToArgb() == Palette.For(ThemeChoice.Light).Accent.ToArgb(); }
        var before = Names(home) == atRest && Yellow("Ny skärmbild") && !Yellow("Spela in…");
        home.ActiveControl = Titled<UiCardButton>(home, "Spela in…");
        using (var ink = HomeProof.Ink()) using (var bar = Offscreen(HomeProof.Bar(ink)))
        {
            Titled<UiCardButton>(home, "Spela in…").PerformClick(); Settled();
            Record("A large button from before the recording gets its new name instead of stopping it", before && ran.Count == 0 && Names(home) == running);
            Record("The focus stays in its place when a button changes its name", home.ActiveControl?.Text == "Stoppa och granska");
            Record("Stopping is the yellow button while a recording runs", Yellow("Stoppa och granska") && !Yellow("Ta bild"));
            Record("The large buttons are read with what they do during a recording", Cards(home).All(c => c.AccessibilityObject.Name == c.Text) && Cards(home)[1].AccessibilityObject.Description is { } said && said.StartsWith("Inspelning pågår.", StringComparison.Ordinal) && said.EndsWith(" F2", StringComparison.Ordinal));
            Record("A warning names the button that is there", VisibleText(home).Contains("Använd knappen Ta bild.") && !VisibleText(home).Contains("Använd knappen Ny skärmbild."));
            foreach (var card in Cards(home)) card.PerformClick();
            Record("The large buttons work during a recording", string.Join("|", ran) == "bild|spela in");
            bar.Finalizing(); bar.Close(); Settled();
        }
        Record("The large buttons get their names back when the recording ends", Names(home) == atRest && VisibleText(home).Contains("Använd knappen Ny skärmbild."));
        using (var ink = HomeProof.Ink()) using (var bar = Offscreen(HomeProof.Bar(ink)))
        {
            Call(home, "OnActivated", EventArgs.Empty);
            Record("A main window that is activated during a recording shows it", Names(home) == running);
            bar.Finalizing(); bar.Close();
        }
    }

    /// <summary>The boxes share one left edge, the framed panel differs from the buttons and the row at the bottom keeps to one line, in every scale.</summary>
    private static void CheckHomeLayout()
    {
        var wrong = new List<string>();
        foreach (var scale in new[] { 100, 125, 150, 200 })
        {
            Ui.DpiOverride = 96 * scale / 100;
            try
            {
                using var home = Offscreen(new HomeForm(() => { }, true, true) { DiagnosticMode = true });
                int Left(Control control) => control.PointToScreen(Point.Empty).X;
                var box = Titled<CheckBox>(home, "Starta med Windows i bakgrunden");
                if (Left(box) + Ui.Scale(box, 5) != Left(Cards(home)[0])) wrong.Add($"kryssrutan vid {scale} %");
                int text = Left(Titled<Button>(home, "Kopiera prompttext…")) + Ui.Scale(box, 16), frame = Left(Titled<Button>(home, "Öppna bild…"));
                if (Math.Abs(text - frame) > 1) wrong.Add($"kopieringsknapparna vid {scale} %");
                var foot = Inside(home).OfType<UiStatus>().Single(status => status.Visible); var rest = foot.Height;
                home.Tell("Kort.", StatusKind.Done); if (foot.Height != rest) wrong.Add($"foten vid {scale} %");
                home.Tell(""); home.ShowRecording(true);
                if (Cards(home).Any(card => card.Height > Ui.Scale(box, 90))) wrong.Add($"korten under inspelning vid {scale} %");
            }
            finally { Ui.DpiOverride = null; }
        }
        Record("Boxes and texts in the main window share their edges at 100 to 200 %" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong) : ""), wrong.Count == 0);
        using var plain = Offscreen(new HomeForm(() => { }, true, true) { DiagnosticMode = true });
        var panel = Inside(plain).OfType<UiStack>().Single(stack => stack.Outline != StackOutline.None);
        Record("The panel that cannot be clicked has the line of a panel", panel.Outline == StackOutline.Line);
        Record("Copying weighs less than opening", Inside(panel).OfType<UiButton>().All(button => button.Role == (button.Text.StartsWith("Kopiera", StringComparison.Ordinal) ? ButtonRole.Quiet : ButtonRole.Secondary)));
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
            menu.AddRecording(() => ran.Add("inspelning"), "F2"); var record = (TrayMenuItem)menu.Items[^1]; var start = (record.Text, record.Icon);
            menu.Refresh(true, ThemeChoice.Dark, recording: true); var stop = (record.Text, record.Icon); menu.Refresh(true, ThemeChoice.Dark);
            Record("The menu says whether F2 starts or stops a recording", start == ("Spela in…", UiIcon.Record) && stop == ("Stoppa och granska", UiIcon.Stop) && (record.Text, record.Icon) == start);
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
        string Says(QuickPanelState state)
        {
            using var panel = new QuickPanelForm(state, Point.Empty, () => { }, () => { }, () => { }, () => { }) { DiagnosticMode = true };
            var heading = Inside(panel).OfType<Label>().Single();
            return $"{heading.Text}, {(Inside(panel).OfType<UiStatus>().Any() ? "ring" : "utan ring")}, {(heading.ForeColor.ToArgb() == Palette.For(AppSettings.Load().Theme).Foreground.ToArgb() ? "text" : "annan färg")}";
        }
        Record("The panel's heading says what goes on", Says(new(false, false, true, true)) == "Vad vill du göra?, utan ring, text" && Says(new(true, false, true, true, "00:27")) == "Inspelning pågår, utan ring, text"
            && Says(new(false, true, true, true, "Startar")) == "Inspelningen startar, ring, text" && Says(new(true, true, true, true, "Färdigställer…")) == "Inspelningen färdigställs, ring, text");
        using var open = Offscreen(new QuickPanelForm(new(false, false, true, true, ReviewOpen: true), Point.Empty, () => { }, () => { }, () => { }, () => { }, stop => chosen = stop) { DiagnosticMode = true });
        var way = Inside(open).OfType<WayBand>().Single();
        // The node of the first stop begins twelve pixels into the band, and the last word ends as far from the other edge.
        Record("The panel's buttons stand in line with the band", Inside(open).OfType<UiButton>().All(b => b.Left == Ui.Scale(open, 12) && b.Right == b.Parent!.ClientSize.Width - Ui.Scale(open, 12)));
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

        CheckMessageSizes();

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

    private static void CheckMessageSizes()
    {
        var wide = new[] { "Vill du spara en kopia av inspelningen?", "Videoverktyget ffmpeg kunde inte startas", "Stänga utan att kopiera eller spara bilden?" };
        foreach (var heading in wide)
            using (var form = new MessageForm(new(heading), new("OK", DialogResult.OK, ButtonRole.Primary)))
                Record("A heading of ordinary length stays on one line: " + heading, form.Controls.OfType<Label>().Single().Height < Ui.Section.Height * 2);
        using var message = new MessageForm(new("Filerna finns kvar", "Filerna finns här:") { Path = @"C:\data\work\session-1\recording.mp4" }, new("OK", DialogResult.OK, ButtonRole.Primary));
        Record("A button with a short word is still easy to hit", message.Buttons.Single().Width == Ui.Scale(message, 96));
        var field = message.Controls.OfType<UiField>().Single();
        Record("The path stands in a field of its own, inside the same edges as the buttons", field.Inner is TextBox { ReadOnly: true, Text: @"C:\data\work\session-1\recording.mp4" } && field.Right == message.Buttons.Single().Right && field.Width == Ui.Scale(message, 452)
            && field.Inner.Height >= field.Inner.Font.Height && field.FillColor == field.Inner.BackColor);
    }

    /// <summary>The instruction for choosing an area stands on the screen where the mouse is.</summary>
    private static void CheckInstructionScreen()
    {
        var all = SystemInformation.VirtualScreen;
        using (var overlay = new CaptureOverlay(White(100, 100), all with { Width = 100, Height = 100 }, true))
        {
            var expected = Screen.FromPoint(Cursor.Position).Bounds; expected.Offset(-all.X, -all.Y);
            Record("The instruction belongs to the screen with the mouse", Field<Rectangle>(overlay, "hintScreen") == expected);
        }
        using var owner = new Control(); using var picture = White(1600, 400);
        using (var g = Graphics.FromImage(picture)) CaptureShade.Mark(g, owner, new(0, 0, 1600, 400), Rectangle.Empty, new(800, 0, 800, 400));
        Record("The instruction is drawn on the given screen only", picture.GetPixel(Ui.Scale(owner, 34), Ui.Scale(owner, 50)).ToArgb() == Color.White.ToArgb() && picture.GetPixel(800 + Ui.Scale(owner, 34), Ui.Scale(owner, 50)).GetBrightness() < 0.2f);
    }
}
