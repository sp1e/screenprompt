using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using ScreenPrompt.Capture;
using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed class TrayContext : ApplicationContext
{
    public const string PipeName = "ScreenPrompt.sp1e.commands";
    private readonly NotifyIcon tray;
    private readonly GlobalHotkey hotkey;
    private readonly GlobalHotkey recordHotkey;
    private readonly Control dispatcher = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly ToolStripMenuItem startupItem;
    private readonly ContextMenuStrip menu;
    private HomeForm? home;
    private QuickPanelForm? quickPanel;
    private long quickPanelClosedAt;
    private bool trayClickClosesPanel;
    private bool capturing;
    private bool disposed;
    private readonly Icon appIcon;
    private CaptureClient? recording;
    private CaptureRequest? request;
    private WorkSession? work;
    private RecordingBarForm? recordingBar;
    private RecordingInkOverlay? ink;
    private readonly List<double> bookmarks = [];
    private List<string> selectedImages = [];
    private readonly List<string> stopNotices = [];
    private bool startingRecording, stoppingRecording, exitAfterStop;
    private bool exiting, exitApproved;
    private CancellationTokenSource? startingLifetime;
    private readonly HashSet<Task> imports = [];
    private bool importing;
    private LiveTranscriptionSession? liveTranscription;
    private bool recordingLiveTranscription;
    private bool transcribeAfterStop = true;
    private string transcriptionLanguage = "auto";

    public TrayContext(bool showHome, bool exerciseEditor, string? exerciseReport, bool exerciseOnce = false, bool exerciseWorkflow = false, bool exerciseTranscription = false, string? speechSource = null)
    {
        _ = dispatcher.Handle;
        hotkey = new();
        hotkey.Pressed += CaptureRegion;
        recordHotkey = new(Keys.R);
        recordHotkey.Pressed += ToggleRecording;
        appIcon = CreateIcon();
        menu = new ContextMenuStrip();
        menu.Items.Add("Öppna ScreenPrompt", null, (_, _) => ShowHome());
        menu.Items.Add("Ny skärmbild  Ctrl+Alt+Shift+S", null, (_, _) => CaptureRegion());
        menu.Items.Add("Spela in / stoppa  Ctrl+Alt+Shift+R", null, (_, _) => ToggleRecording());
        menu.Items.Add("Öppna video…", null, (_, _) => OpenVideo());
        menu.Items.Add("Öppna projekt…", null, (_, _) => OpenProject());
        startupItem = new("Starta med Windows") { CheckOnClick = false };
        startupItem.Click += (_, _) =>
        {
            try
            {
                var enable = !StartupRegistration.IsEnabled(Environment.ProcessPath!);
                StartupRegistration.SetEnabled(Environment.ProcessPath!, enable);
                if (enable && StartupRegistration.IsDisabledInWindows(Environment.ProcessPath!))
                    MessageBox.Show(StartupRegistration.DisabledInWindowsMessage, "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (InvalidOperationException e) { MessageBox.Show(e.Message, "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { MessageBox.Show("Autostart kunde inte ändras.", "ScreenPrompt"); }
        };
        menu.Items.Add(startupItem);
        var startupBlocked = StartupRegistration.BlockReason(Environment.ProcessPath!);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Avsluta", null, (_, _) => ExitThread());
        menu.Opening += (_, _) =>
        {
            startupItem.Checked = StartupRegistration.IsEnabled(Environment.ProcessPath!);
            // An existing registration can still be turned off.
            startupItem.Enabled = startupBlocked is null || startupItem.Checked;
            startupItem.Text = startupItem.Enabled ? "Starta med Windows" : "Starta med Windows (spärrad i OneDrive)";
            startupItem.ToolTipText = startupBlocked;
            Palette.Apply(menu, AppSettings.Load().Theme);
        };
        tray = new NotifyIcon { Text = "ScreenPrompt · Ctrl+Alt+Shift+S", Icon = appIcon, ContextMenuStrip = menu, Visible = true };
        // Pressing the icon deactivates an open panel, so decide on mouse down what the click means.
        tray.MouseDown += (_, _) => trayClickClosesPanel = quickPanel is not null || Environment.TickCount64 - quickPanelClosedAt < 400;
        tray.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (trayClickClosesPanel) quickPanel?.Close(); else ShowQuickPanel();
        };
        tray.DoubleClick += (_, _) => { quickPanel?.Close(); ShowHome(); };
        _ = ListenAsync();
        try { ClipboardService.CleanStaleFiles(); }
        catch (Exception e) when (ExpectedFailure.Is(e)) { /* Clipboard cache is best effort; capture remains available. */ }
        try { WorkSession.Cleanup(Path.Combine(AppPaths.Root, "work"), TimeSpan.FromDays(7), 5L * 1024 * 1024 * 1024); }
        catch (Exception e) when (ExpectedFailure.Is(e)) { /* An active job or unavailable cache must not prevent startup. A linked folder is explained when it is used. */ }
        if (showHome) ShowHome();
        if (exerciseTranscription && exerciseReport is not null && speechSource is not null)
        {
            dispatcher.BeginInvoke(new Action(async () =>
            {
                try { await Diagnostics.ExerciseTranscriptionAsync(speechSource, exerciseReport); }
                catch (Exception e) { Diagnostics.WriteJson(exerciseReport, new { failed = true, errorType = e.GetType().Name }); ExitThread(); }
                if (exerciseOnce) ExitThread();
            }));
        }
        if (exerciseWorkflow && exerciseReport is not null)
        {
            dispatcher.BeginInvoke(new Action(async () =>
            {
                try { await Diagnostics.ExerciseWorkflowAsync(exerciseReport); }
                catch (Exception e) when (ExpectedFailure.Is(e)) { Diagnostics.WriteJson(exerciseReport, new { failed = true, error = e.Message }); ExitThread(); }
                if (exerciseOnce) ExitThread();
            }));
        }
        if (exerciseEditor)
        {
            dispatcher.BeginInvoke(new Action(() =>
            {
                var start = Diagnostics.GuiResources();
                var cycles = new List<object>();
                for (int i = 0; i < 12; i++)
                {
                    using (var editor = new EditorForm(Diagnostics.CreateSampleDocument()) { DiagnosticMode = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), Opacity = 0 })
                    {
                        editor.Show();
                        Application.DoEvents();
                        editor.Refresh();
                        editor.Close();
                    }
                    cycles.Add(Diagnostics.GuiResources());
                }
                var natural = Diagnostics.GuiResources();
                if (exerciseReport is not null) Diagnostics.WriteJson(exerciseReport, new { method = "12 non-activating hidden editor show-refresh-close-dispose cycles using synthetic images; no forced garbage collection", before = start, after = natural, cycles });
                if (exerciseOnce) dispatcher.BeginInvoke(new Action(ExitThread));
            }));
        }
    }

    private async Task ListenAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(lifetime.Token).ConfigureAwait(false);
                using var reader = new StreamReader(pipe);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                string? command;
                try { command = await reader.ReadLineAsync(deadline.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!lifetime.IsCancellationRequested) { continue; }
                if (dispatcher.IsDisposed) return;
                if (command == "show") dispatcher.BeginInvoke(new Action(ShowHome));
                else if (command == "exit") dispatcher.BeginInvoke(new Action(ExitThread));
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (IOException) { /* OS pipe teardown during exit; no busy retry loop. */ }
    }

    internal void ShowHome()
    {
        if (exiting || disposed) return;
        if (home is null || home.IsDisposed)
        {
            home = new HomeForm(CaptureRegion, hotkey.Registered, recordHotkey.Registered, ToggleRecording, OpenVideo, OpenProject);
            home.FormClosed += (_, _) => home = null;
        }
        home.Show();
        if (home.WindowState == FormWindowState.Minimized) home.WindowState = FormWindowState.Normal;
        home.Activate();
    }

    private void ShowQuickPanel()
    {
        if (exiting || disposed || capturing || quickPanel is not null) return;
        var state = new QuickPanelState(recording is not null, startingRecording || stoppingRecording, hotkey.Registered, recordHotkey.Registered);
        quickPanel = new QuickPanelForm(state, Cursor.Position, CaptureRegion, ToggleRecording, OpenVideo, ShowHome);
        quickPanel.FormClosed += (_, _) => { quickPanel = null; quickPanelClosedAt = Environment.TickCount64; };
        quickPanel.Show();
        quickPanel.Activate();
    }

    internal Func<Bitmap?> PickRegion { get; set; } = () =>
    {
        using var overlay = new CaptureOverlay();
        return overlay.ShowDialog() == DialogResult.OK ? overlay.Selection : null;
    };
    internal async void CaptureRegion()
    {
        if (exiting || disposed) return;
        quickPanel?.Close(); // The keyboard shortcut also works while the panel is open.
        if (recording is not null) { await TakeRecordingSnapshotAsync(); return; }
        if (capturing || Application.OpenForms.OfType<RecordingSetupForm>().Any(f => f.SelectingArea)) return;
        capturing = true;
        ConcealedForms? concealed = null;
        try
        {
            concealed = new(Application.OpenForms.Cast<Form>());
            await Task.Delay(180, lifetime.Token);
            var image = PickRegion();
            concealed.Dispose();
            if (image is not null) new EditorForm(new AnnotationDocument(image)).Show();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException)
        { MessageBox.Show("Skärmbilden kunde inte tas. Kontrollera skärmen och försök igen.", "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally
        {
            concealed?.Dispose();
            capturing = false;
        }
    }

    internal void ToggleRecording()
    {
        if (exiting || disposed) return;
        quickPanel?.Close();
        if (recording is not null) { _ = StopRecordingAsync(false); return; }
        if (!capturing && !startingRecording && !stoppingRecording) _ = StartRecordingAsync();
    }
    private async Task StartRecordingAsync()
    {
        startingRecording = true;
        using var startLifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        using var preparation = new RecordingPreparationForm(() => startLifetime.Cancel());
        startingLifetime = startLifetime;
        try
        {
            preparation.Show();
            await RequireMediaToolsAsync(startLifetime.Token);
            var catalog = await CaptureClient.CatalogAsync(Path.Combine(AppPaths.Root, "catalog"), startLifetime.Token);
            if (disposed) return;
            preparation.Hide();
            using var setup = new RecordingSetupForm(catalog);
            if (setup.ShowDialog(home) != DialogResult.OK) return;
            request = setup.Request;
            recordingLiveTranscription = setup.LiveTranscription;
            transcribeAfterStop = setup.TranscribeAfterStop;
            transcriptionLanguage = setup.TranscriptionLanguage;
            // Release heavy UI and hide it before collecting a display/area.
            home?.Hide();
            work = new WorkSession(Path.Combine(AppPaths.Root, "work"));
            request.OutputDirectory = work.DirectoryPath;
            var bounds = request.Target.Kind == "window" ? RecordingWindows.Bounds(request.Target.WindowHandle)
                : new Rectangle(request.Target.X, request.Target.Y, request.Target.Width, request.Target.Height);
            if (bounds.Width < 8 || bounds.Height < 8) throw new IOException("Det valda inspelningsområdet är för litet.");
            bookmarks.Clear(); selectedImages = []; stopNotices.Clear();
            await Task.Delay(180, startLifetime.Token);
            preparation.Show();
            recording = await CaptureClient.StartAsync(request, startLifetime.Token);
            startLifetime.Token.ThrowIfCancellationRequested();
            preparation.Hide();
            var activeClient = recording;
            recording.SnapshotSaved += path =>
            {
                if (!dispatcher.IsDisposed) dispatcher.BeginInvoke(new Action(() =>
                { if (recording == activeClient) OpenRecordingSnapshot(path); }));
            };
            recording.Warning += text =>
            {
                if (!dispatcher.IsDisposed) dispatcher.BeginInvoke(new Action(() =>
                {
                    if (recording != activeClient) return;
                    if (stoppingRecording) stopNotices.Add(text); else recordingBar?.ShowNotice(text);
                }));
            };
            ink = new RecordingInkOverlay(bounds, work.DirectoryPath, () => recording?.ElapsedSeconds ?? 0);
            ink.Show();
            if (!ink.CanExcludeFromCapture && request.Target.Kind != "window")
                throw new IOException("Windows kunde inte undanta ritlagret från inspelningen. Prova fönsterinspelning.");
            recordingBar = new(recording, request, ink);
            recordingBar.StopRequested += () => _ = StopRecordingAsync(false);
            recordingBar.CancelRequested += () =>
            {
                using var excluded = RecordingWindows.ExcludeDialogs();
                if (MessageBox.Show(recordingBar, "Kasta den här inspelningen?", "ScreenPrompt", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    _ = StopRecordingAsync(true);
            };
            recordingBar.SnapshotRequested += () => _ = TakeRecordingSnapshotAsync();
            recordingBar.Show();
            if (recordingLiveTranscription)
                liveTranscription = new LiveTranscriptionSession(work.DirectoryPath,
                    request.Microphone && request.TranscribeMicrophone, request.SystemAudio && request.TranscribeSystemAudio,
                    transcriptionLanguage, () => recording?.ElapsedSeconds ?? 0,
                    text => { if (!disposed && recordingBar is { IsDisposed: false }) recordingBar.ShowLiveText(text); }, lifetime.Token);
            if (!recordHotkey.Registered) recordingBar.ShowNotice("Inspelningens kortkommando är upptaget. Använd knappen Stoppa och granska.");
            _ = ObserveCompletionAsync(recording);
        }
        catch (Exception e) when (ExpectedFailure.Is(e))
        {
            await ReleaseCaptureAsync();
            if (!disposed && !exitAfterStop) { ShowCaptureError(e); home?.Show(); }
        }
        finally
        {
            preparation.Complete();
            startingRecording = false; startingLifetime = null;
            if (exitAfterStop && recording is null && !stoppingRecording) ExitThread();
        }
    }

    private async Task ObserveCompletionAsync(CaptureClient client)
    {
        try { await client.Completion; }
        catch (Exception e) when (ExpectedFailure.Is(e)) { /* Stop path below reports the failure and releases the worker. */ }
        if (recording == client && !stoppingRecording) await StopRecordingAsync(false);
    }
    private async Task TakeRecordingSnapshotAsync()
    {
        if (recording is null || work is null || stoppingRecording) return;
        try
        {
            if (bookmarks.Count >= 100) { recordingBar?.ShowNotice("100 bilder är markerade. Fler bildrutor kan hämtas efter stopp."); return; }
            bookmarks.Add(recording.ElapsedSeconds);
            await recording.SnapshotAsync($"snapshot-{Guid.NewGuid():N}.png");
        }
        catch (Exception e) when (ExpectedFailure.Is(e)) { ShowCaptureError(e); }
    }
    private void OpenRecordingSnapshot(string path)
    {
        if (work is null || ink is null || disposed || stoppingRecording) return;
        try
        {
            using var source = Image.FromFile(path);
            using var flattened = new Bitmap(source);
            using (var graphics = Graphics.FromImage(flattened))
            using (var layer = ink.CurrentInk()) graphics.DrawImage(layer, new Rectangle(Point.Empty, flattened.Size));
            var selected = Path.Combine(work.DirectoryPath, $"selected-{Guid.NewGuid():N}.png");
            flattened.Save(selected, System.Drawing.Imaging.ImageFormat.Png); selectedImages.Add(selected);
            recordingBar?.ShowNotice($"Bild {selectedImages.Count} tagen. Du kan markera och kopiera bildrutor efter stopp.");
        }
        catch (Exception e) when (ExpectedFailure.Is(e)) { ShowCaptureError(e); }
    }
    private async Task StopRecordingAsync(bool discard)
    {
        if (recording is null || stoppingRecording) return;
        stoppingRecording = true;
        var stopReason = discard ? null : recordingBar?.FollowTarget();
        recordingBar?.Finalizing(); ink?.Hide();
        var client = recording;
        WorkSession? reviewWork = null;
        VideoProject? project = null;
        CaptureResult? result = null;
        string? discardNotice = null;
        try
        {
            await StopLiveTranscriptionAsync();
            if (discard)
            {
                discardNotice = await client.CancelAsync();
                return;
            }
            result = await client.StopAsync();
            var info = await new MediaEngine().ProbeAsync(result.VideoPath);
            project = new()
            {
                SourcePath = result.VideoPath, DurationSeconds = info.DurationSeconds, Width = info.Width, Height = info.Height,
                TrimEnd = info.DurationSeconds, AudioTracks = result.AudioTracks.Select(t => new AudioTrack(t.Name, t.Path, t.OffsetSeconds)).ToList(),
                TranscribeMicrophone = result.TranscribeMicrophone, TranscribeSystemAudio = result.TranscribeSystemAudio,
                IncludeMicrophone = request?.Microphone ?? false, IncludeSystemAudio = request?.SystemAudio ?? false,
                Bookmarks = bookmarks.Where(t => t >= 0 && t < info.DurationSeconds).ToList(), SelectedImagePaths = selectedImages,
                Overlays = ink?.Seal(info.DurationSeconds, new(info.Width, info.Height)) ?? [],
                Prompt = new() { AutoTranscribe = transcribeAfterStop, Language = transcriptionLanguage, LiveTranscription = recordingLiveTranscription },
            };
            reviewWork = work; work = null;
        }
        catch (Exception e)
        {
            // Nothing awaits this method, so an unexpected failure must be shown here as well.
            if (!ExpectedFailure.Is(e)) Program.WriteErrorReport(e);
            if (!disposed && result is not null && File.Exists(result.VideoPath)) await OfferRecordingAsync(result.VideoPath, e);
            else if (!disposed) ShowCaptureError(e);
        }
        finally
        {
            var folder = work?.DirectoryPath;
            var discarded = await ReleaseCaptureAsync(discard); stoppingRecording = false;
            if (project is not null && reviewWork is not null)
            {
                var review = new VideoReviewForm(project, reviewWork); review.Show();
                if (!exitAfterStop) review.OpenPrompt(transcribeAfterStop);
            }
            else { reviewWork?.Dispose(); home?.Show(); }
            // The worker reports the same thing both as an event and in its result.
            string?[] notices = result is null ? [] : exitAfterStop ? [result.Warning] : [stopReason, result.Warning, .. stopNotices];
            if (!disposed && notices.OfType<string>().Distinct().ToArray() is { Length: > 0 } shown)
                MessageBox.Show(string.Join("\n\n", shown), "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Information);
            if (!disposed && discard && !discarded)
                MessageBox.Show($"{discardNotice ?? "Alla filer från den kastade inspelningen kunde inte tas bort."}\n\nFilerna finns här:\n{folder}\n\nMappen rensas automatiskt senare.",
                    "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (exitAfterStop) ExitThread();
        }
    }
    /// <summary>Returns false when a discarded recording left files on disk.</summary>
    private async Task<bool> ReleaseCaptureAsync(bool discard = false)
    {
        await StopLiveTranscriptionAsync();
        recordingBar?.Finalizing(); recordingBar?.Close(); recordingBar?.Dispose(); recordingBar = null;
        ink?.Close(); ink?.Dispose(); ink = null;
        var client = recording; recording = null;
        if (client is not null) await client.DisposeAsync();
        var folder = work; work = null; request = null;
        // The worker has exited and released its files. A discarded recording has nothing on the clipboard that must survive.
        if (discard && folder is not null) return await Task.Run(folder.TryDiscard);
        folder?.Dispose(); return true;
    }
    private async Task StopLiveTranscriptionAsync()
    {
        var live = liveTranscription; liveTranscription = null;
        if (live is null) return;
        try { await live.DisposeAsync(); }
        // The preview is optional. Its failure must never keep a finished recording from the review.
        catch (Exception e) { Program.WriteErrorReport(e); }
    }
    private static async Task RequireMediaToolsAsync(CancellationToken token)
    {
        // The review needs both tools. MediaEngine looks in the same places: the tools folder, then PATH.
        foreach (var name in new[] { "ffmpeg", "ffprobe" })
        {
            var local = Path.Combine(AppContext.BaseDirectory, "tools", name + ".exe");
            var started = false;
            try
            {
                using var process = Process.Start(new ProcessStartInfo(File.Exists(local) ? local : name + ".exe", "-version") { UseShellExecute = false, CreateNoWindow = true });
                if (process is not null) { await process.WaitForExitAsync(token); started = process.ExitCode == 0; }
            }
            catch (Win32Exception) { }
            if (!started) throw new IOException($"Videoverktyget {name} kunde inte startas. Installera ffmpeg och starta om ScreenPrompt innan du spelar in.");
        }
    }
    internal Func<string?> ChooseRecordingCopy { get; set; } = () =>
    {
        using var picker = new SaveFileDialog { Filter = "MP4-video|*.mp4", FileName = $"ScreenPrompt-{DateTime.Now:yyyyMMdd-HHmmss}.mp4", Title = "Spara en kopia av inspelningen" };
        return picker.ShowDialog() == DialogResult.OK ? picker.FileName : null;
    };
    // The work folder is hidden and cleaned automatically, so a finished recording is never left without its path.
    private async Task OfferRecordingAsync(string video, Exception error)
    {
        var text = $"Inspelningen är klar, men den kunde inte öppnas för granskning. {Explain(error)}\n\nVideon finns här:\n{video}\n\nMappen rensas automatiskt. Vill du spara en kopia på en annan plats?";
        while (MessageBox.Show(text, "ScreenPrompt", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
        {
            if (ChooseRecordingCopy() is not { } destination) continue;
            try { await Task.Run(() => File.Copy(video, destination, true)); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowCaptureError(e); }
        }
    }
    private static string Explain(Exception e) => e is OperationCanceledException ? "Åtgärden avbröts."
        : ExpectedFailure.Is(e) ? e.Message : "Ett oväntat fel inträffade. En teknisk felrapport har sparats i appens datamapp.";
    private void ShowCaptureError(Exception e)
    {
        using var excluded = recording is null ? null : RecordingWindows.ExcludeDialogs();
        MessageBox.Show(Explain(e), "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
    private void OpenVideo() { if (!exiting && !disposed && !importing) { importing = true; TrackImport(OpenVideoAsync()); } }
    private void OpenProject() { if (!exiting && !disposed && !importing) { importing = true; TrackImport(OpenProjectAsync()); } }
    internal async void TrackImport(Task task)
    {
        imports.Add(task);
        try { await task; }
        catch (Exception e) when (ExpectedFailure.Is(e)) { if (!exiting && !disposed) ShowCaptureError(e); }
        finally { imports.Remove(task); importing = false; }
    }
    private async Task OpenVideoAsync()
    {
        using var picker = new OpenFileDialog { Filter = "Video|*.mp4;*.webm;*.mov;*.mkv", Title = "Välj video att redigera" };
        if (picker.ShowDialog(home) != DialogResult.OK) return;
        WorkSession? session = null;
        try
        {
            session = new WorkSession(Path.Combine(AppPaths.Root, "work"));
            var info = await new MediaEngine().ProbeAsync(picker.FileName, lifetime.Token);
            if (exiting || disposed || lifetime.IsCancellationRequested) return;
            var project = new VideoProject { SourcePath = picker.FileName, DurationSeconds = info.DurationSeconds, Width = info.Width, Height = info.Height, TrimEnd = info.DurationSeconds };
            new VideoReviewForm(project, session).Show(); session = null;
        }
        catch (Exception e) when (ExpectedFailure.Is(e)) { if (!exiting && !disposed) ShowCaptureError(e); }
        finally { session?.Dispose(); }
    }
    private async Task OpenProjectAsync()
    {
        using var picker = new OpenFileDialog { Filter = "ScreenPrompt-projekt|*.screenprompt;*.spproj|Alla filer|*.*", Title = "Öppna redigerbart projekt" };
        if (picker.ShowDialog(home) != DialogResult.OK) return;
        WorkSession? session = null;
        try
        {
            session = new WorkSession(Path.Combine(AppPaths.Root, "work"));
            var project = await ProjectStore.OpenAsync(picker.FileName, session.DirectoryPath, lifetime.Token);
            if (exiting || disposed || lifetime.IsCancellationRequested) return;
            var review = new VideoReviewForm(project, session);
            review.MarkSaved(picker.FileName); review.Show(); session = null;
        }
        catch (Exception e) when (ExpectedFailure.Is(e)) { if (!exiting && !disposed) ShowCaptureError(e); }
        finally { session?.Dispose(); }
    }

    private static Icon CreateIcon()
    {
        // Managed ICO bytes avoid leaking the native HICON returned by Bitmap.GetHicon().
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.FromArgb(29, 73, 66));
            using var pen = new Pen(Color.FromArgb(193, 241, 224), 3);
            graphics.DrawRectangle(pen, 6, 7, 20, 15);
            graphics.DrawLine(pen, 12, 26, 20, 26);
        }
        using var png = new MemoryStream();
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
        {
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)1);
            writer.Write((byte)32); writer.Write((byte)32); writer.Write((byte)0); writer.Write((byte)0);
            writer.Write((short)1); writer.Write((short)32); writer.Write((int)png.Length); writer.Write(22);
            writer.Write(png.ToArray());
        }
        bytes.Position = 0;
        using var icon = new Icon(bytes);
        return (Icon)icon.Clone();
    }

    protected override void ExitThreadCore()
    {
        if (disposed) return;
        if (exitApproved) { base.ExitThreadCore(); return; }
        if (startingRecording)
        {
            exitAfterStop = true; startingLifetime?.Cancel();
            foreach (var form in Application.OpenForms.Cast<Form>().Where(f => f is RecordingSetupForm or CaptureOverlay).ToArray()) form.Close();
            return;
        }
        if (recording is not null || stoppingRecording)
        {
            exitAfterStop = true;
            if (!stoppingRecording) _ = StopRecordingAsync(false);
            return;
        }
        if (!exiting) _ = CloseForExitAsync();
    }
    private async Task CloseForExitAsync()
    {
        exiting = true;
        try
        {
            foreach (var review in Application.OpenForms.OfType<VideoReviewForm>().ToArray())
                if (!review.IsDisposed && !await review.CloseForApplicationExitAsync()) { exitAfterStop = false; return; }
            // Every window may decline, for example an editor with unsaved markings. Ask before anything is torn down, innermost
            // dialog first and the main window last, so that a declined exit leaves the app running.
            foreach (var form in Application.OpenForms.Cast<Form>().Reverse().OrderBy(f => f.Modal ? 0 : f is HomeForm ? 2 : 1).ToArray())
                if (!await CloseWindowAsync(form)) { exitAfterStop = false; return; }
            lifetime.Cancel();
            await Task.WhenAll(imports.ToArray());
            tray.Visible = false; exitApproved = true;
            base.ExitThreadCore();
        }
        finally { exiting = false; }
    }
    private static async Task<bool> CloseWindowAsync(Form form)
    {
        if (form.IsDisposed) return true;
        var modal = form.Modal;
        form.Close();
        if (!modal) return form.IsDisposed;
        // A modal window closes when its own message loop regains control, and a declined close clears its result.
        while (!form.IsDisposed && form.Visible && form.DialogResult != DialogResult.None) await Task.Delay(20);
        return form.IsDisposed || !form.Visible;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            lifetime.Cancel(); quickPanel?.Dispose(); tray.Dispose(); hotkey.Dispose(); recordHotkey.Dispose(); menu.Dispose(); appIcon.Dispose(); dispatcher.Dispose(); lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
