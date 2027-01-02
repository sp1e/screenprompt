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
    private readonly WayBand band = new() { Quiet = true, Current = WayStop.Review, TabIndex = 0 };
    private readonly PromptAppearance appearance;
    private UiComboBox themes => appearance.List;
    private readonly PromptBar toolbar = new() { Dock = DockStyle.Top, TabIndex = 1 };
    private readonly UiStrip tools;
    private readonly Label[] dividers = [new() { AutoSize = false }, new() { AutoSize = false }];
    private readonly UiButton colorButton;
    private readonly UiStrip widths;
    private static readonly int[] Widths = [2, 4, 8, 12];
    // The eraser stands after the drawing tools, which have the order of AnnotationTool.
    private const int Eraser = (int)AnnotationTool.Cover + 1;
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
        appearance.ShowLabel = false;
        themes.Bare = true;
        tips.SetToolTip(themes, "Utseende");

        tools = new(StripStyle.Tools, new StripItem("Penna", UiIcon.Pen) { Hint = "1" }, new StripItem("Ringa in", UiIcon.Ellipse) { Hint = "2" }, new StripItem("Ruta", UiIcon.Rect) { Hint = "3" },
            new StripItem("Pil", UiIcon.Arrow) { Hint = "4" }, new StripItem("Text", UiIcon.Text) { Hint = "5" }, new StripItem("Täck över", UiIcon.Cover) { Hint = "6" },
            new StripItem("Sudda", UiIcon.Eraser) { Hint = "7" }) { Compact = true, AccessibleName = "Ritverktyg", TabIndex = 0 };
        colorButton = Tool("", "Välj ritfärg", ChooseColor, 1);
        colorButton.Swatch = canvas.StrokeColor;
        widths = new(StripStyle.Tools, new StripItem("Linjebredd 2 px", UiIcon.Line2), new StripItem("Linjebredd 4 px", UiIcon.Line4), new StripItem("Linjebredd 8 px", UiIcon.Line8), new StripItem("Linjebredd 12 px", UiIcon.Line12))
            { Compact = true, AccessibleName = "Linjebredd i pixlar", TabIndex = 2 };
        widths.SelectedIndex = Array.IndexOf(Widths, (int)canvas.StrokeWidth);
        undo = Tool("", "Ångra (Ctrl+Z)", Undo, 3, UiIcon.Undo);
        redo = Tool("", "Gör om (Ctrl+Y)", Redo, 4, UiIcon.Redo);
        toolbar.Controls.AddRange([tools, dividers[0], colorButton, widths, dividers[1], undo, redo]);

        var save = new UiButton { Text = "Spara…", AccessibleName = "Spara PNG…", AccessibleDescription = "Spara en bildfil, Ctrl+S", Role = ButtonRole.Quiet, Icon = UiIcon.Save, Sign = true };
        save.Click += (_, _) => SaveImage();
        var copyFile = new UiButton { Text = "Kopiera som fil", AccessibleName = "Kopiera som PNG-fil", AccessibleDescription = "För mottagare som tar emot filer i stället för bilder", Role = ButtonRole.Quiet, Icon = UiIcon.File, Sign = true };
        copyFile.Click += (_, _) => CopyFile();
        var copy = new UiButton { Text = "Kopiera bild", AccessibleName = "Kopiera bild", AccessibleDescription = "Kortkommando Ctrl+C", Role = ButtonRole.Primary, Icon = UiIcon.Copy, Sign = true };
        copy.Click += (_, _) => CopyImage();
        tips.SetToolTip(save, "Spara PNG (Ctrl+S)");
        tips.SetToolTip(copyFile, "Kopiera som PNG-fil");
        tips.SetToolTip(copy, "Kopiera bild (Ctrl+C)");
        footer = new(slim: true, save, copyFile, copy) { TabIndex = 3 };
        Controls.AddRange([canvas, footer, toolbar, band]);
        ConnectParts();
        SelectTool((int)AnnotationTool.Pen);
        UpdateStatus();
        SetSizes(new(1190, 760), new(640, 500));
        ApplyTheme(AppSettings.Load().Theme);
        Arrange();
        ActiveControl = canvas;
    }

    private UiButton Tool(string text, string accessible, Action action, int tab, UiIcon icon = UiIcon.None)
    {
        var button = new UiButton { Text = text, AccessibleName = accessible, Icon = icon, Role = ButtonRole.Quiet, AutoSize = false, TabIndex = tab, Padding = new(8, 4, 8, 4) };
        button.Click += (_, _) => action();
        tips.SetToolTip(button, accessible);
        return button;
    }

    private void ConnectParts()
    {
        tools.SelectedIndexChanged += (_, _) =>
        {
            var erasing = tools.SelectedIndex == Eraser;
            if (!erasing) canvas.Tool = (AnnotationTool)tools.SelectedIndex;
            if (canvas.Erasing == erasing) return; // An outcome stays in the footer when the tool changes.
            canvas.Erasing = erasing;
            UpdateStatus();
        };
        // After a click the keys belong to the picture. Arrow keys keep moving in the row.
        tools.MouseUp += (_, _) => canvas.Focus();
        widths.SelectedIndexChanged += (_, _) => canvas.StrokeWidth = Widths[widths.SelectedIndex];
        widths.MouseUp += (_, _) => canvas.Focus();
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
        foreach (var divider in dividers) divider.BackColor = ((IThemed)toolbar).Colors.Border;
    }

    private protected override void Arrange()
    {
        if (footer is null) return;
        toolbar.Height = S(48);
        toolbar.PerformLayout();
        footer.PerformLayout();
        canvas.Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }

    /// <summary>One tight group from the left, as in Lightshot: tools, color and line width, then undo and redo.</summary>
    private void ArrangeTools()
    {
        if (toolbar.Width <= 0 || redo is null) return;
        int high = S(36), y = (toolbar.Height - high) / 2, x = S(12);
        void Place(Control control, int width) { control.Bounds = new(x, y, width, high); x += width; }
        void Divide(Label line) { x += S(8); line.Bounds = new(x, y + S(6), S(1), high - S(12)); x += S(1) + S(8); }
        Place(tools, tools.NarrowWidth);
        Divide(dividers[0]);
        Place(colorButton, high);
        x += S(4);
        Place(widths, widths.NarrowWidth);
        Divide(dividers[1]);
        Place(undo, high);
        Place(redo, high);
    }

    private void ChooseColor()
    {
        using var dialog = new ColorDialog { Color = canvas.StrokeColor, FullOpen = true };
        if (dialog.ShowOutsideVideo(this) == DialogResult.OK) { canvas.StrokeColor = dialog.Color; colorButton.Swatch = dialog.Color; }
    }
    private void SelectTool(int index)
    {
        tools.SelectedIndex = index;
        canvas.Focus();
    }

    private void UpdateStatus()
    {
        message.Show(canvas.Erasing ? "Klicka på eller dra över det som ska bort." : $"{document.Source.Width} × {document.Source.Height} px{(ownerSaves && delivered is null ? ". Sparas när du stänger." : "")}");
        UpdateSteps();
        UpdateBand();
    }
    private void UpdateSteps()
    {
        bool back = document.CanUndo, forward = document.RedoCount > 0;
        // A dimmed button loses the focus, and the keys belong to the picture.
        if (undo.Focused && !back || redo.Focused && !forward) canvas.Focus();
        undo.Enabled = back;
        redo.Enabled = forward;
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
    // In the middle of a marking or a drag, the step to take back is the one that is going on.
    private void Undo() { if (canvas.CancelPending()) return; if (document.Undo()) MarkEdited(); canvas.Invalidate(); }
    private void Redo() { if (canvas.CancelPending()) return; if (document.Redo()) MarkEdited(); canvas.Invalidate(); }
    private void ShowError(string heading, string? explanation = null)
    {
        if (DiagnosticMode) message.Show(explanation is null ? heading + "." : $"{heading}. {explanation}", StatusKind.Error);
        else MessageForm.Tell(this, heading, explanation);
    }

    public void CopyImage()
    {
        try { using var rendered = document.Render(); ClipboardService.CopyImage(rendered); MarkDelivered("Kopierad", "Kopierad. Klistra in med Ctrl+V."); acceptedImage?.Invoke(rendered); }
        catch (Exception e) when (e is ExternalException or IOException or UnauthorizedAccessException) { ShowError("Bilden kunde inte kopieras", "Försök igen."); }
    }
    private void CopyFile()
    {
        try { using var rendered = document.Render(); ClipboardService.CopyImageFile(rendered); MarkDelivered("Kopierad som fil", "Fil kopierad. Klistra in med Ctrl+V."); acceptedImage?.Invoke(rendered); }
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
        // The picture that is handed over is the one on the screen, without what a drag was about to erase.
        if (keyData is (Keys.Control | Keys.C) or (Keys.Control | Keys.S)) canvas.CancelPending();
        if (keyData == (Keys.Control | Keys.C)) { CopyImage(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { SaveImage(); return true; }
        if (keyData == (Keys.Control | Keys.Z)) { Undo(); return true; }
        if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) { Redo(); return true; }
        if (keyData == Keys.Escape) { if (!canvas.CancelPending()) Close(); return true; }
        if (keyData >= Keys.D1 && keyData <= Keys.D1 + Eraser) { SelectTool(keyData - Keys.D1); return true; }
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
        // Every control is drawn again with a theme, so only a change is applied.
        if (((IThemed)toolbar).Colors != Palette.For(theme)) ApplyTheme(theme);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { document.Dispose(); tips.Dispose(); }
        base.Dispose(disposing);
    }
}
