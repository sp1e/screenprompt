using ScreenPrompt.Capture;
using ScreenPrompt.Media;

namespace ScreenPrompt;

internal enum RecordingPhase { Idle, Starting, Recording, Stopping }

/// <summary>What the user chose before the recording.</summary>
internal sealed record RecordingChoice(CaptureRequest Request, bool LiveTranscription, bool TranscribeAfterStop, string Language);

/// <summary>A recording that has ended. Project and Work are set when there is something to review, and the receiver then owns Work.
/// Leftovers is set when a discarded recording left files on disk.</summary>
internal sealed record EndedRecording(VideoProject? Project, WorkSession? Work, bool TranscribeAfterStop, string? StopReason, string? Warning,
    IReadOnlyList<string> Notices, (string? Notice, string? Folder)? Leftovers);

/// <summary>What a recording needs from the app around it: the questions, the messages and somewhere to deliver the result.</summary>
internal interface IRecordingHost
{
    /// <summary>Asks what to record. Null when the user declined. The app's own windows are out of the way when it returns a choice.</summary>
    RecordingChoice? Choose(CatalogResult catalog);
    bool ConfirmDiscard(IWin32Window owner);
    void StartFailed(Exception error);
    void Failed(Exception error);
    /// <summary>The recording is finished but cannot be reviewed.</summary>
    Task OfferCopyAsync(string video, Exception error);
    void Deliver(EndedRecording ended);
    /// <summary>Called last, whenever the run is idle again after a start or a stop.</summary>
    void Settled();
}

/// <summary>One recording at a time, from the question of what to record until everything is released. It owns the recorder, the work folder,
/// the bar and the drawing layer. Used from the user interface thread.</summary>
internal sealed class RecordingRun(IRecordingHost host, Control dispatcher, bool shortcutWorks, CancellationToken lifetime, bool captureShortcutWorks = true)
{
    private const int MaxPictures = 100;
    private readonly List<double> bookmarks = [];
    private readonly List<string> stopNotices = [];
    private List<TakenPicture> pictures = [];
    private readonly Dictionary<string, double> snapshotTimes = new(StringComparer.OrdinalIgnoreCase);
    private RecordingChoice? choice;
    private CaptureClient? client;
    private WorkSession? work;
    private RecordingBarForm? bar;
    private RecordingInkOverlay? ink;
    private LiveTranscriptionSession? liveText;
    private CancellationTokenSource? starting;

    public RecordingPhase Phase { get; private set; }
    /// <summary>A recording runs or is about to start or end, so that a window that opens now could end up in it.</summary>
    public bool HidesWindows => Phase != RecordingPhase.Idle;
    /// <summary>The recorder is at work, also while it finishes the file.</summary>
    public bool IsActive => Phase is RecordingPhase.Recording or RecordingPhase.Stopping;
    /// <summary>The bar has opened, without taking the focus from the window the user is in.</summary>
    public event Action? BarShown;
    public double ElapsedSeconds => client?.ElapsedSeconds ?? 0;

    /// <summary>Returns false when there is no bar to show.</summary>
    public bool ShowBar()
    {
        if (bar is not { IsDisposed: false }) return false;
        bar.Activate();
        return true;
    }

    public async Task StartAsync()
    {
        if (Phase != RecordingPhase.Idle) return;
        Phase = RecordingPhase.Starting;
        using var startLifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        using var preparation = new RecordingPreparationForm(() => startLifetime.Cancel());
        starting = startLifetime;
        try
        {
            preparation.Show();
            await MediaTools.RequireAsync(startLifetime.Token);
            var catalog = await CaptureClient.CatalogAsync(Path.Combine(AppPaths.Root, "catalog"), startLifetime.Token);
            if (lifetime.IsCancellationRequested) return;
            preparation.Hide();
            choice = host.Choose(catalog);
            if (choice is null) return;
            await BeginAsync(choice, preparation, startLifetime.Token);
        }
        catch (Exception e)
        {
            // Nothing awaits this method, and the recorder may already be running. It is therefore stopped after an unexpected failure too.
            // The phase remains Starting, so that the message stays out of a new recording and the shortcut waits for the answer.
            if (!ExpectedFailure.Is(e)) Program.WriteErrorReport(e);
            await ReleaseAsync();
            host.StartFailed(e);
        }
        finally
        {
            preparation.Complete();
            starting = null;
            if (Phase == RecordingPhase.Starting) { Phase = RecordingPhase.Idle; host.Settled(); }
        }
    }
    public void CancelStart() => starting?.Cancel();

