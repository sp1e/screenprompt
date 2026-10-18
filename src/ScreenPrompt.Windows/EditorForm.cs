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
    private readonly Label message = Ui.Role(new Label { AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Margin = new(0, 0, 12, 0) }, UiRole.Muted);
    private readonly List<ToolStripButton> toolButtons = [];
    private readonly ToolStripButton colorButton;
    private readonly UiComboBox themes = new() { Width = 130, AccessibleName = "Utseende: följ systemet, ljust eller mörkt" };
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
        canvas = Ui.Role(new AnnotationCanvas(document) { Dock = DockStyle.Fill }, UiRole.Stage);
        canvas.Initialize();
        canvas.Changed += UpdateStatus;
        Controls.Add(canvas);

        var toolbar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, Padding = new(10, 6, 10, 6), AutoSize = true, CanOverflow = true };
        var tools = new (AnnotationTool Tool, string Text)[] { (AnnotationTool.Pen, "1 Penna"), (AnnotationTool.Ellipse, "2 Ringa in"), (AnnotationTool.Rectangle, "3 Ruta"), (AnnotationTool.Arrow, "4 Pil"), (AnnotationTool.Text, "5 Text"), (AnnotationTool.Cover, "6 Täck över") };
        foreach (var (tool, text) in tools)
        {
            var button = new ToolStripButton(text) { Tag = tool, DisplayStyle = ToolStripItemDisplayStyle.Text, AccessibleName = text, Padding = new(6, 4, 6, 4) };
            button.Click += (_, _) => SelectTool(tool);
            toolButtons.Add(button);
            toolbar.Items.Add(button);
        }
        toolbar.Items.Add(new ToolStripSeparator());
        colorButton = MakeButton("Färg…", "Välj ritfärg", () =>
        {
            using var dialog = new ColorDialog { Color = canvas.StrokeColor, FullOpen = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) { canvas.StrokeColor = dialog.Color; UpdateSwatch(); }
        });
        colorButton.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
        UpdateSwatch();
        toolbar.Items.Add(colorButton);
        var widths = new UiComboBox { Width = 72, AccessibleName = "Linjebredd i pixlar" };
        widths.Items.AddRange(["2 px", "4 px", "8 px", "12 px"]);
        widths.SelectedIndex = 1;
        widths.SelectedIndexChanged += (_, _) => canvas.StrokeWidth = new[] { 2, 4, 8, 12 }[widths.SelectedIndex];
        toolbar.Items.Add(new ToolStripControlHost(widths) { Margin = new(4, 3, 4, 3) });
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add(MakeButton("Ångra", "Ångra (Ctrl+Z)", Undo));
        toolbar.Items.Add(MakeButton("Gör om", "Gör om (Ctrl+Y)", Redo));

        themes.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]);
        themes.SelectedIndex = (int)AppSettings.Load().Theme;
        themes.SelectedIndexChanged += (_, _) =>
        {
            if (syncingTheme) return;
            try { new AppSettings { Theme = (ThemeChoice)themes.SelectedIndex }.Save(); Palette.Apply(this, (ThemeChoice)themes.SelectedIndex); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowError("Temavalet kunde inte sparas."); }
        };
        toolbar.Items.Add(new ToolStripControlHost(themes) { Alignment = ToolStripItemAlignment.Right, Margin = new(4, 3, 0, 3) });

        var footer = Ui.Role(new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new(16, 10, 12, 10) }, UiRole.Surface);
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize));
        footer.Controls.Add(message, 0, 0);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var save = Ui.Button("Spara PNG…", SaveImage, ButtonRole.Quiet);
        save.AccessibleDescription = "Spara en bildfil, Ctrl+S";
        var copyFile = Ui.Button("Kopiera som PNG-fil", CopyFile);
        copyFile.AccessibleDescription = "För mottagare som tar emot filer i stället för bilder";
        var copy = Ui.Button("Kopiera bild", CopyImage, ButtonRole.Primary, "Ctrl+C");
        copy.Margin = Padding.Empty;
        actions.Controls.AddRange([save, copyFile, copy]);
        footer.Controls.Add(actions, 1, 0);
        Controls.Add(footer);
        Controls.Add(toolbar);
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
    private void UpdateStatus() => message.Text = $"{document.Source.Width} × {document.Source.Height} px · {document.Count} {(document.Count == 1 ? "markering" : "markeringar")} · Esc stänger";
    private void UpdateSwatch()
    {
        var previous = colorButton.Image;
        var swatch = new Bitmap(14, 14);
        using (var g = Graphics.FromImage(swatch))
        using (var fill = new SolidBrush(canvas.StrokeColor))
        using (var edge = new Pen(Color.FromArgb(110, 0, 0, 0)))
        {
            g.FillRectangle(fill, 0, 0, 13, 13);
            g.DrawRectangle(edge, 0, 0, 13, 13);
        }
        colorButton.Image = swatch;
        previous?.Dispose();
    }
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
        if (disposing) { document.Dispose(); colorButton.Image?.Dispose(); }
        base.Dispose(disposing);
    }
}
