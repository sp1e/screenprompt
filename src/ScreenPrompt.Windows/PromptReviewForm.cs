using System.ComponentModel;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

namespace ScreenPrompt;

/// <summary>The stop Lämna över: prompt, original transcript and the pictures that follow with it. The window's parts are in
/// PromptReviewForm.Layout.cs, transcription in PromptReviewForm.Jobs.cs and the picture list in PromptReviewForm.Pictures.cs.</summary>
public sealed partial class PromptReviewForm : PromptScaledForm
{
    private readonly EditedProject edited;
    private readonly string workDirectory;
    private readonly Action? saveOpenImages;
    private Task? closeTask;
    private bool syncing;
    private bool closing;
    private bool allowClose;
    private bool disposed;

    /// <summary>The user chose Spela in in the band. The stop is dimmed when nobody listens before the window is shown.</summary>
    public event EventHandler? RecordRequested;
    /// <summary>The user chose Granska in the band. Without a listener the window that owns this one comes forward.</summary>
    public event EventHandler? ReviewRequested;

    /// <summary>Verification replaces this so that the user's clipboard stays untouched.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string?, IReadOnlyList<string>> CopyBundle { get; set; } = (text, paths) => ClipboardService.CopyPromptBundle(text, paths);
    /// <summary>Verification answers the questions here; otherwise a message window asks.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<MessageText, DialogResult>? Ask { get; set; }

    public PromptReviewForm(EditedProject edited, string workDirectory, PromptTranscriptionOperation? transcribe = null, Action? saveOpenImages = null)
    {
        ArgumentNullException.ThrowIfNull(edited);
        if (!Path.IsPathFullyQualified(workDirectory)) throw new ArgumentException("Arbetsmappen behöver en fullständig lokal sökväg.", nameof(workDirectory));
        this.edited = edited;
        this.workDirectory = workDirectory;
        this.transcribe = transcribe ?? TranscriptionServices.TranscribeAsync;
        injectedTranscriber = transcribe is not null;
        this.saveOpenImages = saveOpenImages;
        thumbnails = new(() => { if (!disposed) images.Invalidate(); });
        appearance = new(AppSettings.Load().Theme);
        Text = "ScreenPrompt · Granska prompt och bilder";
        StartPosition = FormStartPosition.CenterParent;
        BuildParts();
        ConnectParts();
        edited.Changed += ShowChange;
        syncing = true;
        language.SelectedIndex = Array.IndexOf(Languages, Project.Prompt.Language) is var index && index >= 0 ? index : 0;
        provider.SelectedIndex = Project.Prompt.Provider == "external" ? 1 : 0;
        syncing = false;
        modelInstalled = TranscriptionServices.Runtime.IsInstalled;
        if (ModelMissing && !injectedTranscriber && Project.Prompt.OriginalTranscript is null) SetStatus(InstallFirst, StatusKind.Info);
        else SetStatus("Granska originalet, ändra prompten och välj bilder. Inget skickas automatiskt.");
        RefreshImages();
        UpdateControls();
        SetSizes(new(1180, 788), new(640, 480));
        Palette.Apply(this, (ThemeChoice)theme.SelectedIndex);
        Arrange();
        ActiveControl = draft;
        // Windows selects all text in a field that gets the focus first; one key would then replace the prompt.
        draft.Select(0, 0);
    }

    private VideoProject Project => edited.Current;