    private async Task BeginAsync(RecordingChoice chosen, RecordingPreparationForm preparation, CancellationToken token)
    {
        var request = chosen.Request;
        work = new WorkSession(Path.Combine(AppPaths.Root, "work"));
        request.OutputDirectory = work.DirectoryPath;
        var bounds = request.Target.Kind == "window" ? RecordingWindows.Bounds(request.Target.WindowHandle)
            : new Rectangle(request.Target.X, request.Target.Y, request.Target.Width, request.Target.Height);
        if (bounds.Width < 8 || bounds.Height < 8) throw new IOException("Det valda inspelningsområdet är för litet.");
        bookmarks.Clear(); pictures = []; snapshotTimes.Clear(); stopNotices.Clear();
        await Task.Delay(180, token);
        preparation.Show();
        // A message that was already open stays open, but outside the recording.
        foreach (var message in Application.OpenForms.OfType<MessageForm>()) RecordingWindows.ExcludeFromCapture(message.Handle);
        client = await CaptureClient.StartAsync(request, token);
        token.ThrowIfCancellationRequested();
        preparation.Hide();
        FollowClient(client);
        ink = new RecordingInkOverlay(bounds, work.DirectoryPath, () => ElapsedSeconds);
        ink.Show();
        if (!ink.CanExcludeFromCapture && request.Target.Kind != "window")
            throw new IOException("Windows kunde inte undanta ritlagret från inspelningen. Prova fönsterinspelning.");
        ShowBar(client, request, ink);
        if (chosen.LiveTranscription)
            liveText = new LiveTranscriptionSession(work.DirectoryPath, request.Microphone && request.TranscribeMicrophone, request.SystemAudio && request.TranscribeSystemAudio,
                chosen.Language, () => ElapsedSeconds, text => { if (!lifetime.IsCancellationRequested && bar is { IsDisposed: false }) bar.ShowLiveText(text); }, lifetime);
        Phase = RecordingPhase.Recording;
        _ = ObserveCompletionAsync(client);
    }
    private void ShowBar(CaptureClient active, CaptureRequest request, RecordingInkOverlay layer)
    {
        var opened = bar = new(active, request, layer, shortcutWorks, captureShortcutWorks);
        opened.StopRequested += () => _ = StopAsync();
        opened.CancelRequested += () => { if (host.ConfirmDiscard(opened)) _ = StopAsync(discard: true); };
        opened.SnapshotRequested += () => _ = TakePictureAsync();
        opened.Show();
        if (!shortcutWorks) opened.ShowNotice("Inspelningens kortkommando är upptaget. Använd knappen Stoppa och granska.");
        BarShown?.Invoke();
    }
    // The recorder reports from its own thread, and a report can arrive after its recording has been released.
    private void FollowClient(CaptureClient active)
    {
        void Post(Action action)
        {
            if (!dispatcher.IsDisposed) dispatcher.BeginInvoke(() => { if (client == active) action(); });
        }
        active.SnapshotSaved += path => Post(() => KeepPicture(path));
        active.Warning += text => Post(() => { if (Phase == RecordingPhase.Stopping) stopNotices.Add(text); else bar?.ShowNotice(text); });
    }
    // The recorder also ends by itself, for example at the time limit.
    private async Task ObserveCompletionAsync(CaptureClient active)
    {
        try { await active.Completion; }
        catch (Exception e) when (ExpectedFailure.Is(e)) { /* StopAsync below reports the failure and releases the worker. */ }
        if (client == active) await StopAsync();
    }

    public async Task TakePictureAsync()
    {
        if (Phase != RecordingPhase.Recording || client is null) return;
        try
        {
            if (bookmarks.Count >= MaxPictures) { bar?.ShowNotice("100 bilder är markerade. Fler bildrutor kan hämtas efter stopp.", StatusKind.Info); return; }
            var name = $"snapshot-{Guid.NewGuid():N}.png";
            snapshotTimes[name] = client.ElapsedSeconds;
            bookmarks.Add(snapshotTimes[name]);
            await client.SnapshotAsync(name);
        }
        catch (Exception e) when (ExpectedFailure.Is(e)) { host.Failed(e); }
    }
    private void KeepPicture(string path)
    {
        if (work is null || ink is null || lifetime.IsCancellationRequested || Phase == RecordingPhase.Stopping) return;
        try
        {
            using var source = Image.FromFile(path);
            using var flattened = new Bitmap(source);
            using (var graphics = Graphics.FromImage(flattened))
            using (var layer = ink.CurrentInk()) graphics.DrawImage(layer, new Rectangle(Point.Empty, flattened.Size));
            var selected = Path.Combine(work.DirectoryPath, $"selected-{Guid.NewGuid():N}.png");
            flattened.Save(selected, System.Drawing.Imaging.ImageFormat.Png);
            pictures.Add(TakenPicture.FromRecording(snapshotTimes[Path.GetFileName(path)], selected));
            bar?.ShowNotice($"Bild {pictures.Count} tagen. Du kan markera och kopiera bildrutor efter stopp.", StatusKind.Plain, UiIcon.Camera);
        }
        catch (Exception e) when (ExpectedFailure.Is(e)) { host.Failed(e); }
    }

