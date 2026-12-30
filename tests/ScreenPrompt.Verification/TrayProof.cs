using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ScreenPrompt;
using ScreenPrompt.Capture;
using ScreenPrompt.CaptureWorker;
using ScreenPrompt.Media;

/// <summary>Drives the real tray flow against a stand-in recorder. No screen, microphone or registry value is touched.</summary>
internal static partial class Program
{
    private const string FakeMode = "SCREENPROMPT_FAKE_WORKER", FakeVideo = "SCREENPROMPT_FAKE_VIDEO", FakeWindow = "SCREENPROMPT_FAKE_WINDOW";
    private static readonly Rectangle SyntheticScreen = new(60, 60, 320, 200);

    private static void VerifyTray(string[] args, string root)
    {
        if (Argument(args, "--video-source") is not { } video)
        {
            Results.Add(new("tray.recording-flows", "skipped", "No synthetic video source supplied."));
            return;
        }
        video = Path.GetFullPath(video);
        InstallFakeWorker();
        try
        {
            VerifySetup();
            VerifyTrayWindows(root);
            VerifyRecordingFlows(root, video);
            VerifyCaptureClient(root, video);
        }
        finally { RemoveFakeWorker(); }
    }

    private static void VerifySetup()
    {
        RunUi("setup.every-quality-is-accepted-by-the-recorder", async () =>
        {
            for (var quality = 0; quality < 3; quality++)
            {
                using var setup = new RecordingSetupForm(FakeCatalog()) { DiagnosticMode = true };
                setup.Show();
                Named<ComboBox>(setup, "Vad vill du spela in?").SelectedIndex = 2;
                Named<ComboBox>(setup, "Bildkvalitet").SelectedIndex = quality;
                Labelled<Button>(setup, "Starta inspelning").PerformClick();
                Equal(DialogResult.OK, setup.DialogResult, "Setup was not accepted");
                setup.Request.OutputDirectory = AppPaths.Root;
                CaptureValidation.Validate(setup.Request);
            }
            await Task.CompletedTask;
        });
        RunUi("setup.area-selection-keeps-the-dialog-and-its-choices", async () =>
        {
            using var setup = new RecordingSetupForm(FakeCatalog());
            var area = new Rectangle(Screen.PrimaryScreen!.Bounds.Location + new Size(20, 30), new(240, 160));
            double during = -1;
            setup.PickArea = () => { during = setup.Opacity; return area; };
            var answer = ShowModal(() => setup.ShowDialog());
            await Until(() => setup.Visible, "setup dialog");
            Named<ComboBox>(setup, "Bildkvalitet").SelectedIndex = 0;
            Labelled<Button>(setup, "Markera område…").PerformClick();
            await Until(() => during >= 0, "area selection");
            await Task.Delay(200);
            Require(!answer.IsCompleted && !setup.IsDisposed && setup.Visible, "Selecting an area ended the setup dialog");
            Equal(0d, during, "Setup dialog covered the area selection");
            Equal(1d, setup.Opacity, "Setup dialog stayed invisible");
            Labelled<Button>(setup, "Starta inspelning").PerformClick();
            Equal(DialogResult.OK, await answer, "Setup result");
            Equal("area", setup.Request.Target.Kind, "Target kind");
            Equal(area, new Rectangle(setup.Request.Target.X, setup.Request.Target.Y, setup.Request.Target.Width, setup.Request.Target.Height), "Selected area");
            Equal(1920, setup.Request.MaxWidth, "Quality chosen before the area selection");
        });
    }

