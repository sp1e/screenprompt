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
            VerifyRecordingRun(root, video);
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
                Named<UiStrip>(setup, "Vad vill du spela in?").SelectedIndex = 2;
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
            var message = await MessageShown("Projektet är skadat");
            await Answer(message, DialogResult.OK);
        });
        RunUi("messages.own-window-asks-and-returns-the-named-answer", async () =>
        {
            MessageChoice keep = new("Behåll", DialogResult.No), discard = new("Kasta", DialogResult.Yes, ButtonRole.Danger);
            foreach (var expected in new[] { DialogResult.No, DialogResult.Yes })
            {
                var answer = DialogResult.None;
                SynchronizationContext.Current!.Post(_ => answer = MessageForm.Ask(null, new MessageText("Kasta den syntetiska inspelningen?", "Filerna tas bort.") { ExcludeFromCapture = true }, keep, discard), null);
                var message = await MessageShown("Kasta den syntetiska inspelningen?");
                Require(DialogText(message).Contains("Filerna tas bort.") && DialogText(message).Contains("Behåll"), "The message lacks its text");
                Require(IsExcluded(message), "The message is visible to the capture");
                await Answer(message, expected); await Until(() => answer != DialogResult.None, "answer");
                Equal(expected, answer, "Answer");
            }
        });
        RunUi("tray.starts-when-the-data-folder-is-behind-a-junction", async () =>
        {
            var target = Path.Combine(root, "junction-target"); Directory.CreateDirectory(Path.Combine(target, "work"));
            var link = Path.Combine(root, "junction"); await Junction(link, target);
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
        RunUi("tray.exit-keeps-markings-the-user-wants-to-keep", async () =>
        {
            using var tray = new TrayContext(false, false, null);
            var exited = false; tray.ThreadExit += (_, _) => exited = true;
            var editor = new EditorForm(Document()); editor.Show();
            typeof(EditorForm).GetMethod("MarkEdited", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, null);
            Require(editor.HasUnsavedChanges, "Editor fixture has nothing to lose");
            var asked = ShowModal(() => { tray.ExitThread(); return true; }); // The question blocks its caller.
            await Answer(await MessageShown("inte kopierad eller sparad"), DialogResult.No);
            await asked; await Task.Delay(200);
            Require(!exited && !editor.IsDisposed && editor.HasUnsavedChanges, "Exit discarded markings after the user declined");
            asked = ShowModal(() => { tray.ExitThread(); return true; });
            await Answer(await MessageShown("inte kopierad eller sparad"), DialogResult.Yes);
            await asked; await Until(() => exited, "exit");
            Require(editor.IsDisposed, "Editor survived the exit");
        });
        RunUi("startup.failure-is-shown-for-autostart", async () =>
        {
            var error = new InvalidOperationException("synthetic");
            using (var data = DataRoot(Path.Combine(root, "startup-failure")))
            {
                foreach (var args in new string[][] { ["--tray"], [] })
                {
                    var shown = ShowModal(() => { ScreenPrompt.Program.ReportStartupFailure(error, args); return true; });
                    await Answer(await MessageShown("En teknisk felrapport har sparats"), DialogResult.OK); await shown;
                }
                Require(File.ReadAllText(Path.Combine(AppPaths.Root, "last-error.txt")).Contains(nameof(InvalidOperationException)), "The failure was not logged");
                ScreenPrompt.Program.ReportStartupFailure(error, ["--tray", "--exercise-once"]); // Must return without a message.
            }
            // The data folder itself can be the reason that the app does not start.
            var file = Path.Combine(root, "not-a-folder"); File.WriteAllText(file, "");
            using var blocked = Variable("SCREENPROMPT_DATA_ROOT", Path.Combine(file, "data"));
            var unsaved = ShowModal(() => { ScreenPrompt.Program.ReportStartupFailure(error, ["--tray"]); return true; });
            await Answer(await MessageShown("går inte att skriva till"), DialogResult.OK); await unsaved;
        });
    }

    private static void VerifyRecordingFlows(string root, string video)
    {
        foreach (var (letters, folder) in new[] { ("swedish", "Åsa Öberg"), ("cyrillic", "Анна Жукова") })
            RunRecording($"recording.snapshot-works-with-{letters}-letters-in-the-path", root, video, "", async (tray, bar) =>
            {
                tray.CaptureRegion(); // Takes a still while a recording is running.
                await Until(() => Texts(bar).Contains("Bild 1 tagen"), "snapshot notice; bar shows: " + Texts(bar));
                tray.ToggleRecording();
                await CloseReview();
            }, folder);
        // The recorder needs longer than the eight seconds after which a worker that should have exited is stopped.
        RunRecording("recording.discard-removes-the-work-folder", root, video, "slow", async (tray, bar) =>
        {
            var session = await TakeStill(tray, bar);
            await Discard(bar);
            await Until(() => !bar.Visible, "closed recording bar");
            Require(File.Exists(Path.Combine(AppPaths.Root, "cancelled")), "The recorder was stopped before it had finished");
            await Task.Delay(300);
            Require(!Directory.Exists(session), "A discarded recording is still on disk");
            Require(FindDialog() == 0, "A complete discard needs no message");
        });
        RunRecording("recording.discard-reports-files-that-remain", root, video, "leftover", async (tray, bar) =>
        {
            var session = await TakeStill(tray, bar);
            using (File.Open(Directory.GetFiles(session, "selected-*.png").Single(), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await Discard(bar);
                var message = await MessageShown("Syntetiskt besked om kvarlämnade filer.");
                Require(DialogText(message).Contains(session), "The message lacks the folder");
                await Answer(message, DialogResult.OK);
            }
            Require(Directory.GetFiles(session, "*.png").Length == 1, "One locked file kept the others");
        });
        RunRecording("recording.late-warning-is-shown-once", root, video, "slow warning", async (tray, bar) =>
        {
            tray.ToggleRecording();
            var inBar = false;
            using var watch = new System.Windows.Forms.Timer { Interval = 20, Enabled = true }; watch.Tick += (_, _) => inBar |= Texts(bar).Contains("Syntetisk varning.");
            await Shown<VideoReviewForm>();
            var message = await MessageShown("Syntetisk varning");
            Equal(1, DialogText(message).Split("Syntetisk varning").Length - 1, "Times in the message");
            await Answer(message, DialogResult.OK);
            await Task.Delay(300);
            Require(FindDialog() == 0 && !inBar, "The warning was shown more than once");
            await CloseReview();
        });
        RunRecording("recording.failed-snapshot-is-explained", root, video, "no-snapshot", async (tray, bar) =>
        {
            tray.CaptureRegion();
            await Until(() => Texts(bar).Contains("Bilden kunde inte tas just nu."), "snapshot warning");
            tray.ToggleRecording();
            var review = await Shown<VideoReviewForm>();
            var project = ((EditedProject)typeof(VideoReviewForm).GetField("edited", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(review)!).Current;
            Equal(1, project.Bookmarks.Count, "The bookmark is the fallback for a failed still");
            await CloseReview();
        });
        RunRecording("recording.dialogs-are-excluded-from-the-video", root, video, "", async (tray, bar) =>
        {
            var ink = Application.OpenForms.OfType<RecordingInkOverlay>().Single();
            Labelled<Button>(bar, "Ritläge").PerformClick();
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
        RunRecording("recording.file-pickers-are-excluded-from-the-video", root, video, "", async (tray, bar) =>
        {
            tray.ShowHome();
            var home = await Shown<HomeForm>();
            var visible = new List<string>(); var lists = new HashSet<string>();
            using var ordinary = new BackgroundForm();
            foreach (var (name, open) in new (string, Action)[] { ("video", tray.OpenVideo), ("project", tray.OpenProject), ("image", () => Labelled<Button>(home, "Öppna bild…").PerformClick()), ("copy", () => Labelled<Button>(home, "Kopiera videofil…").PerformClick()) })
            {
                bar.BeginInvoke(open);
                var picker = await NativeDialog();
                await Task.Delay(400); // The picker fills its lists after it is shown.
                if (!IsExcluded(picker)) visible.Add(name);
                // An opened list is a window of its own.
                foreach (var list in ChildrenOf(picker, "ComboBox")) { PostMessage(list, 0x014F, 1, 0); await Task.Delay(120); visible.AddRange(VisibleToRecorder(name, lists)); PostMessage(list, 0x014F, 0, 0); await Task.Delay(50); }
                // The suggestions under the name field show the user's file names.
                foreach (var edit in ChildrenOf(picker, "Edit")) foreach (var letter in "C:\\") PostMessage(edit, 0x0102, letter, 0);
                await Task.Delay(800);
                visible.AddRange(VisibleToRecorder(name, lists));
                var field = ChildrenOf(picker, "Edit")[0]; PostMessage(field, 0x007B, field, -1); // The menu of the name field.
                await Task.Delay(300);
                visible.AddRange(VisibleToRecorder(name, lists));
                EndMenu();
                if (!ordinary.Visible) ordinary.Show();
                await Answer(picker, DialogResult.Cancel);
                await Task.Delay(100);
            }
            Require(visible.Count == 0, "Visible to the recorder: " + string.Join(", ", visible.Distinct()));
            Require(lists.IsSupersetOf(["ComboLBox", "Auto-Suggest Dropdown", "#32768"]), "Only these opened: " + string.Join(", ", lists));
            // A window that opened behind a picker must be possible to capture afterwards.
            Require(!IsExcluded(ordinary.Handle), "An ordinary window stayed out of the capture");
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
            using var occupied = new GlobalHotkey(GlobalHotkey.Record);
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
        RunRecording("band.stops-lead-between-the-windows", root, video, "", async (tray, bar) =>
        {
            tray.ToggleRecording();
            var review = await Shown<VideoReviewForm>();
            var prompt = await Shown<PromptReviewForm>();
            foreach (var form in new Form[] { review, prompt })
            {
                Require(BandOf(form).IsStopEnabled(WayStop.Record), form.GetType().Name + " has no way back to the recording");
                await LeadsToRecording(form);
            }
            Require(review.Visible && prompt.Visible, "A new recording closed the windows that were open");
            Require(BandOf(prompt).IsStopEnabled(WayStop.Review), "The prompt has no way back to the review");
            var asked = false; prompt.ReviewRequested += (_, _) => asked = true;
            BandOf(prompt).Activate((int)WayStop.Review);
            Require(asked && review.Visible && review.WindowState == FormWindowState.Normal, "The prompt does not lead back to the review");
            prompt.Close(); await Until(() => prompt.IsDisposed, "closed prompt");
            BandOf(review).Activate((int)WayStop.HandOver);
            await Shown<PromptReviewForm>();
            await CloseReview();
        });
        RunUi("band.image-editor-leads-to-a-recording", async () =>
        {
            using var data = DataRoot(Path.Combine(root, "band-editor"));
            using var mode = Variable(FakeMode, ""); using var source = Variable(FakeVideo, video);
            using var tray = new TrayContext(false, false, null);
            tray.PickRegion = () => Solid(Color.Red);
            tray.CaptureRegion();
            var editor = await Shown<EditorForm>();
            Require(BandOf(editor).IsStopEnabled(WayStop.Record), "The image editor has no way back to the recording");
            await LeadsToRecording(editor);
            Require(editor.Visible, "A new recording closed the image editor");
            editor.Close();
        });
        RunUi("capture.editor-asks-for-the-foreground", async () =>
        {
            using var data = DataRoot(Path.Combine(root, "editor-foreground"));
            using var tray = new TrayContext(false, false, null);
            var forwarded = new List<Form>();
            tray.Forward = forwarded.Add;
            tray.PickRegion = () => Solid(Color.Red);
            tray.CaptureRegion();
            var editor = await Shown<EditorForm>();
            // The region picker hands the foreground to another program when it closes.
            Require(forwarded.Count == 1 && ReferenceEquals(forwarded[0], editor), "The image editor opens without asking for the foreground");
            editor.Close();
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
        RunRecording("recording.band-leads-to-the-review-and-back", root, video, "", async (tray, bar) =>
        {
            // The question about discarding is open when the recording is stopped another way. It must not outlive its recording.
            bar.BeginInvoke(() => Labelled<Button>(bar, "Kasta inspelning").PerformClick());
            await MessageShown("Kasta den här inspelningen?");
            tray.GoTo(WayStop.Review);
            var review = await Shown<VideoReviewForm>();
            Require(FindDialog() == 0 && bar.IsDisposed, "The question outlived the recording");
            await Until(() => !IsStopping(tray), "finished stop");
            tray.GoTo(WayStop.Record);
            var setup = await Shown<RecordingSetupForm>();
            Require(!review.IsDisposed, "The way back closed the review");
            setup.Close();
            await Until(() => setup.IsDisposed, "closed setup");
            await CloseReview();
        });
        RunRecording("recording.live-text-failure-still-opens-the-review", root, video, "", async (tray, bar) =>
        {
            var live = new LiveTranscriptionSession(AppPaths.Root, false, false, "auto", () => 0, _ => throw new AggregateException("synthetic"), CancellationToken.None);
            typeof(RecordingRun).GetField("liveText", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tray.Recording, live);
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
        RunUi("client.cloud-folder-is-not-a-link", async () =>
        {
            var directory = Path.Combine(root, "cloud"); Directory.CreateDirectory(directory);
            using var visible = CloudFolder.ShowTags(); using var registration = CloudFolder.Register(directory);
            Require((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0, "Fixture folder has no cloud tag");
            using var mode = Variable(FakeMode, "cloud"); using var source = Variable(FakeVideo, video);
            await using var client = await CaptureClient.StartAsync(new CaptureRequest { OutputDirectory = directory, Target = FakeCatalog().Displays[0] });
            var result = await client.StopAsync();
            Require((File.GetAttributes(result.VideoPath) & FileAttributes.ReparsePoint) != 0, "Fixture video has no cloud tag");
        });
        RunUi("client.links-are-still-rejected", async () =>
        {
            var target = Path.Combine(root, "link-target"); Directory.CreateDirectory(target);
            var directory = Path.Combine(root, "linked"); Directory.CreateDirectory(directory);
            var folder = Path.Combine(root, "linked-folder"); var file = Path.Combine(directory, "recording.mp4");
            await Junction(folder, target); await Junction(file, target);
            try
            {
                Throws<ArgumentException>(() => CaptureValidation.ValidateOutputDirectory(Path.Combine(folder, "work")));
                using var mode = Variable(FakeMode, "linked"); using var source = Variable(FakeVideo, video);
                await using var client = await CaptureClient.StartAsync(new CaptureRequest { OutputDirectory = directory, Target = FakeCatalog().Displays[0] });
                try { await client.StopAsync(); }
                catch (IOException e) when (e.Message.Contains("ogiltig filreferens")) { return; }
                throw new InvalidOperationException("A linked video was accepted");
            }
            finally { Directory.Delete(folder); Directory.Delete(file); }
        });
    }

    // ---- Recording helpers -------------------------------------------------------------------------------------

    private static int recordingRoots;
    private static void RunRecording(string name, string root, string video, string mode, Func<TrayContext, RecordingBarForm, Task> action, string folder = "Åsa Öberg") => RunUi(name, async () =>
    {
        // Letters outside a-z in the data root, and a code page of its own like the console-less app: the recorder has another one.
        var codePage = GetConsoleCP(); SetConsoleCP(1252); using var console = new Restore(() => SetConsoleCP(codePage));
        // Images cannot be opened past 260 characters, and the session and image names take 92 of them. The test's name does not fit as well.
        using var data = DataRoot(Path.Combine(root, folder, "r" + ++recordingRoots));
        using var worker = Variable(FakeMode, mode); using var source = Variable(FakeVideo, video);
        using var tray = new TrayContext(false, false, null);
        await action(tray, await StartRecording(tray, 2));
    });

    private static async Task<RecordingBarForm> StartRecording(TrayContext tray, int kind, bool dismissNotice = true)
    {
        tray.ToggleRecording();
        var setup = await Shown<RecordingSetupForm>();
        Named<UiStrip>(setup, "Vad vill du spela in?").SelectedIndex = kind;
        Labelled<CheckBox>(setup, "Transkribera lokalt efter stopp").Checked = false;
        Labelled<Button>(setup, "Starta inspelning").PerformClick();
        var bar = await Shown<RecordingBarForm>();
        // Any program may own the shortcut on this machine. How that is reported has its own check.
        await Task.Delay(150);
        if (dismissNotice && FindDialog() is var dialog && dialog != 0 && DialogText(dialog).Contains("kortkommando")) await Answer(dialog, DialogResult.OK);
        return bar;
    }

    /// <summary>Returns the session folder with the recorder's still and the app's copy with the drawings.</summary>
    private static async Task<string> TakeStill(TrayContext tray, RecordingBarForm bar)
    {
        tray.CaptureRegion();
        await Until(() => Texts(bar).Contains("Bild 1 tagen"), "snapshot notice");
        var session = Directory.GetDirectories(Path.Combine(AppPaths.Root, "work"), "session-*").Single();
        Require(Directory.GetFiles(session, "snapshot-*.png").Length == 1 && Directory.GetFiles(session, "selected-*.png").Length == 1, "Still fixture missing");
        return session;
    }
    private static bool IsStopping(TrayContext tray) => tray.Recording.Phase == RecordingPhase.Stopping;
    private static async Task Discard(RecordingBarForm bar)
    {
        bar.BeginInvoke(() => Labelled<Button>(bar, "Kasta inspelning").PerformClick());
        await Answer(await MessageShown("Kasta den här inspelningen?"), DialogResult.Yes);
    }
    private static async Task Junction(string link, string target)
    {
        using var command = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        await command.WaitForExitAsync();
        Require(Directory.Exists(link), "Junction fixture missing");
    }

    private static WayBand BandOf(Form form) => Descendants(form).OfType<WayBand>().Single();
    private static async Task LeadsToRecording(Form form)
    {
        BandOf(form).Activate((int)WayStop.Record);
        var setup = await Shown<RecordingSetupForm>();
        setup.DialogResult = DialogResult.Cancel;
        await Until(() => !Application.OpenForms.OfType<RecordingSetupForm>().Any() && !Application.OpenForms.OfType<RecordingPreparationForm>().Any(), "closed recording setup");
        await Task.Delay(50);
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
        var mode = Environment.GetEnvironmentVariable(FakeMode) ?? "";
        if (mode == "cloud") CloudFolder.ShowTags();
        CaptureValidation.Validate(request);
        static void Emit(string kind, string? message = null, string? path = null) => Console.WriteLine(JsonSerializer.Serialize(new WorkerEvent { Kind = kind, Message = message, Path = path }, CaptureJson.Options));
        void Complete()
        {
            var recording = Path.Combine(request.OutputDirectory, "recording.mp4");
            if (mode != "linked") File.Copy(Environment.GetEnvironmentVariable(FakeVideo)!, recording);
            if (mode == "cloud") CloudFolder.ConvertFile(recording);
            var warning = mode.Contains("warning") ? "Syntetisk varning." : null;
            if (warning is not null) Emit("warning", warning);
            var result = Path.Combine(request.OutputDirectory, "capture-result.json");
            File.WriteAllText(result, JsonSerializer.Serialize(new CaptureResult { VideoPath = recording, Warning = warning }, CaptureJson.Options));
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
            if (mode.Contains("slow") && command is ("stop" or "cancel")) Thread.Sleep(9000);
            if (command == "stop") { Complete(); return 0; }
            if (command == "cancel")
            {
                File.WriteAllText(Path.Combine(AppPaths.Root, "cancelled"), "");
                Emit("cancelled", mode == "leftover" ? "Syntetiskt besked om kvarlämnade filer." : null); return 0;
            }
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
    private static string Texts(Control parent) => string.Join(" | ", Descendants(parent).Where(c => c is Label or UiStatus && c.Visible).Select(c => c.Text));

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
        return found != 0 ? found : OwnMessage()?.Handle ?? 0;
    }
    /// <summary>The app's own message window, which the same checks can read and answer as a Windows box.</summary>
    private static MessageForm? OwnMessage(nint window = 0) => Application.OpenForms.OfType<MessageForm>().LastOrDefault(form => form.Visible && (window == 0 || form.Handle == window));
    private static string DialogText(nint dialog)
    {
        var parts = new List<string>();
        EnumChildWindows(dialog, (child, _) => { var text = new StringBuilder(2048); GetWindowText(child, text, text.Capacity); parts.Add(text.ToString()); return true; }, 0);
        return string.Join(" | ", parts);
    }
    private static async Task Answer(nint dialog, DialogResult answer)
    {
        if (OwnMessage(dialog) is { } own)
        {
            var button = own.Buttons.Single(b => b.DialogResult == answer);
            own.BeginInvoke(button.PerformClick);
            await Until(() => own.IsDisposed || !own.Visible, "closed message");
            return;
        }
        // The only button of an OK box has the cancel command, so that Esc also closes it.
        PostMessage(dialog, 0x0111, (nint)(answer == DialogResult.OK ? DialogResult.Cancel : answer), 0);
        await Until(() => !IsWindowVisible(dialog), "closed dialog");
    }
    private static List<nint> ChildrenOf(nint window, string type)
    {
        var found = new List<nint>();
        EnumChildWindows(window, (child, _) => { var name = new StringBuilder(64); GetClassName(child, name, name.Capacity); if (name.ToString() == type) found.Add(child); return true; }, 0);
        return found;
    }
    private sealed class BackgroundForm : Form { protected override bool ShowWithoutActivation => true; }
    [DllImport("user32.dll")] private static extern bool EndMenu();
    /// <summary>The lists and menus that a picker has open and that the recorder would see. Adds every one that is open to seen.</summary>
    private static List<string> VisibleToRecorder(string picker, HashSet<string> seen)
    {
        var found = new List<string>();
        EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
        {
            var name = new StringBuilder(64); GetClassName(window, name, name.Capacity);
            if (IsWindowVisible(window)) seen.Add(name.ToString());
            if (IsWindowVisible(window) && !IsExcluded(window) && Control.FromHandle(window) is null && name.ToString() != "SysShadow") found.Add(picker + " " + name);
            return true;
        }, 0);
        return found;
    }
    private static bool IsExcluded(nint window) => GetWindowDisplayAffinity(window, out var affinity) && affinity == 0x11;
}