    private void ConnectParts()
    {
        cancel.Click += (_, _) => operationCancellation?.Cancel();
        draft.TextChanged += (_, _) => { if (!syncing && !closing) { edited.EditPrompt(prompt => prompt.Draft = draft.Text); UpdateBand(); } };
        language.SelectedIndexChanged += (_, _) =>
        {
            if (!syncing && language.SelectedIndex >= 0) edited.EditPrompt(prompt => prompt.Language = Languages[language.SelectedIndex]);
        };
        provider.SelectedIndexChanged += (_, _) =>
        {
            consent.Checked = false;
            UpdateControls();
            if (!syncing && provider.SelectedIndex >= 0) edited.EditPrompt(prompt => prompt.Provider = provider.SelectedIndex == 1 ? "external" : "local");
        };
        theme.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || theme.SelectedIndex < 0) return;
            Palette.Apply(this, (ThemeChoice)theme.SelectedIndex);
            try { new AppSettings { Theme = (ThemeChoice)theme.SelectedIndex }.Save(); }
            UpdateCovers();
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("Temat visas, men valet kunde inte sparas.", StatusKind.Error); }
        };
        images.ItemCheck += (_, e) =>
        {
            if (syncing || closing) return;
            var chosen = Rows.Where((_, i) => i == e.Index ? e.NewValue == CheckState.Checked : images.GetItemChecked(i)).Select(PathOf).ToList();
            edited.EditPrompt(prompt => prompt.SelectedImagePaths = chosen);
            UpdateBand();
        };
        images.SelectedIndexChanged += (_, _) => { if (!syncing) { ShowSelectedImage(); UpdateMoves(); } };
        band.StopSelected += (_, e) =>
        {
            if (e.Stop == WayStop.Record) RecordRequested?.Invoke(this, EventArgs.Empty);
            else if (ReviewRequested is { } review) review(this, EventArgs.Empty);
            else Owner?.Activate();
        };
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        band.SetStopEnabled(WayStop.Record, RecordRequested is not null);
        band.SetStopEnabled(WayStop.Review, ReviewRequested is not null || Owner is not null);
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
        var warning = edited.Transcript switch
        {
            TranscriptState.Outdated => "Originaltranskriptet gäller inte längre: ljudkällor eller tidslinje har ändrats. Transkribera igen innan du kopierar prompten.",
            TranscriptState.Unknown => "Kontrollera projektets källor och tidslinje före nästa transkribering.",
            _ => "",
        };
        stale = warning.Length > 0;
        if (staleWarning.Text != warning) staleWarning.Show(warning, StatusKind.Error);
        staleWarning.Visible = stale;
        UpdateTranscriptActions();
        UpdateBand();
        Arrange();
    }
    // Transcripts store machine names; the window shows the Swedish words used elsewhere in the app.
    private static string SourceLabel(string name) => name switch { "microphone" => "mikrofon", "system" => "datorljud", "mixed" => "blandat ljud", _ => name };
    private static string LanguageLabel(string code) => code switch { "sv" => "svenska", "en" => "engelska", "auto" or "" => "automatiskt", _ => code };
    private static string EngineLabel(string engine) => engine.StartsWith("external:", StringComparison.Ordinal)
        ? $"extern tjänst ({engine["external:".Length..]})" : $"lokal ({engine})";

    private void UpdateBand()
    {
        var prompt = Project.Prompt;
        band.SetStatus(WayStop.Record, PromptWords.Recorded(Project.DurationSeconds));
        band.SetStatus(WayStop.Review, PromptWords.Chosen(prompt.SelectedImagePaths.Count));
        band.SetStatus(WayStop.HandOver, busy ? jobWord : stale ? "Transkript inaktuellt" : prompt.OriginalTranscript is null ? "Inget transkript"
            : string.IsNullOrWhiteSpace(prompt.Draft) ? "Ingen text" : "Text klar");
    }

    private Task RegenerateDraftAsync()
    {
        var workspace = Project.Prompt;
        if (!string.IsNullOrWhiteSpace(workspace.Draft)
            && Question(new("Ersätta din redigerade prompt med ett nytt förslag från originalet?") { Title = "Skapa nytt promptförslag" },
                new("Behåll min text", DialogResult.No), new("Ersätt med nytt förslag", DialogResult.Yes, ButtonRole.Primary)) != DialogResult.Yes)
            return Task.CompletedTask;
        edited.EditPrompt(prompt => prompt.Draft = PromptBuilder.Build(prompt.OriginalTranscript, prompt.SelectedImagePaths.Count));
        syncing = true;
        try { draft.Text = workspace.Draft; } finally { syncing = false; }
        UpdateBand();
        return Task.CompletedTask;
    }
    private DialogResult Question(MessageText text, MessageChoice safe, MessageChoice other) => Ask?.Invoke(text) ?? MessageForm.Ask(this, text, safe, other);

    // Markings in open image editors must reach the files before they are shown or copied.
    private bool TrySaveOpenImages(string failure)
    {
        try { saveOpenImages?.Invoke(); return true; }
        catch (Exception e) when (ExpectedFailure.IsImage(e)) { SetStatus(failure, StatusKind.Error); return false; }
    }
    private Task CopyAsync(bool includeText, bool includeImages)
    {
        RefreshSources();
        if (includeImages && !TrySaveOpenImages("Bildens markeringar kunde inte sparas. Inget kopierades. Kontrollera ledigt utrymme och försök igen.")) return Task.CompletedTask;
        var text = includeText ? Project.Prompt.Draft : null;
        IReadOnlyList<string> paths = includeImages ? Project.Prompt.SelectedImagePaths.ToArray() : [];
        if (string.IsNullOrWhiteSpace(text) && paths.Count == 0) { SetStatus("Skriv en prompt eller välj minst en bild före kopiering.", StatusKind.Info); return Task.CompletedTask; }
        if (paths.Any(path => !Project.SelectedImagePaths.Contains(path, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("En vald promptbild saknas i projektets granskade bilder.");
        CopyBundle(text, paths);
        var warning = HasCoverWarning && paths.Count > 0 ? " " + coverWarning.Text : "";
        SetStatus($"Kopierat: {(includeText && !string.IsNullOrWhiteSpace(text) ? "prompttext" : "ingen text")} och {paths.Count} {(paths.Count == 1 ? "bild" : "bilder")}. Klistra in och kontrollera i mottagarappen.{warning}", warning.Length > 0 ? coverWarning.Kind : StatusKind.Done);
        return Task.CompletedTask;
    }
    private void SetStatus(string value, StatusKind kind = StatusKind.Plain) { if (!disposed && !IsDisposed) status.Show(value, kind); }
    // This window makes the prompt changes itself and has already shown them.
    private void ShowChange(ProjectChange change)
    {
        if (change == ProjectChange.Video) { RefreshSources(); UpdateCovers(); }
        else if (change == ProjectChange.Pictures) RefreshImages();
    }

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
            edited.Changed -= ShowChange;
            operationCancellation?.Cancel();
            var bitmap = preview.Image; preview.Image = null; bitmap?.Dispose();
        }
        base.Dispose(disposing);
        // The list draws the thumbnails, so it goes first.
        if (disposing) { thumbnails.Dispose(); tips.Dispose(); }
    }
}

