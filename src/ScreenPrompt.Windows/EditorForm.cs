using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ScreenPrompt;

/// <summary>Drawing on a picture: a screenshot from the tray, or a frame from the video review.</summary>
public sealed class EditorForm : PromptScaledForm
{
    /// <summary>Verification answers the close question here; otherwise a message window asks. Yes closes.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, DialogResult>? Ask { get; set; }
    /// <summary>True while closing would lose markings that have not been copied or saved.</summary>
    public bool HasUnsavedChanges => !ownerSaves && Version != savedVersion && document.Count > 0;
    /// <summary>Counts every change to the markings, so that an owner knows which state it last saved.</summary>
    internal int Version { get; private set; }
    internal event Action? Edited;
    /// <summary>The user chose Spela in in the band. The stop is dimmed when nobody listens before the window is shown.</summary>
    public event EventHandler? RecordRequested;
    /// <summary>The user chose Lämna över in the band. Without a listener the picture is copied.</summary>
    public event EventHandler? HandOverRequested;
    private int savedVersion;
    private string? delivered;
    private readonly bool ownerSaves;
    private readonly AnnotationDocument document;
    private readonly AnnotationCanvas canvas;
    private readonly WayBand band = new() { Current = WayStop.Review, TabIndex = 0 };
    private readonly PromptAppearance appearance;
    private UiComboBox themes => appearance.List;
    private readonly PromptBar toolbar = new() { Dock = DockStyle.Top, TabIndex = 1 };
    private readonly UiStrip tools;
    private readonly Label divider = new() { AutoSize = false };
    private readonly UiButton colorButton;
    private readonly UiComboBox widths = new() { AccessibleName = "Linjebredd i pixlar", TabIndex = 2 };
    private readonly UiButton undo;
    private readonly UiButton redo;
    private readonly PromptToolTip tips = new();
    private readonly PromptFooter footer;
    private PromptStatus message => footer.Status;
    private bool syncingTheme;
    private readonly Action<Bitmap>? acceptedImage;

    /// <param name="ownerSaves">The owner saves the markings when the editor closes, so the editor does not ask.</param>
    public EditorForm(AnnotationDocument document, Action<Bitmap>? acceptedImage = null, bool ownerSaves = false)
    {
        this.ownerSaves = ownerSaves;
        this.acceptedImage = acceptedImage;
        this.document = document;
        Text = "ScreenPrompt · Granska skärmbild";
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        canvas = Ui.Role(new AnnotationCanvas(document) { Dock = DockStyle.Fill, TabIndex = 2 }, UiRole.Stage);
        canvas.Initialize();
        canvas.Changed += MarkEdited;
        appearance = new(AppSettings.Load().Theme);
        band.Trailing = appearance;
        appearance.OnBand(true);

        tools = new(StripStyle.Tools, new StripItem("Penna", UiIcon.Pen) { Hint = "1" }, new StripItem("Ringa in", UiIcon.Ellipse) { Hint = "2" }, new StripItem("Ruta", UiIcon.Rect) { Hint = "3" },
            new StripItem("Pil", UiIcon.Arrow) { Hint = "4" }, new StripItem("Text", UiIcon.Text) { Hint = "5" }, new StripItem("Täck över", UiIcon.Cover) { Hint = "6" }) { AccessibleName = "Ritverktyg", TabIndex = 0 };
        colorButton = Tool("Färg…", "Välj ritfärg", ChooseColor, 1);
        colorButton.Swatch = canvas.StrokeColor;
        widths.Items.AddRange(["2 px", "4 px", "8 px", "12 px"]);
        widths.SelectedIndex = 1;
        undo = Tool("", "Ångra (Ctrl+Z)", Undo, 3, UiIcon.Undo);
        redo = Tool("", "Gör om (Ctrl+Y)", Redo, 4, UiIcon.Redo);
        toolbar.Controls.AddRange([tools, divider, colorButton, widths, undo, redo]);

        var save = new UiButton { Text = "Spara PNG…", AccessibleName = "Spara PNG…", AccessibleDescription = "Spara en bildfil, Ctrl+S", Role = ButtonRole.Quiet, Icon = UiIcon.Save, Hint = "Ctrl+S" };
        save.Click += (_, _) => SaveImage();
        var copyFile = new UiButton { Text = "Kopiera som PNG-fil", AccessibleName = "Kopiera som PNG-fil", AccessibleDescription = "För mottagare som tar emot filer i stället för bilder", Icon = UiIcon.File };
        copyFile.Click += (_, _) => CopyFile();
        var copy = new UiButton { Text = "Kopiera bild", AccessibleName = "Kopiera bild", AccessibleDescription = "Kortkommando Ctrl+C", Role = ButtonRole.Primary, Icon = UiIcon.Copy, Hint = "Ctrl+C" };
        copy.Click += (_, _) => CopyImage();
        footer = new(save, copyFile, copy) { TabIndex = 3 };
        Controls.AddRange([canvas, footer, toolbar, band]);
        ConnectParts();
        SelectTool(AnnotationTool.Pen);
        UpdateStatus();
        SetSizes(new(1190, 760), new(640, 500));
        ApplyTheme(AppSettings.Load().Theme);
        Arrange();
        ActiveControl = canvas;
    }

