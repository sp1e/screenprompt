using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using ScreenPrompt;
using ScreenPrompt.Media;

internal static partial class Program
{
    private static readonly List<Check> checks = [];

    [STAThread]
    private static int Main(string[] args)
    {
        var root = Path.GetFullPath(Argument(args, "--data-root") ?? "artifacts/verification/ui-close");
        // Draws the pictures below in a contrast theme without changing Windows.
        if (Argument(args, "--contrast") is { } contrast) Palette.Forced = ContrastTheme(contrast == "black");
        if (Argument(args, "--components") is { } components)
        {
            Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", Path.Combine(root, "components"));
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            ComponentProof.Write(Path.GetFullPath(components));
            return 0;
        }
        if (Argument(args, "--band") is { } bands)
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            BandProof.Write(Path.GetFullPath(bands));
            return 0;
        }
        if (args.Contains("--ink-clicks"))
        {
            Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", Path.Combine(root, "ink-clicks"));
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            CheckInkLetsClicksThrough();
            foreach (var check in checks) Console.WriteLine($"{(check.Passed ? "PASS" : "FAIL")} {check.Name}");
            return checks.All(check => check.Passed) ? 0 : 1;
        }
        if (args.Contains("--band-cost"))
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            MeasureBand();
            return 0;
        }
        if (Argument(args, "--video-review") is { } pictures)
        {
            Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", Path.Combine(root, "video-review"));
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            WriteVideoReview(Path.GetFullPath(pictures), Path.Combine(root, "video-review"));
            return 0;
        }
        if (Argument(args, "--drawing") is { } drawing)
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            WriteDrawing(Path.GetFullPath(drawing)); CheckDrawing(Path.GetFullPath(drawing));
            foreach (var check in checks) Console.WriteLine($"{(check.Passed ? "PASS" : "FAIL")} {check.Name}");
            return checks.All(check => check.Passed) ? 0 : 1;
        }
        if (Argument(args, "--home") is { } home)
        {
            Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", Path.Combine(root, "home"));
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            HomeProof.Write(Path.GetFullPath(home));
            return 0;
        }
        var source = Path.GetFullPath(Argument(args, "--source") ?? "artifacts/verification/samples/video-probe.mp4");
        var report = Path.GetFullPath(Argument(args, "--report") ?? "artifacts/verification/ui-close-tests.json");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        string? originalDataRoot = Environment.GetEnvironmentVariable("SCREENPROMPT_DATA_ROOT");
        var testRoot = Path.Combine(root, "run-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", testRoot);
        VideoReviewForm? review = null;
        WorkSession? session = null;
        FormClosingEventHandler? reject = null;
        var foregroundBefore = Native.GetForegroundWindow();
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Require(File.Exists(source), "Det redan genererade syntetiska videoprovet saknas.");
            session = new WorkSession(Path.Combine(testRoot, "work"));
            var leasePath = Path.Combine(session.DirectoryPath, ".active");
            var project = new VideoProject { SourcePath = source, DurationSeconds = 2, Width = 1280, Height = 720, TrimEnd = 2 };
            review = new VideoReviewForm(project, session)
            {
                ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new(-30000, -30000), Opacity = 0,
            };
            var diagnostic = typeof(VideoReviewForm).GetProperty("DiagnosticMode", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("DiagnosticMode saknas.");
            Require(diagnostic.GetValue(review) is false, "Close-provet måste använda produktens vanliga stängflöde.");
            var handle = review.Handle;
            long style = Native.GetWindowLongPtr(handle, -20).ToInt64();
            Native.SetWindowLongPtr(handle, -20, new(style | 0x08000000L | 0x00000080L));
            Require((Native.GetWindowLongPtr(handle, -20).ToInt64() & 0x08000000L) != 0, "WS_EX_NOACTIVATE kunde inte aktiveras.");
            review.MarkSaved(Path.Combine(testRoot, "already-saved.screenprompt"));
            // Suppress activation only while showing the test window. Exercise the real close path.
            diagnostic.SetValue(review, true);
            review.Show();
            diagnostic.SetValue(review, false);
            CheckListStatesAndTimes(review, project);
            CheckQuickPanel();
            // Request close before pumping messages: OnShown's 220 ms preview timer
            // is stopped by the real close flow before any media child can start.
            reject = (_, e) => { if (!e.Cancel) e.Cancel = true; };
            review.FormClosing += reject;
            var rejected = RequestClose(review);
            PumpUntil(rejected, TimeSpan.FromSeconds(10));
            Record("Application exit respects a cancelled final FormClosing pass", !rejected.GetAwaiter().GetResult());
            Record("Cancelled review stays alive", !review.IsDisposed && review.Visible);
            Record("Cancelled close preserves the active work-session lease", IsLocked(leasePath));
            Record("Hidden verification does not activate its form", !OwnForeground());

            review.FormClosing -= reject; reject = null;
            var accepted = RequestClose(review);
            PumpUntil(accepted, TimeSpan.FromSeconds(10));
            Record("A second application-exit request succeeds after cancellation", accepted.GetAwaiter().GetResult());
            PumpUntil(() => review.IsDisposed, TimeSpan.FromSeconds(3));
            Record("Accepted exit disposes the review", review.IsDisposed);
            Record("Accepted exit releases the work-session lease", !IsLocked(leasePath));
            Record("Accepted exit does not activate a verification window", !OwnForeground());
            Record("No review windows remain in the verification process", !Application.OpenForms.OfType<VideoReviewForm>().Any());
            CheckReviewSafety(source, testRoot);
            CheckVideoReview(source, testRoot);
            CheckWindowTheme(source, testRoot);
            CheckComponents();
            CheckHome(); CheckTrayMenu(); CheckPanelBand(); CheckTrayMessages();
            CheckRecordingBar(); CheckInkLetsClicksThrough(); CheckPreparation(); CheckSetup(); CheckShade();
            CheckDrawing();
        }
        catch (Exception error)
        {
            checks.Add(new("Close-flow setup or completion", false, error.GetType().Name + ": " + error.Message));
        }
        finally
        {
            if (review is not null)
            {
                if (reject is not null) review.FormClosing -= reject;
                review.Dispose();
            }
            session?.Dispose();
            Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", originalDataRoot);
        }
        using var subject = File.OpenRead(typeof(VideoReviewForm).Assembly.Location);
        var summary = new
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            ProductAssemblyPath = typeof(VideoReviewForm).Assembly.Location,
            ProductAssemblySha256 = Convert.ToHexString(SHA256.HashData(subject)),
            Method = "STA WinForms close-flow test with opacity-zero offscreen WS_EX_NOACTIVATE/TOOLWINDOW review. DiagnosticMode true only for nonactivating Show, false for both actual close requests. MarkSaved avoids prompts. Foreground assertions reject this verification process and allow the user to change applications. No clipboard, capture, playback, or user media access. Close requested before preview timer fires. Review checks use synthetic video, answer close questions through the Ask property and replace the clipboard call.",
            Passed = checks.Count(c => c.Passed), Failed = checks.Count(c => !c.Passed), Checks = checks,
        };
        File.WriteAllText(report, JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"UI close checks: {summary.Passed} passed, {summary.Failed} failed.");
        foreach (var check in checks.Where(c => !c.Passed)) Console.Error.WriteLine(check.Name + ": " + check.Detail);
        return summary.Failed == 0 ? 0 : 1;
    }

    private static Task<bool> RequestClose(VideoReviewForm review)
    {
        var method = typeof(VideoReviewForm).GetMethod("CloseForApplicationExitAsync", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("CloseForApplicationExitAsync saknas.");
        return (Task<bool>)(method.Invoke(review, null) ?? throw new InvalidOperationException("Stängflödet returnerade ingen uppgift."));
    }
    private static bool OwnForeground()
    {
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var processId);
        return processId == Environment.ProcessId;
    }
    private static void PumpUntil(Task task, TimeSpan timeout) => PumpUntil(() => task.IsCompleted, timeout);
    private static void PumpUntil(Func<bool> finished, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        while (!finished())
        {
            if (clock.Elapsed > timeout) throw new TimeoutException("Stängflödet överskred provets tidsgräns.");
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }
    private static bool IsLocked(string path)
    {
        try { using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return false; }
        catch (IOException) { return true; }
    }
    // Empty lists explain themselves, list actions wait for a chosen row and times use a decimal comma (en-GB machine included).
    private static void CheckListStatesAndTimes(VideoReviewForm review, VideoProject project)
    {
        T Field<T>(string name) => (T)(typeof(VideoReviewForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(review)
            ?? throw new InvalidOperationException(name + " saknas."));
        var cuts = Field<ListBox>("cuts");
        var restore = Field<Button>("restoreCut");
        var empty = Field<Label>("cutsEmpty");
        Record("Empty cut list shows how to add a cut and disables restore", empty.Visible && !restore.Enabled && !Field<Button>("removeCover").Enabled && !Field<Button>("openBookmark").Enabled);
        project.Cuts.Add(new(0.5, 1.25));
        typeof(VideoReviewForm).GetMethod("SyncControls", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(review, null);
        Record("Listed cut uses a decimal comma and hides the empty text", cuts.Items.Count == 1 && (string)cuts.Items[0] == "00:00,500 – 00:01,250" && !empty.Visible);
        Record("Restore stays disabled until a cut is chosen", !restore.Enabled);
        cuts.SelectedIndex = 0;
        Record("Choosing a cut enables restore", restore.Enabled);
        project.Cuts.Clear();
        typeof(VideoReviewForm).GetMethod("SyncControls", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(review, null);
        using var time = new SwedishNumericUpDown { DecimalPlaces = 3, Maximum = 100 };
        time.CreateControl();
        time.Text = "1,5";
        var comma = time.Value;
        time.Text = "2.25";
        var point = time.Value;
        Record("Time field reads comma and point and shows a comma", comma == 1.5m && point == 2.25m && time.Text == "2,250");
    }
    // The tray panel: buttons per state, action after close, Esc, focus loss, capture exclusion and placement.
    private static void CheckQuickPanel()
    {
        var ran = new List<string>();
        bool goneWhenRun = false;
        QuickPanelForm? current = null;
        QuickPanelForm Open(QuickPanelState state)
        {
            ran.Clear(); goneWhenRun = false;
            Action Act(string name) => () => { ran.Add(name); goneWhenRun = current!.IsDisposed; };
            current = new QuickPanelForm(state, Point.Empty, Act("capture"), Act("record"), Act("video"), Act("home")) { Location = new(-30000, -30000), Opacity = 0 };
            var diagnostic = typeof(QuickPanelForm).GetProperty("DiagnosticMode", BindingFlags.Instance | BindingFlags.NonPublic)!;
            diagnostic.SetValue(current, true);
            current.Show();
            diagnostic.SetValue(current, false);
            return current;
        }
        static Button Named(QuickPanelForm panel, string text) => panel.Controls[0].Controls.OfType<Button>().Single(b => b.Text == text);
        static string Enabled(QuickPanelForm panel) => string.Join("|", panel.Controls[0].Controls.OfType<Button>().Where(b => b.Enabled).Select(b => b.Text));
        static bool SameWidth(QuickPanelForm panel) => panel.Controls[0].Controls.OfType<Button>().Select(b => b.Width).Distinct().Count() == 1;
        static void PressEnter(QuickPanelForm panel) => Native.PostMessage(panel.ActiveControl!.Handle, 0x0100, 0x0D, 0);
        var click = typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        static void Settle() { for (int i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(5); } }

        using (var idle = Open(new(false, false, true, true)))
        {
            Record("Idle panel offers all four actions", Enabled(idle) == "Ny skärmbild|Spela in…|Öppna video…|Öppna ScreenPrompt");
            Native.GetWindowDisplayAffinity(idle.Handle, out var affinity);
            Record("Idle panel stays visible to screen sharing", affinity == 0);
            // OnClick directly: PerformClick ignores the second click because the panel is hidden by then.
            click.Invoke(Named(idle, "Öppna video…"), [EventArgs.Empty]);
            click.Invoke(Named(idle, "Öppna video…"), [EventArgs.Empty]);
            Native.SendMessage(idle.Handle, 0x0006, 1, 0); // WM_ACTIVATE on and off, as Windows sends while the panel hides.
            Native.SendMessage(idle.Handle, 0x0006, 0, 0);
            Settle();
            Record("Panel action runs once, after the panel is gone", ran.SequenceEqual(["video"]) && goneWhenRun);
        }
        using (var idle = Open(new(false, false, true, true)))
        {
            PressEnter(idle);
            Settle();
            Record("Enter takes a screenshot from the idle panel", ran.SequenceEqual(["capture"]));
        }
        using (var recording = Open(new(true, false, true, true)))
        {
            Record("Recording panel keeps its buttons equally wide", SameWidth(recording));
            PressEnter(recording);
            Settle();
            Record("Enter stops the recording from the recording panel", ran.SequenceEqual(["record"]));
        }
        using (var recording = Open(new(true, false, true, true)))
        {
            Record("Recording panel blocks opening a video", Enabled(recording) == "Ta bild|Stoppa och granska|Öppna ScreenPrompt");
            Native.GetWindowDisplayAffinity(recording.Handle, out var affinity);
            Record("Recording panel is excluded from the recording", affinity == 0x11);
            Native.PostMessage(recording.Handle, 0x0100, 0x1B, 0); // WM_KEYDOWN, Esc
            Settle();
            Record("Esc closes the panel without running an action", recording.IsDisposed && ran.Count == 0);
        }
        using (var busy = Open(new(false, true, true, true)))
        {
            Record("Busy panel only offers the main window", Enabled(busy) == "Öppna ScreenPrompt");
            Native.SendMessage(busy.Handle, 0x0006, 1, 0);
            Native.SendMessage(busy.Handle, 0x0006, 0, 0);
            Settle();
            Record("Losing focus closes the panel without running an action", busy.IsDisposed && ran.Count == 0);
        }

        var size = new Size(300, 270);
        (string Edge, Rectangle Area, Point Click, Point Expected)[] cases =
        [
            ("bottom", new(0, 0, 2560, 1400), new(2000, 1420), new(1850, 1118)), ("corner", new(0, 0, 2560, 1400), new(2550, 1420), new(2248, 1118)),
            ("overflow", new(0, 0, 2560, 1400), new(2000, 1330), new(1850, 1048)), ("top", new(0, 40, 2560, 1400), new(2000, 20), new(1850, 52)),
            ("left", new(60, 0, 2500, 1440), new(30, 1000), new(72, 718)), ("right", new(0, 0, 2500, 1440), new(2530, 1000), new(2188, 718)),
            ("second screen", new(-1920, 0, 1920, 1040), new(-500, 1060), new(-650, 758)),
        ];
        foreach (var c in cases)
            Record("Panel opens next to the icon, taskbar case: " + c.Edge, QuickPanelForm.Place(c.Click, size, c.Area, 12) == c.Expected);
    }
    private static void Record(string name, bool passed) => checks.Add(new(name, passed, passed ? null : "Kontrollen gav oväntat resultat."));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static string? Argument(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index < 0 ? null : index + 1 < args.Length ? args[index + 1] : throw new ArgumentException("Argumentet saknar värde: " + name);
    }
    private sealed record Check(string Name, bool Passed, string? Detail = null);
    private static class Native
    {
        [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
        internal static bool DismissOwnDialog()
        {
            for (var window = FindWindowEx(0, 0, "#32770", null); window != 0; window = FindWindowEx(0, window, "#32770", null))
            {
                GetWindowThreadProcessId(window, out var processId);
                if (processId != Environment.ProcessId) continue;
                foreach (var answer in new[] { 2, 7, 1 }) PostMessage(window, 0x0111, answer, 0); // Cancel, No, OK
                return true;
            }
            return false;
        }
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] internal static extern bool GetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] internal static extern bool SetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
        [DllImport("user32.dll")] internal static extern int GetGuiResources(IntPtr process, uint flags);
        [DllImport("kernel32.dll")] internal static extern IntPtr GetCurrentProcess();
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
        [DllImport("user32.dll")] internal static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] internal static extern IntPtr SendMessage(IntPtr window, int message, nint wParam, nint lParam);
        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] internal static extern IntPtr SendMessage(IntPtr window, int message, nint wParam, string lParam);
        [DllImport("user32.dll", EntryPoint = "PostMessageW")] internal static extern bool PostMessage(IntPtr window, int message, nint wParam, nint lParam);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] internal static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] internal static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    }
}
