using System.Runtime.InteropServices;

namespace ScreenPrompt;

public sealed class HomeForm : Form
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private readonly Font headingFont = new("Segoe UI", 27, FontStyle.Bold);
    private readonly Font subtitleFont = new("Segoe UI", 14);
    private readonly ComboBox theme = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, AccessibleName = "Välj systemtema, ljust eller mörkt tema" };
    private bool syncingTheme;
    private readonly Label feedback = new() { AutoSize = true, MaximumSize = new(740, 0), Margin = new(0, 14, 0, 8), AccessibleName = "Status" };

    public HomeForm(Action capture, string hotkeyStatus, Action? record = null, Action? openVideo = null, Action? openProject = null)
    {
        Text = "ScreenPrompt";
        ClientSize = new(840, 740);
        MinimumSize = new(700, 620);
        StartPosition = FormStartPosition.CenterScreen;
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(30) };
        body.Controls.Add(new Label { Text = "ScreenPrompt", AutoSize = true, Font = headingFont, Margin = new(0, 0, 0, 4) });
        body.Controls.Add(new Label { Text = "Visa vad du menar.", AutoSize = true, Font = subtitleFont, Margin = new(0, 0, 0, 20) });
        body.Controls.Add(Paragraph("Ta en skärmbild, markera det viktiga och kopiera bilden direkt till din prompt. Du behöver inte spara först."));

        var actions = new FlowLayoutPanel { AutoSize = true, MaximumSize = new(740, 0), Margin = new(0, 12, 0, 12), WrapContents = true };
        actions.Controls.Add(Button("Ny skärmbild", capture));
        actions.Controls.Add(Button("Öppna bild…", ImportImage));
        actions.Controls.Add(Button("Kopiera prompttext…", CopyPrompt));
        actions.Controls.Add(Button("Kopiera videofil…", CopyVideo));
        body.Controls.Add(actions);
        var videoActions = new FlowLayoutPanel { AutoSize = true, MaximumSize = new(740, 0), Margin = new(0, 0, 0, 10), WrapContents = true };
        videoActions.Controls.Add(Button("Spela in video…", record ?? (() => { })));
        videoActions.Controls.Add(Button("Öppna video…", openVideo ?? (() => { })));
        videoActions.Controls.Add(Button("Öppna projekt…", openProject ?? (() => { })));
        body.Controls.Add(videoActions);
        body.Controls.Add(Paragraph(hotkeyStatus));
        body.Controls.Add(Paragraph("I bildeditorn: penna, inringning, ruta, pil, text och täckning. Ctrl+C kopierar den färdiga bilden. Ctrl+Z ångrar."));

        var themeRow = new FlowLayoutPanel { AutoSize = true, Margin = new(0, 20, 0, 10) };
        themeRow.Controls.Add(new Label { Text = "Utseende", AutoSize = true, Padding = new(0, 7, 12, 0) });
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

        var startup = new CheckBox { Text = "Starta med Windows i bakgrunden", AutoSize = true, Margin = new(0, 4, 0, 8), AccessibleName = "Starta med Windows" };
        startup.Checked = StartupRegistration.IsEnabled(Environment.ProcessPath!);
        startup.CheckedChanged += (_, _) =>
        {
            try { StartupRegistration.SetEnabled(Environment.ProcessPath!, startup.Checked); feedback.Text = startup.Checked ? "Autostart är aktiverad för ditt Windows-konto." : "Autostart är avaktiverad."; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { feedback.Text = "Autostart kunde inte ändras. Försök igen eller kontrollera Windows-inställningarna."; }
        };
        body.Controls.Add(startup);
        body.Controls.Add(feedback);
        body.Controls.Add(Paragraph("Windows 0.3 · Spela in och redigera, transkribera lokalt efter stopp och granska en separat prompt med dina valda bilder. Ctrl+Alt+Shift+R startar eller stoppar. Öppna Transkript och prompt i videogranskningen."));
        body.Controls.Add(Paragraph("Stäng fönstret för att fortsätta i bakgrunden. Avsluta programmet via ikonen vid klockan."));
        Controls.Add(body);
        body.SizeChanged += (_, _) =>
        {
            var width = Math.Max(350, body.ClientSize.Width - body.Padding.Horizontal - 24);
            foreach (var label in body.Controls.OfType<Label>()) label.MaximumSize = new(width, 0);
            actions.MaximumSize = new(width, 0);
            videoActions.MaximumSize = new(width, 0);
        };
        Palette.Apply(this, AppSettings.Load().Theme);
    }

    private static Label Paragraph(string text) => new() { Text = text, AutoSize = true, MaximumSize = new(740, 0), Margin = new(0, 0, 0, 12) };
    private static Button Button(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new(162, 45), Padding = new(10, 6, 10, 6), Margin = new(0, 0, 10, 10), AccessibleName = text };
        button.Click += (_, _) => action();
        return button;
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
        var text = TextDialog.Ask(this, "Granska prompttext", "Skriv eller klistra in din text. Transkribering och promptförslag kommer i en senare etapp.");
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
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        var choice = AppSettings.Load().Theme;
        syncingTheme = true;
        try { theme.SelectedIndex = (int)choice; }
        finally { syncingTheme = false; }
        Palette.Apply(this, choice);
    }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { headingFont.Dispose(); subtitleFont.Dispose(); }
    }
}