    private UiButton Tool(string text, string accessible, Action action, int tab, UiIcon icon = UiIcon.None)
    {
        var button = new UiButton { Text = text, AccessibleName = accessible, Icon = icon, Role = icon == UiIcon.None ? ButtonRole.Secondary : ButtonRole.Quiet, AutoSize = false, TabIndex = tab, Padding = new(13, 4, 13, 4) };
        button.Click += (_, _) => action();
        tips.SetToolTip(button, accessible);
        return button;
    }

    private void ConnectParts()
    {
        tools.SelectedIndexChanged += (_, _) => canvas.Tool = (AnnotationTool)tools.SelectedIndex;
        // After a click the keys belong to the picture. Arrow keys keep moving in the row.
        tools.MouseUp += (_, _) => canvas.Focus();
        widths.SelectedIndexChanged += (_, _) => canvas.StrokeWidth = new[] { 2, 4, 8, 12 }[widths.SelectedIndex];
        themes.SelectedIndexChanged += (_, _) =>
        {
            if (syncingTheme) return;
            try { new AppSettings { Theme = (ThemeChoice)themes.SelectedIndex }.Save(); ApplyTheme((ThemeChoice)themes.SelectedIndex); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowError("Temavalet kunde inte sparas"); }
        };
        band.StopSelected += (_, e) =>
        {
            if (e.Stop == WayStop.Record) RecordRequested?.Invoke(this, EventArgs.Empty);
            else if (HandOverRequested is { } handOver) handOver(this, EventArgs.Empty);
            else CopyImage();
        };
        toolbar.Layout += (_, _) => ArrangeTools();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        band.SetStopEnabled(WayStop.Record, RecordRequested is not null);
    }

    private void ApplyTheme(ThemeChoice theme)
    {
        Palette.Apply(this, theme);
        divider.BackColor = ((IThemed)toolbar).Colors.Border;
    }

    private protected override void Arrange()
    {
        if (footer is null) return;
        toolbar.Height = S(61);
        appearance.ShowLabel = ClientSize.Width >= S(900);
        toolbar.PerformLayout();
        footer.PerformLayout();
        canvas.Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }

    private void ArrangeTools()
    {
        if (toolbar.Width <= 0 || redo is null) return;
        int gap = S(4), high = S(44), y = S(8);
        var side = S(16);
        int swatch = S(112), width = S(92), after = S(6) * 2 + S(1) + swatch + gap + width + S(12) + high * 2 + gap;
        if (tools.NarrowWidth + after > toolbar.Width - side * 2) side = S(8);
        var room = toolbar.Width - side * 2 - after;
        tools.Bounds = new(side, y, Math.Max(tools.NarrowWidth, Math.Min(tools.GetPreferredSize(Size.Empty).Width, room)), high);
        var x = side + tools.UsedWidth + S(6);
        divider.Bounds = new(x, y + S(4), S(1), high - S(8));
        x += S(1) + S(6);
        colorButton.Bounds = new(x, y, swatch, high);
        x += swatch + gap;
        widths.Bounds = new(x, y, width, high);
        redo.Bounds = new(toolbar.Width - side - high, y, high, high);
        undo.Bounds = new(redo.Left - gap - high, y, high, high);
    }

    private void ChooseColor()
    {
        using var dialog = new ColorDialog { Color = canvas.StrokeColor, FullOpen = true };
        if (dialog.ShowOutsideVideo(this) == DialogResult.OK) { canvas.StrokeColor = dialog.Color; colorButton.Swatch = dialog.Color; }
    }
    private void SelectTool(AnnotationTool tool)
    {
        canvas.Tool = tool;
        tools.SelectedIndex = (int)tool;
        canvas.Focus();
    }

