using ScreenPrompt.Capture;

namespace ScreenPrompt;

public sealed class RecordingBarForm : UiFittedForm
{
    private const string Preliminary = "Preliminär";
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    private readonly WayBand band = new() { Compact = true, Recording = true };
    private readonly UiStack body = new(gap: 14) { Edges = new(16, 16, 16, 14) };
    private readonly UiStatus notice = new() { Margin = Padding.Empty };
    private readonly UiStatus liveStatus = new() { Margin = Padding.Empty };
    private readonly Label liveText = Ui.Role(new Label { AutoSize = true, Font = Ui.Body, Margin = Padding.Empty, Padding = new(10, 8, 10, 8), UseMnemonic = false, AccessibleName = "Preliminär lokal livetext" }, UiRole.Sunken);
    private readonly UiButton stop, snapshot, cancel, draw;
    private readonly CaptureRequest request;
    private readonly RecordingInkOverlay ink;
    private bool finalizing;
    public event Action? StopRequested;
    public event Action? CancelRequested;
    public event Action? SnapshotRequested;
    protected override bool ShowWithoutActivation => true;

    public RecordingBarForm(CaptureClient capture, CaptureRequest request, RecordingInkOverlay ink) : this(() => capture.ElapsedSeconds, request, ink) { }

    internal RecordingBarForm(Func<double> elapsed, CaptureRequest request, RecordingInkOverlay ink) : base(640)
    {
        this.request = request; this.ink = ink;
        Text = "ScreenPrompt · Inspelning";
        FormBorderStyle = FormBorderStyle.FixedToolWindow; TopMost = true; ShowInTaskbar = true;
        StartPosition = FormStartPosition.Manual; Location = new(Screen.PrimaryScreen!.WorkingArea.Left + 20, Screen.PrimaryScreen.WorkingArea.Top + 20);
        stop = WithIcon(Ui.Button("Stoppa och granska", () => StopRequested?.Invoke(), ButtonRole.Primary), UiIcon.Stop);
        snapshot = WithIcon(Ui.Button("Ta bild", () => SnapshotRequested?.Invoke()), UiIcon.Camera);
        cancel = WithIcon(Ui.Button("Kasta inspelning", () => CancelRequested?.Invoke(), ButtonRole.QuietDanger), UiIcon.Trash);
        draw = WithIcon(Ui.Button("Ritläge", () => SetDrawing(draw!.Toggled != true)), UiIcon.Pen);
        draw.Toggled = false;
        var sources = Ui.Text($"Mikrofon {(request.Microphone ? "på" : "av")} · Datorljud {(request.SystemAudio ? "på" : "av")}"); sources.Font = Ui.Small;
        body.Add(UiStack.Row(8, new UiGlyph(UiIcon.Mic, 18), sources));
        body.Add(notice).Add(liveStatus).Add(liveText);
        foreach (Control row in new Control[] { notice, liveStatus, liveText }) body.Reveal(row, false);
        body.Add(new UiStack(StackFlow.Row, 8).Add(stop).Add(snapshot).Add(cancel, push: true));
        body.Add(UiStack.Line());
        var heading = Ui.Text("Rita i inspelningen"); heading.Font = Ui.SmallStrong;
        var keys = Ui.Text("Ctrl+Alt+Shift+R stoppar · Ctrl+Alt+Shift+S tar bild · Högst 48 ritändringar per inspelning", UiRole.Muted); keys.Font = Ui.Smallest;
        body.Add(heading).Add(Tools(), above: -4).Add(keys, above: -2);
        PrepareBand();
        Fill(body, band);
        Palette.Apply(this, AppSettings.Load().Theme);
        timer.Tick += (_, _) => { ShowTime(elapsed()); if (FollowTarget() is not null) StopRequested?.Invoke(); };
        ShowTime(elapsed());
        timer.Start();
        FormClosing += (_, e) => { if (!finalizing) { e.Cancel = true; StopRequested?.Invoke(); } };
    }

