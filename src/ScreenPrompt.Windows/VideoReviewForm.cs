using System.ComponentModel;
using ScreenPrompt.Media;

namespace ScreenPrompt;

/// <summary>Reviews and edits one video. This file holds the state, the controls and the theme. Layout places the controls, Editing changes the project,
/// Jobs renders, saves and opens frames, and Closing guards unsaved work.</summary>
public sealed partial class VideoReviewForm : Form
{
    private const string StartText = "Granska videon. Ctrl+C kopierar den redigerade filen. Ctrl+S sparar projektet.";

    private readonly EditedProject edited;
    private VideoProject Project => edited.Current;
    private readonly WorkSession session;
    private readonly MediaEngine media = new();
    private readonly EditedVideo editedVideo;
    private readonly CancellationTokenSource lifetime = new();
    private readonly System.Windows.Forms.Timer seekDelay = new() { Interval = 220 };

    private readonly WayBand band = new() { Dock = DockStyle.None, Quiet = true, Inset = 20, Current = WayStop.Review };
    private readonly ReviewPreview preview = new();
    private readonly TimelineView timeline = new() { AccessibleName = "Tidslinje i originalvideons tid" };
    private readonly UiStrip tabs = new(StripStyle.Tabs, new("Klipp", UiIcon.Scissors), new("Täck över", UiIcon.Cover), new("Ljud", UiIcon.Speaker), new("Exportera", UiIcon.Download)) { AccessibleName = "Verktyg" };
    private readonly NumericUpDown current = TimeControl("Bildrutans tid i originalvideon");
    private readonly NumericUpDown trimStart = TimeControl("Behåll från, sekunder i originalvideon");
    private readonly NumericUpDown trimEnd = TimeControl("Behåll till, sekunder i originalvideon");
    private readonly NumericUpDown rangeStart = TimeControl("Markerat intervall från, sekunder i originalvideon");
    private readonly NumericUpDown rangeEnd = TimeControl("Markerat intervall till, sekunder i originalvideon");
    private readonly NumericUpDown coverX = CoordinateControl("Övertäckning X");
    private readonly NumericUpDown coverY = CoordinateControl("Övertäckning Y");
    private readonly NumericUpDown coverWidth = CoordinateControl("Övertäckning bredd");
    private readonly NumericUpDown coverHeight = CoordinateControl("Övertäckning höjd");
    private readonly ListBox cuts = new UiList { AccessibleName = "Borttagna mittavsnitt" };
    private readonly ListBox covers = new UiList { AccessibleName = "Tidsatta övertäckningar" };
    private readonly ListBox bookmarks = new UiList { Thumbnails = true, AccessibleName = "Manuellt markerade bilder under inspelningen" };
    private readonly CheckBox microphone = new UiCheckBox { Text = "Mikrofon i videoexporten", AutoSize = false };
    private readonly CheckBox systemAudio = new UiCheckBox { Text = "Datorljud i videoexporten", AutoSize = false };
    private readonly CheckBox transcribeMicrophone = new UiCheckBox { Text = "Mikrofon till transkribering", AutoSize = false };
    private readonly CheckBox transcribeSystem = new UiCheckBox { Text = "Datorljud till transkribering", AutoSize = false };
    private readonly UiComboBox themes = ThemeList(bare: true);
    private readonly UiComboBox narrowThemes = ThemeList();
    private readonly ReviewLabel timing = new("", TextStep.Small14, UiRole.Muted) { AccessibleRole = AccessibleRole.StaticText };
    private readonly Label cutsEmpty = Empty("Inga borttagna mittavsnitt. Markera ett intervall och välj Ta bort markerat mittavsnitt.");
    private readonly Label coversEmpty = Empty("Inga övertäckningar. Dra i videobilden och välj Lägg till svart övertäckning.");
    private readonly Label bookmarksEmpty = Empty("Inga bilder markerades under inspelningen.");
    private const string DrawRectangle = "Dra i videobilden eller ange rektangelns pixlar.";
    private readonly ReviewLabel rectangleStatus = new(DrawRectangle, TextStep.Small14, UiRole.Muted);
    private readonly UiStatus message = new() { AutoSize = false, Soft = true };
    private readonly ToolTip tips = new();
    private readonly UiButton restoreCut;
    private readonly UiButton removeCover;
    private readonly UiButton openBookmark;
    private readonly UiButton undoButton;
    private readonly UiButton redoButton;
    private readonly UiButton cancelOperation = new() { Text = "Avbryt jobb", Role = ButtonRole.Strong, Icon = UiIcon.Close, Hint = "Esc", Sign = true, Enabled = false, Visible = false, AutoSize = false, AccessibleName = "Avbryt jobb" };
    private readonly List<Control> actions = [];
    private readonly ReviewPanel editPanel = new(ReviewPanel.Shape.Tabs) { AccessibleRole = AccessibleRole.PropertyPage };