    public async Task StopAsync(bool discard = false)
    {
        if (Phase != RecordingPhase.Recording || client is null) return;
        Phase = RecordingPhase.Stopping;
        var stopReason = discard ? null : bar?.FollowTarget();
        bar?.Finalizing(); ink?.Hide();
        WorkSession? reviewWork = null;
        VideoProject? project = null;
        CaptureResult? result = null;
        string? discardNotice = null;
        try
        {
            await StopLiveTextAsync();
            if (discard) discardNotice = await client.CancelAsync();
            else
            {
                result = await client.StopAsync();
                project = await ReadProjectAsync(result);
                reviewWork = work; work = null;
            }
        }
        catch (Exception e)
        {
            // Nothing awaits this method, so an unexpected failure must be shown here as well.
            if (!ExpectedFailure.Is(e)) Program.WriteErrorReport(e);
            if (result is not null && File.Exists(result.VideoPath)) await host.OfferCopyAsync(result.VideoPath, e); else host.Failed(e);
        }
        finally
        {
            var folder = work?.DirectoryPath;
            var transcribe = choice?.TranscribeAfterStop ?? true;
            var clean = await ReleaseAsync(discard);
            Phase = RecordingPhase.Idle;
            host.Deliver(new(project, reviewWork, transcribe, result is null ? null : stopReason, result?.Warning, result is null ? [] : [.. stopNotices],
                discard && !clean ? (discardNotice, folder) : null));
            host.Settled();
        }
    }
    private async Task<VideoProject> ReadProjectAsync(CaptureResult result)
    {
        var info = await new MediaEngine().ProbeAsync(result.VideoPath);
        var drawn = ink is null ? [] : await ink.SealAsync(info.DurationSeconds, new(info.Width, info.Height));
        return new()
        {
            SourcePath = result.VideoPath, DurationSeconds = info.DurationSeconds, Width = info.Width, Height = info.Height,
            TrimEnd = info.DurationSeconds, AudioTracks = result.AudioTracks.Select(t => new AudioTrack(t.Name, t.Path, t.OffsetSeconds)).ToList(),
            TranscribeMicrophone = result.TranscribeMicrophone, TranscribeSystemAudio = result.TranscribeSystemAudio,
            IncludeMicrophone = choice?.Request.Microphone ?? false, IncludeSystemAudio = choice?.Request.SystemAudio ?? false,
            Bookmarks = bookmarks.Where(t => t >= 0 && t < info.DurationSeconds).ToList(),
            SelectedImagePaths = [.. pictures.Select(picture => picture.Path)],
            TakenPictures = [.. pictures.Select(picture => picture with { SourceSeconds = Math.Clamp(picture.SourceSeconds, 0, info.DurationSeconds) })],
            Overlays = drawn,
            Prompt = new() { AutoTranscribe = choice?.TranscribeAfterStop ?? true, Language = choice?.Language ?? "auto", LiveTranscription = choice?.LiveTranscription ?? false },
        };
    }

    /// <summary>Returns false when a discarded recording left files on disk.</summary>
    private async Task<bool> ReleaseAsync(bool discard = false)
    {
        await StopLiveTextAsync();
        bar?.Finalizing(); bar?.Close(); bar?.Dispose(); bar = null;
        ink?.Close(); ink?.Dispose(); ink = null;
        var recorder = client; client = null;
        if (recorder is not null) await recorder.DisposeAsync();
        var folder = work; work = null; choice = null;
        // The worker has exited and released its files. A discarded recording has nothing on the clipboard that must survive.
        if (discard && folder is not null) return await Task.Run(folder.TryDiscard);
        folder?.Dispose(); return true;
    }
    private async Task StopLiveTextAsync()
    {
        var live = liveText; liveText = null;
        if (live is null) return;
        try { await live.DisposeAsync(); }
        // The preview is optional. Its failure must never keep a finished recording from the review.
        catch (Exception e) { Program.WriteErrorReport(e); }
    }
}