    private static void VerifyTrayWindows(string root)
    {
        RunUi("capture.shortcut-keeps-an-open-text-dialog", async () =>
        {
            using var tray = new TrayContext(true, false, null);
            var home = await Shown<HomeForm>();
            var answer = ShowModal(() => TextDialog.Ask(home, "Syntetisk text", "Prov", "Kopiera"));
            var dialog = await Shown<TextDialog>();
            Named<TextBox>(dialog, "Text").Text = "En lång syntetisk text";
            var captured = false;
            double during = -1;
            tray.PickRegion = () =>
            {
                during = dialog.Opacity; captured = true;
                Require(!home.Visible, "The main window covered the capture");
                tray.ToggleRecording(); // The recording shortcut must not open a dialog under the selection surface.
                return Solid(Color.Red);
            };
            tray.CaptureRegion();
            await Until(() => captured, "capture");
            var editor = await Shown<EditorForm>();
            await Task.Delay(200);
            Require(!answer.IsCompleted && dialog.Visible, "Capturing ended the open text dialog");
            Require(!Application.OpenForms.OfType<RecordingPreparationForm>().Any() && !Application.OpenForms.OfType<RecordingSetupForm>().Any(), "Recording started during a capture");
            Equal(0d, during, "The text dialog was visible to the capture");
            Require(dialog.Opacity == 1 && home.Visible, "Windows were not restored");
            Labelled<Button>(dialog, "Kopiera").PerformClick();
            Equal("En lång syntetisk text", await answer, "Typed text");
            editor.Close();
        });
        RunUi("tray.damaged-import-shows-the-swedish-reason", async () =>
        {
            using var tray = new TrayContext(false, false, null);
            static async Task Damaged() { await Task.Yield(); throw new InvalidDataException("Projektet är skadat."); }
            tray.TrackImport(Damaged());
            var message = await MessageShown("Projektet är skadat.");
            await Answer(message, DialogResult.OK);
        });
        RunUi("tray.starts-when-the-data-folder-is-behind-a-junction", async () =>
        {
            var target = Path.Combine(root, "junction-target"); Directory.CreateDirectory(Path.Combine(target, "work"));
            var link = Path.Combine(root, "junction");
            using (var command = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!)
                await command.WaitForExitAsync();
            Require(Directory.Exists(link), "Junction fixture missing");
            try
            {
                using var data = DataRoot(link);
                using var tray = new TrayContext(false, false, null);
            }
            finally { Directory.Delete(link); }
        });
        RunUi("tray.exit-stops-when-a-window-declines", async () =>
        {
            using var tray = new TrayContext(true, false, null);
            var home = await Shown<HomeForm>();
            var exited = false; tray.ThreadExit += (_, _) => exited = true;
            var declines = true; var asked = 0;
            using var editor = new Form { Text = "Syntetisk editor", ShowInTaskbar = false };
            editor.FormClosing += (_, e) => { asked++; e.Cancel = declines; };
            editor.Show();
            tray.ExitThread();
            await Until(() => asked > 0, "exit question");
            await Task.Delay(300);
            Require(!exited && !editor.IsDisposed && !home.IsDisposed, "Exit went on after a window declined");
            // The app must stay fully usable after a declined exit.
            var captured = false;
            tray.PickRegion = () => { captured = true; return null; };
            tray.CaptureRegion();
            await Until(() => captured, "capture after a declined exit");
            await Until(() => home.Visible, "restored main window");
            declines = false;
            var dialog = ShowModal(() => TextDialog.Ask(home, "Syntetisk text", "Prov"));
            await Shown<TextDialog>();
            tray.ExitThread();
            await Until(() => exited, "exit");
            Require(asked == 2 && editor.IsDisposed && home.IsDisposed && await dialog is null, "Windows survived the exit");
        });
    }

