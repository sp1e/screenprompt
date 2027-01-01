using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

namespace ScreenPrompt;

public delegate Task<TranscriptDocument> PromptTranscriptionOperation(VideoProject project, string workDirectory,
    string language, string provider, bool externalConsent, IProgress<string>? progress, CancellationToken cancellationToken);

public sealed partial class PromptReviewForm
{
    private const string InstallFirst = "Installera den lokala modellen först. Transkriberingen behöver sedan inget nätverk.";
    private static readonly string[] Languages = ["auto", "sv", "en"];
    private readonly PromptTranscriptionOperation transcribe;
    private readonly bool injectedTranscriber;
    private CancellationTokenSource? operationCancellation;
    private Task operationTask = Task.CompletedTask;
    private string jobWord = "Transkriberar";
    // Checking the model reads the whole file, so the window remembers the answer between jobs.
    private bool modelInstalled;
    private bool busy;
    private bool stale;

    private bool External => provider.SelectedIndex == 1;
    private bool ShowsModel => !External && modelInstalled && !busy;
    private bool ModelMissing => !External && !modelInstalled;
    private bool CanTranscribe => !ModelMissing || injectedTranscriber;

    public Task StartDefaultTranscriptionAsync()
    {
        if (disposed || closing || busy || !Project.Prompt.AutoTranscribe || Project.Prompt.OriginalTranscript is not null
            || Project.Prompt.Provider != "local" || !TranscriptionServices.Runtime.IsInstalled) return Task.CompletedTask;
        return BeginTranscriptionAsync("local", false);
    }