    private bool syncing;
    private bool busy;
    private bool closing;
    private bool allowClose;
    private bool disposed;
    private PromptReviewForm? promptReview;
    private Action? recordRequested;
    private Control? returnFocus;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    /// <summary>Verification answers the close question here; otherwise a dialog asks.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, DialogResult>? Ask { get; set; }
    /// <summary>What the stop Spela in does. The stop is disabled until the owner of the recording sets this.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action? RecordRequested { get => recordRequested; set { recordRequested = value; UpdateBand(); } }
    protected override bool ShowWithoutActivation => DiagnosticMode;

    public VideoReviewForm(VideoProject project, WorkSession session)
    {
        edited = new(project);
        this.session = session;
        editedVideo = new(media, session.DirectoryPath);
        capturedImages = project.SelectedImagePaths.Count;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        undoButton = ActionButton("Ångra", () => { Undo(); return Task.CompletedTask; }, ButtonRole.Quiet, UiIcon.Undo, "Ångra, Ctrl+Z");
        redoButton = ActionButton("Gör om", () => { Redo(); return Task.CompletedTask; }, ButtonRole.Quiet, UiIcon.Redo, "Gör om, Ctrl+Y");
        restoreCut = InlineButton("Återställ valt mittavsnitt", RemoveCut, UiIcon.Undo);
        removeCover = InlineButton("Ta bort vald övertäckning", RemoveCover, UiIcon.Trash);
        openBookmark = InlineButton("Öppna markerad bild i bildeditorn", OpenBookmark, UiIcon.Image, compact: false);
        BuildLayout();
        ConnectFields();
        ConnectTimeline();
        picturesMissingCover = MissingCovers().Length;
        edited.Changed += ShowChange;
        SyncControls();
        SetMessage(StartText);
        SetWindowSize();
        ApplyTheme();
    }