    private static void VerifyRecordingFlows(string root, string video)
    {
        RunRecording("recording.snapshot-works-with-swedish-letters-in-the-path", root, video, "", async (tray, bar) =>
        {
            tray.CaptureRegion(); // Takes a still while a recording is running.
            await Until(() => Texts(bar).Contains("Bild 1 tagen"), "snapshot notice; bar shows: " + Texts(bar));
            tray.ToggleRecording();
            await CloseReview();
        });
        RunRecording("recording.failed-snapshot-is-explained", root, video, "no-snapshot", async (tray, bar) =>
        {
            tray.CaptureRegion();
            await Until(() => Texts(bar).Contains("Bilden kunde inte tas just nu."), "snapshot warning");
            tray.ToggleRecording();
            var review = await Shown<VideoReviewForm>();
            var project = (VideoProject)typeof(VideoReviewForm).GetField("project", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(review)!;
            Equal(1, project.Bookmarks.Count, "The bookmark is the fallback for a failed still");
            await CloseReview();
        });
        RunRecording("recording.dialogs-are-excluded-from-the-video", root, video, "", async (tray, bar) =>
        {
            var ink = Application.OpenForms.OfType<RecordingInkOverlay>().Single();
            Labelled<CheckBox>(bar, "Ritläge").Checked = true;
            Named<ComboBox>(bar, "Ritverktyg").SelectedIndex = (int)AnnotationTool.Text;
            PostMessage(ink.Handle, 0x0201, 1, (40 << 16) | 40);
            var text = await Shown<TextDialog>();
            var textExcluded = IsExcluded(text.Handle);
            text.Close();
            await Until(() => text.IsDisposed, "closed text dialog");
            bar.BeginInvoke(() => Labelled<Button>(bar, "Färg…").PerformClick());
            var color = await NativeDialog();
            var colorExcluded = IsExcluded(color);
            await Answer(color, DialogResult.Cancel);
            bar.BeginInvoke(() => Labelled<Button>(bar, "Kasta inspelning").PerformClick());
            var discard = await MessageShown("Kasta den här inspelningen?");
            var discardExcluded = IsExcluded(discard);
            // Only the dialogs are excluded. A window opened meanwhile must be capturable again afterwards.
            using var ordinary = new Form { ShowInTaskbar = false }; ordinary.Show();
            await Answer(discard, DialogResult.No);
            await Task.Delay(100);
            Require(textExcluded && colorExcluded && discardExcluded, $"Visible to the recorder: text {!textExcluded}, color {!colorExcluded}, discard {!discardExcluded}");
            Require(!IsExcluded(ordinary.Handle), "An ordinary window was excluded from capture");
            ordinary.Close();
            tray.ToggleRecording();
            await CloseReview();
        });
        RunUi("recording.closed-window-is-explained-after-stop", async () =>
        {
            using var target = new Form { Text = "Syntetiskt fönster", StartPosition = FormStartPosition.Manual, Bounds = SyntheticScreen, ShowInTaskbar = false };
            target.Show();
            using var data = DataRoot(Path.Combine(root, "closed-window"));
            using var mode = Variable(FakeMode, ""); using var source = Variable(FakeVideo, video);
            using var window = Variable(FakeWindow, target.Handle.ToInt64().ToString());
            using var tray = new TrayContext(false, false, null);
            await StartRecording(tray, 1);
            target.Close();
            await Shown<VideoReviewForm>();
            await Answer(await MessageShown("har stängts"), DialogResult.OK);
            await CloseReview();
        });
        RunUi("recording.taken-shortcut-is-a-notice-without-a-dialog", async () =>
        {
            using var occupied = new GlobalHotkey(Keys.R);
            using var data = DataRoot(Path.Combine(root, "taken-shortcut"));
            using var mode = Variable(FakeMode, ""); using var source = Variable(FakeVideo, video);
            using var tray = new TrayContext(false, false, null);
            var bar = await StartRecording(tray, 2, dismissNotice: false);
            await Task.Delay(400);
            Require(FindDialog() == 0, "A dialog blocks the recording bar");
            Require(Texts(bar).Contains("kortkommando är upptaget"), "The taken shortcut is not mentioned");
            Labelled<Button>(bar, "Stoppa och granska").PerformClick();
            await CloseReview();
        });
        var damaged = Path.Combine(root, "damaged.mp4"); File.WriteAllBytes(damaged, new byte[4096]);
        RunRecording("recording.unreadable-video-is-located-and-can-be-saved", root, damaged, "", async (tray, bar) =>
        {
            var copy = Path.Combine(root, "räddad inspelning.mp4");
            tray.ChooseRecordingCopy = () => copy;
            tray.ToggleRecording();
            var message = await MessageShown("recording.mp4");
            Require(DialogText(message).Contains(Path.Combine(AppPaths.Root, "work"), StringComparison.OrdinalIgnoreCase), "The message lacks the full path");
            await Answer(message, DialogResult.Yes);
            await Until(() => File.Exists(copy) && new FileInfo(copy).Length == 4096, "saved copy");
            await Until(() => !bar.Visible, "closed recording bar");
        });
        // A raw H.264 stream has no container and therefore no duration.
        var endless = Path.Combine(root, "endless.h264");
        RunFfmpeg(Tool("ffmpeg"), ["-f", "lavfi", "-i", "color=c=navy:s=64x64:r=5:d=1", "-c:v", "libx264", "-f", "h264", endless]);
        RunRecording("recording.video-without-duration-is-not-lost-silently", root, endless, "", async (tray, bar) =>
        {
            tray.ToggleRecording();
            // A media engine that can derive the duration opens the review instead; both outcomes reach the user.
            await Until(() => FindDialog() != 0 || Application.OpenForms.OfType<VideoReviewForm>().Any(f => f.Visible), "message or review");
            if (Application.OpenForms.OfType<VideoReviewForm>().Any()) { await CloseReview(); return; }
            Require(DialogText(FindDialog()).Contains("recording.mp4"), "The message lacks the path");
            await Answer(FindDialog(), DialogResult.No);
            await Until(() => !bar.Visible, "closed recording bar");
        });
        RunUi("recording.missing-media-tools-stop-before-the-recording", async () =>
        {
            using var data = DataRoot(Path.Combine(root, "missing-tools"));
            using var mode = Variable(FakeMode, ""); using var source = Variable(FakeVideo, video);
            using var path = Variable("PATH", Environment.SystemDirectory);
            using var tray = new TrayContext(false, false, null);
            var started = ShowModal(() => { tray.ToggleRecording(); return true; }); // The message can block its caller.
            await Until(() => FindDialog() != 0 || Application.OpenForms.OfType<RecordingSetupForm>().Any(f => f.Visible), "message or setup");
            Require(FindDialog() != 0 && DialogText(FindDialog()).Contains("Installera ffmpeg"), "Recording can start although it cannot be reviewed");
            await Answer(FindDialog(), DialogResult.OK);
            await started;
        });
        RunRecording("recording.live-text-failure-still-opens-the-review", root, video, "", async (tray, bar) =>
        {
            var live = new LiveTranscriptionSession(AppPaths.Root, false, false, "auto", () => 0, _ => throw new AggregateException("synthetic"), CancellationToken.None);
            typeof(TrayContext).GetField("liveTranscription", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tray, live);
            tray.ToggleRecording();
            await CloseReview();
            Require(File.ReadAllText(Path.Combine(AppPaths.Root, "last-error.txt")).Contains(nameof(AggregateException)), "The failure was not logged");
        });
    }

    private static void VerifyCaptureClient(string root, string video)
    {
        foreach (var (name, wait) in new[] { ("client.stop-survives-a-closed-command-pipe", 500), ("client.stop-returns-an-already-finished-video", 1600) })
            RunUi(name, async () =>
            {
                using var mode = Variable(FakeMode, "closed-pipe"); using var source = Variable(FakeVideo, video);
                var directory = Path.Combine(root, "client-" + wait); Directory.CreateDirectory(directory);
                await using var client = await CaptureClient.StartAsync(new CaptureRequest { OutputDirectory = directory, Target = FakeCatalog().Displays[0] });
                await Task.Delay(wait);
                var result = await client.StopAsync();
                Require(File.Exists(result.VideoPath), "Finished video missing");
            });
    }

    // ---- Recording helpers -------------------------------------------------------------------------------------

    private static void RunRecording(string name, string root, string video, string mode, Func<TrayContext, RecordingBarForm, Task> action) => RunUi(name, async () =>
    {
        // Swedish letters in the data root, and a code page of its own like the console-less app: the recorder has another one.
        var codePage = GetConsoleCP(); SetConsoleCP(1252); using var console = new Restore(() => SetConsoleCP(codePage));
        using var data = DataRoot(Path.Combine(root, "Åsa Öberg", name));
        using var worker = Variable(FakeMode, mode); using var source = Variable(FakeVideo, video);
        using var tray = new TrayContext(false, false, null);
        await action(tray, await StartRecording(tray, 2));
    });

    private static async Task<RecordingBarForm> StartRecording(TrayContext tray, int kind, bool dismissNotice = true)
    {
        tray.ToggleRecording();
        var setup = await Shown<RecordingSetupForm>();
        Named<ComboBox>(setup, "Vad vill du spela in?").SelectedIndex = kind;
        Labelled<CheckBox>(setup, "Transkribera lokalt efter stopp").Checked = false;
        Labelled<Button>(setup, "Starta inspelning").PerformClick();
        var bar = await Shown<RecordingBarForm>();
        // Any program may own the shortcut on this machine. How that is reported has its own check.
        await Task.Delay(150);
        if (dismissNotice && FindDialog() is var dialog && dialog != 0 && DialogText(dialog).Contains("kortkommando")) await Answer(dialog, DialogResult.OK);
        return bar;
    }

    private static async Task CloseReview()
    {
        var review = await Shown<VideoReviewForm>();
        review.BeginInvoke(review.Close); // The unsaved-changes question blocks its caller.
        await Until(() => review.IsDisposed || FindDialog() != 0, "closing review");
        if (!review.IsDisposed) await Answer(FindDialog(), DialogResult.No);
        await Until(() => review.IsDisposed, "closed review");
    }

    private static CatalogResult FakeCatalog() => new()
    {
        Displays = [new("display", "Syntetisk skärm", 0, SyntheticScreen.X, SyntheticScreen.Y, SyntheticScreen.Width, SyntheticScreen.Height)],
        Windows = long.TryParse(Environment.GetEnvironmentVariable(FakeWindow), out var handle) ? [new("window", "Syntetiskt fönster", handle)] : [],
    };

    private static void InstallFakeWorker()
    {
        var directory = Path.GetDirectoryName(CaptureClient.WorkerPath)!;
        Require(!File.Exists(Path.Combine(directory, "ScreenRecorderLib.dll")), "Refusing to replace a real recorder");
        Directory.CreateDirectory(directory);
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory)) File.Copy(file, Path.Combine(directory, Path.GetFileName(file)), true);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "ScreenPrompt.Verification.exe"), CaptureClient.WorkerPath, true);
    }

    private static void RemoveFakeWorker()
    {
        for (var attempt = 0; ; attempt++)
            try { Directory.Delete(Path.GetDirectoryName(CaptureClient.WorkerPath)!, true); return; }
            catch (Exception e) when (attempt < 25 && e is (IOException or UnauthorizedAccessException)) { Thread.Sleep(200); } // A worker is still exiting.
    }

    /// <summary>Speaks the recorder's protocol from this same executable, with a prepared file as the recording.</summary>
    private static int FakeWorker(string[] args)
    {
        if (args[0] == "--catalog") { File.WriteAllText(args[1], JsonSerializer.Serialize(FakeCatalog(), CaptureJson.Options)); return 0; }
        var request = JsonSerializer.Deserialize<CaptureRequest>(File.ReadAllText(args[1]), CaptureJson.Options)!;
        var mode = Environment.GetEnvironmentVariable(FakeMode);
        static void Emit(string kind, string? message = null, string? path = null) => Console.WriteLine(JsonSerializer.Serialize(new WorkerEvent { Kind = kind, Message = message, Path = path }, CaptureJson.Options));
        void Complete()
        {
            var recording = Path.Combine(request.OutputDirectory, "recording.mp4");
            File.Copy(Environment.GetEnvironmentVariable(FakeVideo)!, recording);
            var result = Path.Combine(request.OutputDirectory, "capture-result.json");
            File.WriteAllText(result, JsonSerializer.Serialize(new CaptureResult { VideoPath = recording }, CaptureJson.Options));
            Emit("completed", path: result);
        }
        Emit("ready");
        if (mode == "closed-pipe")
        {
            // The five-minute limit: the recorder finishes by itself and no longer reads commands.
            CloseHandle(GetStdHandle(-10)); Thread.Sleep(1200); Complete(); Thread.Sleep(1500);
            return 0;
        }
        while (Console.In.ReadLine() is { } command)
        {
            if (command == "stop") { Complete(); return 0; }
            if (command == "cancel") { Emit("cancelled"); return 0; }
            if (!command.StartsWith("snapshot ", StringComparison.Ordinal)) continue;
            if (mode == "no-snapshot") { Emit("warning", "Bilden kunde inte tas just nu."); continue; }
            try
            {
                var path = CaptureValidation.SnapshotPath(request.OutputDirectory, command[9..]);
                using (var image = Solid(Color.Red)) image.Save(path, ImageFormat.Png);
                Emit("snapshot", path: path);
            }
            catch (ArgumentException) { Emit("warning", "Bildens filplats är ogiltig."); }
        }
        return 0;
    }

    // ---- Window helpers ----------------------------------------------------------------------------------------

    private static void RunUi(string name, Func<Task> action) => Run(name, () =>
    {
        Exception? failure = null;
        // A modal loop that never ends would otherwise hold the desktop until the caller gives up.
        using var watchdog = new System.Threading.Timer(_ => { Console.WriteLine("failed: " + name + " never returned to the test"); Environment.Exit(1); }, null, TimeSpan.FromSeconds(120), Timeout.InfiniteTimeSpan);
        ThreadExceptionEventHandler unhandled = (_, e) => failure ??= new InvalidOperationException("Unhandled UI exception", e.Exception);
        Application.ThreadException += unhandled;
        using var loop = new ApplicationContext(); using var starter = new Control(); _ = starter.Handle;
        starter.BeginInvoke(async () =>
        {
            try { await action().WaitAsync(TimeSpan.FromSeconds(90)); }
            catch (Exception e) { failure ??= e; }
            finally
            {
                for (var i = 0; i < 100 && (FindDialog() != 0 || Application.OpenForms.Count > 0); i++)
                {
                    if (FindDialog() is var dialog && dialog != 0) foreach (var answer in new[] { DialogResult.No, DialogResult.OK, DialogResult.Cancel }) PostMessage(dialog, 0x0111, (nint)answer, 0);
                    else if (Application.OpenForms.Cast<Form>().Last() is var form) form.BeginInvoke(form.Close); // Closing may ask a question.
                    await Task.Delay(50);
                }
                loop.ExitThread();
            }
        });
        Application.Run(loop);
        Application.ThreadException -= unhandled;
        if (failure is not null) throw new InvalidOperationException(failure.Message, failure);
    });

    private static Task<T> ShowModal<T>(Func<T> show)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        SynchronizationContext.Current!.Post(_ => { try { result.SetResult(show()); } catch (Exception e) { result.SetException(e); } }, null);
        return result.Task;
    }
    private static async Task Until(Func<bool> ready, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!ready())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException("Timed out waiting for " + what + (FindDialog() is var dialog && dialog != 0 ? "; dialog: " + DialogText(dialog) : ""));
            await Task.Delay(20);
        }
    }
    private static async Task<T> Shown<T>() where T : Form
    {
        await Until(() => Application.OpenForms.OfType<T>().Any(f => f.Visible), typeof(T).Name);
        return Application.OpenForms.OfType<T>().First(f => f.Visible);
    }
    private static async Task<nint> NativeDialog() { await Until(() => FindDialog() != 0, "native dialog"); return FindDialog(); }
    private static async Task<nint> MessageShown(string text)
    {
        await Until(() => FindDialog() is var dialog && dialog != 0 && DialogText(dialog).Contains(text), "message: " + text);
        return FindDialog();
    }
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => Descendants(c).Prepend(c));
    private static T Named<T>(Control parent, string name) where T : Control => Descendants(parent).OfType<T>().Single(c => c.AccessibleName == name);
    private static T Labelled<T>(Control parent, string text) where T : Control => Descendants(parent).OfType<T>().Single(c => c.Text == text);
    private static string Texts(Control parent) => string.Join(" | ", Descendants(parent).OfType<Label>().Where(l => l.Visible).Select(l => l.Text));

    private sealed class Restore(Action action) : IDisposable { public void Dispose() => action(); }
    private static IDisposable Variable(string name, string value)
    {
        var previous = Environment.GetEnvironmentVariable(name); Environment.SetEnvironmentVariable(name, value);
        return new Restore(() => Environment.SetEnvironmentVariable(name, previous));
    }
    private static IDisposable DataRoot(string path) { Directory.CreateDirectory(path); return Variable("SCREENPROMPT_DATA_ROOT", path); }

    private delegate bool WindowCallback(nint window, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint thread, WindowCallback callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint window, WindowCallback callback, nint parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int length);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, uint message, nint first, nint second);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern uint GetConsoleCP();
    [DllImport("kernel32.dll")] private static extern bool SetConsoleCP(uint codePage);
    [DllImport("kernel32.dll")] private static extern nint GetStdHandle(int handle);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);

    private static nint FindDialog()
    {
        nint found = 0;
        EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
        {
            var name = new StringBuilder(64); GetClassName(window, name, name.Capacity);
            if (name.ToString() != "#32770" || !IsWindowVisible(window)) return true;
            found = window; return false;
        }, 0);
        return found;
    }
    private static string DialogText(nint dialog)
    {
        var parts = new List<string>();
        EnumChildWindows(dialog, (child, _) => { var text = new StringBuilder(2048); GetWindowText(child, text, text.Capacity); parts.Add(text.ToString()); return true; }, 0);
        return string.Join(" | ", parts);
    }
    private static async Task Answer(nint dialog, DialogResult answer)
    {
        // The only button of an OK box has the cancel command, so that Esc also closes it.
        PostMessage(dialog, 0x0111, (nint)(answer == DialogResult.OK ? DialogResult.Cancel : answer), 0);
        await Until(() => !IsWindowVisible(dialog), "closed dialog");
    }
    private static bool IsExcluded(nint window) => GetWindowDisplayAffinity(window, out var affinity) && affinity == 0x11;
}