/// <summary>The short words that the band shows under the stops.</summary>
internal static class PromptWords
    public static string MissingCovers(IReadOnlyList<int> missing, IReadOnlyList<int> unknown)
    {
        var first = missing.Count == 0 ? "" : $"Bild {Numbers(missing)} saknar en övertäckning. Ta om {(missing.Count == 1 ? "bilden" : "bilderna")}.";
        var second = unknown.Count == 0 ? "" : $"Det är okänt om bild {Numbers(unknown)} saknar en övertäckning. Kontrollera {(unknown.Count == 1 ? "bilden" : "bilderna")}.";
        return first.Length > 0 && second.Length > 0 ? $"{first} {second}" : first + second;
    }
    private static string Numbers(IReadOnlyList<int> rows) => rows.Count == 1 ? $"{rows[0]}" : $"{string.Join(", ", rows.SkipLast(1))} och {rows[^1]}";
{
    public static string Recorded(double seconds)
    {
        var whole = Math.Max(1, (int)Math.Round(seconds));
        return whole < 60 ? $"{whole} s inspelat" : $"{whole / 60} min {whole % 60} s inspelat";
    }
    public static string Chosen(int pictures) => pictures switch { 0 => "Inga bilder valda", 1 => "1 bild vald", _ => $"{pictures} bilder valda" };
    public static string Marks(int count) => count switch { 0 => "Inga markeringar", 1 => "1 markering", _ => $"{count} markeringar" };
}