    // Set as soon as there is a window, so that not even its first frame is recorded.
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); RecordingWindows.ExcludeFromCapture(Handle); }

    private static UiButton WithIcon(UiButton button, UiIcon icon) { button.Icon = icon; return button; }

    private void PrepareBand()
    {
        // The way to the review goes through a finished recording.
        band.SetStopEnabled(WayStop.HandOver, false);
        band.StopSelected += (_, e) => { if (e.Stop == WayStop.Review) StopRequested?.Invoke(); };
    }

    private UiStack Tools()
    {
        var tool = new UiComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 118, AccessibleName = "Ritverktyg" };
        tool.Items.AddRange(["Penna", "Ringa in", "Ruta", "Pil", "Text", "Täck över"]); tool.SelectedIndex = 0;
        tool.SelectedIndexChanged += (_, _) => ink.Tool = (AnnotationTool)tool.SelectedIndex;
        var width = new UiComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 94, AccessibleName = "Linjebredd" };
        width.Items.AddRange(["2 px", "4 px", "8 px", "12 px"]); width.SelectedIndex = 1;
        width.SelectedIndexChanged += (_, _) => ink.StrokeWidth = new[] { 2, 4, 8, 12 }[width.SelectedIndex];
        UiButton color = null!;
        color = Ui.Button("Färg…", () => PickColor(color));
        color.Swatch = ink.StrokeColor;
        var clear = Ui.Button("Rensa ritning", ink.ClearInk, ButtonRole.Quiet);
        foreach (var button in new[] { draw, color, clear }) button.Padding = new(12, 4, 12, 4);
        // An opened list is a window of its own and does not inherit the exclusion.
        foreach (var list in new[] { tool, width }) list.DropDown += (_, _) => RecordingWindows.ExcludeList(list);
        return new UiStack(StackFlow.Row, 8).Add(draw).Add(tool, width: 118).Add(color).Add(width, width: 94).Add(clear);
    }

    private void PickColor(UiButton button)
    {
        using var excluded = RecordingWindows.ExcludeDialogs();
        using var picker = new ColorDialog { Color = ink.StrokeColor };
        if (picker.ShowDialog(this) == DialogResult.OK) button.Swatch = ink.StrokeColor = picker.Color;
    }

    private void SetDrawing(bool enabled) { draw.Toggled = enabled; ink.SetDrawing(enabled); }

    private void ShowTime(double seconds)
    {
        if (!finalizing) band.SetStatus(WayStop.Record, $"Spelar in {TimeSpan.FromSeconds(seconds):mm\\:ss} / 05:00");
    }

    /// <summary>Moves the ink with the recorded window. Returns why the recording cannot go on, or null.</summary>
    public string? FollowTarget()
    {
        if (request.Target.Kind != "window") return null;
        try
        {
            var bounds = RecordingWindows.Bounds(request.Target.WindowHandle);
            if (bounds.Size != ink.Size) return "Fönstret som spelades in bytte storlek eller minimerades. Inspelningen har stoppats.";
            ink.Location = bounds.Location;
            return null;
        }
        catch (IOException) { return "Fönstret som spelades in har stängts. Inspelningen har stoppats."; }
    }

    public void Finalizing()
    {
        if (finalizing) return;
        finalizing = true; timer.Stop(); SetDrawing(false);
        stop.Enabled = snapshot.Enabled = cancel.Enabled = draw.Enabled = false;
        band.Recording = false; band.SetStatus(WayStop.Record, "Färdigställer…"); band.SetStopEnabled(WayStop.Review, false);
        body.Reveal(liveStatus, false);
        ShowNotice("Färdigställer inspelningen…", StatusKind.Busy);
    }

    public void ShowNotice(string text, StatusKind kind = StatusKind.Error, UiIcon icon = UiIcon.None) { notice.Show(text, kind, icon); body.Reveal(notice, true); }

    /// <summary>Recognized speech gets a box of its own. What the recognition is doing is shown on a line above it.</summary>
    public void ShowLiveText(string text)
    {
        if (finalizing) return;
        if (text.StartsWith(Preliminary, StringComparison.Ordinal))
        {
            liveText.Text = text;
            body.Reveal(liveStatus, false); body.Reveal(liveText, true);
            return;
        }
        liveStatus.Show(text, text.StartsWith("Livetexten stannade", StringComparison.Ordinal) ? StatusKind.Error
            : text.Contains('…') ? StatusKind.Busy : StatusKind.Info);
        body.Reveal(liveStatus, true);
    }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}
