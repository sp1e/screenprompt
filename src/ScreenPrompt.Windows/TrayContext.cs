using System.IO.Pipes;
using ScreenPrompt.Capture;
using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed partial class TrayContext : ApplicationContext
{
    public const string PipeName = "ScreenPrompt.sp1e.commands";
    private readonly NotifyIcon tray;
    private readonly GlobalHotkey hotkey;
    private readonly GlobalHotkey recordHotkey;
    private readonly Control dispatcher = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly TrayMenu menu;
    private HomeForm? home;
    private QuickPanelForm? quickPanel;
    private long quickPanelClosedAt;
    private bool trayClickClosesPanel;
    private bool capturing;
    private bool disposed;
    private readonly Icon appIcon;
    private bool exitAfterStop;
    private bool exiting, exitApproved;
    private readonly HashSet<Task> imports = [];
    private bool importing;

    public TrayContext(bool showHome, bool exerciseEditor, string? exerciseReport, bool exerciseOnce = false, bool exerciseWorkflow = false, bool exerciseTranscription = false, string? speechSource = null)
    {
        _ = dispatcher.Handle;
        hotkey = new();
        hotkey.Pressed += CaptureRegion;
        recordHotkey = new(GlobalHotkey.Record);
        recordHotkey.Pressed += ToggleRecording;
        Recording = new(this, dispatcher, recordHotkey.Registered, lifetime.Token, hotkey.Registered);
        Recording.BarShown += () => home?.SyncRecording();
        appIcon = AppIcon.Load(SystemInformation.SmallIconSize);
        menu = BuildMenu();
        tray = new NotifyIcon { Text = "ScreenPrompt · F1", Icon = appIcon, ContextMenuStrip = menu, Visible = true };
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

    private TrayMenu BuildMenu()
    {
        var built = new TrayMenu(StartupRegistration.BlockReason(Environment.ProcessPath!), ToggleStartup);
        built.Add("Öppna ScreenPrompt", UiIcon.Window, ShowHome);
        built.Add("Ny skärmbild", UiIcon.Region, CaptureRegion, hotkey.Registered ? "F1" : null);
        built.AddRecording(ToggleRecording, recordHotkey.Registered ? GlobalHotkey.RecordText : null);
        built.Add("Öppna video…", UiIcon.Film, OpenVideo);
        built.Add("Öppna projekt…", UiIcon.File, OpenProject);
        built.Items.Add(built.Startup);
        built.Items.Add(new ToolStripSeparator());
        built.Add("Avsluta", UiIcon.Close, ExitThread);
        // Drawn above whatever is recorded, so the menu follows the same rule as the quick panel.
        built.Opening += (_, _) => { built.Refresh(StartupRegistration.IsEnabled(Environment.ProcessPath!), AppSettings.Load().Theme, Recording.IsActive); RecordingWindows.SetExcluded(built.Handle, Recording.HidesWindows); };
        return built;
    }

    private void ToggleStartup()
    {
        try
        {
            var enable = !StartupRegistration.IsEnabled(Environment.ProcessPath!);
            StartupRegistration.SetEnabled(Environment.ProcessPath!, enable);
            if (enable && StartupRegistration.IsDisabledInWindows(Environment.ProcessPath!)) TrayMessages.StartupDisabled(Recording.HidesWindows);
        }
        catch (InvalidOperationException e) { TrayMessages.StartupBlocked(e.Message, Recording.HidesWindows); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { TrayMessages.StartupFailed(Recording.HidesWindows); }
    }

    /// <summary>Leads to the window of a stop on the band. The review windows use it for the way back to Spela in.</summary>
    internal void GoTo(WayStop stop)
    {
        if (exiting || disposed) return;
        if (stop == WayStop.Record)
        {
            if (!Recording.ShowBar() && !Recording.IsActive) ToggleRecording();
            return;
        }
        if (Recording.IsActive) { if (stop == WayStop.Review) _ = Recording.StopAsync(); return; }
        if (LatestReview() is not { } review) return;
        BringForward(review);
        if (stop == WayStop.HandOver) review.OpenPrompt();
    }
    private static VideoReviewForm? LatestReview() => Application.OpenForms.OfType<VideoReviewForm>().LastOrDefault(form => form.Visible && !form.IsDisposed);
    // Every window that shows the band leads back to Spela in through GoTo.
    internal VideoReviewForm CreateReview(VideoProject project, WorkSession session) => new(project, session) { RecordRequested = () => GoTo(WayStop.Record) };
    internal EditorForm CreateEditor(AnnotationDocument document)
    {
        var editor = new EditorForm(document);
        editor.RecordRequested += (_, _) => GoTo(WayStop.Record);
        return editor;
    }
    /// <summary>Brings the image editor to the foreground after a region capture. Tests replace it to see that the editor asks for it.</summary>
    internal Action<Form> Forward { get; set; } = BringForward;
    private static void BringForward(Form form)
    {
        if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
        form.Activate();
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
            home = new HomeForm(CaptureRegion, hotkey.Registered, recordHotkey.Registered, ToggleRecording, OpenVideo, OpenProject, openImage: document => CreateEditor(document).Show());
            home.FormClosed += (_, _) => home = null;
        }
        home.Show();
        if (home.WindowState == FormWindowState.Minimized) home.WindowState = FormWindowState.Normal;
        home.Activate();
    }

    private void ShowQuickPanel()
    {
        if (exiting || disposed || capturing || quickPanel is not null) return;
        var state = new QuickPanelState(Recording.IsActive, Recording.Phase is RecordingPhase.Starting or RecordingPhase.Stopping, hotkey.Registered, recordHotkey.Registered,
            Recording.Phase switch
            {
                RecordingPhase.Starting => "Startar",
                RecordingPhase.Stopping => "Färdigställer…",
                RecordingPhase.Recording => TimeSpan.FromSeconds(Recording.ElapsedSeconds).ToString("mm\\:ss"),
                _ => null,
            },
            LatestReview() is not null);
        quickPanel = new QuickPanelForm(state, Cursor.Position, CaptureRegion, ToggleRecording, OpenVideo, ShowHome, GoTo);
        quickPanel.FormClosed += (_, _) => { quickPanel = null; quickPanelClosedAt = Environment.TickCount64; };
        quickPanel.Show();
        quickPanel.Activate();
    }

    internal Func<Bitmap?> PickRegion { get; set; } = () =>
    {
        using var overlay = new CaptureOverlay();
        return overlay.Ask() == DialogResult.OK ? overlay.Selection : null;
    };
    internal async void CaptureRegion()
    {
        if (exiting || disposed) return;
        quickPanel?.Close(); // The keyboard shortcut also works while the panel is open.
        if (Recording.IsActive) { await Recording.TakePictureAsync(); return; }
        if (capturing || Application.OpenForms.OfType<RecordingSetupForm>().Any(f => f.SelectingArea)) return;
        capturing = true;
        var before = Native.GetForegroundWindow();
        ConcealedForms? concealed = null;
        try
        {
            concealed = new(Application.OpenForms.Cast<Form>());
            await ConcealedForms.SettleAsync();
            if (exiting || disposed) return;
            var image = PickRegion();
            if (image is null) { concealed.Dispose(); Native.SetForegroundWindow(before); return; }
            var editor = CreateEditor(new AnnotationDocument(image));
            editor.Show();
            // The picture is what the user asked for, so the main window makes room for it. It stays when it waits for an answer, also from a dialog of Windows.
            if (home is { CanFocus: true }) home.Hide();
            concealed.Dispose();
            Forward(editor); // The closed region picker gave the foreground to the program underneath.
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException)
        { concealed?.Dispose(); TrayMessages.CaptureFailed(); }
        finally
        {
            concealed?.Dispose();
            capturing = false;
        }
    }

    private void ShowCaptureError(Exception e) => TrayMessages.Failure(e, Recording.HidesWindows);
    internal void OpenVideo() { if (!exiting && !disposed && !importing) { importing = true; TrackImport(OpenVideoAsync()); } }
    internal void OpenProject() { if (!exiting && !disposed && !importing) { importing = true; TrackImport(OpenProjectAsync()); } }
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
        if (picker.ShowOutsideVideo(home) != DialogResult.OK) return;
        WorkSession? session = null;
        try
        {
            session = new WorkSession(Path.Combine(AppPaths.Root, "work"));
            var info = await new MediaEngine().ProbeAsync(picker.FileName, lifetime.Token);
            if (exiting || disposed || lifetime.IsCancellationRequested) return;
            var project = new VideoProject { SourcePath = picker.FileName, DurationSeconds = info.DurationSeconds, Width = info.Width, Height = info.Height, TrimEnd = info.DurationSeconds };
            CreateReview(project, session).Show(); session = null;
        }
        catch (Exception e) when (ExpectedFailure.Is(e)) { if (!exiting && !disposed) ShowCaptureError(e); }
        finally { session?.Dispose(); }
    }
    private async Task OpenProjectAsync()
    {
        using var picker = new OpenFileDialog { Filter = "ScreenPrompt-projekt|*.screenprompt;*.spproj|Alla filer|*.*", Title = "Öppna redigerbart projekt" };
        if (picker.ShowOutsideVideo(home) != DialogResult.OK) return;
        WorkSession? session = null;
        try
        {
            session = new WorkSession(Path.Combine(AppPaths.Root, "work"));
            var project = await ProjectStore.OpenAsync(picker.FileName, session.DirectoryPath, lifetime.Token);
            if (exiting || disposed || lifetime.IsCancellationRequested) return;
            var review = CreateReview(project, session);
            review.MarkSaved(picker.FileName); review.Show(); session = null;
        }
        catch (Exception e) when (ExpectedFailure.Is(e)) { if (!exiting && !disposed) ShowCaptureError(e); }
        finally { session?.Dispose(); }
    }

    protected override void ExitThreadCore()
    {
        if (disposed) return;
        if (exitApproved) { base.ExitThreadCore(); return; }
        if (Recording.Phase == RecordingPhase.Starting)
        {
            exitAfterStop = true; Recording.CancelStart();
            foreach (var form in Application.OpenForms.Cast<Form>().Where(f => f is RecordingSetupForm or CaptureOverlay).ToArray()) form.Close();
            return;
        }
        if (Recording.IsActive)
        {
            exitAfterStop = true;
            _ = Recording.StopAsync();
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