    private Task StartTranscriptionAsync()
    {
        var external = External;
        if (external && !consent.Checked) { SetStatus("Godkänn ljudöverföring för detta jobb innan du väljer extern transkribering.", StatusKind.Info); return Task.CompletedTask; }
        if (!external && !injectedTranscriber && !TranscriptionServices.Runtime.IsInstalled)
        { RefreshModelStatus(); SetStatus(InstallFirst, StatusKind.Info); return Task.CompletedTask; }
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
            var result = await transcribe(snapshot, workDirectory, snapshot.Prompt.Language, selectedProvider, approved, JobProgress(), token);
            token.ThrowIfCancellationRequested();
            if (closing || disposed || !ReferenceEquals(Project.Prompt, workspace)) return;
            // Publish only a complete successful job; user-edited drafts survive retranscription.
            var proposed = string.IsNullOrWhiteSpace(workspace.Draft) ? PromptBuilder.Build(result, workspace.SelectedImagePaths.Count) : null;
            if (proposed?.Length > PromptWorkspace.MaximumTextCharacters) throw new InvalidDataException("Promptförslaget överskrider projektets textgräns.");
            edited.EditPrompt(prompt =>
            {
                prompt.OriginalTranscript = result;
                if (proposed is not null) prompt.Draft = proposed;
            });
            RefreshImages();
            if (string.IsNullOrWhiteSpace(result.Text)) SetStatus("Inget tal hittades. Du kan skriva prompten själv.", StatusKind.Info);
            else SetStatus("Transkriptet är klart. Granska originalet och prompten före kopiering.", StatusKind.Done);
        }, "Transkriberar", "Förbereder valt ljud för transkribering…");
    }

    private Task InstallModelAsync()
    {
        if (Question(new("Installera lokal transkribering?", "Hämta lokal CPU-motor (cirka 8,2 MB) och flerspråkig modell (cirka 59,7 MB) från GitHub och Hugging Face? Filerna integritetskontrolleras. Inget inspelat ljud skickas.") { Title = "Installera lokal transkribering" },
            new("Avbryt", DialogResult.Cancel), new("Hämta och installera", DialogResult.OK, ButtonRole.Primary, UiIcon.Download)) != DialogResult.OK) return Task.CompletedTask;
        return RunJobAsync(async token =>
        {
            await TranscriptionServices.Runtime.InstallAsync(JobProgress(), token);
            if (!disposed && !closing) { RefreshModelStatus(); SetStatus("Lokal modell installerad. Välj Transkribera när du vill köra jobbet.", StatusKind.Done); }
        }, "Installerar modell", "Hämtar och kontrollerar modellfiler…");
    }

    private Progress<string> JobProgress() => new(value => { if (busy && !closing && !disposed) SetStatus(value, KindOf(value)); });
    /// <summary>The engine reports in words. A finished step gets a check mark, a finding without speech an information mark, and the rest is work in progress.</summary>
    internal static StatusKind KindOf(string progress) =>
        progress.StartsWith("Inget tal", StringComparison.Ordinal) || progress.Contains("digital tystnad", StringComparison.Ordinal) ? StatusKind.Info
        : progress.Contains(" klart för granskning", StringComparison.Ordinal) || progress.EndsWith(" klara.", StringComparison.Ordinal) ? StatusKind.Done : StatusKind.Busy;

    private Task RunJobAsync(Func<CancellationToken, Task> action, string word, string notice)
    {
        if (busy || closing || disposed) return operationTask;
        busy = true;
        jobWord = word;
        operationCancellation = new();
        UpdateControls();
        SetStatus(notice, StatusKind.Busy);
        operationTask = ExecuteJobAsync(action, operationCancellation);
        return operationTask;
    }
    private async Task ExecuteJobAsync(Func<CancellationToken, Task> action, CancellationTokenSource cancellation)
    {
        try { await action(cancellation.Token); }
        catch (OperationCanceledException) { if (!closing && !disposed) SetStatus("Jobbet avbröts. Föregående transkript och prompt finns kvar.", StatusKind.Info); }
        catch (Exception e) when (HasOwnExplanation(e)) { if (!closing && !disposed) SetStatus($"{e.Message} Föregående transkript och prompt finns kvar.", StatusKind.Error); }
        catch (Exception)
        { if (!closing && !disposed) SetStatus("Transkriberingen misslyckades. Föregående transkript och prompt finns kvar. Kontrollera källjud, modell och tjänsteinställningar.", StatusKind.Error); }
        finally
        {
            cancellation.Dispose();
            if (ReferenceEquals(operationCancellation, cancellation)) operationCancellation = null;
            busy = false;
            if (!disposed && !closing) UpdateControls();
        }
    }
    // These errors carry a Swedish text that says what to do. Other messages can come from the system or a service.
    private static bool HasOwnExplanation(Exception error) => error is TimeoutException or MediaProcessException || error.Message == TranscriptionLimits.TooLong;

    private void RefreshModelStatus() { modelInstalled = TranscriptionServices.Runtime.IsInstalled; UpdateControls(); }

    /// <summary>Sets what can be used and seen from the job, the service and the model. External settings and consent only matter once
    /// the external service is chosen. The text and the copy buttons stay available while a job runs.</summary>
    private void UpdateControls()
    {
        // Without the model the install button stands in the place of the transcription.
        var start = CanTranscribe ? transcribeButton : installModel;
        var hadFocus = busy ? start.Focused : cancel.Focused;
        foreach (var control in new Control[] { language, provider, images, configureExternal, installModel }) control.Enabled = !busy;
        consent.Enabled = !busy && External;
        transcribeButton.Enabled = !busy && CanTranscribe;
        transcribeButton.Visible = CanTranscribe;
        UpdateTranscriptActions();
        UpdateMoves();
        cancel.Enabled = cancel.Visible = busy;
        configureExternal.Visible = consent.Visible = consentCard.Visible = External;
        installModel.Visible = ModelMissing;
        // The install button already says the model is missing.
        modelStatus.Visible = ShowsModel;
        if (hadFocus) (busy ? cancel : start).Focus();
        UpdateBand();
        Arrange();
    }

    /// <summary>Transcribing is what the row is for until there is a transcript that still holds, and a new suggestion needs a transcript to
    /// start from. Called before Arrange, because the weight changes the width of the button.</summary>
    private void UpdateTranscriptActions()
    {
        var missing = Project.Prompt.OriginalTranscript is null;
        var role = transcribeButton.Enabled && (missing || stale) ? ButtonRole.Strong : ButtonRole.Secondary;
        if (transcribeButton.Role != role) { transcribeButton.Role = role; transcribeButton.Invalidate(); }
        regenerate.Enabled = !busy && !missing;
    }
}
