using ScreenPrompt.Capture;
using System.ComponentModel;

namespace ScreenPrompt;

public sealed class RecordingSetupForm : Form
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private readonly CatalogResult catalog;
    private readonly UiStrip kind = new(StripStyle.Segments, new("Område på en skärm", UiIcon.Region), new("Ett fönster", UiIcon.Window), new("En skärm", UiIcon.Monitor)) { AccessibleName = "Vad vill du spela in?" };
    private readonly ComboBox target = Choice("Skärm eller fönster", 460);
    private readonly ComboBox quality = Choice("Bildkvalitet", 320);
    private readonly ComboBox micDevice = Choice("Mikrofonenhet", 300);
    private readonly ComboBox systemDevice = Choice("Datorljudsenhet", 300);
    private readonly UiSwitch mic = new() { AccessibleName = "Mikrofon", Margin = Padding.Empty };
    private readonly UiSwitch system = new() { AccessibleName = "Datorljud", Margin = Padding.Empty };
    private readonly UiCheckBox transcribeMic = Option("Transkribera mikrofonen", true);
    private readonly UiCheckBox transcribeSystem = Option("Transkribera datorljudet", true);
    private readonly UiCheckBox afterStop = Option("Transkribera lokalt efter stopp", true);
    private readonly UiCheckBox live = Option("Visa livetext under inspelningen (lokalt, kräver mer CPU)", false);
    private readonly ComboBox speechLanguage = Choice("Språk för transkribering", 220);
    private readonly UiButton choose;
    private readonly ScreenSketch sketch = new();
    private readonly Label areaSize = Ui.Text("");
    private readonly UiStack areaRow = new(StackFlow.Row, 20), areaTexts = new(gap: 10), targets = new(gap: 14);
    private readonly SectionToggle transcription = new("Transkribering");
    private readonly UiStack body = new() { Edges = new(28, 24, 28, 24), MaximumContent = 760 };
    private readonly UiScroll scroll;
    private readonly UiStack footer;
    private readonly UiStatus feedback = new() { Margin = Padding.Empty };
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
        Text = "Spela in · ScreenPrompt"; AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        quality.Items.AddRange(["Normal · 1080p, 30 bilder/s", "Snål · 720p, 20 bilder/s", "Originalstorlek · 30 bilder/s"]); quality.SelectedIndex = 1;
        speechLanguage.Items.AddRange(["Identifiera språk", "Svenska", "Engelska"]); speechLanguage.SelectedIndex = 0;
        choose = Ui.Button("Markera område…", () => _ = SelectAreaAsync());
        choose.Icon = UiIcon.Region;
        areaRow.Add(sketch).Add(areaTexts.Add(areaSize).Add(choose), fill: true);
        targets.Add(kind).Add(areaRow).Add(target, fill: true).Add(feedback);
        Section("Vad spelas in", targets, first: true);
        Section("Ljud", Sound());
        Section("Bild", quality);
        var speech = Speech();
        body.Add(transcription, above: 18, fill: true).Add(speech, left: 28);
        body.Reveal(speech, false);
        footer = Footer();
        scroll = new UiScroll(body);
        Controls.Add(scroll); Controls.Add(footer);
        kind.SelectedIndexChanged += (_, _) => { RefreshTargets(); FitHeight(); };
        PrepareSound();
        transcription.Toggled += () => { body.Reveal(speech, transcription.Open); FitHeight(); if (transcription.Open) scroll.ScrollControlIntoView(speech); };
        Summarize(); RefreshTargets();
        ClientSize = new(Ui.Scale(this, 640), Ui.Scale(this, 640)); MinimumSize = new(Ui.Scale(this, 600), Ui.Scale(this, 480));
        FitHeight();
        Palette.Apply(this, AppSettings.Load().Theme);
    }

    private void Section(string title, Control content, bool first = false) =>
        body.Add(Ui.Text(title, UiRole.Section), above: first ? 0 : 26).Add(content, above: 10);

    /// <summary>Lets the window follow a section that opens or closes, as far as the screen allows.</summary>
    private void FitHeight()
    {
        if (WindowState != FormWindowState.Normal) return;
        var area = Screen.FromControl(this).WorkingArea;
        var wanted = scroll.HeightFor(ClientSize.Width) + footer.GetPreferredSize(new(ClientSize.Width, 0)).Height + (Height - ClientSize.Height);
        Height = Math.Min(wanted, area.Height - Ui.Scale(this, 16));
        if (Visible && !DiagnosticMode && Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
    }

    private UiStack Sound()
    {
        var panel = Ui.Role(new UiStack { Outline = StackOutline.Line, Edges = new(1, 1, 1, 1) }, UiRole.Surface);
        return panel.Add(SoundRow(UiIcon.Mic, "Mikrofon", micDevice, mic)).Add(UiStack.Line()).Add(SoundRow(UiIcon.Speaker, "Datorljud", systemDevice, system));
    }
    private static UiStack SoundRow(UiIcon icon, string name, ComboBox device, UiSwitch choice)
    {
        var label = Ui.Text(name); label.Font = Ui.Strong;
        // Without a text of its own the switch would be nameless in a click on the word beside it.
        label.Click += (_, _) => { if (choice.Enabled) choice.Checked = !choice.Checked; };
        return new UiStack(StackFlow.Row, 14) { Edges = new(16, 12, 15, 12) }.Add(new UiGlyph(icon, 24)).Add(label, width: 88).Add(device, fill: true).Add(choice);
    }

    private void PrepareSound()
    {
        FillDevices(micDevice, catalog.Microphones); FillDevices(systemDevice, catalog.SystemAudio);
        mic.Enabled = catalog.Microphones.Count > 0; mic.Checked = mic.Enabled;
        system.Enabled = catalog.SystemAudio.Count > 0; system.Checked = system.Enabled;
        mic.CheckedChanged += (_, _) => { micDevice.Enabled = mic.Checked; transcribeMic.Enabled = mic.Checked; if (!mic.Checked) transcribeMic.Checked = false; };
        system.CheckedChanged += (_, _) => { systemDevice.Enabled = system.Checked; transcribeSystem.Enabled = system.Checked; if (!system.Checked) transcribeSystem.Checked = false; };
        micDevice.Enabled = transcribeMic.Enabled = mic.Checked; transcribeMic.Checked = mic.Checked;
        systemDevice.Enabled = transcribeSystem.Enabled = system.Checked; transcribeSystem.Checked = system.Checked;
    }

    private UiStack Speech()
    {
        live.Enabled = TranscriptionServices.Runtime.IsInstalled;
        live.CheckedChanged += (_, _) => { if (live.Checked) afterStop.Checked = true; afterStop.Enabled = !live.Checked; };
        foreach (var option in new[] { transcribeMic, transcribeSystem, afterStop, live }) option.CheckedChanged += (_, _) => Summarize();
        speechLanguage.SelectedIndexChanged += (_, _) => Summarize();
        return new UiStack(gap: 4).Add(transcribeMic).Add(transcribeSystem).Add(afterStop)
            .Add(UiStack.Row(14, Ui.Text("Språk"), speechLanguage), above: 4).Add(live, above: 4)
            .Add(Ui.Text("Livetexten är preliminär. Efter stopp transkriberas allt ljud du valt. Saknas taligenkänningsmodellen installerar du den i promptgranskningen.", UiRole.Muted));
    }

    // What the closed section holds, so that nothing is chosen unseen.
    private void Summarize()
    {
        var when = !transcribeMic.Checked && !transcribeSystem.Checked ? "Inget ljud valt" : live.Checked ? "Livetext och lokalt efter stopp"
            : afterStop.Checked ? "Lokalt efter stopp" : "Startar inte av sig själv";
        transcription.Summary = $"{when} · {speechLanguage.Text}";
    }

    private UiStack Footer()
    {
        var cancel = Ui.Button("Avbryt", () => { }, hint: "Esc");
        cancel.DialogResult = DialogResult.Cancel;
        var start = Ui.Button("Starta inspelning", Accept, ButtonRole.Primary);
        start.Icon = UiIcon.Record;
        AcceptButton = start; CancelButton = cancel;
        var row = Ui.Role(new UiStack(StackFlow.Row, 12) { Dock = DockStyle.Bottom, LineAbove = true, Edges = new(20, 16, 20, 16) }, UiRole.Surface);
        return row.Add(Ui.Text("Längst fem minuter.", UiRole.Muted), fill: true).Add(cancel).Add(start);
    }

    private static UiComboBox Choice(string name, int width) => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name };
    private static UiCheckBox Option(string text, bool isChecked) => new() { Text = text, Checked = isChecked, Margin = Padding.Empty };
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
        targets.Reveal(target, !areaMode); targets.Reveal(areaRow, areaMode);
        if (areaMode)
        {
            if (area is not null) target.Items.Add(area);
            ShowArea();
            Tell(area is null ? "Markera ett område innan du startar." : "");
        }
        else
        {
            var found = kind.SelectedIndex == 1 ? catalog.Windows : catalog.Displays;
            foreach (var item in found) target.Items.Add(item);
            Tell(found.Count > 0 ? "" : kind.SelectedIndex == 1 ? "Inga fönster hittades." : "Inga skärmar hittades.", StatusKind.Error);
        }
        if (target.Items.Count > 0) target.SelectedIndex = 0;
    }
    private void ShowArea()
    {
        areaTexts.Reveal(areaSize, area is not null);
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == area?.Name) ?? Screen.PrimaryScreen!;
        sketch.Show(screen.Bounds, area is null ? Rectangle.Empty : new(area.X, area.Y, area.Width, area.Height));
        if (area is null) return;
        var swedish = System.Globalization.CultureInfo.GetCultureInfo("sv-SE");
        areaSize.Text = $"Valt område: {area.Width.ToString("N0", swedish)} × {area.Height.ToString("N0", swedish)} pixlar.";
        sketch.AccessibleDescription = areaSize.Text;
    }
    private void Tell(string text, StatusKind kind = StatusKind.Info) { feedback.Show(text, kind); targets.Reveal(feedback, text.Length > 0); }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Rectangle?> PickArea { get; set; } = () =>
    {
        using var overlay = new CaptureOverlay(regionOnly: true);
        return overlay.Ask() == DialogResult.OK ? overlay.SelectionBounds : null;
    };
    private async Task SelectAreaAsync()
    {
        if (SelectingArea) return;
        SelectingArea = true;
        using var concealed = new ConcealedForms(Owner is { } owner ? [owner, this] : [this]);
        try
        {
            await ConcealedForms.SettleAsync();
            if (IsDisposed || DialogResult != DialogResult.None) return;
            if (PickArea() is not { } bounds) return;
            UseArea(bounds);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or System.ComponentModel.Win32Exception or ArgumentException or OutOfMemoryException)
        { Tell("Området kunde inte väljas. Kontrollera skärmen och försök igen.", StatusKind.Error); }
        finally { SelectingArea = false; }
    }
    internal void UseArea(Rectangle bounds)
    {
        var screen = Screen.AllScreens.FirstOrDefault(s => s.Bounds.Contains(bounds));
        if (screen is null) { Tell("Välj ett område som ryms inom en skärm.", StatusKind.Error); return; }
        area = new("area", screen.DeviceName, X: bounds.X, Y: bounds.Y, Width: bounds.Width, Height: bounds.Height);
        RefreshTargets();
    }
    private void Accept()
    {
        if (SelectingArea) return;
        if (target.SelectedItem is not CaptureTarget selected) { Tell("Välj ett fönster, en skärm eller markera ett område."); return; }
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
