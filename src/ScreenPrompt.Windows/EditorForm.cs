using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ScreenPrompt;

public sealed class EditorForm : Form
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private readonly AnnotationDocument document;
    private readonly AnnotationCanvas canvas;
    private readonly StatusStrip status = new();
    private readonly ToolStripStatusLabel message = new();
    private readonly List<ToolStripButton> toolButtons = [];
    private readonly ToolStripComboBox themes = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 115, AccessibleName = "Ljust eller mörkt tema" };
    private bool syncingTheme;
    private readonly Action<Bitmap>? acceptedImage;

    public EditorForm(AnnotationDocument document, Action<Bitmap>? acceptedImage = null)
    {
        this.acceptedImage = acceptedImage;
        this.document = document;
        Text = "ScreenPrompt · Granska skärmbild";
        ClientSize = new(1160, 760);
        MinimumSize = new(860, 500);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        canvas = new(document) { Dock = DockStyle.Fill };
        canvas.Initialize();
        canvas.Changed += UpdateStatus;
        Controls.Add(canvas);

        var toolbar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, Padding = new(8), AutoSize = true, CanOverflow = true };
        var tools = new (AnnotationTool Tool, string Text)[] { (AnnotationTool.Pen, "1 Penna"), (AnnotationTool.Ellipse, "2 Ringa in"), (AnnotationTool.Rectangle, "3 Ruta"), (AnnotationTool.Arrow, "4 Pil"), (AnnotationTool.Text, "5 Text"), (AnnotationTool.Cover, "6 Täck över") };
        foreach (var (tool, text) in tools)
        {
            var button = new ToolStripButton(text) { Tag = tool, DisplayStyle = ToolStripItemDisplayStyle.Text, AccessibleName = text };
            button.Click += (_, _) => SelectTool(tool);
            toolButtons.Add(button);
            toolbar.Items.Add(button);
        }
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add(MakeButton("Färg…", "Välj ritfärg", () =>
        {
            using var dialog = new ColorDialog { Color = canvas.StrokeColor, FullOpen = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) canvas.StrokeColor = dialog.Color;
        }));
        var widths = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 72, AccessibleName = "Linjebredd i pixlar" };
        // Inherit the toolbar font instead of allocating a deferred native HFONT per editor.
        widths.ComboBox.ResetFont();
        widths.Items.AddRange(["2 px", "4 px", "8 px", "12 px"]);
        widths.SelectedIndex = 1;
        widths.SelectedIndexChanged += (_, _) => canvas.StrokeWidth = new[] { 2, 4, 8, 12 }[widths.SelectedIndex];
        toolbar.Items.Add(widths);
        toolbar.Items.Add(MakeButton("Ångra", "Ångra (Ctrl+Z)", Undo));
        toolbar.Items.Add(MakeButton("Gör om", "Gör om (Ctrl+Y)", Redo));

        var actions = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, Padding = new(8), CanOverflow = true };
        actions.Items.Add(MakeButton("Kopiera bild  Ctrl+C", "Kopiera den färdiga bilden", CopyImage));
        actions.Items.Add(MakeButton("Kopiera som PNG-fil", "Kopiera PNG-fil för mottagare som använder filurklipp", CopyFile));
        actions.Items.Add(MakeButton("Spara PNG…", "Spara en bildfil (Ctrl+S)", SaveImage));
        actions.Items.Add(new ToolStripSeparator());
        themes.ComboBox.ResetFont();
        themes.Items.AddRange(["Systemtema", "Ljust tema", "Mörkt tema"]);
        themes.SelectedIndex = (int)AppSettings.Load().Theme;
        themes.SelectedIndexChanged += (_, _) =>
        {
            if (syncingTheme) return;
            try { new AppSettings { Theme = (ThemeChoice)themes.SelectedIndex }.Save(); Palette.Apply(this, (ThemeChoice)themes.SelectedIndex); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowError("Temavalet kunde inte sparas."); }
        };
        actions.Items.Add(themes);
        status.Items.Add(message);
        Controls.Add(status);
        Controls.Add(toolbar);
        Controls.Add(actions);
        SelectTool(AnnotationTool.Pen);
        UpdateStatus();
        Palette.Apply(this, AppSettings.Load().Theme);
    }

    private static ToolStripButton MakeButton(string text, string accessible, Action action)
    {
        var button = new ToolStripButton(text) { ToolTipText = accessible, AccessibleName = accessible, DisplayStyle = ToolStripItemDisplayStyle.Text };
        button.Click += (_, _) => action();
        return button;
    }
    private void SelectTool(AnnotationTool tool)
    {
        canvas.Tool = tool;
        foreach (var button in toolButtons) button.Checked = (AnnotationTool)button.Tag! == tool;
        canvas.Focus();
    }
    private void UpdateStatus() => message.Text = $"{document.Source.Width} × {document.Source.Height} px  ·  {document.Count} markeringar  ·  Ctrl+C kopierar  ·  Esc stänger";
    private void Undo() { document.Undo(); canvas.Invalidate(); UpdateStatus(); }
    private void Redo() { document.Redo(); canvas.Invalidate(); UpdateStatus(); }
    private void ShowError(string text) => MessageBox.Show(this, text, "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public void CopyImage()
    {
        try { using var rendered = document.Render(); ClipboardService.CopyImage(rendered); acceptedImage?.Invoke(rendered); message.Text = "Bilden är kopierad med dina markeringar. Klistra in med Ctrl+V."; }
        catch (Exception e) when (e is ExternalException or IOException or UnauthorizedAccessException) { ShowError("Bilden kunde inte kopieras. Försök igen."); }
    }
    private void CopyFile()
    {
        try { using var rendered = document.Render(); ClipboardService.CopyImageFile(rendered); acceptedImage?.Invoke(rendered); message.Text = "PNG-filen är redo att klistras in. Du behöver inte spara projektet."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException) { ShowError("Bilden kunde inte kopieras som fil. Kontrollera utrymme och försök igen."); }
    }
    private void SaveImage()
    {
        try { Directory.CreateDirectory(AppPaths.Root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowError("Appens exportmapp kunde inte öppnas."); return; }
        using var dialog = new SaveFileDialog { Filter = "PNG-bild|*.png", FileName = $"ScreenPrompt-{DateTime.Now:yyyyMMdd-HHmmss}.png", InitialDirectory = AppPaths.Root };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { using var image = document.Render(); image.Save(dialog.FileName, ImageFormat.Png); message.Text = "Bilden är sparad."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException) { ShowError("Bilden kunde inte sparas på den valda platsen."); }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.C)) { CopyImage(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { SaveImage(); return true; }
        if (keyData == (Keys.Control | Keys.Z)) { Undo(); return true; }
        if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) { Redo(); return true; }
        if (keyData == Keys.Escape) { Close(); return true; }
        if (keyData >= Keys.D1 && keyData <= Keys.D6) { SelectTool((AnnotationTool)(keyData - Keys.D1)); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        var theme = AppSettings.Load().Theme;
        syncingTheme = true;
        try { themes.SelectedIndex = (int)theme; }
        finally { syncingTheme = false; }
        Palette.Apply(this, theme);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) document.Dispose();
        base.Dispose(disposing);
    }
}
