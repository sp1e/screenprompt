using System.Runtime.InteropServices;

namespace ScreenPrompt;

public sealed class HomeForm : Form
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private const int WindowWidth = 640;
    private const string Resting = "Stänger du fönstret fortsätter ScreenPrompt i bakgrunden. Avsluta via ikonen vid klockan.";
    private readonly ComboBox theme = new UiComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, AccessibleName = "Utseende: följ systemet, ljust eller mörkt" };
    private bool syncingTheme;
    private readonly UiCheckBox startup = new() { Text = "Starta med Windows i bakgrunden", AccessibleName = "Starta med Windows", Margin = Padding.Empty };
    private readonly string? startupBlocked;
    private bool syncingStartup;
    private readonly UiStatus feedback = new() { Margin = Padding.Empty };
    private readonly UiStack body = new(gap: 14) { Edges = new(32, 28, 32, 24), MaximumContent = 760 };
    private readonly List<(Control AtRest, Control Recording)> faces = [];
    private bool showsRecording;
    private readonly UiStack statusRow;
    private readonly UiScroll scroll;
    private int fittedHeight;
    private readonly Action<AnnotationDocument> openImage;

    public HomeForm(Action capture, bool captureHotkey, bool recordHotkey, Action? record = null, Action? openVideo = null, Action? openProject = null, string? startupBlocked = null, Action<AnnotationDocument>? openImage = null)
    {
        this.openImage = openImage ?? (document => new EditorForm(document).Show());
        this.startupBlocked = startupBlocked ??= StartupRegistration.BlockReason(Environment.ProcessPath!);
        Text = "ScreenPrompt"; AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        body.Add(Ui.Text("Vad vill du göra?", UiRole.Title));
        AddActions(capture, record ?? (() => { }), captureHotkey, recordHotkey);
        body.Add(OpenCard(openVideo ?? (() => { }), openProject ?? (() => { })));
        body.Add(UiStack.Line(), above: 12);
        // A label leaves some room after its text. The row lets that room pass its edge, so that the version ends where the boxes do.
        var settings = new UiStack(StackFlow.Row, 14) { Edges = new(0, 0, -5, 0) };
        body.Add(settings.Add(Ui.Text("Inställningar", UiRole.Heading)).Add(Smallest($"Version {Version()}"), push: true), above: 4);
        body.Add(UiStack.Row(14, Ui.Text("Utseende"), theme));
        // The box keeps room around it for the focus ring. That room goes into the margin, so that the box stands in line with the rest.
        body.Add(startup, left: -5);
        if (startupBlocked is not null) body.Add(Ui.Text(startupBlocked, UiRole.Muted), above: -8, left: 32);
        statusRow = Ui.Role(new UiStack { Dock = DockStyle.Bottom, LineAbove = true, Edges = new(32, 16, 32, 14) }, UiRole.Surface);
        statusRow.Add(feedback); feedback.Show(Resting);
        scroll = new UiScroll(body);
        Controls.Add(scroll); Controls.Add(statusRow);
        PrepareTheme(); PrepareStartup();
        ClientSize = new(Ui.Scale(this, WindowWidth), 0);
        FitHeight();
        MinimumSize = new(Ui.Scale(this, 560), Ui.Scale(this, 480));
        Palette.Apply(this, AppSettings.Load().Theme);
    }

    private void AddActions(Action capture, Action record, bool captureHotkey, bool recordHotkey)
    {
        string? captureKey = captureHotkey ? GlobalHotkey.CaptureText : null, recordKey = recordHotkey ? GlobalHotkey.RecordText : null;
        AddFaces(new UiCardButton("Ny skärmbild", "Markera ett område, rita i bilden och kopiera den med Ctrl+C. PrintScreen lämnas till Lightshot.",
                UiIcon.Region, () => Run(capture), primary: true, captureKey),
            new UiCardButton("Ta bild", "Ta en bild av det som spelas in. Markera och kopiera den efter stopp.",
                UiIcon.Camera, () => Run(capture), hint: captureKey), above: 6);
        if (!captureHotkey && !recordHotkey) body.Add(Taken($"{GlobalHotkey.CaptureText} och {GlobalHotkey.RecordText} används av ett annat program. Använd knapparna här eller ikonen vid klockan."));
        else if (!captureHotkey) AddFaces(Taken(GlobalHotkey.CaptureText, "Ny skärmbild"), Taken(GlobalHotkey.CaptureText, "Ta bild"));
        AddFaces(new UiCardButton("Spela in…", "Spela in upp till fem minuter. Sedan granskar du videon och en separat prompt med valda bilder.",
                UiIcon.Record, () => Run(record), hint: recordKey),
            new UiCardButton("Stoppa och granska", "Inspelning pågår. Videon öppnas för granskning när du stoppar.",
                UiIcon.Stop, () => Run(record), primary: true, recordKey));
        if (captureHotkey && !recordHotkey) AddFaces(Taken(GlobalHotkey.RecordText, "Spela in"), Taken(GlobalHotkey.RecordText, "Stoppa och granska"));
    }

    /// <summary>Two controls in the same place: one at rest and one while a recording runs.</summary>
    private void AddFaces(Control atRest, Control recording, int above = 0)
    {
        body.Add(atRest, above).Add(recording, above);
        body.Reveal(recording, false);
        faces.Add((atRest, recording));
    }

    /// <summary>Names the large buttons after what they do right now, as the quick panel does.</summary>
    internal void ShowRecording(bool running)
    {
        if (showsRecording == running) return;
        showsRecording = running;
        foreach (var (atRest, recording) in faces)
        {
            var (shown, hidden) = running ? (recording, atRest) : (atRest, recording);
            body.Reveal(shown, true);
            // Hiding a button that has the focus would send the focus on to another action.
            if (ActiveControl == hidden) ActiveControl = shown;
            body.Reveal(hidden, false);
        }
        Refit();
    }

    // The bar is open for as long as the recorder works.
    internal void SyncRecording()
    {
        var bar = Application.OpenForms.OfType<RecordingBarForm>().LastOrDefault(form => !form.IsDisposed);
        if (bar is not null) { bar.FormClosed -= RecordingEnded; bar.FormClosed += RecordingEnded; }
        ShowRecording(bar is not null);
    }
    private void RecordingEnded(object? sender, FormClosedEventArgs e) { if (!IsDisposed) ShowRecording(false); }

    // The bar opens without taking the focus from this window. A button that is out of date gets its new name instead of doing something else than it says.
    private void Run(Action action)
    {
        var said = showsRecording;
        SyncRecording();
        if (showsRecording == said) action();
    }

    private static UiStatus Taken(string key, string button) => Taken($"{key} används av ett annat program. Använd knappen {button}.");
    private static UiStatus Taken(string text)
    {
        var row = new UiStatus { Margin = Padding.Empty };
        row.Show(text, StatusKind.Error);
        return row;
    }

    private static Label Smallest(string text) { var label = Ui.Text(text, UiRole.Muted); label.Font = Ui.Smallest; return label; }

    private UiStack OpenCard(Action openVideo, Action openProject)
    {
        var name = Ui.Text("Öppna eller kopiera"); name.Font = Ui.CardTitle;
        var texts = new UiStack(gap: 2).Add(name).Add(Ui.Text("Använd en text, en bild, en video eller ett projekt du redan har.", UiRole.Muted));
        var card = Ui.Role(new UiStack(gap: 8) { Outline = StackOutline.Line, Edges = new(20, 18, 20, 18) }, UiRole.Surface);
        card.Add(new UiStack(StackFlow.Row, 18).Add(new UiGlyph(UiIcon.Folder, 34)).Add(texts, left: 2, fill: true));
        card.Add(Equal(Ui.Button("Öppna bild…", ImportImage), Ui.Button("Öppna video…", openVideo), Ui.Button("Öppna projekt…", openProject)), above: 8, left: 54);
        // Without a frame it is the texts that should stand in line, so the row starts a button's margin further out.
        card.Add(UiStack.Row(8, Ui.Button("Kopiera prompttext…", CopyPrompt, ButtonRole.Quiet), Ui.Button("Kopiera videofil…", CopyVideo, ButtonRole.Quiet)), left: 54 - 16);
        return card;
    }

    private static UiStack Equal(params UiButton[] buttons)
    {
        var row = new UiStack(StackFlow.Equal, 8);
        foreach (var button in buttons) { button.Padding = new(8, 4, 8, 4); row.Add(button); }
        return row;
    }

    private void PrepareTheme()
    {
        theme.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]);
        theme.SelectedIndex = (int)AppSettings.Load().Theme;
        theme.SelectedIndexChanged += (_, _) =>
        {
            if (syncingTheme) return;
            try { new AppSettings { Theme = (ThemeChoice)theme.SelectedIndex }.Save(); Palette.Apply(this, (ThemeChoice)theme.SelectedIndex); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("Temavalet kunde inte sparas.", StatusKind.Error); }
        };
    }

    private void PrepareStartup()
    {
        startup.Checked = StartupRegistration.IsEnabled(Environment.ProcessPath!);
        // An existing registration can still be turned off.
        startup.Enabled = startupBlocked is null || startup.Checked;
        startup.AccessibleDescription = startupBlocked;
        if (StartupRegistration.IsDisabledInWindows(Environment.ProcessPath!)) Tell(StartupRegistration.DisabledInWindowsMessage, StatusKind.Error);
        startup.CheckedChanged += (_, _) =>
        {
            if (syncingStartup) return;
            try
            {
                StartupRegistration.SetEnabled(Environment.ProcessPath!, startup.Checked);
                var disabled = startup.Checked && StartupRegistration.IsDisabledInWindows(Environment.ProcessPath!);
                if (disabled) Tell(StartupRegistration.DisabledInWindowsMessage, StatusKind.Error);
                else Tell(startup.Checked ? "Autostart är på för ditt Windows-konto." : "Autostart är av.", StatusKind.Done);
                if (disabled) SyncStartup();
                if (startupBlocked is not null) startup.Enabled = false;
            }
            catch (InvalidOperationException e) { startup.Checked = false; startup.Enabled = false; Tell(e.Message, StatusKind.Error); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { Tell("Autostart kunde inte ändras. Försök igen eller kontrollera Windows-inställningarna.", StatusKind.Error); }
        };
    }

    /// <summary>Says something in the row at the bottom. The row is always there, so that the window stands still. An empty text brings back what it says at rest.</summary>
    internal void Tell(string text, StatusKind kind = StatusKind.Plain)
    {
        feedback.Show(text.Length > 0 ? text : Resting, kind);
        Refit();
    }
    private void Refit() { if (WindowState == FormWindowState.Normal && ClientSize.Height == fittedHeight) FitHeight(); }
    /// <summary>Shows everything without scrolling, as far as the screen allows. A size that the user has chosen is left alone.</summary>
    private void FitHeight()
    {
        var area = (IsHandleCreated ? Screen.FromControl(this) : Screen.PrimaryScreen)?.WorkingArea ?? new(0, 0, 1280, 900);
        var wanted = scroll.HeightFor(ClientSize.Width) + statusRow.GetPreferredSize(new(ClientSize.Width, 0)).Height;
        fittedHeight = Math.Min(wanted, area.Height - Ui.Scale(this, 60));
        ClientSize = new(ClientSize.Width, fittedHeight);
        if (Visible && !DiagnosticMode && Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
    }
    internal string StatusText => feedback.Text;

    private static string Version()
    {
        var version = Application.ProductVersion;
        var build = version.IndexOf('+');
        return build < 0 ? version : version[..build];
    }

    private void ImportImage()
    {
        using var picker = new OpenFileDialog { Filter = "Bilder|*.png;*.jpg;*.jpeg;*.bmp|Alla filer|*.*", Title = "Välj en bild att markera" };
        if (picker.ShowOutsideVideo(this) != DialogResult.OK) return;
        try
        {
            using var source = Image.FromFile(picker.FileName);
            if ((long)source.Width * source.Height > 80_000_000) { Tell("Bilden är för stor. Välj ett mindre utsnitt.", StatusKind.Error); return; }
            openImage(new AnnotationDocument(new Bitmap(source)));
        }
        catch (Exception e) when (e is IOException or ArgumentException or OutOfMemoryException or ExternalException) { Tell("Bilden kunde inte öppnas. Prova en PNG- eller JPEG-bild.", StatusKind.Error); }
    }
    private void CopyPrompt()
    {
        var text = TextDialog.Ask(this, "Kopiera prompttext", "Skriv eller klistra in texten. Du kan ändra den innan du kopierar.", "Kopiera");
        if (string.IsNullOrEmpty(text)) return;
        try { ClipboardService.CopyText(text); Tell("Texten är kopierad. Klistra in med Ctrl+V.", StatusKind.Done); }
        catch (ExternalException) { Tell("Urklipp är upptaget. Försök kopiera igen.", StatusKind.Error); }
    }
    private void CopyVideo()
    {
        using var picker = new OpenFileDialog { Filter = "Videofiler|*.mp4;*.webm;*.mov;*.mkv", Title = "Välj en befintlig videofil att kopiera" };
        if (picker.ShowOutsideVideo(this) != DialogResult.OK) return;
        try { ClipboardService.CopyFile(picker.FileName); Tell("Videofilen är kopierad. Klistra in i ett program som tar emot videofiler. En tillfällig fil behålls för inklistringen.", StatusKind.Done); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException or ArgumentException) { Tell("Videofilen kunde inte kopieras. Välj MP4, WebM, MOV eller MKV och försök igen.", StatusKind.Error); }
    }
    // Shows the current state without writing it back. Task Manager and the tray menu can change it while the window is open.
    private void SyncStartup()
    {
        syncingStartup = true;
        try { startup.Checked = StartupRegistration.IsEnabled(Environment.ProcessPath!); }
        finally { syncingStartup = false; }
        if (startup.Checked && feedback.Text == StartupRegistration.DisabledInWindowsMessage) Tell("");
    }
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        SyncRecording();
        SyncStartup();
        var choice = AppSettings.Load().Theme;
        syncingTheme = true;
        try { theme.SelectedIndex = (int)choice; }
        finally { syncingTheme = false; }
        Palette.Refresh(this, choice);
    }
}