    private static NumericUpDown TimeControl(string name) => new SwedishNumericUpDown { DecimalPlaces = 3, Increment = 0.1m, Maximum = 86400, AccessibleName = name };
    private static NumericUpDown CoordinateControl(string name) => new() { Maximum = 32768, AccessibleName = name };
    private static ReviewLabel Empty(string text) => new(text, TextStep.Small14, UiRole.Muted) { Boxed = true };
    private static UiComboBox ThemeList(bool bare = false)
    {
        var list = new UiComboBox { AccessibleName = "Utseende: följ systemet, ljust eller mörkt", Margin = Padding.Empty, Bare = bare };
        list.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]);
        return list;
    }
    private UiButton ActionButton(string text, Func<Task> action, ButtonRole role = ButtonRole.Secondary, UiIcon icon = UiIcon.None, string? description = null)
    {
        var button = new UiButton { Text = text, AccessibleName = text, Role = role, Icon = icon, AutoSize = false };
        button.Click += async (_, _) => await action();
        if (description is not null) button.AccessibleDescription = description;
        actions.Add(button);
        return button;
    }
    private static UiButton InlineButton(string text, Action action, UiIcon icon, ButtonRole role = ButtonRole.Secondary, bool compact = true)
    {
        var button = Ui.Button(text, action, role);
        button.Icon = icon; button.Compact = compact; button.AutoSize = false;
        return button;
    }

    private void ConnectFields()
    {
        foreach (var time in new[] { current, trimStart, trimEnd, rangeStart, rangeEnd })
            time.Maximum = (decimal)Math.Max(0, Math.Min(Project.DurationSeconds, 86400));
        rangeEnd.Value = Clamp((decimal)Project.TrimEnd, rangeEnd);
        coverX.Maximum = coverWidth.Maximum = Math.Max(1, Project.Width);
        coverY.Maximum = coverHeight.Maximum = Math.Max(1, Project.Height);
        preview.SelectionMade += TakeRectangle;
        current.ValueChanged += (_, _) => { if (!syncing) SetPosition((double)current.Value); };
        trimStart.ValueChanged += (_, _) => { if (!syncing) ApplyEdit(video => video.TrimStart = (double)trimStart.Value); };
        trimEnd.ValueChanged += (_, _) => { if (!syncing) ApplyEdit(video => video.TrimEnd = (double)trimEnd.Value); };
        microphone.CheckedChanged += (_, _) => { if (!syncing) ApplyEdit(video => video.IncludeMicrophone = microphone.Checked); };
        systemAudio.CheckedChanged += (_, _) => { if (!syncing) ApplyEdit(video => video.IncludeSystemAudio = systemAudio.Checked); };
        transcribeMicrophone.CheckedChanged += (_, _) => { if (!syncing) ApplyEdit(video => video.TranscribeMicrophone = transcribeMicrophone.Checked); };
        transcribeSystem.CheckedChanged += (_, _) => { if (!syncing) ApplyEdit(video => video.TranscribeSystemAudio = transcribeSystem.Checked); };
        cancelOperation.Click += (_, _) => operationCancellation?.Cancel();
        seekDelay.Tick += (_, _) => { seekDelay.Stop(); BeginPreview(); };
        foreach (var list in new[] { themes, narrowThemes }) list.SelectedIndexChanged += (_, _) => ChooseTheme(list.SelectedIndex);
        band.StopSelected += (_, e) =>
        {
            if (e.Stop == WayStop.HandOver) OpenPrompt();
            else if (e.Stop == WayStop.Record && !busy && !closing) recordRequested?.Invoke();
        };
    }

    private void SyncControls()
    {
        syncing = true;
        try
        {
            trimStart.Value = Clamp((decimal)Project.TrimStart, trimStart);
            trimEnd.Value = Clamp((decimal)Project.TrimEnd, trimEnd);
            microphone.Checked = Project.IncludeMicrophone;
            systemAudio.Checked = Project.IncludeSystemAudio;
            transcribeMicrophone.Checked = Project.TranscribeMicrophone;
            transcribeSystem.Checked = Project.TranscribeSystemAudio;
            microphone.Enabled = Project.AudioTracks.Any(track => track.Name == "microphone");
            systemAudio.Enabled = Project.AudioTracks.Any(track => track.Name == "system");
            transcribeMicrophone.Enabled = microphone.Enabled;
            transcribeSystem.Enabled = systemAudio.Enabled;
            Fill(cuts, Project.Cuts.Select(cut => $"{FormatTime(cut.Start)} – {FormatTime(cut.End)}"));
            Fill(covers, Project.Redactions.Select(cover => $"{FormatTime(cover.Start)} – {FormatTime(cover.End)} · {cover.Width} × {cover.Height} px"));
            Fill(bookmarks, Project.Bookmarks.Select(BookmarkRow));
            SyncTimeline();
        }
        finally { syncing = false; }
        UpdateListActions();
        preview.SourceSize = new(Project.Width, Project.Height);
        timing.Text = $"Original: {FormatTime(Project.DurationSeconds)} · {Project.Width} × {Project.Height} px · Export: {FormatTime(Timeline.KeptDuration(Project))}";
        // The tabs show how many edits there are. A screen reader hears the numbers here too.
        timing.AccessibleName = $"{FileName}, {timing.Text} · {Amount(Project.Cuts.Count, "borttaget mittavsnitt", "borttagna mittavsnitt")}, {Amount(Project.Redactions.Count, "övertäckning", "övertäckningar")}";
        Text = $"ScreenPrompt · Granska och redigera video{(edited.HasUnsavedWork ? " *" : "")}";
        UpdateBand();
        Arrange();
    }
    private static string Amount(int count, string one, string several) => $"{count} {(count == 1 ? one : several)}";
    private string FileName => Path.GetFileName(edited.SavedPath ?? Project.SourcePath);

    // The chosen row stays chosen as long as the list has the same rows.
    private static void Fill(ListBox list, IEnumerable<object> rows)
    {
        var items = rows.ToArray();
        var chosen = list.Items.Count == items.Length ? list.SelectedIndex : -1;
        var top = list.TopIndex;
        list.BeginUpdate();
        try
        {
            list.Items.Clear(); list.Items.AddRange(items);
            list.SelectedIndex = chosen;
            if (top > 0 && top < items.Length) list.TopIndex = top;
        }
        finally { list.EndUpdate(); }
    }

    /// <summary>Each stop says how far the work has come. Nothing leads away while a job runs.</summary>
    private void UpdateBand()
    {
        var recorded = Path.GetFullPath(Project.SourcePath).StartsWith(Path.GetFullPath(session.DirectoryPath) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        var images = Project.Prompt.SelectedImagePaths.Count;
        var hasText = !string.IsNullOrWhiteSpace(Project.Prompt.OriginalTranscript?.Text) || !string.IsNullOrWhiteSpace(Project.Prompt.Draft);
        band.SetStatus(WayStop.Record, recorded && edited.SavedPath is null ? $"{Length(Project.DurationSeconds)} inspelat" : "Video öppnad");
        band.SetStatus(WayStop.Review, images switch { 0 => "Inga bilder valda", 1 => "1 bild vald", _ => $"{images} bilder valda" });
        band.SetStatus(WayStop.HandOver, hasText ? "Text klar" : "Ingen text än");
        band.SetStopEnabled(WayStop.Record, !busy && recordRequested is not null);
        band.SetStopEnabled(WayStop.HandOver, !busy);
    }
    private static string Length(double seconds)
    {
        var whole = (int)Math.Round(seconds);
        return whole < 60 ? $"{whole} s" : whole % 60 == 0 ? $"{whole / 60} min" : $"{whole / 60} min {whole % 60} s";
    }

    private static decimal Clamp(decimal value, NumericUpDown control) => Math.Clamp(value, control.Minimum, control.Maximum);
    // Comma before milliseconds, as in the time fields (SwedishNumericUpDown), whatever the Windows region.
    private static string FormatTime(double value)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, value));
        var minutes = time.ToString(@"mm\:ss\,fff");
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{minutes}" : minutes;
    }
    // A list action stays disabled until a row is chosen; an empty list says how to fill it. Undo and redo wait for a step to take.
    private void UpdateListActions()
    {
        EnableStep(undoButton, edited.UndoCount > 0);
        EnableStep(redoButton, edited.RedoCount > 0);
        restoreCut.Enabled = cuts.SelectedIndex >= 0;
        removeCover.Enabled = covers.SelectedIndex >= 0;
        openBookmark.Enabled = !busy && bookmarks.SelectedIndex >= 0;
        foreach (var (list, empty) in new[] { (cuts, cutsEmpty), (covers, coversEmpty), (bookmarks, bookmarksEmpty) })
        {
            empty.Visible = list.Items.Count == 0;
            if (list.Parent is UiField frame) frame.Visible = list.Items.Count > 0;
        }
    }

    // Windows moves the keyboard from a disabled button to the next one. After the last undo that is Gör om, and a second Enter would take the step back.
    private void EnableStep(UiButton button, bool possible)
    {
        if (!possible && !busy && ActiveControl == button) timeline.Select();
        button.Enabled = possible && !busy;
    }

    private void SetBusy(bool value)
    {
        if (value && !busy) returnFocus = ContainsFocus ? ActiveControl : null;
        busy = value;
        foreach (var action in actions) action.Enabled = !value;
        editPanel.Enabled = tabs.Enabled = timeline.Enabled = current.Enabled = preview.Enabled = bookmarks.Enabled = !value;
        copyVideo.Visible = openPrompt.Visible = !value;
        cancelOperation.Enabled = cancelOperation.Visible = value;
        MoveFocus();
        UseWaitCursor = value;
        UpdateListActions();
        UpdateBand();
        Arrange();
    }

    // The control that had the focus is disabled during a job, so the keyboard goes to the button that cancels it and back again afterwards.
    private void MoveFocus()
    {
        if (busy) { if (returnFocus is not null) cancelOperation.Select(); return; }
        var target = returnFocus;
        returnFocus = null;
        if (target is not { CanSelect: true } || !ContainsFocus) return;
        var before = syncing;
        syncing = true;
        try { target.Select(); }
        finally { syncing = before; }
    }

    private void SetMessage(string text, StatusKind kind = StatusKind.Plain)
    {
        if (disposed) return;
        message.Show(text, kind);
        Arrange();
    }
    private void ShowError(string heading, string text)
    {
        if (DiagnosticMode) SetMessage(text, StatusKind.Error);
        else MessageForm.Tell(this, heading, text);
    }

    private void ChooseTheme(int index)
    {
        if (syncing || index < 0) return;
        try { new AppSettings { Theme = (ThemeChoice)index }.Save(); ApplyTheme(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowError("Temavalet är inte sparat", "Temavalet kunde inte sparas."); }
    }
    private void ApplyTheme()
    {
        var theme = AppSettings.Load().Theme;
        syncing = true;
        try { themes.SelectedIndex = narrowThemes.SelectedIndex = (int)theme; }
        finally { syncing = false; }
        Palette.Refresh(this, theme);
        preview.Invalidate();
    }

    // The window is drawn before it is seen, so that it does not open as an empty surface.
    protected override void OnLoad(EventArgs e) { Native.Cloak(this, true); base.OnLoad(e); }
    protected override void OnShown(EventArgs e)
    {
        try { Native.DrawNow(this); }
        finally { Native.Cloak(this, false); }
        base.OnShown(e);
        if (!DiagnosticMode) SetPosition(Project.TrimStart);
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

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            applicationExit?.TrySetResult(true);
            lifetime.Cancel(); previewCancellation?.Cancel(); operationCancellation?.Cancel();
            seekDelay.Dispose(); tips.Dispose();
            promptReview?.Dispose(); promptReview = null;
            preview.ClearImage();
            foreach (var thumbnail in thumbnails.Values) thumbnail.Image?.Dispose();
            thumbnails.Clear();
            // Only one of the two parents is in the window, depending on its width.
            themeBar.Dispose();
            session.Dispose();
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
