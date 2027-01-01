namespace ScreenPrompt;

public sealed partial class VideoReviewForm
{
    private TaskCompletionSource<bool>? applicationExit;

    internal Task<bool> CloseForApplicationExitAsync()
    {
        if (disposed || IsDisposed) return Task.FromResult(true);
        if (applicationExit is { Task.IsCompleted: false }) return applicationExit.Task;
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        applicationExit = pending;
        if (!closing) Close();
        return pending.Task;
    }
    private void RejectApplicationExit()
    {
        applicationExit?.TrySetResult(false);
        applicationExit = null;
    }
    private void CancelClosing()
    {
        allowClose = false; closing = false; RejectApplicationExit();
        if (!disposed) { SetBusy(false); quietPreview = true; QueuePreview(); }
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
            catch (Exception error) when (ExpectedFailure.IsImage(error)) { edited.MarkUnsaved(); /* The question below remains: Yes tries again and reports, No discards. */ }
            // Image editors stay open while the project is written, so new markings bring the question back.
            while (edited.HasUnsavedWork && !DiagnosticMode)
            {
                var answer = AskToSave();
                if (answer == DialogResult.Cancel) return;
                if (answer == DialogResult.No) break;
                var destination = ChooseProjectPath();
                if (destination is null) return;
                SetBusy(true); SetMessage("Sparar projekt innan stängning…", StatusKind.Busy);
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
        if (failure is null || disposed) return;
        SetMessage(failure, StatusKind.Error);
        ShowError("Projektet är inte sparat", failure);
    }

    /// <summary>Yes saves the project, No closes without saving, and Cancel is the safe answer that keeps the window.</summary>
    private DialogResult AskToSave()
    {
        const string question = "Vill du spara ett redigerbart projekt innan du stänger?";
        const string explanation = "Projektet innehåller originalvideo och källjud. En redan kopierad videofil påverkas inte.";
        return Ask?.Invoke($"{question} {explanation}") ?? MessageForm.Ask(this, new MessageText(question, explanation) { Title = "Osparade redigeringar", Stacked = true },
            new("Fortsätt redigera", DialogResult.Cancel, ButtonRole.Quiet, Hint: "Esc"),
            new MessageChoice("Spara projektet", DialogResult.Yes, ButtonRole.Primary, UiIcon.Save),
            new MessageChoice("Stäng utan att spara", DialogResult.No, ButtonRole.DangerText));
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        applicationExit?.TrySetResult(true);
    }
}
