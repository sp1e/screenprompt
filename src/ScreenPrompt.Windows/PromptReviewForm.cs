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
    private readonly TextBox original = TextArea("originalTranscript", "Originaltranskript, skrivskyddat", true);
    private readonly TextBox draft = TextArea("promptDraft", "Redigerbart promptförslag", false);
    private readonly CheckedListBox images = new() { Name = "promptImages", Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, AccessibleName = "Bilder till prompten, i kopieringsordning" };
    private readonly PictureBox preview = new() { Name = "imagePreview", Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "Förhandsvisning av vald bild" };
    private readonly ComboBox language = Choice("language", "Språk för transkribering", ["Automatiskt språk", "Svenska", "English"]);
    private readonly ComboBox provider = Choice("provider", "Transkriberingstjänst", ["Lokalt på datorn", "Extern tjänst"]);
    private readonly ComboBox theme = Choice("theme", "Ljust eller mörkt tema", ["Systemtema", "Ljust tema", "Mörkt tema"]);
    private readonly CheckBox consent = new ReadableDisabledCheckBox() { Name = "externalConsent", Text = "Jag godkänner att valda ljudkällor skickas till min konfigurerade tjänst för detta jobb.", AutoSize = true, MaximumSize = new(1000, 0), Enabled = false };
    private readonly Label sources = new() { Name = "audioSources", AutoSize = true, Dock = DockStyle.Fill, MaximumSize = new(1100, 0), Padding = new(0, 4, 0, 4) };
    private readonly Label modelStatus = new() { Name = "modelStatus", AutoSize = true, Padding = new(4, 6, 4, 0) };
    private readonly Label status = new() { Name = "jobStatus", AutoSize = true, Dock = DockStyle.Fill, Padding = new(4), AccessibleName = "Jobbstatus" };
    private readonly Button cancel = new() { Name = "cancelTranscription", Text = "Avbryt jobb", AutoSize = true, Enabled = false };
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
    protected override bool ShowWithoutActivation => DiagnosticMode;

    public PromptReviewForm(Func<VideoProject> getProject, string workDirectory, PromptTranscriptionOperation? transcribe = null)
    {
        ArgumentNullException.ThrowIfNull(getProject);
        if (!Path.IsPathFullyQualified(workDirectory)) throw new ArgumentException("Arbetsmappen behöver en fullständig lokal sökväg.", nameof(workDirectory));
        this.getProject = getProject;
        this.workDirectory = workDirectory;
        this.transcribe = transcribe ?? TranscriptionServices.TranscribeAsync;
        injectedTranscriber = transcribe is not null;
        Text = "ScreenPrompt · Granska prompt och bilder";
        ClientSize = new(1180, 820);
        MinimumSize = new(960, 700);
        StartPosition = FormStartPosition.CenterParent;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new(10) };
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        toolbar.Controls.Add(ActionButton("transcribe", "Transkribera", StartTranscriptionAsync, true));
        toolbar.Controls.Add(ActionButton("installModel", "Installera lokal modell…", InstallModelAsync, true));
        toolbar.Controls.Add(cancel);
        toolbar.Controls.Add(language);
        toolbar.Controls.Add(provider);
        toolbar.Controls.Add(ActionButton("configureExternal", "Konfigurera extern tjänst…", () =>
        {
            if (TranscriptionServices.ConfigureExternal(this)) SetStatus("Extern tjänst konfigurerad. Godkänn ljudöverföring före varje jobb.");
            return Task.CompletedTask;
        }, true));
        toolbar.Controls.Add(theme);
        toolbar.Controls.Add(modelStatus);
        root.Controls.Add(toolbar, 0, 0);

        var information = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1 };
        information.Controls.Add(sources);
        information.Controls.Add(consent);
        root.Controls.Add(information, 0, 1);

        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new(1140, 560), SplitterDistance = 790, Panel1MinSize = 430, Panel2MinSize = 270, FixedPanel = FixedPanel.Panel2, SplitterWidth = 8 };
        var text = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        text.RowStyles.Add(new(SizeType.AutoSize));
        text.RowStyles.Add(new(SizeType.Percent, 45));
        text.RowStyles.Add(new(SizeType.AutoSize));
        text.RowStyles.Add(new(SizeType.Percent, 55));
        text.RowStyles.Add(new(SizeType.AutoSize));
        text.Controls.Add(Heading("Originaltranskript · bevaras när du ändrar prompten"), 0, 0);
        text.Controls.Add(original, 0, 1);
        text.Controls.Add(Heading("Promptförslag · granska och ändra före kopiering"), 0, 2);
        text.Controls.Add(draft, 0, 3);
        text.Controls.Add(ActionButton("regenerateDraft", "Skapa nytt promptförslag från originalet…", RegenerateDraftAsync, true), 0, 4);
        split.Panel1.Controls.Add(text);
        var pictures = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new(4, 0, 0, 0) };
        pictures.RowStyles.Add(new(SizeType.AutoSize));
        pictures.RowStyles.Add(new(SizeType.Absolute, 160));
        pictures.RowStyles.Add(new(SizeType.AutoSize));
        pictures.RowStyles.Add(new(SizeType.Percent, 100));
        pictures.RowStyles.Add(new(SizeType.AutoSize));
        pictures.Controls.Add(Heading("Välj markerade bilder att bifoga"), 0, 0);
        pictures.Controls.Add(images, 0, 1);
        var imageActions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        imageActions.Controls.Add(ActionButton("imageUp", "Flytta upp", () => { MoveImage(-1); return Task.CompletedTask; }, true));
        imageActions.Controls.Add(ActionButton("imageDown", "Flytta ned", () => { MoveImage(1); return Task.CompletedTask; }, true));
        pictures.Controls.Add(imageActions, 0, 2);
        pictures.Controls.Add(preview, 0, 3);
        pictures.Controls.Add(new Label { AutoSize = true, Dock = DockStyle.Fill, MaximumSize = new(320, 0), Text = "Endast ikryssade, färdigmarkerade bilder följer med. Videon kopieras separat i videogranskningen." }, 0, 4);
        split.Panel2.Controls.Add(pictures);
        root.Controls.Add(split, 0, 2);
        var copy = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new(0, 6, 0, 0) };
        copy.Controls.Add(ActionButton("copyText", "Kopiera text", () => CopyAsync(true, false)));
        copy.Controls.Add(ActionButton("copyImages", "Kopiera bilder", () => CopyAsync(false, true)));
        copy.Controls.Add(ActionButton("copyCombined", "Kopiera prompt och bilder", () => CopyAsync(true, true)));
        copy.Controls.Add(new Label { AutoSize = true, Padding = new(4, 6, 0, 0), Text = "Du klistrar in och skickar själv i Claude eller Codex." });
        root.Controls.Add(copy, 0, 3);
        root.Controls.Add(status, 0, 4);
        Controls.Add(root);
        root.SizeChanged += (_, _) =>
        {
            var available = Math.Max(200, root.ClientSize.Width - root.Padding.Horizontal - 8);
            sources.MaximumSize = new(available, 0);
            consent.MaximumSize = new(available, 0);
            status.MaximumSize = new(available, 0);
        };

        jobControls.AddRange([language, provider, consent]);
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
        RefreshImages();
        Palette.Apply(this, (ThemeChoice)theme.SelectedIndex);
        RefreshModelStatus();
        SetStatus("Granska originalet, ändra prompten och välj bilder. Inget skickas automatiskt.");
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
        var choice = new ComboBox { Name = name, AccessibleName = accessibleName, DropDownStyle = ComboBoxStyle.DropDownList, Width = 155 };
        choice.Items.AddRange(items.Cast<object>().ToArray());
        return choice;
    }
    private static Label Heading(string value) => new() { Text = value, AutoSize = true, Padding = new(0, 6, 0, 4), Dock = DockStyle.Fill };
    private Button ActionButton(string name, string label, Func<Task> action, bool disabledDuringJob = false)
    {
        var button = new Button { Name = name, Text = label, AutoSize = true, AccessibleName = label };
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
            foreach (var path in ordered) images.Items.Add(new ImageChoice(path), selected.Contains(path));
            var focusIndex = Array.FindIndex(ordered, path => string.Equals(path, focused, StringComparison.OrdinalIgnoreCase));
            if (ordered.Length > 0) images.SelectedIndex = focusIndex >= 0 ? focusIndex : 0;
            RefreshSources();
        }
        finally { images.EndUpdate(); syncing = false; }
        ShowSelectedImage();
    }

    private void RefreshSources()
    {
        var p = Project;
        var requested = new List<string>();
        if (p.TranscribeMicrophone) requested.Add("mikrofon");
        if (p.TranscribeSystemAudio) requested.Add("datorljud");
        var requestedText = requested.Count == 0 ? "inga ljudkällor" : string.Join(" + ", requested);
        var actual = p.Prompt.OriginalTranscript;
        sources.Text = $"Nästa jobb: {requestedText}. Transkriberar den behållna tidslinjen."
            + (actual is null ? "" : $"\nOriginalets källor: {string.Join(", ", actual.SourceNames)} · språk: {actual.Language} · motor: {actual.Engine}.");
        if (actual is not null)
        {
            try
            {
                if (!string.Equals(actual.SourceFingerprint, MediaEngine.GetTranscriptionFingerprint(p), StringComparison.OrdinalIgnoreCase))
                    sources.Text += "\nLjudkällor eller tidslinje skiljer sig från originaltranskriptets underlag. Transkribera igen för ett aktuellt original.";
            }
            catch (ArgumentException) { sources.Text += "\nKontrollera projektets källor och tidslinje före nästa transkribering."; }
        }
    }

    private void ShowSelectedImage()
    {
        var previous = preview.Image;
        preview.Image = null;
        previous?.Dispose();
        if (images.SelectedItem is not ImageChoice image) return;
        try
        {
            if (!Path.IsPathFullyQualified(image.Path) || !File.Exists(image.Path) || new FileInfo(image.Path).Length > 32 * 1024 * 1024
                || (File.GetAttributes(image.Path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            using var stream = new FileStream(image.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var loaded = Image.FromStream(stream, false, true);
            if ((long)loaded.Width * loaded.Height > 40_000_000) throw new InvalidDataException();
            preview.Image = new Bitmap(loaded);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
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
        try { images.Items.RemoveAt(index); images.Items.Insert(destination, item); images.SetItemChecked(destination, check); images.SelectedIndex = destination; }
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
    private void SetBusy(bool value)
    {
        foreach (var control in jobControls) control.Enabled = !value;
        consent.Enabled = !value && provider.SelectedIndex == 1;
        images.Enabled = !value;
        cancel.Enabled = value;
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
    private Task CopyAsync(bool includeText, bool includeImages)
    {
        var text = includeText ? Project.Prompt.Draft : null;
        IReadOnlyList<string> paths = includeImages ? Project.Prompt.SelectedImagePaths.ToArray() : [];
        if (string.IsNullOrWhiteSpace(text) && paths.Count == 0) { SetStatus("Skriv en prompt eller välj minst en bild före kopiering."); return Task.CompletedTask; }
        if (paths.Any(path => !Project.SelectedImagePaths.Contains(path, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("En vald promptbild saknas i projektets granskade bilder.");
        ClipboardService.CopyPromptBundle(text, paths);
        SetStatus($"Kopierat: {(includeText && !string.IsNullOrWhiteSpace(text) ? "prompttext" : "ingen text")} och {paths.Count} bilder. Klistra in och kontrollera i mottagarappen.");
        return Task.CompletedTask;
    }
    private void RefreshModelStatus() => modelStatus.Text = TranscriptionServices.Runtime.IsInstalled ? "Lokal modell finns" : "Lokal modell saknas";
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
    private sealed record ImageChoice(string Path)
    {
        public override string ToString() => System.IO.Path.GetFileName(Path);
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