    private void UpdateStatus()
    {
        message.Show($"{document.Source.Width} × {document.Source.Height} px · {document.Count} {(document.Count == 1 ? "markering" : "markeringar")} · Esc stänger");
        UpdateBand();
    }
    private void UpdateBand()
    {
        band.SetStatus(WayStop.Record, ownerSaves ? "Bildruta ur videon" : "Skärmbild tagen");
        band.SetStatus(WayStop.Review, PromptWords.Marks(document.Count));
        band.SetStatus(WayStop.HandOver, delivered ?? (ownerSaves ? "Sparas när du stänger" : "Inte kopierad"));
        band.SetPassed(WayStop.HandOver, delivered is null ? null : true);
    }
    private void MarkDelivered(string word, string text) { savedVersion = Version; delivered = word; message.Show(text, StatusKind.Done); UpdateBand(); }

    private void MarkEdited() { Version++; delivered = null; UpdateStatus(); Edited?.Invoke(); }
    private void Undo() { if (document.Undo()) MarkEdited(); canvas.Invalidate(); }
    private void Redo() { if (document.Redo()) MarkEdited(); canvas.Invalidate(); }
    private void ShowError(string heading, string? explanation = null)
    {
        if (DiagnosticMode) message.Show(explanation is null ? heading + "." : $"{heading}. {explanation}", StatusKind.Error);
        else MessageForm.Tell(this, heading, explanation);
    }

    public void CopyImage()
    {
        try { using var rendered = document.Render(); ClipboardService.CopyImage(rendered); MarkDelivered("Kopierad", "Bilden är kopierad med dina markeringar. Klistra in med Ctrl+V."); acceptedImage?.Invoke(rendered); }
        catch (Exception e) when (e is ExternalException or IOException or UnauthorizedAccessException) { ShowError("Bilden kunde inte kopieras", "Försök igen."); }
    }
    private void CopyFile()
    {
        try { using var rendered = document.Render(); ClipboardService.CopyImageFile(rendered); MarkDelivered("Kopierad som fil", "PNG-filen är redo att klistras in. Du behöver inte spara projektet."); acceptedImage?.Invoke(rendered); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException) { ShowError("Bilden kunde inte kopieras som fil", "Kontrollera utrymme och försök igen."); }
    }
    private void SaveImage()
    {
        try { Directory.CreateDirectory(AppPaths.Root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowError("Appens exportmapp kunde inte öppnas"); return; }
        using var dialog = new SaveFileDialog { Filter = "PNG-bild|*.png", FileName = $"ScreenPrompt-{DateTime.Now:yyyyMMdd-HHmmss}.png", InitialDirectory = AppPaths.Root };
        if (dialog.ShowOutsideVideo(this) == DialogResult.OK) SaveImageTo(dialog.FileName);
    }
    private void SaveImageTo(string path)
    {
        try { using var image = document.Render(); image.Save(path, ImageFormat.Png); MarkDelivered("Sparad", "Bilden är sparad."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException) { ShowError("Bilden kunde inte sparas på den valda platsen"); }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.C)) { CopyImage(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { SaveImage(); return true; }
        if (keyData == (Keys.Control | Keys.Z)) { Undo(); return true; }
        if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) { Redo(); return true; }
        if (keyData == Keys.Escape) { if (!canvas.CancelPending()) Close(); return true; }
        if (keyData >= Keys.D1 && keyData <= Keys.D6) { SelectTool((AnnotationTool)(keyData - Keys.D1)); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!e.Cancel && HasUnsavedChanges && !DiagnosticMode)
        {
            const string question = "Stänga utan att kopiera eller spara bilden?", explanation = "Bilden med dina markeringar är inte kopierad eller sparad.";
            Activate(); // Several editors can be open; show which picture the question is about.
            var answer = Ask?.Invoke(question + " " + explanation) ?? MessageForm.Ask(this, new MessageText(question, explanation) { Title = "Osparade markeringar" },
                new("Fortsätt redigera", DialogResult.No), new MessageChoice("Stäng utan att spara", DialogResult.Yes, ButtonRole.Danger));
            if (answer != DialogResult.Yes) e.Cancel = true;
        }
        base.OnFormClosing(e);
    }
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        var theme = AppSettings.Load().Theme;
        syncingTheme = true;
        try { themes.SelectedIndex = (int)theme; }
        finally { syncingTheme = false; }
        ApplyTheme(theme);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { document.Dispose(); tips.Dispose(); }
        base.Dispose(disposing);
    }
}
