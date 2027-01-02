using System.Drawing.Imaging;
using ScreenPrompt;
using ScreenPrompt.Capture;

internal static partial class Program
{
    private static Rectangle InForm(Form form, Control control) => form.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
    private static string Places(Form form) => string.Join(" ", Inside(form).Where(c => c is Button or ComboBox).Select(c => InForm(form, c)));

    private static void CheckRecordingBar()
    {
        using var ink = HomeProof.Ink();
        var ran = new List<string>();
        using var bar = HomeProof.Bar(ink);
        bar.StopRequested += () => ran.Add("stopp"); bar.CancelRequested += () => ran.Add("kasta"); bar.SnapshotRequested += () => ran.Add("bild");
        Record("The recording bar is out of the video before it is shown", bar.IsHandleCreated && OutOfVideo(bar.Handle));
        Offscreen(bar);
        var band = Inside(bar).OfType<WayBand>().Single();
        Record("The band shows the time and leads to the review", band.StatusOf(WayStop.Record) == "00:27 av 05:00" && band.IsStopEnabled(WayStop.Review) && !band.IsStopEnabled(WayStop.HandOver));
        Titled<Button>(bar, "Ta bild").PerformClick(); Titled<Button>(bar, "Kasta inspelning").PerformClick(); Titled<Button>(bar, "Stoppa och granska").PerformClick();
        band.FocusedItem = (int)WayStop.Review; Press(band, Keys.Enter); bar.Close();
        Record("Buttons, band and close button ask for the right thing", string.Join("|", ran) == "bild|kasta|stopp|stopp|stopp" && !bar.IsDisposed);

        var draw = Titled<UiButton>(bar, "Ritläge");
        draw.PerformClick(); var on = draw.Toggled == true && draw.AccessibilityObject.State.HasFlag(AccessibleStates.Checked);
        draw.PerformClick(); Record("Drawing mode is turned on and off with one button", on && draw.Toggled == false);
        foreach (var name in new[] { "Ritverktyg", "Linjebredd" })
        {
            var list = Inside(bar).OfType<ComboBox>().Single(c => c.AccessibleName == name);
            list.DroppedDown = true; Settled();
            var popup = RecordingWindows.ListOf(list);
            Record($"The opened list {name} is kept out of the video", popup != 0 && OutOfVideo(popup));
            list.DroppedDown = false;
        }

        CheckBarShortcuts(ink, bar);
        var height = bar.ClientSize.Height; var places = Places(bar);
        bar.ShowNotice("Bild 1 tagen.", StatusKind.Plain, UiIcon.Camera); bar.ShowLiveText("Lokal livetext väntar på ljuddata från de valda källorna…"); Settled();
        var waiting = VisibleText(bar);
        bar.ShowLiveText("Preliminär lokal livetext 20–40 s: Syntetisk text."); Settled();
        Record("Notices and live text have rows of their own", bar.ClientSize.Height > height && waiting.Contains("Bild 1 tagen.") && waiting.Contains("väntar") && VisibleText(bar) is var both && both.Contains("Bild 1 tagen.") && both.Contains("Syntetisk text.") && !both.Contains("väntar"));
        bar.ShowLiveText("Preliminär lokal livetext 0–300 s: " + string.Concat(Enumerable.Repeat("Ett långt syntetiskt stycke. ", 25))); Settled();
        Record("Long live text leaves the buttons on the screen", bar.Height < 700 * bar.DeviceDpi / 96);
        bar.ActiveControl = Titled<Button>(bar, "Ta bild");
        bar.Finalizing(); bar.ShowLiveText("Preliminär lokal livetext: för sent"); Settled();
        Record("Nothing in the bar moves when messages and live text come and go", Places(bar) == places);
        Record("No tool takes over the focus or looks ready while the video is finished", bar.ActiveControl is null && !Inside(bar).Any(c => c.Focused) && !Inside(bar).Any(c => c is Button or ComboBox && c.Enabled));
        Record("While the video is finished nothing more can be asked of the bar", new[] { "Stoppa och granska", "Ta bild", "Kasta inspelning", "Ritläge" }.All(text => !Titled<Button>(bar, text).Enabled)
            && !band.IsStopEnabled(WayStop.Review) && band.StatusOf(WayStop.Record) == "Färdigställer…" && VisibleText(bar).Contains("Färdigställer inspelningen…") && !VisibleText(bar).Contains("för sent"));
        bar.Close(); Record("The bar closes when the recording is finished", bar.IsDisposed);
    }

