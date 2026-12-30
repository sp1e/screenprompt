using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed class VideoReviewForm : Form
{
    private VideoProject project;
    private readonly WorkSession session;
    private readonly MediaEngine media = new();
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? previewCancellation;
    private CancellationTokenSource? operationCancellation;
    private Task previewTask = Task.CompletedTask;
    private Task operationTask = Task.CompletedTask;
    private readonly System.Windows.Forms.Timer seekDelay = new() { Interval = 220 };
    private readonly PreviewCanvas preview = Ui.Role(new PreviewCanvas { Dock = DockStyle.Fill, AccessibleName = "Videobild. Dra för att välja ett område att täcka över." }, UiRole.Stage);
    private readonly UiSlider seek = new() { Dock = DockStyle.Fill, Maximum = 100000, AccessibleName = "Sök i originalvideon" };
    private readonly NumericUpDown current = TimeControl("Bildrutans tid i originalvideon");
    private readonly NumericUpDown trimStart = TimeControl("Behåll från, sekunder i originalvideon");
    private readonly NumericUpDown trimEnd = TimeControl("Behåll till, sekunder i originalvideon");
    private readonly NumericUpDown rangeStart = TimeControl("Markerat intervall från, sekunder i originalvideon");
    private readonly NumericUpDown rangeEnd = TimeControl("Markerat intervall till, sekunder i originalvideon");
    private readonly NumericUpDown coverX = CoordinateControl("Övertäckning X");
    private readonly NumericUpDown coverY = CoordinateControl("Övertäckning Y");
    private readonly NumericUpDown coverWidth = CoordinateControl("Övertäckning bredd");
    private readonly NumericUpDown coverHeight = CoordinateControl("Övertäckning höjd");
    private readonly ListBox cuts = new() { Height = 76, IntegralHeight = false, AccessibleName = "Borttagna mittavsnitt" };
    private readonly ListBox covers = new() { Height = 76, IntegralHeight = false, AccessibleName = "Tidsatta övertäckningar" };
    private readonly ListBox bookmarks = new() { Height = 76, IntegralHeight = false, AccessibleName = "Manuellt markerade bilder under inspelningen" };
    private readonly CheckBox microphone = new() { Text = "Mikrofon i videoexporten", AutoSize = true };
    private readonly CheckBox systemAudio = new() { Text = "Datorljud i videoexporten", AutoSize = true };
    private readonly CheckBox transcribeMicrophone = new() { Text = "Mikrofon till transkribering", AutoSize = true };
    private readonly CheckBox transcribeSystem = new() { Text = "Datorljud till transkribering", AutoSize = true };
    private readonly ComboBox themes = new UiComboBox { Width = 140, AccessibleName = "Utseende: följ systemet, ljust eller mörkt", Margin = new(0, 6, 0, 0) };
    private readonly Label timing = Ui.Text("", UiRole.Muted, margin: new(4, 2, 0, 0));
    private readonly Label cutsEmpty = Ui.Text("Inga borttagna mittavsnitt. Markera ett intervall ovan och välj Ta bort markerat mittavsnitt.", UiRole.Muted, 320);
    private readonly Label coversEmpty = Ui.Text("Inga övertäckningar. Dra i videobilden och välj Lägg till svart övertäckning.", UiRole.Muted, 320);
    private readonly Label bookmarksEmpty = Ui.Text("Inga bilder markerades under inspelningen.", UiRole.Muted, 320);
    private readonly UiButton restoreCut;
    private readonly UiButton removeCover;
    private readonly UiButton openBookmark;
    private readonly Label rectangleStatus = Ui.Text("Dra i videobilden eller ange rektangelns pixlar.", UiRole.Muted, 320);
    private readonly Label message = Ui.Role(new Label { AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AccessibleName = "Status" }, UiRole.Muted);
    private readonly List<Control> actions = [];
    private readonly UiButton cancelOperation = new() { Text = "Avbryt jobb", Role = ButtonRole.Quiet, Enabled = false, Visible = false, AccessibleName = "Avbryt jobb" };
    private readonly Stack<string> undo = [];
    private readonly Stack<string> redo = [];
    private readonly List<FrameEditorSession> frameEditors = [];
    private readonly Dictionary<string, string> exportEncoders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Panel editPanel;
    private bool syncing;
    private bool busy;
    private bool dirty;
    private bool closing;
    private bool allowClose;
    private bool disposed;
    private string? savedProjectPath;
    private TaskCompletionSource<bool>? applicationExit;
    private string encoderNotice = "";
    private PromptReviewForm? promptReview;
    private int changeVersion;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    /// <summary>Verification answers the close question here; otherwise a dialog asks.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, DialogResult>? Ask { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;

    public VideoReviewForm(VideoProject project, WorkSession session)
    {
        this.project = project;
        this.session = session;
        dirty = true;
        Text = "ScreenPrompt · Granska och redigera video";
        ClientSize = new(1280, 880);
        MinimumSize = new(1020, 690);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new(12, 10, 12, 0) };
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        // Edit tools on the left, delivery on the right. A narrow window wraps the row instead of hiding buttons.
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new(0, 0, 0, 8) };
        var editTools = toolbar;
        editTools.Controls.Add(ActionButton("Ångra", () => { Undo(); return Task.CompletedTask; }, ButtonRole.Quiet, "Ångra, Ctrl+Z"));
        editTools.Controls.Add(ActionButton("Gör om", () => { Redo(); return Task.CompletedTask; }, ButtonRole.Quiet, "Gör om, Ctrl+Y"));
        editTools.Controls.Add(ActionButton("Bildruta till bildeditor", () => StartOperationAsync("Hämtar markerad bildruta…", OpenFrameAsync)));
        var delivery = toolbar;
        var firstDelivery = ActionButton("Transkript och prompt…", () => { OpenPrompt(); return Task.CompletedTask; });
        delivery.Controls.Add(firstDelivery);
        delivery.Controls.Add(ActionButton("Spela upp", () => StartOperationAsync("Förbereder uppspelning…", PlayVideoAsync), description: "Öppnar den redigerade videon i din videospelare"));
        delivery.Controls.Add(ActionButton("Spara projekt…", SaveProjectAsync, description: "Sparar originalmaterial och redigeringar, Ctrl+S"));
        delivery.Controls.Add(ActionButton("Spara video…", SaveVideoAsync));
        var copy = ActionButton("Kopiera video", () => StartOperationAsync("Renderar video för urklipp…", CopyVideoAsync), ButtonRole.Primary);
        copy.Hint = "Ctrl+C"; copy.AccessibleDescription = "Kortkommando Ctrl+C"; copy.Margin = new(0, 0, 0, 6);
        delivery.Controls.Add(copy);
        void AlignDelivery()
        {
            var used = toolbar.Controls.Cast<Control>().Sum(c => c.Width + c.Margin.Horizontal) - firstDelivery.Margin.Left;
            var spare = Math.Max(0, toolbar.ClientSize.Width - toolbar.Padding.Horizontal - used - 2);
            if (firstDelivery.Margin.Left != spare) firstDelivery.Margin = firstDelivery.Margin with { Left = spare };
        }
        toolbar.SizeChanged += (_, _) => AlignDelivery();
        cancelOperation.Click += (_, _) => operationCancellation?.Cancel();
        themes.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]);
        themes.SelectedIndex = (int)AppSettings.Load().Theme;
        themes.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || themes.SelectedIndex < 0) return;
            try { new AppSettings { Theme = (ThemeChoice)themes.SelectedIndex }.Save(); ApplyTheme(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowError("Temavalet kunde inte sparas."); }
        };
        root.Controls.Add(toolbar, 0, 0);

        var split = new SplitContainer { Size = new(1240, 640), Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2, Panel1MinSize = 420, Panel2MinSize = 360, SplitterWidth = 10 };
        split.SplitterDistance = 836;
        var imagePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        imagePanel.RowStyles.Add(new(SizeType.Percent, 100));
        imagePanel.RowStyles.Add(new(SizeType.AutoSize));
        imagePanel.Controls.Add(preview, 0, 0);
        var previewHelp = Ui.Text("Stillbild med dina redigeringar. Alla tider till höger gäller originalvideon. Spela upp öppnar den redigerade filen i din videospelare.", UiRole.Muted, 820, new(2, 8, 0, 0));
        imagePanel.Controls.Add(previewHelp, 0, 1);
        split.Panel1.Controls.Add(imagePanel);
        editPanel = Ui.Role(new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new(16, 12, 4, 12) }, UiRole.Surface);
        var options = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new(0, 0, 12, 8) };
        options.ColumnStyles.Add(new(SizeType.Percent, 100));
        void Add(Control control, int top = 3) { control.Margin = new(0, top, 0, 3); options.Controls.Add(control); }
        Add(Heading("Trimma början och slutet"), 0);
        Add(FieldGrid(("Behåll från", trimStart, null), ("Behåll till", trimEnd, null)));
        Add(Heading("Markerat tidsintervall"), 16);
        Add(FieldGrid(("Från", rangeStart, NowButton("Sätt från till bildrutans tid", () => rangeStart.Value = current.Value)),
            ("Till", rangeEnd, NowButton("Sätt till till bildrutans tid", () => rangeEnd.Value = current.Value))));
        Add(Ui.Text("Nu hämtar tiden från den aktuella bildrutan.", UiRole.Muted, 320));
        Add(InlineButton("Ta bort markerat mittavsnitt", AddCut));
        Add(ListFrame(cuts)); Add(cutsEmpty);
        Add(restoreCut = InlineButton("Återställ valt mittavsnitt", RemoveCut));
        Add(Heading("Täck över under markerat intervall"), 16);
        Add(rectangleStatus);
        Add(CoordinateRow("X", coverX, "Y", coverY));
        Add(CoordinateRow("Bredd", coverWidth, "Höjd", coverHeight));
        Add(InlineButton("Lägg till svart övertäckning", AddCover));
        Add(ListFrame(covers)); Add(coversEmpty);
        Add(removeCover = InlineButton("Ta bort vald övertäckning", RemoveCover));
        Add(Heading("Ljud"), 16);
        Add(microphone); Add(systemAudio);
        Add(Ui.Text("Separata ljudval kräver inspelade källfiler. Grundmixen följer inspelningens ljudreglage.", UiRole.Muted, 320));
        Add(transcribeMicrophone); Add(transcribeSystem);
        Add(Ui.Text("Transkript och prompt transkriberar valda källor och klipp lokalt. Ett befintligt transkript ändras först när du kör ett nytt jobb.", UiRole.Muted, 320));
        Add(Heading("Bilder markerade under inspelningen"), 16);
        Add(ListFrame(bookmarks)); Add(bookmarksEmpty);
        Add(openBookmark = InlineButton("Öppna markerad bild i bildeditorn", () =>
        {
            if (bookmarks.SelectedIndex >= 0 && bookmarks.SelectedIndex < this.project.Bookmarks.Count)
                SetPosition(this.project.Bookmarks[bookmarks.SelectedIndex]);
            _ = StartOperationAsync("Hämtar markerad bildruta…", OpenFrameAsync);
        }));
        // A list action stays disabled until a row is chosen; an empty list says how to fill it.
        foreach (var list in new[] { cuts, covers, bookmarks }) list.SelectedIndexChanged += (_, _) => UpdateListActions();
        Add(Ui.Text("Ett sparat projekt innehåller originalvideo och källjud för fortsatt redigering. Kopierad eller sparad video innehåller dina färdiga redigeringar.", UiRole.Muted, 320), 16);
        editPanel.Controls.Add(options);
        split.Panel2.Controls.Add(editPanel);
        root.Controls.Add(split, 0, 1);

        var timePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true };
        timePanel.ColumnStyles.Add(new(SizeType.Percent, 100));
        timePanel.ColumnStyles.Add(new(SizeType.AutoSize));
        timePanel.ColumnStyles.Add(new(SizeType.AutoSize));
        timePanel.Controls.Add(seek, 0, 0);
        timePanel.Controls.Add(Ui.Text("Originaltid, sekunder", UiRole.Muted, margin: new(8, 0, 6, 0)), 1, 0);
        timePanel.GetControlFromPosition(1, 0)!.Anchor = AnchorStyles.Left;
        timePanel.Controls.Add(current, 2, 0);
        timing.Dock = DockStyle.Fill;
        timePanel.Controls.Add(timing, 0, 1);
        timePanel.SetColumnSpan(timing, 3);
        root.Controls.Add(timePanel, 0, 2);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new(0, 4, 0, 6) };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize));
        footer.ColumnStyles.Add(new(SizeType.AutoSize));
        footer.ColumnStyles.Add(new(SizeType.AutoSize));
        footer.Controls.Add(message, 0, 0);
        footer.Controls.Add(cancelOperation, 1, 0);
        footer.Controls.Add(Ui.Text("Utseende", UiRole.Muted, margin: new(12, 10, 8, 0)), 2, 0);
        footer.Controls.Add(themes, 3, 0);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);

        foreach (var time in new[] { current, trimStart, trimEnd, rangeStart, rangeEnd })
            time.Maximum = (decimal)Math.Max(0, Math.Min(project.DurationSeconds, 86400));
        rangeEnd.Value = Clamp((decimal)project.TrimEnd, rangeEnd);
        coverX.Maximum = coverWidth.Maximum = Math.Max(1, project.Width);
        coverY.Maximum = coverHeight.Maximum = Math.Max(1, project.Height);
        preview.SelectionMade += rectangle =>
        {
            coverX.Value = rectangle.X; coverY.Value = rectangle.Y;
            coverWidth.Value = rectangle.Width; coverHeight.Value = rectangle.Height;
            rectangleStatus.Text = $"Valt område: {rectangle.Width} × {rectangle.Height} px vid {rectangle.X}, {rectangle.Y}.";
        };
        seek.ValueChanged += (_, _) => { if (!syncing) SetPosition(project.DurationSeconds * seek.Value / seek.Maximum); };
        current.ValueChanged += (_, _) => { if (!syncing) SetPosition((double)current.Value); };
        trimStart.ValueChanged += (_, _) => { if (!syncing) ApplyEdit(() => this.project.TrimStart = (double)trimStart.Value); };
        trimEnd.ValueChanged += (_, _) => { if (!syncing) ApplyEdit(() => this.project.TrimEnd = (double)trimEnd.Value); };
        microphone.CheckedChanged += (_, _) => { if (!syncing) ApplyEdit(() => this.project.IncludeMicrophone = microphone.Checked); };
        systemAudio.CheckedChanged += (_, _) => { if (!syncing) ApplyEdit(() => this.project.IncludeSystemAudio = systemAudio.Checked); };
        transcribeMicrophone.CheckedChanged += (_, _) => { if (!syncing) ApplyEdit(() => this.project.TranscribeMicrophone = transcribeMicrophone.Checked); };
        transcribeSystem.CheckedChanged += (_, _) => { if (!syncing) ApplyEdit(() => this.project.TranscribeSystemAudio = transcribeSystem.Checked); };
        bookmarks.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && bookmarks.SelectedIndex >= 0 && bookmarks.SelectedIndex < this.project.Bookmarks.Count)
                SetPosition(this.project.Bookmarks[bookmarks.SelectedIndex]);
        };
        seekDelay.Tick += (_, _) => { seekDelay.Stop(); BeginPreview(); };
        SyncControls();
        SetMessage("Granska videon. Ctrl+C kopierar den redigerade filen. Ctrl+S sparar projektet.");
        ApplyTheme();
    }

    private static NumericUpDown TimeControl(string name) => new SwedishNumericUpDown { DecimalPlaces = 3, Increment = 0.1m, Width = 94, Maximum = 86400, AccessibleName = name };
    private static NumericUpDown CoordinateControl(string name) => new() { Width = 82, Maximum = 32768, AccessibleName = name };
    private static Label Heading(string text) => Ui.Text(text, UiRole.Heading);
    // Label, value and an optional "Nu" button per row, so the fields line up instead of wrapping.
    private static TableLayoutPanel FieldGrid(params (string Label, Control Field, Control? Action)[] rows)
    {
        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Margin = Padding.Empty };
        for (var column = 0; column < 3; column++) grid.ColumnStyles.Add(new(SizeType.AutoSize));
        for (var row = 0; row < rows.Length; row++)
        {
            var (label, field, action) = rows[row];
            grid.Controls.Add(FieldLabel(label, 0), 0, row);
            field.Margin = new(0, 4, 6, 4);
            grid.Controls.Add(field, 1, row);
            if (action is not null) grid.Controls.Add(action, 2, row);
        }
        return grid;
    }
    private static FlowLayoutPanel CoordinateRow(string firstText, Control first, string secondText, Control second)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        row.Controls.Add(FieldLabel(firstText, 0));
        row.Controls.Add(first);
        row.Controls.Add(FieldLabel(secondText, 8));
        row.Controls.Add(second);
        return row;
    }
    private static Label FieldLabel(string text, int left) => Ui.Text(text, margin: new(left, 8, 10, 0));
    private UiButton ActionButton(string text, Func<Task> action, ButtonRole role = ButtonRole.Secondary, string? description = null)
    {
        var button = Ui.Button(text, () => { }, role);
        button.Padding = new(9, 6, 9, 6); button.Margin = new(0, 0, 2, 6);
        button.Click += async (_, _) => await action();
        if (description is not null) button.AccessibleDescription = description;
        actions.Add(button);
        return button;
    }
    private static UiButton InlineButton(string text, Action action, ButtonRole role = ButtonRole.Secondary)
    {
        var button = Ui.Button(text, action, role);
        button.Compact = true;
        return button;
    }
    private static UiButton NowButton(string accessibleName, Action action)
    {
        var button = Ui.Button("Nu", action);
        button.AccessibleName = accessibleName;
        button.Compact = true;
        button.Margin = new(0, 1, 0, 0);
        return button;
    }
    private static Panel ListFrame(ListBox list)
    {
        var frame = Ui.Framed(list, 2);
        frame.Dock = DockStyle.Top;
        frame.Height = list.Height + 6;
        return frame;
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!DiagnosticMode) SetPosition(project.TrimStart);
    }
    private void SyncControls()
    {
        syncing = true;
        try
        {
            trimStart.Value = Clamp((decimal)project.TrimStart, trimStart);
            trimEnd.Value = Clamp((decimal)project.TrimEnd, trimEnd);
            microphone.Checked = project.IncludeMicrophone;
            systemAudio.Checked = project.IncludeSystemAudio;
            transcribeMicrophone.Checked = project.TranscribeMicrophone;
            transcribeSystem.Checked = project.TranscribeSystemAudio;
            microphone.Enabled = project.AudioTracks.Any(track => track.Name == "microphone");
            systemAudio.Enabled = project.AudioTracks.Any(track => track.Name == "system");
            transcribeMicrophone.Enabled = microphone.Enabled;
            transcribeSystem.Enabled = systemAudio.Enabled;
            cuts.Items.Clear();
            foreach (var cut in project.Cuts) cuts.Items.Add($"{FormatTime(cut.Start)} – {FormatTime(cut.End)}");
            covers.Items.Clear();
            foreach (var cover in project.Redactions) covers.Items.Add($"{FormatTime(cover.Start)} – {FormatTime(cover.End)} · {cover.Width}×{cover.Height} px");
            bookmarks.Items.Clear();
            foreach (var bookmark in project.Bookmarks) bookmarks.Items.Add(FormatTime(bookmark));
        }
        finally { syncing = false; }
        UpdateListActions();
        preview.SourceSize = new(project.Width, project.Height);
        timing.Text = $"Original: {FormatTime(project.DurationSeconds)}  ·  {project.Width} × {project.Height} px  ·  Export: {FormatTime(EditedDuration())}  ·  {project.Cuts.Count} borttagna mittavsnitt, {project.Redactions.Count} övertäckningar";
        Text = $"ScreenPrompt · Granska och redigera video{(dirty ? " *" : "")}";
    }
    private static decimal Clamp(decimal value, NumericUpDown control) => Math.Clamp(value, control.Minimum, control.Maximum);
    // Comma before milliseconds, as in the time fields (SwedishNumericUpDown), whatever the Windows region.
    private static string FormatTime(double value)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, value));
        var minutes = time.ToString(@"mm\:ss\,fff");
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{minutes}" : minutes;
    }
    private void UpdateListActions()
    {
        restoreCut.Enabled = cuts.SelectedIndex >= 0;
        removeCover.Enabled = covers.SelectedIndex >= 0;
        openBookmark.Enabled = bookmarks.SelectedIndex >= 0;
        cutsEmpty.Visible = cuts.Items.Count == 0;
        coversEmpty.Visible = covers.Items.Count == 0;
        bookmarksEmpty.Visible = bookmarks.Items.Count == 0;
    }
    private double EditedDuration()
    {
        var start = Math.Clamp(project.TrimStart, 0, project.DurationSeconds);
        var end = Math.Clamp(project.TrimEnd, start, project.DurationSeconds);
        double removed = 0, previousEnd = start;
        foreach (var cut in project.Cuts.OrderBy(x => x.Start))
        {
            var cutStart = Math.Max(previousEnd, Math.Max(start, cut.Start));
            var cutEnd = Math.Min(end, cut.End);
            if (cutEnd <= cutStart) continue;
            removed += cutEnd - cutStart;
            previousEnd = cutEnd;
        }
        return Math.Max(0, end - start - removed);
    }
    private void SetPosition(double value)
    {
        if (busy || closing) return;
        var seconds = Math.Clamp(value, 0, Math.Max(0, project.DurationSeconds - 0.001));
        syncing = true;
        try
        {
            current.Value = Clamp((decimal)seconds, current);
            seek.Value = project.DurationSeconds > 0 ? Math.Clamp((int)Math.Round(seconds / project.DurationSeconds * seek.Maximum), 0, seek.Maximum) : 0;
        }
        finally { syncing = false; }
        QueuePreview();
    }
    private void QueuePreview()
    {
        if (DiagnosticMode || disposed || closing || busy) return;
        previewCancellation?.Cancel();
        seekDelay.Stop(); seekDelay.Start();
    }
    private void BeginPreview()
    {
        if (disposed || closing || busy) return;
        previewCancellation?.Cancel();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        previewCancellation = cancellation;
        var previous = previewTask;
        previewTask = LoadPreviewAsync(previous, (double)current.Value, cancellation);
    }
    private async Task LoadPreviewAsync(Task previous, double seconds, CancellationTokenSource cancellation)
    {
        var path = Path.Combine(session.DirectoryPath, $"preview-{Guid.NewGuid():N}.png");
        try
        {
            // Chaining cancelled seeks keeps at most one decoder process active.
            await Settled(previous);
            cancellation.Token.ThrowIfCancellationRequested();
            if (Timeline.SourceToOutput(project, seconds) is null)
            {
                preview.ClearImage();
                SetMessage("Den här tidpunkten är bortklippt. Sök till en del som finns kvar i exporten.");
                return;
            }
            await media.ExtractFrameAsync(project, seconds, path, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            using var file = new Bitmap(stream);
            var bitmap = new Bitmap(file);
            if (disposed || closing || cancellation.IsCancellationRequested) { bitmap.Dispose(); return; }
            preview.SetImage(bitmap);
            SetMessage($"Bildruta vid {FormatTime(seconds)}. Dra en rektangel för en ny övertäckning.");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (ExpectedFailure.IsImage(e))
        {
            if (!disposed && !closing && !cancellation.IsCancellationRequested)
            {
                preview.ClearImage();
                SetMessage("Bildrutan kunde inte visas. Kontrollera videofilen och att medieverktyget finns tillgängligt.");
            }
        }
        finally
        {
            TryDeletePreview(path);
            if (ReferenceEquals(previewCancellation, cancellation)) previewCancellation = null;
            cancellation.Dispose();
        }
    }
    // A failed job has already been reported. It must not fail the next job or stop the window from closing.
    private static async Task Settled(Task task) =>
        await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
    private void ApplyEdit(Action edit)
    {
        if (busy || syncing || closing) return;
        var previous = JsonSerializer.Serialize(project);
        var workspace = project.Prompt;
        var images = project.SelectedImagePaths;
        edit();
        try { _ = Timeline.KeepRanges(project); }
        catch (ArgumentException)
        {
            project = JsonSerializer.Deserialize<VideoProject>(previous)!;
            project.Prompt = workspace; project.SelectedImagePaths = images;
            SyncControls();
            ShowError("Redigeringen lämnar inget giltigt videoavsnitt. Behåll minst en del och kontrollera tiderna.");
            return;
        }
        undo.Push(previous);
        if (undo.Count > 40)
        {
            var recent = undo.Take(40).Reverse().ToArray();
            undo.Clear(); foreach (var snapshot in recent) undo.Push(snapshot);
        }
        redo.Clear();
        MarkDirty();
        SyncControls();
        promptReview?.RefreshSources();
        QueuePreview();
    }
    private void Undo()
    {
        if (busy || undo.Count == 0) return;
        redo.Push(JsonSerializer.Serialize(project));
        var selectedImages = project.SelectedImagePaths;
        var workspace = project.Prompt;
        project = JsonSerializer.Deserialize<VideoProject>(undo.Pop()) ?? throw new InvalidOperationException("Projektet kunde inte återställas.");
        project.SelectedImagePaths = selectedImages; project.Prompt = workspace;
        MarkDirty(); SyncControls(); promptReview?.RefreshSources(); QueuePreview();
    }
    private void Redo()
    {
        if (busy || redo.Count == 0) return;
        undo.Push(JsonSerializer.Serialize(project));
        var selectedImages = project.SelectedImagePaths;
        var workspace = project.Prompt;
        project = JsonSerializer.Deserialize<VideoProject>(redo.Pop()) ?? throw new InvalidOperationException("Projektet kunde inte återställas.");
        project.SelectedImagePaths = selectedImages; project.Prompt = workspace;
        MarkDirty(); SyncControls(); promptReview?.RefreshSources(); QueuePreview();
    }
    private bool ValidRange(out double start, out double end)
    {
        start = (double)rangeStart.Value; end = (double)rangeEnd.Value;
        if (end > start && start >= 0 && end <= project.DurationSeconds) return true;
        ShowError("Välj ett tidsintervall där Till är större än Från och ligger inom originalvideon.");
        return false;
    }
    private void AddCut()
    {
        if (ValidRange(out var start, out var end)) ApplyEdit(() => project.Cuts.Add(new(start, end)));
    }
    private void RemoveCut()
    {
        var index = cuts.SelectedIndex;
        if (index >= 0) ApplyEdit(() => project.Cuts.RemoveAt(index));
    }
    private void AddCover()
    {
        if (!ValidRange(out var start, out var end)) return;
        var x = (int)coverX.Value; var y = (int)coverY.Value;
        var width = (int)coverWidth.Value; var height = (int)coverHeight.Value;
        if (width <= 0 || height <= 0 || x + width > project.Width || y + height > project.Height)
        {
            ShowError("Välj en rektangel med bredd och höjd inom videobilden."); return;
        }
        ApplyEdit(() => project.Redactions.Add(new(start, end, x, y, width, height)));
    }
    private void RemoveCover()
    {
        var index = covers.SelectedIndex;
        if (index >= 0) ApplyEdit(() => project.Redactions.RemoveAt(index));
    }
    private async Task StartOperationAsync(string text, Func<CancellationToken, Task> operation)
    {
        if (busy || closing || disposed) return;
        seekDelay.Stop(); previewCancellation?.Cancel();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operationCancellation = cancellation;
        SetBusy(true); SetMessage(text);
        operationTask = RunOperationAsync(operation, cancellation);
        await operationTask;
    }
    private async Task RunOperationAsync(Func<CancellationToken, Task> operation, CancellationTokenSource cancellation)
    {
        try { await Settled(previewTask); cancellation.Token.ThrowIfCancellationRequested(); await operation(cancellation.Token); }
        catch (OperationCanceledException) { if (!disposed) SetMessage("Jobbet avbröts. Dina redigeringar finns kvar."); }
        catch (Exception e) when (ExpectedFailure.IsImage(e))
        {
            if (!disposed && !closing) ShowError("Jobbet kunde inte slutföras. Kontrollera ledigt utrymme, filerna och medieverktyget. Dina redigeringar finns kvar.");
        }
        finally
        {
            if (ReferenceEquals(operationCancellation, cancellation)) operationCancellation = null;
            cancellation.Dispose();
            if (!disposed) { SetBusy(false); if (!closing) QueuePreview(); }
        }
    }
    private void SetBusy(bool value)
    {
        busy = value;
        foreach (var action in actions) action.Enabled = !value;
        editPanel.Enabled = seek.Enabled = current.Enabled = preview.Enabled = !value;
        cancelOperation.Enabled = cancelOperation.Visible = value;
        UseWaitCursor = value;
    }
    private async Task<string> EnsureExportAsync(CancellationToken token)
    {
        if (project.TrimEnd <= project.TrimStart || EditedDuration() <= 0)
            throw new InvalidOperationException("Ingen video återstår efter klippen.");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(project))));
        var path = Path.Combine(session.DirectoryPath, $"edited-{fingerprint}.mp4");
        if (!File.Exists(path))
        {
            await media.ExportAsync(project, path, token);
            exportEncoders[path] = media.LastEncoder ?? "okänd";
        }
        token.ThrowIfCancellationRequested();
        encoderNotice = EncoderStatus(path);
        return path;
    }
    private string EncoderStatus(string path)
    {
        if (!exportEncoders.TryGetValue(path, out var encoder)) return "Tidigare renderad export.";
        return encoder.StartsWith("libx264", StringComparison.OrdinalIgnoreCase)
            ? $"CPU-kodning: {encoder}. Exporten kan använda mer CPU."
            : $"Videokodare: {encoder}.";
    }
    private async Task CopyVideoAsync(CancellationToken token)
    {
        var path = await EnsureExportAsync(token);
        token.ThrowIfCancellationRequested();
        ClipboardService.CopyFile(path);
        SetMessage("Videofilen är kopierad och finns kvar efter stängning.");
    }
    private async Task PlayVideoAsync(CancellationToken token)
    {
        var path = await EnsureExportAsync(token);
        token.ThrowIfCancellationRequested();
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        SetMessage("Den redigerade videon öppnades i din videospelare.");
    }
    private async Task OpenFrameAsync(CancellationToken token)
    {
        var path = Path.Combine(session.DirectoryPath, $"frame-{Guid.NewGuid():N}.png");
        bool retained = false;
        try
        {
            await media.ExtractFrameAsync(project, (double)current.Value, path, token);
            token.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            using var file = new Bitmap(stream);
            var document = new AnnotationDocument(new Bitmap(file));
            var editor = new EditorForm(document, ownerSaves: true) { DiagnosticMode = DiagnosticMode };
            var frame = new FrameEditorSession(editor, document, path);
            frameEditors.Add(frame);
            project.SelectedImagePaths.Add(path); MarkDirty(); retained = true;
            promptReview?.RefreshImages();
            editor.Edited += () =>
            {
                var firstChange = !dirty;
                MarkDirty();
                if (firstChange) SyncControls();
            };
            editor.FormClosing += (_, e) =>
            {
                // When the review closes, OnFormClosing saves the markings and asks before it is approved.
                if (e.Cancel || allowClose || (e.CloseReason == CloseReason.FormOwnerClosing && !DiagnosticMode)) return;
                try
                {
                    PersistFrameEditor(frame);
                }
                catch (Exception error) when (ExpectedFailure.IsImage(error))
                {
                    e.Cancel = true;
                    ShowError("Bildens markeringar kunde inte sparas i arbetsprojektet. Försök igen eller kopiera bilden innan du stänger.");
                }
            };
            editor.FormClosed += (_, _) => frameEditors.Remove(frame);
            editor.Show(this);
            SetMessage("Bildrutan är öppen i bildeditorn. Ctrl+C där kopierar bilden med dina markeringar.");
        }
        finally { if (!retained) TryDeletePreview(path); }
    }
    private async Task SaveVideoAsync()
    {
        if (busy || closing) return;
        using var dialog = new SaveFileDialog { Filter = "MP4-video|*.mp4", FileName = $"ScreenPrompt-{DateTime.Now:yyyyMMdd-HHmmss}.mp4", InitialDirectory = AppPaths.Root };
        if (dialog.ShowDialog(this) == DialogResult.OK) await SaveVideoToAsync(dialog.FileName);
    }
    private async Task SaveVideoToAsync(string destinationPath)
    {
        if (IsProjectMedia(destinationPath))
        {
            ShowError("Filen ingår i projektet och kan inte ersättas. Välj ett annat namn för den redigerade videon.");
            return;
        }
        await StartOperationAsync("Renderar och sparar redigerad video…", async token =>
        {
            var export = await EnsureExportAsync(token);
            token.ThrowIfCancellationRequested();
            var temporary = destinationPath + $".{Guid.NewGuid():N}.tmp";
            try
            {
                await using (var source = new FileStream(export, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true))
                await using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                    await source.CopyToAsync(destination, token);
                token.ThrowIfCancellationRequested();
                File.Move(temporary, destinationPath, true);
            }
            finally { TryDeletePreview(temporary); }
            SetMessage("Den redigerade videon är sparad.");
        });
    }
    private bool IsProjectMedia(string path)
    {
        var target = Path.GetFullPath(path);
        return new[] { project.SourcePath }.Concat(project.AudioTracks.Select(track => track.Path))
            .Concat(project.Overlays.Select(overlay => overlay.ImagePath)).Concat(project.SelectedImagePaths)
            .Any(source => string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase));
    }
    private async Task SaveProjectAsync()
    {
        if (busy || closing) return;
        var destination = ChooseProjectPath();
        if (destination is null) return;
        await StartOperationAsync("Sparar redigerbart projekt…", async token => await SaveProjectToAsync(destination, token));
    }
    private string? ChooseProjectPath()
    {
        using var dialog = new SaveFileDialog { Filter = "ScreenPrompt-projekt|*.screenprompt", FileName = savedProjectPath is null ? $"ScreenPrompt-{DateTime.Now:yyyyMMdd-HHmmss}.screenprompt" : Path.GetFileName(savedProjectPath), InitialDirectory = savedProjectPath is null ? AppPaths.Root : Path.GetDirectoryName(savedProjectPath), Title = "Spara projekt med originalvideo och separata ljudkällor" };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }
    private async Task SaveProjectToAsync(string path, CancellationToken token)
    {
        SaveOpenImages();
        var savedVersion = changeVersion;
        await ProjectStore.SaveAsync(project, path, token);
        token.ThrowIfCancellationRequested();
        savedProjectPath = path; dirty = changeVersion != savedVersion; SyncControls();
        SetMessage("Projektet är sparat med originalmaterial och redigeringar. Exportera video när du vill dela enbart slutresultatet.");
    }
    // The prompt, the project and the close question read image files, so markings in open editors go to disk first.
    private void SaveOpenImages()
    {
        foreach (var frame in frameEditors.ToArray())
            if (!frame.Editor.IsDisposed) PersistFrameEditor(frame);
    }
    private void PersistFrameEditor(FrameEditorSession frame)
    {
        if (frame.SavedVersion == frame.Editor.Version) return;
        using var rendered = frame.Document.Render();
        var flattenedPath = Path.Combine(session.DirectoryPath, $"annotated-{Guid.NewGuid():N}.png");
        rendered.Save(flattenedPath, System.Drawing.Imaging.ImageFormat.Png);
        var index = project.SelectedImagePaths.IndexOf(frame.Path);
        if (index >= 0) project.SelectedImagePaths[index] = flattenedPath;
        var promptIndex = project.Prompt.SelectedImagePaths.IndexOf(frame.Path);
        if (promptIndex >= 0) project.Prompt.SelectedImagePaths[promptIndex] = flattenedPath;
        frame.Path = flattenedPath; frame.SavedVersion = frame.Editor.Version;
        MarkDirty(); SyncControls(); promptReview?.RefreshImages();
    }

    private void MarkDirty() { dirty = true; changeVersion++; }

    public void OpenPrompt(bool transcribeAfterStop = false)
    {
        if (closing || disposed || busy) return;
        try { SaveOpenImages(); }
        catch (Exception e) when (ExpectedFailure.IsImage(e))
        {
            ShowError("Bildens markeringar kunde inte sparas i arbetsprojektet. Kontrollera ledigt utrymme och försök igen.");
            return;
        }
        if (promptReview is null || promptReview.IsDisposed)
        {
            promptReview = new PromptReviewForm(() => project, session.DirectoryPath, saveOpenImages: SaveOpenImages) { DiagnosticMode = DiagnosticMode };
            promptReview.Changed += (_, _) => { MarkDirty(); SyncControls(); };
            promptReview.FormClosed += (_, _) => promptReview = null;
            promptReview.Show(this);
        }
        else { promptReview.RefreshImages(); promptReview.Show(); promptReview.Activate(); }
        if (transcribeAfterStop && !DiagnosticMode && project.Prompt.AutoTranscribe && project.AudioTracks.Count > 0)
            _ = promptReview.StartDefaultTranscriptionAsync();
    }
    public void MarkSaved(string path) { savedProjectPath = path; dirty = false; SyncControls(); }
    internal Task<bool> CloseForApplicationExitAsync()
    {
        if (disposed || IsDisposed) return Task.FromResult(true);
        if (applicationExit is { Task.IsCompleted: false }) return applicationExit.Task;
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        applicationExit = pending;
        if (!closing) Close();
        return pending.Task;
    }
    internal async Task WaitForPreviewAsync()
    {
        bool pending = seekDelay.Enabled;
        seekDelay.Stop();
        if (pending || (previewTask.IsCompleted && !preview.HasImage)) BeginPreview();
        await previewTask;
    }
    private void RejectApplicationExit()
    {
        applicationExit?.TrySetResult(false);
        applicationExit = null;
    }
    private void CancelClosing()
    {
        allowClose = false; closing = false; RejectApplicationExit();
        if (!disposed) { SetBusy(false); QueuePreview(); }
    }
    private void SetMessage(string text) { if (!disposed) message.Text = encoderNotice.Length == 0 ? text : $"{text}  ·  {encoderNotice}"; }
    private void ShowError(string text)
    {
        if (DiagnosticMode) SetMessage(text);
        else MessageBox.Show(this, text, "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
    private void ApplyTheme()
    {
        var theme = AppSettings.Load().Theme;
        syncing = true;
        try { themes.SelectedIndex = (int)theme; }
        finally { syncing = false; }
        Palette.Apply(this, theme);
        preview.Invalidate();
    }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); ApplyTheme(); }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // NumericUpDown's edit field and ordinary text boxes keep their native copy/undo behavior.
        bool editingText = ContainsFocusedTextEditor(this);
        if (keyData == (Keys.Control | Keys.C) && !editingText) { _ = StartOperationAsync("Renderar video för urklipp…", CopyVideoAsync); return true; }
        if (keyData == (Keys.Control | Keys.S)) { _ = SaveProjectAsync(); return true; }
        if (keyData == (Keys.Control | Keys.Z) && !editingText) { Undo(); return true; }
        if ((keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) && !editingText) { Redo(); return true; }
        if (keyData == Keys.Escape && busy) { operationCancellation?.Cancel(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    private static bool ContainsFocusedTextEditor(Control root)
    {
        foreach (Control control in root.Controls)
        {
            if (control.Focused && control is TextBoxBase) return true;
            if (control.ContainsFocus && ContainsFocusedTextEditor(control)) return true;
        }
        return false;
    }
    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (allowClose || (DiagnosticMode && promptReview is null))
        {
            base.OnFormClosing(e);
            if (e.Cancel) CancelClosing();
            else lifetime.Cancel();
            return;
        }
        e.Cancel = true;
        if (closing) return;
        closing = true;
        string? failure = null;
        try
        {
            seekDelay.Stop(); previewCancellation?.Cancel(); operationCancellation?.Cancel();
            if (promptReview is not null) await promptReview.CloseForParentAsync();
            await Settled(operationTask); await Settled(previewTask);
            if (disposed) return;
            try { SaveOpenImages(); }
            catch (Exception error) when (ExpectedFailure.IsImage(error)) { MarkDirty(); /* The question below remains: Yes tries again and reports, No discards. */ }
            // Image editors stay open while the project is written, so new markings bring the question back.
            while (dirty && !DiagnosticMode)
            {
                const string question = "Vill du spara ett redigerbart projekt innan du stänger? Projektet innehåller originalvideo och källjud. En redan kopierad videofil påverkas inte.";
                var answer = Ask?.Invoke(question) ?? MessageBox.Show(this, question, "Osparade redigeringar", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel) return;
                if (answer == DialogResult.No) break;
                var destination = ChooseProjectPath();
                if (destination is null) return;
                SetBusy(true); SetMessage("Sparar projekt innan stängning…");
                await SaveProjectToAsync(destination, lifetime.Token);
                if (disposed) return;
            }
            allowClose = true;
            BeginInvoke((Action)Close);
        }
        catch (Exception error) when (ExpectedFailure.IsImage(error))
        {
            failure = "Projektet kunde inte sparas. Granskningen är kvar så att du kan välja en annan plats eller kasta ändringarna.";
        }
        // Every way out without an approved close unlocks the window again, also an unexpected error.
        finally { if (!allowClose) CancelClosing(); }
        if (failure is not null && !disposed) ShowError(failure);
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        applicationExit?.TrySetResult(true);
    }
    private static void TryDeletePreview(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Own temporary media is eligible for session cache cleanup. */ }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            applicationExit?.TrySetResult(true);
            lifetime.Cancel(); previewCancellation?.Cancel(); operationCancellation?.Cancel();
            seekDelay.Dispose();
            promptReview?.Dispose(); promptReview = null;
            preview.ClearImage();
            session.Dispose();
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class PreviewCanvas : Control
    {
        private Bitmap? bitmap;
        private Point? dragStart;
        private Point dragEnd;
        public event Action<Rectangle>? SelectionMade;
        public bool HasImage => bitmap is not null;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Size SourceSize { get; set; }
        public PreviewCanvas() { DoubleBuffered = true; ResizeRedraw = true; TabStop = true; }
        public void SetImage(Bitmap image) { var previous = bitmap; bitmap = image; previous?.Dispose(); Invalidate(); }
        public void ClearImage() { bitmap?.Dispose(); bitmap = null; Invalidate(); }
        private RectangleF Fit()
        {
            if (SourceSize.Width <= 0 || SourceSize.Height <= 0) return RectangleF.Empty;
            var scale = Math.Min((float)ClientSize.Width / SourceSize.Width, (float)ClientSize.Height / SourceSize.Height);
            return new((ClientSize.Width - SourceSize.Width * scale) / 2, (ClientSize.Height - SourceSize.Height * scale) / 2, SourceSize.Width * scale, SourceSize.Height * scale);
        }
        private Point ToSource(Point point)
        {
            var fit = Fit();
            return fit.Width <= 0 ? Point.Empty : new(Math.Clamp((int)Math.Round((point.X - fit.X) * SourceSize.Width / fit.Width), 0, SourceSize.Width), Math.Clamp((int)Math.Round((point.Y - fit.Y) * SourceSize.Height / fit.Height), 0, SourceSize.Height));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var fit = Fit();
            if (bitmap is not null) e.Graphics.DrawImage(bitmap, fit);
            else TextRenderer.DrawText(e.Graphics, "Sök till en bildruta för att granska videon", Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            if (dragStart is { } start)
            {
                using var pen = new Pen(Color.OrangeRed, 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                e.Graphics.DrawRectangle(pen, Math.Min(start.X, dragEnd.X), Math.Min(start.Y, dragEnd.Y), Math.Abs(start.X - dragEnd.X), Math.Abs(start.Y - dragEnd.Y));
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || bitmap is null || !Fit().Contains(e.Location)) return;
            Focus(); dragStart = e.Location; dragEnd = e.Location; Capture = true;
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragStart is not null) { dragEnd = e.Location; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || dragStart is not { } first) return;
            var start = ToSource(first); var end = ToSource(e.Location);
            dragStart = null; Capture = false; Invalidate();
            var rectangle = Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
            if (rectangle.Width > 0 && rectangle.Height > 0) SelectionMade?.Invoke(rectangle);
        }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { dragStart = null; Invalidate(); } }
        protected override void Dispose(bool disposing) { if (disposing) { bitmap?.Dispose(); bitmap = null; } base.Dispose(disposing); }
    }

    private sealed class FrameEditorSession(EditorForm editor, AnnotationDocument document, string path)
    {
        public EditorForm Editor { get; } = editor;
        public AnnotationDocument Document { get; } = document;
        public string Path { get; set; } = path;
        public int SavedVersion { get; set; } = editor.Version;
    }
}
