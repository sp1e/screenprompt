using ScreenPrompt.Capture;

namespace ScreenPrompt;

public sealed class RecordingBarForm : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 250 };
    private readonly Label status = new() { AutoSize = true, Margin = new(6, 8, 6, 6) };
    private readonly Label notice = new() { AutoSize = true, Margin = new(6, 4, 6, 4) };
    private readonly Label liveText = new() { AutoSize = true, MaximumSize = new(620, 90), Margin = new(6, 4, 6, 4), Visible = false, AccessibleName = "Preliminär lokal livetext" };
    private readonly Button stop;
    private readonly Button snapshot;
    private readonly CheckBox draw;
    private bool finalizing;
    public event Action? StopRequested;
    public event Action? CancelRequested;
    public event Action? SnapshotRequested;
    protected override bool ShowWithoutActivation => true;

    public RecordingBarForm(CaptureClient capture, CaptureRequest request, RecordingInkOverlay ink)
    {
        Text = "ScreenPrompt · Inspelning"; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedToolWindow; TopMost = true; ShowInTaskbar = true;
        StartPosition = FormStartPosition.Manual; Location = new(Screen.PrimaryScreen!.WorkingArea.Left + 20, Screen.PrimaryScreen.WorkingArea.Top + 20);
        var body = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(8) };
        body.Controls.Add(status);
        body.Controls.Add(notice);
        body.Controls.Add(liveText);
        var actions = new FlowLayoutPanel { AutoSize = true };
        stop = new Button { Text = "Stoppa och granska", AutoSize = true };
        snapshot = new Button { Text = "Ta bild", AutoSize = true };
        var cancel = new Button { Text = "Kasta inspelning", AutoSize = true };
        stop.Click += (_, _) => StopRequested?.Invoke(); snapshot.Click += (_, _) => SnapshotRequested?.Invoke(); cancel.Click += (_, _) => CancelRequested?.Invoke();
        actions.Controls.AddRange([stop, snapshot, cancel]); body.Controls.Add(actions);
        var tools = new FlowLayoutPanel { AutoSize = true };
        draw = new CheckBox { Text = "Ritläge", AutoSize = true, Appearance = Appearance.Button };
        draw.CheckedChanged += (_, _) => ink.SetDrawing(draw.Checked);
        var tool = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120, AccessibleName = "Ritverktyg" };
        tool.Items.AddRange(["Penna", "Ringa in", "Ruta", "Pil", "Text", "Täck över"]); tool.SelectedIndex = 0;
        tool.SelectedIndexChanged += (_, _) => ink.Tool = (AnnotationTool)tool.SelectedIndex;
        var color = new Button { Text = "Färg…", AutoSize = true };
        color.Click += (_, _) => { using var picker = new ColorDialog { Color = ink.StrokeColor }; if (picker.ShowDialog(this) == DialogResult.OK) ink.StrokeColor = picker.Color; };
        var width = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70, AccessibleName = "Linjebredd" };
        width.Items.AddRange(["2 px", "4 px", "8 px", "12 px"]); width.SelectedIndex = 1;
        width.SelectedIndexChanged += (_, _) => ink.StrokeWidth = new[] { 2, 4, 8, 12 }[width.SelectedIndex];
        var clear = new Button { Text = "Rensa ritning", AutoSize = true }; clear.Click += (_, _) => ink.ClearInk();
        tools.Controls.AddRange([draw, tool, color, width, clear]); body.Controls.Add(tools);
        body.Controls.Add(new Label { Text = "Ctrl+Alt+Shift+R stoppar · Ctrl+Alt+Shift+S tar bild · Högst 48 ritändringar per inspelning", AutoSize = true });
        Controls.Add(body); Palette.Apply(this, AppSettings.Load().Theme);
        timer.Tick += (_, _) =>
        {
            status.Text = $"● Spelar in {TimeSpan.FromSeconds(capture.ElapsedSeconds):mm\\:ss} / 05:00 · Mikrofon {(request.Microphone ? "på" : "av")} · Datorljud {(request.SystemAudio ? "på" : "av")}";
            if (request.Target.Kind == "window")
            {
                try
                {
                    var bounds = RecordingWindows.Bounds(request.Target.WindowHandle);
                    if (bounds.Size != ink.Size) { StopRequested?.Invoke(); return; }
                    ink.Location = bounds.Location;
                }
                catch (IOException) { StopRequested?.Invoke(); }
            }
        };
        timer.Start();
        FormClosing += (_, e) => { if (!finalizing) { e.Cancel = true; StopRequested?.Invoke(); } };
        Shown += (_, _) => { RecordingWindows.ExcludeFromCapture(Handle); };
    }
    public void Finalizing()
    {
        finalizing = true; timer.Stop(); draw.Checked = false; stop.Enabled = snapshot.Enabled = false;
        status.Text = "Färdigställer inspelningen…";
    }
    public void ShowNotice(string text) => notice.Text = text;
    public void ShowLiveText(string text) { liveText.Visible = true; liveText.Text = text; }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}