    /// <summary>Asks Windows which window a click would reach. No click is sent.</summary>
    private static void CheckInkLetsClicksThrough()
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        var place = new Rectangle(area.Right - 152, area.Top + 16, 136, 56); // Away from the corner where Windows shows notifications.
        var middle = new Point(place.Left + place.Width / 2, place.Top + place.Height / 2);
        using var ink = new RecordingInkOverlay(place, Path.GetTempPath(), () => 0);
        // WindowFromPoint asks Windows which window a click at the point would reach. No click is sent.
        bool Reached() => Native.WindowFromPoint(middle) == ink.Handle;
        bool Passes() => (Native.GetWindowLongPtr(ink.Handle, -20).ToInt64() & RecordingWindows.ClickThrough) != 0 && !Reached();
        ink.Show(); Settled();
        Record("The ink lies above ordinary windows from the start", (Native.GetWindowLongPtr(ink.Handle, -20).ToInt64() & RecordingWindows.Topmost) != 0);
        Record("A click goes through the ink to the program below when the recording starts", Passes());
        using var bar = HomeProof.Bar(ink); Offscreen(bar);
        Record("A click still goes through the ink when the bar has opened", Passes());
        ink.SetDrawing(true); Settled();
        Record("In drawing mode the ink takes the click", Reached());
        // WM_MOUSEACTIVATE asks the window what a click does to it. An activated ink would rise above the bar and hide its buttons.
        var answer = Native.SendMessage(ink.Handle, 0x0021, ink.Handle, (0x0201 << 16) | 1);
        Record("A click on the ink does not activate it", answer == 3);
        // Closing the text dialog activates the ink. Windows then puts it above the bar, as this does.
        RecordingWindows.Raise(ink.Handle);
        var covered = RecordingWindows.IsBelow(bar.Handle, ink.Handle); bar.StayAboveInk();
        Record("The bar comes back above an ink that covered it", covered && !RecordingWindows.IsBelow(bar.Handle, ink.Handle));
        ink.SetDrawing(false); Settled();
        Record("After drawing mode a click goes through the ink again", Passes());
        ink.Location = place.Location with { X = place.X - 1 }; ink.Location = place.Location; ink.ClearInk(); Settled();
        Record("Moving and clearing the ink leaves clicks going through", Passes());
        bar.Finalizing(); bar.Close(); ink.Close();
    }

    private static void CheckBarShortcuts(RecordingInkOverlay ink, Form bar)
    {
        using var without = new RecordingBarForm(() => 27, new() { Target = new("display", "Skärm 1") }, ink, stopShortcut: false, captureShortcut: false);
        UiButton Stop(Form form) => Titled<UiButton>(form, "Stoppa och granska");
        UiButton Picture(Form form) => Titled<UiButton>(form, "Ta bild");
        Record("The bar shows a shortcut only when it works", Stop(bar).Hint == "F2" && Picture(bar).Hint == "F1" && Stop(without).Hint is null && Picture(without).Hint is null
            && !Inside(without).OfType<Label>().Any(label => label.Text.Contains("F1") || label.Text.Contains("F2")));
        Record("The buttons and their shortcuts fit beside each other", InForm(bar, Picture(bar)).Right < InForm(bar, Titled<Button>(bar, "Kasta inspelning")).Left);
        without.Finalizing();
    }

    private static void CheckPreparation()
    {
        var cancelled = 0;
        using var form = Offscreen(new RecordingPreparationForm(() => cancelled++));
        form.Close(); Settled();
        Record("Closing the preparation cancels it and waits for the answer", cancelled == 1 && !form.IsDisposed && VisibleText(form).Contains("Avbryter…") && !Titled<Button>(form, "Avbryt").Enabled);
        form.Complete(); Record("The preparation closes when it is done", form.IsDisposed);
    }

    private static void CheckSetup()
    {
        using (var setup = Offscreen(new RecordingSetupForm(HomeProof.Catalog()) { DiagnosticMode = true }))
        {
            var kind = Inside(setup).OfType<UiStrip>().Single(); var section = Inside(setup).OfType<SectionToggle>().Single();
            var start = Titled<UiButton>(setup, "Starta inspelning"); var choose = Titled<UiButton>(setup, "Markera område…");
            start.PerformClick();
            Record("An area must be chosen before the start", setup.DialogResult == DialogResult.None && !start.Enabled && setup.AcceptButton == choose && choose.Role == ButtonRole.Strong && VisibleText(setup).Contains("Markera ett område innan du startar."));
            setup.UseArea(new(Screen.PrimaryScreen!.Bounds.Location + new Size(10, 10), new(320, 180))); Settled();
            Record("The chosen area is named", VisibleText(setup).Contains("320 × 180 pixlar"));
            Record("A chosen area makes the start the next step", start.Enabled && setup.AcceptButton == start && choose.Role == ButtonRole.Secondary);
            setup.UseArea(new(-90000, 0, 100, 100));
            Record("An area outside the screens is refused", VisibleText(setup).Contains("ryms inom en skärm"));
            var closed = setup.ClientSize.Height; var hiddenChoice = !Titled<CheckBox>(setup, "Transkribera mikrofonen").Visible;
            section.PerformClick(); Settled();
            Record("The transcription choices fold out and the window follows", hiddenChoice && Titled<CheckBox>(setup, "Transkribera mikrofonen").Visible && setup.ClientSize.Height > closed && section.AccessibilityObject.State.HasFlag(AccessibleStates.Expanded));
            Titled<CheckBox>(setup, "Transkribera lokalt efter stopp").Checked = false;
            Record("The folded section says what is chosen", section.Summary.Length > 0 && !section.Summary.Contains("Lokalt efter stopp"));
            Press(kind, Keys.Right); Settled();
            Record("Arrow keys choose what is recorded", kind.SelectedIndex == 1 && Inside(setup).OfType<ComboBox>().Any(c => c.Visible && c.Text == "Hamnkontoret – Ny bokning"));
            foreach (var sound in Inside(setup).OfType<UiSwitch>()) sound.Checked = false;
            Titled<Button>(setup, "Starta inspelning").PerformClick();
            Record("The choices end up in the request", setup.DialogResult == DialogResult.OK && setup.Request is { Target.Kind: "window", Microphone: false, SystemAudio: false } && !setup.TranscribeAfterStop);
        }
        CheckSetupLines(); CheckMissingSources();
    }

    private static void CheckSetupLines()
    {
        using var setup = Offscreen(new RecordingSetupForm(HomeProof.Catalog()) { DiagnosticMode = true });
        var kind = Inside(setup).OfType<UiStrip>().Single(); var heights = new List<int>();
        foreach (var index in new[] { 1, 2, 0 }) { kind.SelectedIndex = index; Settled(); heights.Add(setup.ClientSize.Height); }
        setup.UseArea(new(Screen.PrimaryScreen!.Bounds.Location, new(320, 180))); Settled(); heights.Add(setup.ClientSize.Height);
        Record("The window keeps its height whatever is recorded", heights.Distinct().Count() == 1);
        setup.UseArea(new(-90000, 0, 100, 100)); Settled();
        var refused = setup.ClientSize.Height;
        setup.UseArea(new(Screen.PrimaryScreen!.Bounds.Location, new(320, 180))); Settled();
        Record("The window makes room for the message about a refused area and takes it back", refused > heights[0] && setup.ClientSize.Height == heights[0]);
        Inside(setup).OfType<SectionToggle>().Single().PerformClick(); Settled();
        var box = InForm(setup, Titled<CheckBox>(setup, "Transkribera mikrofonen"));
        var language = InForm(setup, Titled<Label>(setup, "Språk").Parent!);
        Record("The footer and the check boxes follow the lines of the content", InForm(setup, Titled<Button>(setup, "Starta inspelning")).Right == InForm(setup, kind).Right
            && box.Left + Ui.Scale(setup, 5) == language.Left && language.Left == InForm(setup, kind).Left + Ui.Scale(setup, 28));
        float Size(string text) => Titled<Label>(setup, text).Font.Size;
        Record("The question outweighs the groups below it", Size("Vad vill du spela in?") > Size("Ljud") && Size("Ljud") == Size("Bild"));
    }

    private static void CheckMissingSources()
    {
        using var empty = Offscreen(new RecordingSetupForm(new CatalogResult()) { DiagnosticMode = true });
        var start = Titled<Button>(empty, "Starta inspelning"); var kind = Inside(empty).OfType<UiStrip>().Single();
        ComboBox List(Form form, string name) => Inside(form).OfType<ComboBox>().Single(c => c.AccessibleName == name);
        foreach (var (index, text) in new[] { (1, "Inga fönster hittades."), (2, "Inga skärmar hittades.") })
        {
            kind.SelectedIndex = index; Settled();
            Record($"{text} The window says how to go on and cannot start", VisibleText(empty).Contains(text) && VisibleText(empty).Contains("starta Spela in… på nytt.") && !start.Enabled && !List(empty, "Skärm eller fönster").Visible);
        }
        Record("An empty sound list says what is missing", List(empty, "Mikrofonenhet") is { Enabled: false, Text: "Ingen mikrofon hittades" } && List(empty, "Datorljudsenhet") is { Enabled: false, Text: "Inget datorljud hittades" });
        using var silent = Offscreen(new RecordingSetupForm(new CatalogResult { Displays = HomeProof.Catalog().Displays }) { DiagnosticMode = true });
        Inside(silent).OfType<UiStrip>().Single().SelectedIndex = 2; Titled<Button>(silent, "Starta inspelning").PerformClick();
        Record("The text in an empty sound list is not a device", silent.DialogResult == DialogResult.OK && silent.Request is { Microphone: false, SystemAudio: false, MicrophoneDeviceId: null, SystemAudioDeviceId: null });
    }

    private static void CheckShade()
    {
        using var picture = new Bitmap(1000, 700); using var owner = new Control();
        using (var g = Graphics.FromImage(picture)) { g.Clear(Color.White); CaptureShade.Paint(g, owner, new(0, 0, 1000, 700), new(600, 400, 80, 50), new(0, 0, 1000, 700)); }
        Record("The chosen area is clear and the rest is dimmed", picture.GetPixel(640, 425).ToArgb() == Color.White.ToArgb() && picture.GetPixel(10, 690).GetBrightness() < 0.75f);
        Record("The sketch keeps the area's place on the screen", ScreenSketch.Place(new(0, 0, 1920, 1080), new(960, 540, 960, 540), new(0, 0, 192, 108)) == new Rectangle(96, 54, 96, 54));
    }
}
