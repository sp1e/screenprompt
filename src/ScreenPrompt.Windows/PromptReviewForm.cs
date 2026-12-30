using System.ComponentModel;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

namespace ScreenPrompt;

public delegate Task<TranscriptDocument> PromptTranscriptionOperation(VideoProject project, string workDirectory,
    string language, string provider, bool externalConsent, IProgress<string>? progress, CancellationToken cancellationToken);

public sealed class PromptReviewForm : Form
{
    private readonly Func<VideoProject> getProject;
    private readonly string workDirectory;
    private readonly PromptTranscriptionOperation transcribe;
    private readonly bool injectedTranscriber;
    private readonly Action? saveOpenImages;
    private readonly TextBox original = TextArea("originalTranscript", "Originaltranskript, skrivskyddat", true);
    private readonly TextBox draft = TextArea("promptDraft", "Redigerbart promptförslag", false);
    private readonly CheckedListBox images = new() { Name = "promptImages", Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, AccessibleName = "Bilder till prompten, i kopieringsordning" };
    private readonly PictureBox preview = new() { Name = "imagePreview", Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "Förhandsvisning av vald bild" };
    private readonly ComboBox language = Choice("language", "Språk för transkribering", ["Automatiskt språk", "Svenska", "English"]);
    private readonly ComboBox provider = Choice("provider", "Transkriberingstjänst", ["Lokalt på datorn", "Extern tjänst"]);
    private readonly ComboBox theme = Choice("theme", "Ljust eller mörkt tema", ["Systemtema", "Ljust tema", "Mörkt tema"]);
    private readonly CheckBox consent = new ReadableDisabledCheckBox() { Name = "externalConsent", Text = "Jag godkänner att valda ljudkällor skickas till min konfigurerade tjänst för detta jobb.", AutoSize = true, MaximumSize = new(1000, 0), Enabled = false };
    private readonly Label sources = Ui.Role(new Label { Name = "audioSources", AutoSize = true, MaximumSize = new(1100, 0), Margin = new(0, 2, 0, 6), UseMnemonic = false }, UiRole.Muted);
    private readonly Label staleWarning = Ui.Role(new Label { Name = "staleTranscript", AutoSize = true, MaximumSize = new(1100, 0), Margin = new(0, 0, 0, 6), UseMnemonic = false, Visible = false }, UiRole.Danger);
    private readonly Label modelStatus = Ui.Role(new Label { Name = "modelStatus", AutoSize = true, Margin = new(6, 10, 0, 0) }, UiRole.Muted);
    private readonly Label status = new() { Name = "jobStatus", AutoSize = true, Margin = new(0, 0, 0, 2), UseMnemonic = false, AccessibleName = "Jobbstatus" };
    private readonly UiButton cancel = new() { Name = "cancelTranscription", Text = "Avbryt jobb", AccessibleName = "Avbryt jobb", Role = ButtonRole.Quiet, Enabled = false, Visible = false };
    private readonly UiButton installModel;
    private readonly UiButton configureExternal;
    private readonly FlowLayoutPanel toolbar = new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new(0, 0, 0, 4) };
    // Label and theme list wrap together on a narrow window.
    private readonly FlowLayoutPanel appearance = new() { AutoSize = true, WrapContents = false, Margin = new(12, 0, 0, 0) };
    private readonly List<Control> jobControls = [];
    private CancellationTokenSource? operationCancellation;
    private Task operationTask = Task.CompletedTask;
    private Task? closeTask;
    private bool syncing;
    private bool busy;
    private bool closing;
    private bool allowClose;
    private bool disposed;

    public event EventHandler? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    /// <summary>Verification replaces this so that the user's clipboard stays untouched.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string?, IReadOnlyList<string>> CopyBundle { get; set; } = (text, paths) => ClipboardService.CopyPromptBundle(text, paths);
    protected override bool ShowWithoutActivation => DiagnosticMode;

    public PromptReviewForm(Func<VideoProject> getProject, string workDirectory, PromptTranscriptionOperation? transcribe = null, Action? saveOpenImages = null)
    {
        ArgumentNullException.ThrowIfNull(getProject);
        if (!Path.IsPathFullyQualified(workDirectory)) throw new ArgumentException("Arbetsmappen behöver en fullständig lokal sökväg.", nameof(workDirectory));
        this.getProject = getProject;
        this.workDirectory = workDirectory;
        this.transcribe = transcribe ?? TranscriptionServices.TranscribeAsync;
        injectedTranscriber = transcribe is not null;
        this.saveOpenImages = saveOpenImages;
        Text = "ScreenPrompt · Granska prompt och bilder";
        ClientSize = new(1180, 820);
        MinimumSize = new(960, 700);
        StartPosition = FormStartPosition.CenterParent;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new(16, 12, 16, 8) };
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));

        // Transcription settings on the left, appearance on the right. A narrow window wraps the row.
        toolbar.Controls.Add(FieldLabel("Språk", 0));
        toolbar.Controls.Add(language);
        toolbar.Controls.Add(FieldLabel("Tjänst", 10));
        toolbar.Controls.Add(provider);
        var transcribeButton = ActionButton("transcribe", "Transkribera", StartTranscriptionAsync, true);
        transcribeButton.Margin = new(14, 0, 6, 6);
        toolbar.Controls.Add(transcribeButton);
        configureExternal = ActionButton("configureExternal", "Konfigurera extern tjänst…", () =>
        {
            if (TranscriptionServices.ConfigureExternal(this)) SetStatus("Extern tjänst konfigurerad. Godkänn ljudöverföring före varje jobb.");
            return Task.CompletedTask;
        }, true);
        toolbar.Controls.Add(configureExternal);
        installModel = ActionButton("installModel", "Installera lokal modell…", InstallModelAsync, true);
        toolbar.Controls.Add(installModel);
        toolbar.Controls.Add(cancel);
        toolbar.Controls.Add(modelStatus);
        appearance.Controls.Add(FieldLabel("Utseende", 0));
        theme.Margin = new(0, 6, 0, 6);
        appearance.Controls.Add(theme);
        toolbar.Controls.Add(appearance);
        toolbar.SizeChanged += (_, _) => AlignAppearance();
        Shown += (_, _) => AlignAppearance();
        root.Controls.Add(toolbar, 0, 0);

        var information = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = new(0, 2, 0, 6) };
        information.Controls.Add(sources);
        information.Controls.Add(staleWarning);
        information.Controls.Add(consent);
        root.Controls.Add(information, 0, 1);

        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new(1140, 560), SplitterDistance = 790, Panel1MinSize = 430, Panel2MinSize = 270, FixedPanel = FixedPanel.Panel2, SplitterWidth = 16, Margin = Padding.Empty };
        var text = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        text.RowStyles.Add(new(SizeType.AutoSize));
        text.RowStyles.Add(new(SizeType.Percent, 45));
        text.RowStyles.Add(new(SizeType.AutoSize));
        text.RowStyles.Add(new(SizeType.Percent, 55));
        text.RowStyles.Add(new(SizeType.AutoSize));
        text.Controls.Add(Header("Originaltranskript", "Skrivskyddat. Ändringar i prompten påverkar inte originalet."), 0, 0);
        text.Controls.Add(Ui.Framed(original, 8, UiRole.Sunken), 0, 1);
        text.Controls.Add(Header("Prompt", "Granska och ändra texten före kopiering."), 0, 2);
        text.Controls.Add(Ui.Framed(draft, 8), 0, 3);
        var regenerate = ActionButton("regenerateDraft", "Skapa nytt förslag från originalet…", RegenerateDraftAsync, true, compact: true);
        regenerate.Margin = new(0, 2, 0, 0);
        text.Controls.Add(regenerate, 0, 4);
        split.Panel1.Controls.Add(text);
        var pictures = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        pictures.RowStyles.Add(new(SizeType.AutoSize));
        pictures.RowStyles.Add(new(SizeType.Percent, 52));
        pictures.RowStyles.Add(new(SizeType.AutoSize));
        pictures.RowStyles.Add(new(SizeType.Percent, 48));
        pictures.RowStyles.Add(new(SizeType.AutoSize));
        pictures.Controls.Add(Header("Bilder", "Ikryssade bilder följer med, i den här ordningen."), 0, 0);
        pictures.Controls.Add(Ui.Framed(images, 2), 0, 1);
        var imageActions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new(0, 0, 0, 4) };
        imageActions.Controls.Add(ActionButton("imageUp", "Flytta upp", () => { MoveImage(-1); return Task.CompletedTask; }, true, compact: true));
        imageActions.Controls.Add(ActionButton("imageDown", "Flytta ned", () => { MoveImage(1); return Task.CompletedTask; }, true, compact: true));
        pictures.Controls.Add(imageActions, 0, 2);
        pictures.Controls.Add(Ui.Framed(Ui.Role(preview, UiRole.Stage), 0, UiRole.Stage), 0, 3);
        pictures.Controls.Add(Ui.Text("Bara färdigmarkerade bilder visas här. Videon kopierar du i videogranskningen.", UiRole.Muted, 320, new(0, 2, 0, 0)), 0, 4);
        split.Panel2.Controls.Add(pictures);
        root.Controls.Add(split, 0, 2);
        Controls.Add(root);

        // Status and delivery stay visible at the bottom, like the other review windows.
        var footer = Ui.Role(new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new(16, 10, 12, 10) }, UiRole.Surface);
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.AutoSize));
        var notes = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new(0, 2, 12, 0) };
        notes.Controls.Add(status);
        notes.Controls.Add(Ui.Text("Du klistrar in och skickar själv i Claude eller Codex.", UiRole.Muted, margin: Padding.Empty));
        footer.Controls.Add(notes, 0, 0);
        var copy = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        copy.Controls.Add(ActionButton("copyText", "Kopiera text", () => CopyAsync(true, false), role: ButtonRole.Quiet));
        copy.Controls.Add(ActionButton("copyImages", "Kopiera bilder", () => CopyAsync(false, true)));
        var copyCombined = ActionButton("copyCombined", "Kopiera prompt och bilder", () => CopyAsync(true, true), role: ButtonRole.Primary);
        copyCombined.Margin = Padding.Empty;
        copy.Controls.Add(copyCombined);
        footer.Controls.Add(copy, 1, 0);
        Controls.Add(footer);
        root.SizeChanged += (_, _) =>
        {
            var available = Math.Max(200, root.ClientSize.Width - root.Padding.Horizontal - 8);
            sources.MaximumSize = staleWarning.MaximumSize = new(available, 0);
            consent.MaximumSize = new(available, 0);
        };
        footer.SizeChanged += (_, _) =>
            status.MaximumSize = new(Math.Max(200, footer.ClientSize.Width - footer.Padding.Horizontal - copy.Width - 24), 0);

        jobControls.AddRange([language, provider, consent]);
        cancel.Margin = new(6, 0, 6, 6);
        cancel.Click += (_, _) => operationCancellation?.Cancel();
        draft.TextChanged += (_, _) => { if (!syncing && !closing) { Project.Prompt.Draft = draft.Text; NotifyChanged(); } };
        language.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && language.SelectedIndex >= 0) { Project.Prompt.Language = new[] { "auto", "sv", "en" }[language.SelectedIndex]; NotifyChanged(); }
        };
        provider.SelectedIndexChanged += (_, _) =>
        {
            consent.Checked = false;
            consent.Enabled = !busy && provider.SelectedIndex == 1;
            ShowProviderControls();
            if (!syncing && provider.SelectedIndex >= 0) { Project.Prompt.Provider = provider.SelectedIndex == 1 ? "external" : "local"; NotifyChanged(); }
        };
        theme.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || theme.SelectedIndex < 0) return;
            Palette.Apply(this, (ThemeChoice)theme.SelectedIndex);
            try { new AppSettings { Theme = (ThemeChoice)theme.SelectedIndex }.Save(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("Temat visas, men valet kunde inte sparas."); }
        };
        images.ItemCheck += (_, e) =>
        {
            if (syncing || closing) return;
            var selected = images.Items.Cast<ImageChoice>().Where((_, i) => i == e.Index ? e.NewValue == CheckState.Checked : images.GetItemChecked(i)).Select(item => item.Path).ToList();
            Project.Prompt.SelectedImagePaths = selected;
            NotifyChanged();
        };
        images.SelectedIndexChanged += (_, _) => { if (!syncing) ShowSelectedImage(); };
        syncing = true;
        language.SelectedIndex = Array.IndexOf(new[] { "auto", "sv", "en" }, Project.Prompt.Language) is var index && index >= 0 ? index : 0;
        provider.SelectedIndex = Project.Prompt.Provider == "external" ? 1 : 0;
        theme.SelectedIndex = (int)AppSettings.Load().Theme;
        syncing = false;
        SetStatus("Granska originalet, ändra prompten och välj bilder. Inget skickas automatiskt.");
        RefreshImages();
        ShowProviderControls();
        RefreshModelStatus();
        Palette.Apply(this, (ThemeChoice)theme.SelectedIndex);
    }

    private VideoProject Project => getProject();
    private static TextBox TextArea(string name, string accessibleName, bool readOnly) => new()
    {
        Name = name, AccessibleName = accessibleName, Multiline = true, ReadOnly = readOnly,
        Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true,
        AcceptsTab = false, WordWrap = true, HideSelection = false, MaxLength = PromptWorkspace.MaximumTextCharacters,
    };
    private static ComboBox Choice(string name, string accessibleName, string[] items)
    {
        var choice = new UiComboBox { Name = name, AccessibleName = accessibleName, DropDownStyle = ComboBoxStyle.DropDownList, Width = 155 };
        choice.Items.AddRange(items.Cast<object>().ToArray());
        return choice;
    }
    // Section heading with a short muted explanation on the same line when it fits.
    private static FlowLayoutPanel Header(string title, string note)
    {
        var header = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new(0, 6, 0, 2) };
        header.Controls.Add(Ui.Text(title, UiRole.Heading, margin: new(0, 0, 10, 4)));
        header.Controls.Add(Ui.Text(note, UiRole.Muted, margin: new(0, 3, 0, 4)));
        return header;
    }
    private static Label FieldLabel(string text, int left) => Ui.Text(text, UiRole.Muted, margin: new(left, 9, 6, 0));
    private UiButton ActionButton(string name, string label, Func<Task> action, bool disabledDuringJob = false, ButtonRole role = ButtonRole.Secondary, bool compact = false)
    {
        var button = new UiButton { Name = name, Text = label, AccessibleName = label, Role = role, Compact = compact };
        button.Click += async (_, _) =>
        {
            try { await action(); }
            catch (Exception)
            { if (!disposed && !closing) SetStatus("Åtgärden kunde inte slutföras. Kontrollera filerna och försök igen."); }
        };
        if (disabledDuringJob) jobControls.Add(button);
        return button;
    }

    public void RefreshImages()
    {
        if (disposed || closing) return;
        var project = Project;
        var focused = (images.SelectedItem as ImageChoice)?.Path;
        var focusedRow = images.SelectedIndex;
        var selected = project.Prompt.SelectedImagePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Checked files come first in the user's persisted copy order. Refresh never adds a selection.
        var ordered = project.Prompt.SelectedImagePaths.Concat(project.SelectedImagePaths)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        syncing = true;
        images.BeginUpdate();
        try
        {
            original.Text = project.Prompt.OriginalTranscript?.Text ?? "";
            draft.Text = project.Prompt.Draft;
            images.Items.Clear();
            for (var i = 0; i < ordered.Length; i++) images.Items.Add(new ImageChoice(ordered[i], i + 1), selected.Contains(ordered[i]));
            var focusIndex = Array.FindIndex(ordered, path => string.Equals(path, focused, StringComparison.OrdinalIgnoreCase));
            // Saved markings give the image a new file name on the same row.
            if (ordered.Length > 0) images.SelectedIndex = focusIndex >= 0 ? focusIndex : Math.Clamp(focusedRow, 0, ordered.Length - 1);
            RefreshSources();
        }
        finally { images.EndUpdate(); syncing = false; }
        ShowSelectedImage();
    }

    public void RefreshSources()
    {
        if (disposed || closing) return;
        var p = Project;
        var requested = new List<string>();
        if (p.TranscribeMicrophone) requested.Add("mikrofon");
        if (p.TranscribeSystemAudio) requested.Add("datorljud");
        var requestedText = requested.Count == 0 ? "inga ljudkällor" : string.Join(" + ", requested);
        var actual = p.Prompt.OriginalTranscript;
        sources.Text = $"Nästa jobb: {requestedText}. Transkriberar den behållna tidslinjen."
            + (actual is null ? "" : $"\nOriginalets källor: {string.Join(", ", actual.SourceNames.Select(SourceLabel))} · språk: {LanguageLabel(actual.Language)} · motor: {EngineLabel(actual.Engine)}.");
        var warning = "";
        if (actual is not null)
        {
            try
            {
                if (!string.Equals(actual.SourceFingerprint, MediaEngine.GetTranscriptionFingerprint(p), StringComparison.OrdinalIgnoreCase))
                    warning = "Originaltranskriptet gäller inte längre: ljudkällor eller tidslinje har ändrats. Transkribera igen innan du kopierar prompten.";
            }
            catch (ArgumentException) { warning = "Kontrollera projektets källor och tidslinje före nästa transkribering."; }
        }
        staleWarning.Text = warning;
        staleWarning.Visible = warning.Length > 0;
    }
    // Transcripts store machine names; the window shows the Swedish words used elsewhere in the app.
    private static string SourceLabel(string name) => name switch { "microphone" => "mikrofon", "system" => "datorljud", "mixed" => "blandat ljud", _ => name };
    private static string LanguageLabel(string code) => code switch { "sv" => "svenska", "en" => "engelska", "auto" or "" => "automatiskt", _ => code };
    private static string EngineLabel(string engine) => engine.StartsWith("external:", StringComparison.Ordinal)
        ? $"extern tjänst ({engine["external:".Length..]})" : $"lokal ({engine})";

    private void ShowSelectedImage()
    {
        var previous = preview.Image;
        preview.Image = null;
        previous?.Dispose();
        if (images.SelectedItem is not ImageChoice image) return;
        try
        {
            if (!Path.IsPathFullyQualified(image.Path) || !File.Exists(image.Path) || new FileInfo(image.Path).Length > 32 * 1024 * 1024
                || LinkGuard.IsLink(image.Path, File.GetAttributes(image.Path))) throw new InvalidDataException();
            using var stream = new FileStream(image.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var loaded = Image.FromStream(stream, false, true);
            if ((long)loaded.Width * loaded.Height > 40_000_000) throw new InvalidDataException();
            preview.Image = new Bitmap(loaded);
        }
        catch (Exception e) when (ExpectedFailure.IsImage(e))
        { SetStatus("Bilden kan inte förhandsvisas. Kontrollera den markerade filen före kopiering."); }
    }

    private void MoveImage(int direction)
    {
        var index = images.SelectedIndex;
        var destination = index + direction;
        if (busy || index < 0 || destination < 0 || destination >= images.Items.Count) return;
        var item = images.Items[index];
        var check = images.GetItemChecked(index);
        syncing = true;
        try
        {
            images.Items.RemoveAt(index); images.Items.Insert(destination, item); images.SetItemChecked(destination, check);
            // Keep "Bild n" equal to the row position after the swap.
            foreach (var row in new[] { index, destination })
            {
                var on = images.GetItemChecked(row);
                images.Items[row] = (ImageChoice)images.Items[row] with { Number = row + 1 };
                images.SetItemChecked(row, on);
            }
            images.SelectedIndex = destination;
        }
        finally { syncing = false; }
        Project.Prompt.SelectedImagePaths = images.CheckedItems.Cast<ImageChoice>().Select(image => image.Path).ToList();
        NotifyChanged();
        ShowSelectedImage();
    }

    public Task StartDefaultTranscriptionAsync()
    {
        if (disposed || closing || busy || !Project.Prompt.AutoTranscribe || Project.Prompt.OriginalTranscript is not null
            || Project.Prompt.Provider != "local" || !TranscriptionServices.Runtime.IsInstalled) return Task.CompletedTask;
        return BeginTranscriptionAsync("local", false);
    }

    private Task StartTranscriptionAsync()
    {
        var external = provider.SelectedIndex == 1;
        if (external && !consent.Checked) { SetStatus("Godkänn ljudöverföring för detta jobb innan du väljer extern transkribering."); return Task.CompletedTask; }
        if (!external && !injectedTranscriber && !TranscriptionServices.Runtime.IsInstalled)
        { SetStatus("Installera den lokala modellen först. Transkriberingen behöver sedan inget nätverk."); return Task.CompletedTask; }
        var approved = external && consent.Checked;
        consent.Checked = false;
        return BeginTranscriptionAsync(external ? "external" : "local", approved);
    }

    private Task BeginTranscriptionAsync(string selectedProvider, bool approved)
    {
        var snapshot = Project.Snapshot();
        var workspace = Project.Prompt;
        return RunJobAsync(async token =>
        {
            var result = await transcribe(snapshot, workDirectory, snapshot.Prompt.Language, selectedProvider, approved,
                new Progress<string>(value => { if (busy && !closing && !disposed) SetStatus(value); }), token);
            token.ThrowIfCancellationRequested();
            if (closing || disposed || !ReferenceEquals(Project.Prompt, workspace)) return;
            // Publish only a complete successful job; user-edited drafts survive retranscription.
            var proposed = string.IsNullOrWhiteSpace(workspace.Draft) ? PromptBuilder.Build(result, workspace.SelectedImagePaths.Count) : null;
            if (proposed?.Length > PromptWorkspace.MaximumTextCharacters) throw new InvalidDataException("Promptförslaget överskrider projektets textgräns.");
            workspace.OriginalTranscript = result;
            if (proposed is not null) workspace.Draft = proposed;
            RefreshImages();
            NotifyChanged();
            SetStatus(string.IsNullOrWhiteSpace(result.Text) ? "Inget tal hittades. Du kan skriva prompten själv." : "Transkriptet är klart. Granska originalet och prompten före kopiering.");
        }, "Förbereder valt ljud för transkribering…");
    }

    private Task InstallModelAsync()
    {
        if (MessageBox.Show(this, "Hämta lokal CPU-motor (cirka 8,2 MB) och flerspråkig modell (cirka 59,7 MB) från GitHub och Hugging Face? Filerna integritetskontrolleras. Inget inspelat ljud skickas.",
            "Installera lokal transkribering", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return Task.CompletedTask;
        return RunJobAsync(async token =>
        {
            await TranscriptionServices.Runtime.InstallAsync(new Progress<string>(value => { if (busy && !closing && !disposed) SetStatus(value); }), token);
            if (!disposed && !closing) { RefreshModelStatus(); SetStatus("Lokal modell installerad. Välj Transkribera när du vill köra jobbet."); }
        }, "Hämtar och kontrollerar modellfiler…");
    }

    private Task RunJobAsync(Func<CancellationToken, Task> action, string notice)
    {
        if (busy || closing || disposed) return operationTask;
        busy = true;
        operationCancellation = new();
        SetBusy(true);
        SetStatus(notice);
        operationTask = ExecuteJobAsync(action, operationCancellation);
        return operationTask;
    }
    private async Task ExecuteJobAsync(Func<CancellationToken, Task> action, CancellationTokenSource cancellation)
    {
        try { await action(cancellation.Token); }
        catch (OperationCanceledException) { if (!closing && !disposed) SetStatus("Jobbet avbröts. Föregående transkript och prompt finns kvar."); }
        catch (Exception e) when (HasOwnExplanation(e)) { if (!closing && !disposed) SetStatus($"{e.Message} Föregående transkript och prompt finns kvar."); }
        catch (Exception)
        { if (!closing && !disposed) SetStatus("Transkriberingen misslyckades. Föregående transkript och prompt finns kvar. Kontrollera källjud, modell och tjänsteinställningar."); }
        finally
        {
            cancellation.Dispose();
            if (ReferenceEquals(operationCancellation, cancellation)) operationCancellation = null;
            busy = false;
            if (!disposed && !closing) SetBusy(false);
        }
    }
    // These errors carry a Swedish text that says what to do. Other messages can come from the system or a service.
    private static bool HasOwnExplanation(Exception error) => error is TimeoutException or MediaProcessException || error.Message == TranscriptionLimits.TooLong;
    private void SetBusy(bool value)
    {
        foreach (var control in jobControls) control.Enabled = !value;
        consent.Enabled = !value && provider.SelectedIndex == 1;
        images.Enabled = !value;
        cancel.Enabled = cancel.Visible = value;
        AlignAppearance();
    }
    private void AlignAppearance()
    {
        var used = toolbar.Controls.Cast<Control>().Where(c => c.Visible).Sum(c => c.Width + c.Margin.Horizontal) - appearance.Margin.Left;
        var spare = toolbar.ClientSize.Width - toolbar.Padding.Horizontal - used - 2;
        if (spare < 12) spare = 0; // Wraps to its own line; start it at the left edge.
        if (appearance.Margin.Left != spare) appearance.Margin = appearance.Margin with { Left = spare };
    }
    // External settings and consent only matter once the external service is chosen.
    private void ShowProviderControls()
    {
        var external = provider.SelectedIndex == 1;
        configureExternal.Visible = external;
        consent.Visible = external;
        var missing = !external && !TranscriptionServices.Runtime.IsInstalled;
        installModel.Visible = missing;
        // The install button already says the model is missing.
        modelStatus.Visible = !external && !missing;
        AlignAppearance();
    }

    private Task RegenerateDraftAsync()
    {
        var workspace = Project.Prompt;
        if (!string.IsNullOrWhiteSpace(workspace.Draft)
            && MessageBox.Show(this, "Ersätta din redigerade prompt med ett nytt förslag från originalet?", "Skapa nytt promptförslag", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return Task.CompletedTask;
        workspace.Draft = PromptBuilder.Build(workspace.OriginalTranscript, workspace.SelectedImagePaths.Count);
        syncing = true;
        try { draft.Text = workspace.Draft; } finally { syncing = false; }
        NotifyChanged();
        return Task.CompletedTask;
    }
    // Markings in open image editors must reach the files before they are shown or copied.
    private bool TrySaveOpenImages(string failure)
    {
        try { saveOpenImages?.Invoke(); return true; }
        catch (Exception e) when (ExpectedFailure.IsImage(e)) { SetStatus(failure); return false; }
    }
    private Task CopyAsync(bool includeText, bool includeImages)
    {
        RefreshSources();
        if (includeImages && !TrySaveOpenImages("Bildens markeringar kunde inte sparas. Inget kopierades. Kontrollera ledigt utrymme och försök igen.")) return Task.CompletedTask;
        var text = includeText ? Project.Prompt.Draft : null;
        IReadOnlyList<string> paths = includeImages ? Project.Prompt.SelectedImagePaths.ToArray() : [];
        if (string.IsNullOrWhiteSpace(text) && paths.Count == 0) { SetStatus("Skriv en prompt eller välj minst en bild före kopiering."); return Task.CompletedTask; }
        if (paths.Any(path => !Project.SelectedImagePaths.Contains(path, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("En vald promptbild saknas i projektets granskade bilder.");
        CopyBundle(text, paths);
        SetStatus($"Kopierat: {(includeText && !string.IsNullOrWhiteSpace(text) ? "prompttext" : "ingen text")} och {paths.Count} bilder. Klistra in och kontrollera i mottagarappen.");
        return Task.CompletedTask;
    }
    private void RefreshModelStatus()
    {
        modelStatus.Text = TranscriptionServices.Runtime.IsInstalled ? "Lokal modell installerad" : "Lokal modell saknas";
        ShowProviderControls();
    }
    private void SetStatus(string value) { if (!disposed && !IsDisposed) status.Text = value; }
    private void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public Task CloseForParentAsync() => closeTask ??= CloseCoreAsync();
    private async Task CloseCoreAsync()
    {
        if (disposed || IsDisposed) return;
        closing = true;
        operationCancellation?.Cancel();
        await operationTask;
        if (disposed || IsDisposed) return;
        allowClose = true;
        Close();
    }
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (disposed || closing) return;
        TrySaveOpenImages("Bildens markeringar kunde inte sparas. Bilden här kan sakna dem. Kontrollera ledigt utrymme och försök igen.");
        RefreshSources();
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!allowClose && !disposed)
        {
            e.Cancel = true;
            // Finish this native FormClosing pass before asking Close to enter it again.
            BeginInvoke(new Action(() => { _ = CloseForParentAsync(); }));
        }
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            operationCancellation?.Cancel();
            var bitmap = preview.Image; preview.Image = null; bitmap?.Dispose();
        }
        base.Dispose(disposing);
    }
    private sealed record ImageChoice(string Path, int Number)
    {
        // File names carry a GUID; the list shows the row number and where the image came from.
        public override string ToString() => $"Bild {Number} · " + System.IO.Path.GetFileName(Path) switch
        {
            var name when name.StartsWith("frame-", StringComparison.OrdinalIgnoreCase) => "bildruta ur videon",
            var name when name.StartsWith("annotated-", StringComparison.OrdinalIgnoreCase) => "bildruta med ritning",
            var name when name.StartsWith("selected-", StringComparison.OrdinalIgnoreCase) => "tagen under inspelningen",
            var name => System.IO.Path.GetFileNameWithoutExtension(name),
        };
    }
    private sealed class ReadableDisabledCheckBox : CheckBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Enabled) return;
            // Native disabled text ignores ForeColor and can become black on a dark
            // surface. Preserve the disabled glyph/semantics, repaint the explanation.
            var glyph = CheckBoxRenderer.GetGlyphSize(e.Graphics, System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled);
            var left = glyph.Width + (int)Math.Round(5 * DeviceDpi / 96d);
            var textArea = new Rectangle(left, 0, Math.Max(0, ClientSize.Width - left), ClientSize.Height);
            using var brush = new SolidBrush(BackColor);
            e.Graphics.FillRectangle(brush, textArea);
            TextRenderer.DrawText(e.Graphics, Text, Font, textArea, ForeColor, BackColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
    }
}
