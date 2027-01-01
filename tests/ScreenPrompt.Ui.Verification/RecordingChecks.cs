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
        Record("The band shows the time and leads to the review", band.StatusOf(WayStop.Record) == "Spelar in 00:27 / 05:00" && band.IsStopEnabled(WayStop.Review) && !band.IsStopEnabled(WayStop.HandOver));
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
            Titled<Button>(setup, "Starta inspelning").PerformClick();
            Record("An area must be chosen before the start", setup.DialogResult == DialogResult.None && VisibleText(setup).Contains("eller markera ett område."));
            setup.UseArea(new(Screen.PrimaryScreen!.Bounds.Location + new Size(10, 10), new(320, 180))); Settled();
            Record("The chosen area is named", VisibleText(setup).Contains("320 × 180 pixlar"));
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
        using var empty = Offscreen(new RecordingSetupForm(new CatalogResult()) { DiagnosticMode = true });
        Inside(empty).OfType<UiStrip>().Single().SelectedIndex = 1; Settled();
        Record("A missing window is reported and cannot be recorded", VisibleText(empty).Contains("Inga fönster hittades."));
    }

    private static void CheckShade()
    {
        using var picture = new Bitmap(1000, 700); using var owner = new Control();
        using (var g = Graphics.FromImage(picture)) { g.Clear(Color.White); CaptureShade.Paint(g, owner, new(0, 0, 1000, 700), new(600, 400, 80, 50), new(0, 0, 1000, 700)); }
        Record("The chosen area is clear and the rest is dimmed", picture.GetPixel(640, 425).ToArgb() == Color.White.ToArgb() && picture.GetPixel(10, 690).GetBrightness() < 0.75f);
        Record("The sketch keeps the area's place on the screen", ScreenSketch.Place(new(0, 0, 1920, 1080), new(960, 540, 960, 540), new(0, 0, 192, 108)) == new Rectangle(96, 54, 96, 54));
    }
}
