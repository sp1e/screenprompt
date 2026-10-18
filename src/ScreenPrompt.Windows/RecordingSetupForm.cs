using ScreenPrompt.Capture;
using System.ComponentModel;

namespace ScreenPrompt;

public sealed class RecordingSetupForm : Form
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private readonly CatalogResult catalog;
    private readonly ComboBox kind = Choice("Vad vill du spela in?", 280);
    private readonly ComboBox target = Choice("Skärm eller fönster", 530);
    private readonly ComboBox quality = Choice("Bildkvalitet", 300);
    private readonly ComboBox micDevice = Choice("Mikrofonenhet", 440);
    private readonly ComboBox systemDevice = Choice("Datorljudsenhet", 440);
    private readonly CheckBox mic = new() { Text = "Mikrofon", Checked = true, AutoSize = true };
    private readonly CheckBox system = new() { Text = "Datorljud", Checked = true, AutoSize = true };
    private readonly CheckBox transcribeMic = new() { Text = "Mikrofon som underlag för transkribering", Checked = true, AutoSize = true };
    private readonly CheckBox transcribeSystem = new() { Text = "Datorljud som underlag för transkribering", Checked = true, AutoSize = true };
    private readonly CheckBox afterStop = new() { Text = "Transkribera lokalt efter stopp", Checked = true, AutoSize = true };
    private readonly CheckBox live = new() { Text = "Lokal livetext under inspelning (tillval, använder mer CPU)", AutoSize = true };
    private readonly ComboBox speechLanguage = Choice("Språk för transkribering", 300);
    private readonly Label feedback = new() { AutoSize = true, MaximumSize = new(580, 0), Margin = new(0, 10, 0, 10) };
    private CaptureTarget? area;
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
        Text = "Spela in · ScreenPrompt"; ClientSize = new(660, 740); MinimumSize = new(620, 580);
        StartPosition = FormStartPosition.CenterParent;
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(24) };
        kind.Items.AddRange(["Område på en skärm", "Ett fönster", "En skärm"]); kind.SelectedIndex = 0;
        quality.Items.AddRange(["Normal · 1080p, 30 bilder/s", "Snål · 720p, 20 bilder/s", "Originalstorlek · 30 bilder/s"]); quality.SelectedIndex = 1;
        body.Controls.Add(new Label { Text = "Välj vad du vill visa", AutoSize = true }); body.Controls.Add(kind); body.Controls.Add(target);
        var choose = new Button { Text = "Markera område…", AutoSize = true, Padding = new(10, 6, 10, 6) };
        choose.Click += async (_, _) => await SelectAreaAsync();
        body.Controls.Add(choose); body.Controls.Add(quality);
        body.Controls.Add(mic); body.Controls.Add(micDevice); body.Controls.Add(system); body.Controls.Add(systemDevice);
        body.Controls.Add(transcribeMic); body.Controls.Add(transcribeSystem);
        speechLanguage.Items.AddRange(["Identifiera språk", "Svenska", "Engelska"]); speechLanguage.SelectedIndex = 0;
        body.Controls.Add(speechLanguage); body.Controls.Add(afterStop);
        live.Enabled = TranscriptionServices.Runtime.IsInstalled;
        live.CheckedChanged += (_, _) => { if (live.Checked) afterStop.Checked = true; afterStop.Enabled = !live.Checked; };
        body.Controls.Add(live);
        body.Controls.Add(new Label { Text = "Livetext visar preliminära ljudbitar. Efter stopp transkriberas hela ditt valda underlag.\nSaknas modellen kan du installera den i promptgranskningen. Maxlängd 5 minuter.", AutoSize = true, MaximumSize = new(590, 0), Margin = new(0, 10, 0, 8) });
        body.Controls.Add(feedback);
        var buttons = new FlowLayoutPanel { AutoSize = true };
        var start = new Button { Text = "Starta inspelning", AutoSize = true, Padding = new(12, 8, 12, 8) };
        start.Click += (_, _) => Accept();
        var cancel = new Button { Text = "Avbryt", AutoSize = true, DialogResult = DialogResult.Cancel, Padding = new(12, 8, 12, 8) };
        buttons.Controls.AddRange([start, cancel]); body.Controls.Add(buttons); Controls.Add(body);
        AcceptButton = start; CancelButton = cancel;
        kind.SelectedIndexChanged += (_, _) => { choose.Enabled = kind.SelectedIndex == 0; RefreshTargets(); };
        FillDevices(micDevice, catalog.Microphones); FillDevices(systemDevice, catalog.SystemAudio);
        mic.Enabled = catalog.Microphones.Count > 0; mic.Checked = mic.Enabled;
        system.Enabled = catalog.SystemAudio.Count > 0; system.Checked = system.Enabled;
        mic.CheckedChanged += (_, _) => { micDevice.Enabled = mic.Checked; transcribeMic.Enabled = mic.Checked; if (!mic.Checked) transcribeMic.Checked = false; };
        system.CheckedChanged += (_, _) => { systemDevice.Enabled = system.Checked; transcribeSystem.Enabled = system.Checked; if (!system.Checked) transcribeSystem.Checked = false; };
        micDevice.Enabled = transcribeMic.Enabled = mic.Checked; transcribeMic.Checked = mic.Checked;
        systemDevice.Enabled = transcribeSystem.Enabled = system.Checked; transcribeSystem.Checked = system.Checked;
        RefreshTargets(); Palette.Apply(this, AppSettings.Load().Theme);
    }

    private static ComboBox Choice(string name, int width) => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name, Margin = new(0, 4, 0, 8) };
    private static void FillDevices(ComboBox combo, List<CaptureDevice> devices)
    {
        combo.DisplayMember = nameof(CaptureDevice.Name);
        foreach (var device in devices) combo.Items.Add(device);
        if (devices.Count > 0) combo.SelectedIndex = Math.Max(0, devices.FindIndex(d => d.IsDefault));
    }
    private void RefreshTargets()
    {
        target.Items.Clear(); target.DisplayMember = nameof(CaptureTarget.Name);
        if (kind.SelectedIndex == 0)
        { if (area is not null) target.Items.Add(area); target.Enabled = false; feedback.Text = area is null ? "Markera ett område innan du startar." : $"Valt område: {area.Width} × {area.Height} pixlar."; }
        else
        {
            var targets = kind.SelectedIndex == 1 ? catalog.Windows : catalog.Displays;
            foreach (var item in targets) target.Items.Add(item);
            target.Enabled = true; feedback.Text = "Båda ljudkällorna är på från början när enheterna finns.";
        }
        if (target.Items.Count > 0) target.SelectedIndex = 0;
    }
    private async Task SelectAreaAsync()
    {
        Hide();
        try
        {
            await Task.Delay(180);
            using var overlay = new CaptureOverlay(regionOnly: true);
            if (overlay.ShowDialog() != DialogResult.OK) return;
            var bounds = overlay.SelectionBounds;
            var screen = Screen.AllScreens.FirstOrDefault(s => s.Bounds.Contains(bounds));
            if (screen is null) { feedback.Text = "Välj ett område som ryms inom en skärm."; return; }
            area = new("area", screen.DeviceName, X: bounds.X, Y: bounds.Y, Width: bounds.Width, Height: bounds.Height);
            RefreshTargets();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or System.ComponentModel.Win32Exception or ArgumentException or OutOfMemoryException)
        { feedback.Text = "Området kunde inte väljas. Kontrollera skärmen och försök igen."; }
        finally { Show(); Activate(); }
    }
    private void Accept()
    {
        if (target.SelectedItem is not CaptureTarget selected) { feedback.Text = "Välj ett fönster, en skärm eller markera ett område."; return; }
        Request = new()
        {
            Target = selected, Fps = quality.SelectedIndex == 1 ? 20 : 30,
            MaxWidth = quality.SelectedIndex switch { 1 => 1280, 2 => 8192, _ => 1920 },
            MaxHeight = quality.SelectedIndex switch { 1 => 720, 2 => 8192, _ => 1080 },
            Microphone = mic.Checked, SystemAudio = system.Checked,
            MicrophoneDeviceId = (micDevice.SelectedItem as CaptureDevice)?.Id,
            SystemAudioDeviceId = (systemDevice.SelectedItem as CaptureDevice)?.Id,
            TranscribeMicrophone = mic.Checked && transcribeMic.Checked,
            TranscribeSystemAudio = system.Checked && transcribeSystem.Checked,
        };
        DialogResult = DialogResult.OK; Close();
    }
}
