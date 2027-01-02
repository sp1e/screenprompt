using ScreenPrompt;
using ScreenPrompt.Capture;
using ScreenPrompt.Media;

/// <summary>Drives RecordingRun by itself, with a host that answers without any window of the app.</summary>
internal static partial class Program
{
    private static void VerifyRecordingRun(string root, string video)
    {
        RunAlone("run.delivers-the-recording-and-settles-last", root, video, "", async (run, host) =>
        {
            await run.StartAsync();
            Equal(RecordingPhase.Recording, run.Phase, "Phase after the start");
            await run.StartAsync();
            Equal(1, host.Questions, "A second start asked again");
            await run.TakePictureAsync();
            await Until(() => Application.OpenForms.OfType<RecordingBarForm>().Any(bar => Texts(bar).Contains("Bild 1 tagen")), "picture notice");
            var stop = run.StopAsync();
            Equal(RecordingPhase.Stopping, run.Phase, "Phase during the stop");
            Require(run.HidesWindows && run.IsActive, "A stopping recording let a window open in it");
            await run.StopAsync(discard: true);
            await stop;
            var ended = host.Ended.Single();
            Require(ended is { Project.SelectedImagePaths.Count: 1, Project.TakenPictures: [{ Origin: PictureOrigin.Recording }], Project.Bookmarks.Count: <= 1, Work: not null, Leftovers: null } && File.Exists(ended.Project!.SourcePath), "The delivered recording is incomplete");
            Equal("choose Starting, deliver Idle, settled Idle", host.Log, "Calls to the host");
            Require(!run.ShowBar() && !Application.OpenForms.OfType<RecordingBarForm>().Any(), "The bar remained");
            ended.Work!.Dispose();
        });
        RunAlone("run.declined-question-leaves-nothing", root, video, "", async (run, host) =>
        {
            host.Choice = null;
            await run.StartAsync();
            Equal("choose Starting, settled Idle", host.Log, "Calls to the host");
            Require(Sessions().Length == 0, "A declined recording has a work folder");
        });
        RunAlone("run.failed-start-is-reported-before-a-new-one-is-possible", root, video, "", async (run, host) =>
        {
            host.Choice!.Request.Target = host.Choice.Request.Target with { Width = 4 };
            await run.StartAsync();
            Equal("choose Starting, start-failed Starting, settled Idle", host.Log, "Calls to the host");
            Require(!Application.OpenForms.OfType<RecordingBarForm>().Any() && !Application.OpenForms.OfType<RecordingPreparationForm>().Any(), "A window remained");
        });
        RunAlone("run.unexpected-failure-in-the-start-is-reported", root, video, "", async (run, host) =>
        {
            host.Choice = new(null!, false, false, "auto");
            await run.StartAsync();
            Equal("choose Starting, start-failed Starting, settled Idle", host.Log, "Calls to the host");
            Require(!Application.OpenForms.OfType<RecordingPreparationForm>().Any(), "A window remained");
        });
        RunAlone("run.cancelled-start-can-be-followed-by-a-recording", root, video, "", async (run, host) =>
        {
            var start = run.StartAsync(); run.CancelStart();
            await start;
            Equal(RecordingPhase.Idle, run.Phase, "Phase after a cancelled start");
            Require(host.Questions == 0 && host.Ended.Count == 0, "A cancelled start went on");
            await run.StartAsync();
            Equal(RecordingPhase.Recording, run.Phase, "Phase after the next start");
            await run.StopAsync(discard: true);
            Require(host.Ended.Single() is { Project: null, Work: null, Leftovers: null } && Sessions().Length == 0, "A discarded recording was delivered or kept");
        });
        RunAlone("run.recorder-that-ends-by-itself-is-delivered-once", root, video, "closed-pipe", async (run, host) =>
        {
            await run.StartAsync();
            await Until(() => host.Ended.Count > 0 && run.Phase == RecordingPhase.Idle, "delivered recording");
            await run.StopAsync();
            Require(host.Ended.Single() is { Project: not null, Work: { } work } && host.Log.EndsWith("deliver Idle, settled Idle", StringComparison.Ordinal), "Not delivered once: " + host.Log);
            host.Ended[0].Work!.Dispose();
        });
    }

    private static string[] Sessions() => Directory.Exists(Path.Combine(AppPaths.Root, "work")) ? Directory.GetDirectories(Path.Combine(AppPaths.Root, "work"), "session-*") : [];
    private static void RunAlone(string name, string root, string video, string mode, Func<RecordingRun, SilentHost, Task> action) => RunUi(name, async () =>
    {
        using var data = DataRoot(Path.Combine(root, "run", "r" + ++recordingRoots));
        using var worker = Variable(FakeMode, mode); using var source = Variable(FakeVideo, video);
        using var dispatcher = new Control(); _ = dispatcher.Handle;
        using var lifetime = new CancellationTokenSource();
        var host = new SilentHost();
        var run = host.Run = new RecordingRun(host, dispatcher, true, lifetime.Token);
        await action(run, host);
    });

    private sealed class SilentHost : IRecordingHost
    {
        private readonly List<string> log = [];
        public RecordingRun? Run { get; set; }
        public RecordingChoice? Choice { get; set; } = new(new CaptureRequest { Target = FakeCatalog().Displays[0] }, false, false, "auto");
        public int Questions { get; private set; }
        public List<EndedRecording> Ended { get; } = [];
        public string Log => string.Join(", ", log);
        private void Note(string call) => log.Add(call + " " + Run!.Phase);

        public RecordingChoice? Choose(CatalogResult catalog) { Questions++; Note("choose"); return Choice; }
        public bool ConfirmDiscard(IWin32Window owner) => true;
        public void StartFailed(Exception error) => Note("start-failed");
        public void Failed(Exception error) => Note("failed " + error.Message);
        public Task OfferCopyAsync(string video, Exception error) { Note("offer-copy " + error.Message); return Task.CompletedTask; }
        public void Deliver(EndedRecording ended) { Ended.Add(ended); Note("deliver"); }
        public void Settled() => Note("settled");
    }
}
