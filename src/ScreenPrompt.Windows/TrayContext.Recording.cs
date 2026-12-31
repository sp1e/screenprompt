using ScreenPrompt.Capture;
using ScreenPrompt.Media;

namespace ScreenPrompt;

/// <summary>What the app does around a recording: asks what to record, shows messages and opens the review. RecordingRun does the rest.</summary>
public sealed partial class TrayContext : IRecordingHost
{
    internal RecordingRun Recording { get; }
    internal Func<string?> ChooseRecordingCopy { get; set; } = () =>
    {
        using var picker = new SaveFileDialog { Filter = "MP4-video|*.mp4", FileName = $"ScreenPrompt-{DateTime.Now:yyyyMMdd-HHmmss}.mp4", Title = "Spara en kopia av inspelningen" };
        return picker.ShowOutsideVideo() == DialogResult.OK ? picker.FileName : null;
    };

    internal void ToggleRecording()
    {
        if (exiting || disposed) return;
        quickPanel?.Close();
        if (Recording.IsActive) _ = Recording.StopAsync();
        else if (!capturing) _ = Recording.StartAsync();
    }

    RecordingChoice? IRecordingHost.Choose(CatalogResult catalog)
    {
        using var setup = new RecordingSetupForm(catalog);
        if (setup.ShowDialog(home) != DialogResult.OK) return null;
        // Release heavy UI and hide it before collecting a display/area.
        home?.Hide();
        return new(setup.Request, setup.LiveTranscription, setup.TranscribeAfterStop, setup.TranscriptionLanguage);
    }
    bool IRecordingHost.ConfirmDiscard(IWin32Window owner) => TrayMessages.Discard(owner);
    void IRecordingHost.StartFailed(Exception error)
    {
        if (disposed || exitAfterStop) return;
        ShowCaptureError(error); home?.Show();
    }
    void IRecordingHost.Failed(Exception error) { if (!disposed) ShowCaptureError(error); }

    // The work folder is hidden and cleaned automatically, so a finished recording is never left without its path.
    async Task IRecordingHost.OfferCopyAsync(string video, Exception error)
    {
        while (!disposed && TrayMessages.OfferCopy(video, error))
        {
            if (ChooseRecordingCopy() is not { } destination) continue;
            try { await Task.Run(() => File.Copy(video, destination, true)); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowCaptureError(e); }
        }
    }

    void IRecordingHost.Deliver(EndedRecording ended)
    {
        if (ended is { Project: { } project, Work: { } session })
        {
            var review = CreateReview(project, session); review.Show();
            if (!exitAfterStop) review.OpenPrompt(ended.TranscribeAfterStop);
        }
        else home?.Show();
        if (disposed) return;
        // The worker reports the same thing both as an event and in its result.
        string?[] notices = exitAfterStop ? [ended.Warning] : [ended.StopReason, ended.Warning, .. ended.Notices];
        if (notices.OfType<string>().Distinct().ToArray() is { Length: > 0 } shown)
        {
            var toReview = !exitAfterStop && LatestReview() is not null && ended.Project is not null;
            TrayMessages.Tell(TrayMessages.Finished(exitAfterStop ? null : ended.StopReason, shown), toReview);
            if (toReview && !exiting && !disposed && LatestReview() is { } opened) BringForward(opened);
        }
        if (!disposed && ended.Leftovers is { } left) TrayMessages.FilesRemain(left.Notice, left.Folder);
    }
    void IRecordingHost.Settled() { if (exitAfterStop) ExitThread(); }
}
