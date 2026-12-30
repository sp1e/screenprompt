using ScreenPrompt.Capture;

namespace ScreenPrompt;

public sealed class RecordingBarForm : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    private readonly Label status = Ui.Role(new Label { AutoSize = true, Font = Ui.Heading, Margin = new(0, 0, 0, 2), UseMnemonic = false }, UiRole.Danger);
    private readonly Label sources = Ui.Text("", UiRole.Muted, margin: new(0, 0, 0, 8));
    private readonly Label notice = Ui.Text("", maxWidth: 600, margin: new(0, 0, 0, 8));
    private readonly Label liveText = Ui.Role(new Label { AutoSize = true, MaximumSize = new(600, 90), Margin = new(0, 0, 0, 8), Visible = false, UseMnemonic = false, AccessibleName = "Preliminär lokal livetext" }, UiRole.Sunken);
    private readonly UiButton stop;
    private readonly UiButton snapshot;
    private readonly CheckBox draw;
    private readonly CaptureRequest request;
    private readonly RecordingInkOverlay ink;
    private bool finalizing;
    public event Action? StopRequested;
    public event Action? CancelRequested;
    public event Action? SnapshotRequested;
    protected override bool ShowWithoutActivation => true;

    public RecordingBarForm(CaptureClient capture, CaptureRequest request, RecordingInkOverlay ink)
    {
        this.request = request; this.ink = ink;
        Text = "ScreenPrompt · Inspelning"; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedToolWindow; TopMost = true; ShowInTaskbar = true;
        StartPosition = FormStartPosition.Manual; Location = new(Screen.PrimaryScreen!.WorkingArea.Left + 20, Screen.PrimaryScreen.WorkingArea.Top + 20);
        var body = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(16, 12, 16, 10) };
        sources.Text = $"Mikrofon {(request.Microphone ? "på" : "av")} · Datorljud {(request.SystemAudio ? "på" : "av")}";
        notice.Visible = false;
        liveText.Padding = new(8, 6, 8, 6);
        body.Controls.Add(status);
        body.Controls.Add(sources);
        body.Controls.Add(notice);
        body.Controls.Add(liveText);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 0, 0, 4) };
        stop = Ui.Button("Stoppa och granska", () => StopRequested?.Invoke(), ButtonRole.Primary);
        snapshot = Ui.Button("Ta bild", () => SnapshotRequested?.Invoke());
        var cancel = Ui.Button("Kasta inspelning", () => CancelRequested?.Invoke(), ButtonRole.Quiet);
        actions.Controls.AddRange([stop, snapshot, cancel]); body.Controls.Add(actions);
        body.Controls.Add(Ui.Text("Rita i inspelningen", UiRole.Muted, margin: new(0, 6, 0, 4)));
        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 0, 0, 6) };
        draw = new CheckBox { Text = "Ritläge", AutoSize = true, Appearance = Appearance.Button, MinimumSize = new(0, 34), TextAlign = ContentAlignment.MiddleCenter, Padding = new(8, 0, 8, 0), Margin = new(0, 3, 6, 0) };
        draw.CheckedChanged += (_, _) => ink.SetDrawing(draw.Checked);
        var tool = new UiComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120, AccessibleName = "Ritverktyg", Margin = new(0, 8, 6, 0) };
        tool.Items.AddRange(["Penna", "Ringa in", "Ruta", "Pil", "Text", "Täck över"]); tool.SelectedIndex = 0;
        tool.SelectedIndexChanged += (_, _) => ink.Tool = (AnnotationTool)tool.SelectedIndex;
        var color = Ui.Button("Färg…", () => { using var excluded = RecordingWindows.ExcludeDialogs(); using var picker = new ColorDialog { Color = ink.StrokeColor }; if (picker.ShowDialog(this) == DialogResult.OK) ink.StrokeColor = picker.Color; });
        var width = new UiComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70, AccessibleName = "Linjebredd", Margin = new(0, 8, 6, 0) };
        width.Items.AddRange(["2 px", "4 px", "8 px", "12 px"]); width.SelectedIndex = 1;
        width.SelectedIndexChanged += (_, _) => ink.StrokeWidth = new[] { 2, 4, 8, 12 }[width.SelectedIndex];
        var clear = Ui.Button("Rensa ritning", ink.ClearInk, ButtonRole.Quiet);
        tools.Controls.AddRange([draw, tool, color, width, clear]); body.Controls.Add(tools);
        body.Controls.Add(Ui.Text("Ctrl+Alt+Shift+R stoppar · Ctrl+Alt+Shift+S tar bild · Högst 48 ritändringar per inspelning", UiRole.Muted, margin: Padding.Empty));
        Controls.Add(body); Palette.Apply(this, AppSettings.Load().Theme);
        timer.Tick += (_, _) =>
        {
            var text = $"● Spelar in {TimeSpan.FromSeconds(capture.ElapsedSeconds):mm\\:ss} / 05:00";
            if (status.Text != text) status.Text = text;
            if (FollowTarget() is not null) StopRequested?.Invoke();
        };
        timer.Start();
        FormClosing += (_, e) => { if (!finalizing) { e.Cancel = true; StopRequested?.Invoke(); } };
        Shown += (_, _) => { RecordingWindows.ExcludeFromCapture(Handle); };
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
        finalizing = true; timer.Stop(); draw.Checked = false; stop.Enabled = snapshot.Enabled = notice.Visible = false;
        status.Text = "Färdigställer inspelningen…";
    }
    public void ShowNotice(string text) { notice.Text = text; notice.Visible = true; }
    public void ShowLiveText(string text) { liveText.Visible = true; liveText.Text = text; }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}
