using ScreenPrompt.Capture;
using System.ComponentModel;

namespace ScreenPrompt;

public sealed class RecordingSetupForm : Form
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private readonly CatalogResult catalog;
    private readonly ComboBox kind = Choice("Vad vill du spela in?", 300);
    private readonly ComboBox target = Choice("Skärm eller fönster", 460);
    private readonly ComboBox quality = Choice("Bildkvalitet", 300);
    private readonly ComboBox micDevice = Choice("Mikrofonenhet", 436, 24);
    private readonly ComboBox systemDevice = Choice("Datorljudsenhet", 436, 24);
    private readonly CheckBox mic = Option("Mikrofon", true);
    private readonly CheckBox system = Option("Datorljud", true);
    private readonly CheckBox transcribeMic = Option("Transkribera mikrofonen", true);
    private readonly CheckBox transcribeSystem = Option("Transkribera datorljudet", true);
    private readonly CheckBox afterStop = Option("Transkribera lokalt efter stopp", true);
    private readonly CheckBox live = Option("Visa livetext under inspelningen (lokalt, kräver mer CPU)", false);
    private readonly ComboBox speechLanguage = Choice("Språk för transkribering", 300);
    private readonly UiButton choose;
    private readonly Label feedback = Ui.Text("", margin: new(0, 2, 0, 0));
    private CaptureTarget? area;
    internal bool SelectingArea { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CaptureRequest Request { get; private set; } = new();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool LiveTranscription => live.Checked;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool TranscribeAfterStop => afterStop.Checked;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string TranscriptionLanguage => speechLanguage.SelectedIndex switch { 1 => "sv", 2 => "en", _ => "auto" };

    public RecordingSetupForm(CatalogResult catalog)
    {
        this.catalog = catalog;
        Text = "Spela in · ScreenPrompt"; ClientSize = new(600, 780); MinimumSize = new(540, 520);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(28, 20, 28, 12) };
        kind.Items.AddRange(["Område på en skärm", "Ett fönster", "En skärm"]); kind.SelectedIndex = 0;
        quality.Items.AddRange(["Normal · 1080p, 30 bilder/s", "Snål · 720p, 20 bilder/s", "Originalstorlek · 30 bilder/s"]); quality.SelectedIndex = 1;
        speechLanguage.Items.AddRange(["Identifiera språk", "Svenska", "Engelska"]); speechLanguage.SelectedIndex = 0;
        choose = Ui.Button("Markera område…", () => _ = SelectAreaAsync());
        choose.Margin = new(0, 2, 0, 4);

        Section(body, "Vad spelas in", first: true);
        body.Controls.Add(kind); body.Controls.Add(target); body.Controls.Add(choose); body.Controls.Add(feedback);
        Section(body, "Bild");
        body.Controls.Add(quality);
        Section(body, "Ljud");
        body.Controls.Add(mic); body.Controls.Add(micDevice); body.Controls.Add(system); body.Controls.Add(systemDevice);
        Section(body, "Transkribering");
        body.Controls.Add(transcribeMic); body.Controls.Add(transcribeSystem); body.Controls.Add(afterStop);
        body.Controls.Add(Ui.Text("Språk", UiRole.Muted, margin: new(0, 6, 0, 0))); body.Controls.Add(speechLanguage);
        live.Enabled = TranscriptionServices.Runtime.IsInstalled;
        live.CheckedChanged += (_, _) => { if (live.Checked) afterStop.Checked = true; afterStop.Enabled = !live.Checked; };
        body.Controls.Add(live);
        body.Controls.Add(Ui.Text("Livetexten är preliminär. Efter stopp transkriberas allt ljud du valt. Saknas taligenkänningsmodellen installerar du den i promptgranskningen.",
            UiRole.Muted, 520, new(0, 6, 0, 0)));

        var footer = Ui.Role(new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new(28, 12, 22, 14) }, UiRole.Surface);
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize));
        footer.Controls.Add(Ui.Text("Längst fem minuter.", UiRole.Muted, margin: new(0, 12, 0, 0)), 0, 0);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var cancel = Ui.Button("Avbryt", () => { });
        cancel.DialogResult = DialogResult.Cancel;
        var start = Ui.Button("Starta inspelning", Accept, ButtonRole.Primary);
        start.Margin = Padding.Empty;
        buttons.Controls.AddRange([cancel, start]);
        footer.Controls.Add(buttons, 1, 0);
        Controls.Add(body); Controls.Add(footer);
        AcceptButton = start; CancelButton = cancel;
        kind.SelectedIndexChanged += (_, _) => RefreshTargets();
        FillDevices(micDevice, catalog.Microphones); FillDevices(systemDevice, catalog.SystemAudio);
        mic.Enabled = catalog.Microphones.Count > 0; mic.Checked = mic.Enabled;
        system.Enabled = catalog.SystemAudio.Count > 0; system.Checked = system.Enabled;
        mic.CheckedChanged += (_, _) => { micDevice.Enabled = mic.Checked; transcribeMic.Enabled = mic.Checked; if (!mic.Checked) transcribeMic.Checked = false; };
        system.CheckedChanged += (_, _) => { systemDevice.Enabled = system.Checked; transcribeSystem.Enabled = system.Checked; if (!system.Checked) transcribeSystem.Checked = false; };
        micDevice.Enabled = transcribeMic.Enabled = mic.Checked; transcribeMic.Checked = mic.Checked;
        systemDevice.Enabled = transcribeSystem.Enabled = system.Checked; transcribeSystem.Checked = system.Checked;
        RefreshTargets(); Palette.Apply(this, AppSettings.Load().Theme);
    }

    private static void Section(Control body, string title, bool first = false) =>
        body.Controls.Add(Ui.Text(title, UiRole.Heading, margin: new(0, first ? 0 : 14, 0, 4)));
    private static ComboBox Choice(string name, int width, int indent = 0) => new UiComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name, Margin = new(indent, 2, 0, 8) };
    private static CheckBox Option(string text, bool isChecked) => new() { Text = text, Checked = isChecked, AutoSize = true, Margin = new(0, 2, 0, 4) };
    private static void FillDevices(ComboBox combo, List<CaptureDevice> devices)
    {
        combo.DisplayMember = nameof(CaptureDevice.Name);
        foreach (var device in devices) combo.Items.Add(device);
        if (devices.Count > 0) combo.SelectedIndex = Math.Max(0, devices.FindIndex(d => d.IsDefault));
    }
    private void RefreshTargets()
    {
        target.Items.Clear(); target.DisplayMember = nameof(CaptureTarget.Name);
        var areaMode = kind.SelectedIndex == 0;
        // Area mode keeps its hidden target list so Accept reads one selection path.
        target.Visible = !areaMode; choose.Visible = areaMode;
        if (areaMode)
        {
            if (area is not null) target.Items.Add(area);
            feedback.Text = area is null ? "Markera ett område innan du startar." : $"Valt område: {area.Width} × {area.Height} pixlar.";
        }
        else
        {
            var targets = kind.SelectedIndex == 1 ? catalog.Windows : catalog.Displays;
            foreach (var item in targets) target.Items.Add(item);
            feedback.Text = targets.Count == 0 ? (kind.SelectedIndex == 1 ? "Inga fönster hittades." : "Inga skärmar hittades.") : "";
        }
        feedback.Visible = feedback.Text.Length > 0;
        if (target.Items.Count > 0) target.SelectedIndex = 0;
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Rectangle?> PickArea { get; set; } = () =>
    {
        using var overlay = new CaptureOverlay(regionOnly: true);
        return overlay.ShowDialog() == DialogResult.OK ? overlay.SelectionBounds : null;
    };
    private async Task SelectAreaAsync()
    {
        if (SelectingArea) return;
        SelectingArea = true;
        using var concealed = new ConcealedForms([this]);
        try
        {
            await Task.Delay(180);
            if (IsDisposed || DialogResult != DialogResult.None) return;
            if (PickArea() is not { } bounds) return;
            var screen = Screen.AllScreens.FirstOrDefault(s => s.Bounds.Contains(bounds));
            if (screen is null) { feedback.Text = "Välj ett område som ryms inom en skärm."; feedback.Visible = true; return; }
            area = new("area", screen.DeviceName, X: bounds.X, Y: bounds.Y, Width: bounds.Width, Height: bounds.Height);
            RefreshTargets();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or System.ComponentModel.Win32Exception or ArgumentException or OutOfMemoryException)
        { feedback.Text = "Området kunde inte väljas. Kontrollera skärmen och försök igen."; feedback.Visible = true; }
        finally { SelectingArea = false; }
    }
    private void Accept()
    {
        if (SelectingArea) return;
        if (target.SelectedItem is not CaptureTarget selected) { feedback.Text = "Välj ett fönster, en skärm eller markera ett område."; feedback.Visible = true; return; }
        Request = new()
        {
            Target = selected, Fps = quality.SelectedIndex == 1 ? 20 : 30,
            // 7680 × 4320 is the largest size the recorder accepts.
            MaxWidth = quality.SelectedIndex switch { 1 => 1280, 2 => 7680, _ => 1920 },
            MaxHeight = quality.SelectedIndex switch { 1 => 720, 2 => 4320, _ => 1080 },
            Microphone = mic.Checked, SystemAudio = system.Checked,
            MicrophoneDeviceId = (micDevice.SelectedItem as CaptureDevice)?.Id,
            SystemAudioDeviceId = (systemDevice.SelectedItem as CaptureDevice)?.Id,
            TranscribeMicrophone = mic.Checked && transcribeMic.Checked,
            TranscribeSystemAudio = system.Checked && transcribeSystem.Checked,
        };
        DialogResult = DialogResult.OK; Close();
    }
}
