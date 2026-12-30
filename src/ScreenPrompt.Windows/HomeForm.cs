using System.Runtime.InteropServices;

namespace ScreenPrompt;

public sealed class HomeForm : Form
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private const int ContentWidth = 620;
    private readonly ComboBox theme = new UiComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, AccessibleName = "Utseende: följ systemet, ljust eller mörkt" };
    private bool syncingTheme;
    private readonly CheckBox startup = new() { Text = "Starta med Windows i bakgrunden", AutoSize = true, Margin = new(0, 2, 0, 0), AccessibleName = "Starta med Windows" };
    private bool syncingStartup;
    private readonly Label feedback = Ui.Text("", margin: new(0, 10, 0, 0));

    public HomeForm(Action capture, bool captureHotkey, bool recordHotkey, Action? record = null, Action? openVideo = null, Action? openProject = null)
    {
        Text = "ScreenPrompt";
        ClientSize = new(720, 800);
        MinimumSize = new(600, 560);
        StartPosition = FormStartPosition.CenterScreen;
        feedback.AccessibleName = "Status";
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(32, 28, 32, 24) };
        body.Controls.Add(Ui.Text("ScreenPrompt", UiRole.Title, margin: new(0, 0, 0, 4)));
        body.Controls.Add(Ui.Text("Ta en skärmbild eller spela in skärmen, markera det viktiga och kopiera resultatet till din prompt.", UiRole.Muted, ContentWidth, new(0, 0, 0, 8)));

        body.Controls.Add(Section("Skärmbild", "Markera ett område, rita i bilden och kopiera den med Ctrl+C. PrintScreen lämnas till Lightshot.",
            Ui.Button("Ny skärmbild", capture, ButtonRole.Primary, captureHotkey ? "Ctrl+Alt+Shift+S" : null),
            Ui.Button("Öppna bild…", ImportImage)));
        body.Controls.Add(Section("Inspelning", "Spela in upp till fem minuter. Efter stopp granskar du videon och en separat prompt med de bilder du väljer.",
            Ui.Button("Spela in…", record ?? (() => { }), hint: recordHotkey ? "Ctrl+Alt+Shift+R" : null),
            Ui.Button("Öppna video…", openVideo ?? (() => { })),
            Ui.Button("Öppna projekt…", openProject ?? (() => { }))));
        body.Controls.Add(Section("Kopiera utan att spela in", "Granska en text eller lägg en befintlig videofil i urklipp.",
            Ui.Button("Kopiera prompttext…", CopyPrompt),
            Ui.Button("Kopiera videofil…", CopyVideo)));
        var blocked = (captureHotkey, recordHotkey) switch
        {
            (false, false) => "Ctrl+Alt+Shift+S och Ctrl+Alt+Shift+R används av ett annat program. Använd knapparna här eller ikonen vid klockan.",
            (false, true) => "Ctrl+Alt+Shift+S används av ett annat program. Använd knappen Ny skärmbild.",
            (true, false) => "Ctrl+Alt+Shift+R används av ett annat program. Använd knappen Spela in.",
            _ => null,
        };
        if (blocked is not null) body.Controls.Add(Ui.Text(blocked, UiRole.Danger, ContentWidth, new(0, 4, 0, 0)));

        body.Controls.Add(Ui.Text("Inställningar", UiRole.Heading, margin: new(0, 26, 0, 8)));
        var themeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 0, 0, 8) };
        themeRow.Controls.Add(Ui.Text("Utseende", margin: new(0, 6, 14, 0)));
        theme.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]);
        theme.SelectedIndex = (int)AppSettings.Load().Theme;
        theme.SelectedIndexChanged += (_, _) =>
        {
            if (syncingTheme) return;
            try { new AppSettings { Theme = (ThemeChoice)theme.SelectedIndex }.Save(); Palette.Apply(this, (ThemeChoice)theme.SelectedIndex); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { feedback.Text = "Temavalet kunde inte sparas."; }
        };
        themeRow.Controls.Add(theme);
        body.Controls.Add(themeRow);

        var startupBlocked = StartupRegistration.BlockReason(Environment.ProcessPath!);
        startup.Checked = StartupRegistration.IsEnabled(Environment.ProcessPath!);
        // An existing registration can still be turned off.
        startup.Enabled = startupBlocked is null || startup.Checked;
        if (StartupRegistration.IsDisabledInWindows(Environment.ProcessPath!)) feedback.Text = StartupRegistration.DisabledInWindowsMessage;
        startup.CheckedChanged += (_, _) =>
        {
            if (syncingStartup) return;
            try
            {
                StartupRegistration.SetEnabled(Environment.ProcessPath!, startup.Checked);
                var disabled = startup.Checked && StartupRegistration.IsDisabledInWindows(Environment.ProcessPath!);
                feedback.Text = disabled ? StartupRegistration.DisabledInWindowsMessage : startup.Checked ? "Autostart är på för ditt Windows-konto." : "Autostart är av.";
                if (disabled) SyncStartup();
                if (startupBlocked is not null) startup.Enabled = false;
            }
            catch (InvalidOperationException e) { startup.Checked = false; startup.Enabled = false; feedback.Text = e.Message; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { feedback.Text = "Autostart kunde inte ändras. Försök igen eller kontrollera Windows-inställningarna."; }
        };
        body.Controls.Add(startup);
        if (startupBlocked is not null)
        {
            startup.AccessibleDescription = startupBlocked;
            body.Controls.Add(Ui.Text(startupBlocked, UiRole.Muted, ContentWidth, new(20, 4, 0, 0)));
        }
        body.Controls.Add(feedback);
        body.Controls.Add(Ui.Text($"Version {Version()} · Stänger du fönstret fortsätter ScreenPrompt i bakgrunden. Avsluta via ikonen vid klockan.",
            UiRole.Muted, ContentWidth, new(0, 26, 0, 0)));
        Controls.Add(body);
        body.SizeChanged += (_, _) => Constrain(body, Math.Clamp(body.ClientSize.Width - body.Padding.Horizontal - 8, 320, Ui.Scale(this, ContentWidth)));
        Palette.Apply(this, AppSettings.Load().Theme);
    }

    private static string Version()
    {
        var version = Application.ProductVersion;
        var build = version.IndexOf('+');
        return build < 0 ? version : version[..build];
    }

    private static FlowLayoutPanel Section(string title, string description, params UiButton[] buttons)
    {
        var section = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new(0, 18, 0, 0) };
        section.Controls.Add(Ui.Text(title, UiRole.Heading, margin: new(0, 0, 0, 4)));
        section.Controls.Add(Ui.Text(description, UiRole.Muted, ContentWidth, new(0, 0, 0, 10)));
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        foreach (var button in buttons) { button.MinimumSize = new(150, 0); row.Controls.Add(button); }
        section.Controls.Add(row);
        return section;
    }

    // Wrap text and button rows at the readable width instead of the window width.
    private static void Constrain(Control parent, int width)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is Label or FlowLayoutPanel) child.MaximumSize = new(width, 0);
            if (child is FlowLayoutPanel) Constrain(child, width);
        }
    }

    private void ImportImage()
    {
        using var picker = new OpenFileDialog { Filter = "Bilder|*.png;*.jpg;*.jpeg;*.bmp|Alla filer|*.*", Title = "Välj en bild att markera" };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var source = Image.FromFile(picker.FileName);
            if ((long)source.Width * source.Height > 80_000_000) { feedback.Text = "Bilden är för stor. Välj ett mindre utsnitt."; return; }
            new EditorForm(new AnnotationDocument(new Bitmap(source))).Show();
        }
        catch (Exception e) when (e is IOException or ArgumentException or OutOfMemoryException or ExternalException) { feedback.Text = "Bilden kunde inte öppnas. Prova en PNG- eller JPEG-bild."; }
    }
    private void CopyPrompt()
    {
        var text = TextDialog.Ask(this, "Kopiera prompttext", "Skriv eller klistra in texten. Du kan ändra den innan du kopierar.", "Kopiera");
        if (string.IsNullOrEmpty(text)) return;
        try { ClipboardService.CopyText(text); feedback.Text = "Texten är kopierad. Klistra in med Ctrl+V."; }
        catch (ExternalException) { feedback.Text = "Urklipp är upptaget. Försök kopiera igen."; }
    }
    private void CopyVideo()
    {
        using var picker = new OpenFileDialog { Filter = "Videofiler|*.mp4;*.webm;*.mov;*.mkv", Title = "Välj en befintlig videofil att kopiera" };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try { ClipboardService.CopyFile(picker.FileName); feedback.Text = "Videofilen är kopierad. Klistra in i ett program som tar emot videofiler. En tillfällig fil behålls för inklistringen."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException or ArgumentException) { feedback.Text = "Videofilen kunde inte kopieras. Välj MP4, WebM, MOV eller MKV och försök igen."; }
    }
    // Shows the current state without writing it back. Task Manager and the tray menu can change it while the window is open.
    private void SyncStartup()
    {
        syncingStartup = true;
        try { startup.Checked = StartupRegistration.IsEnabled(Environment.ProcessPath!); }
        finally { syncingStartup = false; }
        if (startup.Checked && feedback.Text == StartupRegistration.DisabledInWindowsMessage) feedback.Text = "";
    }
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        SyncStartup();
        var choice = AppSettings.Load().Theme;
        syncingTheme = true;
        try { theme.SelectedIndex = (int)choice; }
        finally { syncingTheme = false; }
        Palette.Apply(this, choice);
    }
}
