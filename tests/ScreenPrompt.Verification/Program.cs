using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using ScreenPrompt;

internal static partial class Program
{
    private sealed record Check(string Name, string Status, string Detail);
    private sealed record ProducerResult(uint Sequence, string? Lease, IReadOnlyList<string>? Leases = null);
    private static readonly List<Check> Results = [];
    private static uint expectedSequence;
    private static bool clipboardUsable;
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--producer") return Producer(args);
        if (args.Length == 2 && args[0] is "--catalog" or "--record") return FakeWorker(args);
        if (args.Contains("--clipboard-readiness"))
        {
            using var readinessSnapshot = ClipboardSnapshot.Capture(out var reason);
            Console.WriteLine(readinessSnapshot is not null ? "Clipboard can be preserved for verification." : reason);
            return readinessSnapshot is null ? 2 : 0;
        }
        var output = Argument(args, "--output") ?? throw new ArgumentException("An absolute --output report path is required.");
        if (!Path.IsPathFullyQualified(output)) throw new ArgumentException("--output must be absolute.");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var testRoot = Path.Combine(Path.GetDirectoryName(output)!, "verification-data-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", testRoot);
        Directory.CreateDirectory(testRoot);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Run("render.redaction-is-opaque", () => { using var d = Document(); using var b = d.Render(); AssertRedacted(b); Equal(Color.Red.ToArgb(), d.Source.GetPixel(16, 16).ToArgb(), "Source was mutated"); });
        Run("render.png-is-flattened", () => { using var d = Document(); using var b = d.Render(); using var stream = new MemoryStream(); b.Save(stream, ImageFormat.Png); stream.Position = 0; using var read = new Bitmap(stream); AssertRedacted(read); });
        Run("render.all-tools-change-pixels", () =>
        {
            foreach (var tool in Enum.GetValues<AnnotationTool>())
            {
                using var d = new AnnotationDocument(Solid(Color.White));
                d.Add(new(tool, [new(5, 5), new(48, 48)], Color.Black, 4, "A"));
                using var b = d.Render();
                var changed = false;
                for (var y = 0; y < b.Height; y++) for (var x = 0; x < b.Width; x++) changed |= b.GetPixel(x, y).ToArgb() != Color.White.ToArgb();
                Require(changed, $"{tool} produced no pixels");
            }
        });
        Run("history.undo-redo-and-branch", () =>
        {
            using var d = new AnnotationDocument(Solid(Color.White));
            var points = new PointF[] { new(3, 3), new(20, 20) };
            d.Add(new(AnnotationTool.Cover, points, Color.Black));
            points[0] = new(50, 50);
            using (var b = d.Render()) Equal(Color.Black.ToArgb(), b.GetPixel(10, 10).ToArgb(), "Input points were not copied");
            Require(d.Undo() && d.Count == 0 && !d.Undo(), "Undo boundary failed");
            Require(d.Redo() && d.Count == 1 && !d.Redo(), "Redo boundary failed");
            d.Undo(); d.Add(new(AnnotationTool.Cover, [new(40, 40), new(60, 60)], Color.Blue));
            Require(!d.Redo() && d.Count == 1, "New branch retained redo");
            using var b2 = d.Render(); Equal(Color.White.ToArgb(), b2.GetPixel(10, 10).ToArgb(), "Undone pixels survived");
        });
        Run("history.erase-and-undo", () =>
        {
            using var d = new AnnotationDocument(Solid(Color.White));
            for (var i = 0; i < 4; i++) d.Add(new(AnnotationTool.Pen, [new(i * 10, 5)], Color.Black));
            var all = d.Markings.ToArray();
            Require(d.Erase(all[1]) && !d.Erase(all[1]) && d.Markings.SequenceEqual([all[0], all[2], all[3]]), "Erasing took the wrong marking");
            Require(d.Undo() && d.Erase(all[1], all[3], all[0]) && d.Count == 1, "A drag did not erase everything");
            Require(d.Undo() && d.Markings.SequenceEqual(all), "One undo did not bring the whole drag back in its order");
            Require(d.Redo() && d.Markings.SequenceEqual([all[2]]) && d.Erase(all[2]) && d.Count == 0 && d.CanUndo && !d.Redo(), "An empty picture could not be undone");
            Require(d.Undo() && d.Undo() && d.Markings.SequenceEqual(all) && d.Undo() && d.Count == 3, "Undo stopped at the erased markings");
            Require(d.RedoCount == 3 && !d.Erase() && d.RedoCount == 3, "Erasing nothing dropped the steps to redo");
        });
        Run("erase.hits-what-you-see", () =>
        {
            Annotation Mark(AnnotationTool tool, params (float X, float Y)[] points) => new(tool, [.. points.Select(p => new PointF(p.X, p.Y))], Color.Black, 4, "Text");
            bool Hit(Annotation marking, float x, float y) => AnnotationHit.At([marking], new(x, y), 6).Any();
            var ring = Mark(AnnotationTool.Ellipse, (100, 100), (300, 200)); var box = Mark(AnnotationTool.Rectangle, (300, 200), (100, 100));
            Require(Hit(ring, 200, 100) && Hit(ring, 300, 150) && !Hit(ring, 200, 150) && !Hit(ring, 102, 102), "An ellipse is hit on its line only");
            Require(Hit(box, 102, 102) && Hit(box, 200, 205) && !Hit(box, 200, 150) && !Hit(box, 200, 212), "A rectangle is hit on its line only");
            var line = Mark(AnnotationTool.Pen, (10, 10), (60, 60), (110, 10)); var dot = Mark(AnnotationTool.Pen, (10, 10));
            Require(Hit(line, 35, 38) && Hit(line, 110, 10) && !Hit(line, 60, 40) && Hit(dot, 14, 12) && !Hit(dot, 30, 10), "A pen line is hit along the hand");
            var arrow = Mark(AnnotationTool.Arrow, (100, 100), (200, 100));
            Require(Hit(arrow, 150, 105) && Hit(arrow, 182, 112) && !Hit(arrow, 120, 112), "An arrow is hit on its line and its head");
            Require(Hit(Mark(AnnotationTool.Text, (100, 100)), 115, 112) && !Hit(Mark(AnnotationTool.Text, (100, 100)), 400, 112), "A text is hit on its letters");
            var cover = Mark(AnnotationTool.Cover, (90, 90), (310, 210));
            Require(AnnotationHit.At([box, cover], new(102, 102), 6).SequenceEqual([cover]), "A marking under a cover cannot be seen and was hit");
            Require(!AnnotationHit.At([box, cover], new(88, 150), 20).Any() && AnnotationHit.At([ring, Mark(AnnotationTool.Cover, (90, 90), (200, 210))], new(300, 150), 6).Any(), "A wholly hidden marking was hit beside its cover, or a half hidden one was not");
            Require(AnnotationHit.At([cover, box], new(102, 102), 6).SequenceEqual([box, cover]), "The top marking comes first");
            Require(!Hit(Mark(AnnotationTool.Cover, (50, 50)), 50, 50) && !Hit(Mark(AnnotationTool.Rectangle, (50, 50)), 50, 50), "A marking without size was hit");
        });
        Run("geometry.negative-origin-and-crop", () =>
        {
            var virtualScreen = new Rectangle(-1920, -200, 64, 64);
            var selected = CaptureGeometry.LocalSelectionToScreen(virtualScreen, new(40, 40), new(10, 10));
            Equal(new Rectangle(-1910, -190, 30, 30), selected, "Screen coordinate mapping");
            Equal(new Rectangle(-1920, -200, 20, 30), CaptureGeometry.LocalSelectionToScreen(virtualScreen, new(-4, -8), new(20, 30)), "Clipping");
            using var desktop = Solid(Color.White); desktop.SetPixel(10, 10, Color.Magenta);
            using var crop = CaptureGeometry.Crop(desktop, virtualScreen, selected);
            Equal(new Size(30, 30), crop.Size, "Crop size"); Equal(Color.Magenta.ToArgb(), crop.GetPixel(0, 0).ToArgb(), "Crop offset");
            Throws<ArgumentException>(() => { using var invalid = CaptureGeometry.Crop(desktop, virtualScreen, new(-1930, -200, 20, 20)); });
        });
        Run("theme.explicit-choice-and-persistence", () =>
        {
            Require(!Palette.IsDark(ThemeChoice.Light) && Palette.IsDark(ThemeChoice.Dark), "Explicit choice ignored");
            new AppSettings { Theme = ThemeChoice.Dark }.Save(); Equal(ThemeChoice.Dark, AppSettings.Load().Theme, "Saved theme");
            new AppSettings { Theme = ThemeChoice.Light }.Save(); Equal(ThemeChoice.Light, AppSettings.Load().Theme, "Changed saved theme");
            File.WriteAllText(AppPaths.Settings, "broken"); Equal(ThemeChoice.System, AppSettings.Load().Theme, "Corrupt settings fallback");
            foreach (var choice in new[] { ThemeChoice.Light, ThemeChoice.Dark })
            {
                var p = Palette.For(choice); Require(Contrast(p.Foreground, p.Background) >= 4.5 && Contrast(p.Foreground, p.Surface) >= 4.5 && Contrast(p.Muted, p.Background) >= 4.5, "Insufficient text contrast");
            }
        });
        Run("startup.quoted-command-only", () =>
        {
            Equal("\"C:\\Program Files\\ScreenPrompt\\ScreenPrompt.exe\" --tray", StartupRegistration.CommandFor(@"C:\Program Files\ScreenPrompt\ScreenPrompt.exe"), "Startup quoting");
            Throws<ArgumentException>(() => StartupRegistration.CommandFor("relative.exe"));
            Throws<ArgumentException>(() => StartupRegistration.CommandFor("C:\\bad\"path.exe"));
        });
        Run("startup.blocked-for-unsigned-onedrive-copy", () =>
        {
            string?[] roots = [@"C:\Users\u\OneDrive - Org", null, " ", "relative"];
            const string inside = @"C:\Users\u\OneDrive - Org\Apps\ScreenPrompt\ScreenPrompt.exe";
            Equal<string?>(StartupRegistration.BlockedMessage, StartupRegistration.BlockReason(inside, roots, signed: false), "Unsigned OneDrive copy");
            Equal<string?>(null, StartupRegistration.BlockReason(inside, roots, signed: true), "Signed OneDrive copy");
            Equal<string?>(null, StartupRegistration.BlockReason(@"C:\Program Files\ScreenPrompt\ScreenPrompt.exe", roots, signed: false), "Outside OneDrive");
            Equal<string?>(null, StartupRegistration.BlockReason(@"C:\Users\u\OneDrive - Org2\ScreenPrompt.exe", roots, signed: false), "Sibling folder with shared prefix");
            Equal<string?>(StartupRegistration.BlockedMessage, StartupRegistration.BlockReason(@"c:\users\U\onedrive - org\ScreenPrompt.exe", [@"C:\Users\u\OneDrive - Org\"], signed: false), "Case and trailing separator");
        });
        Run("startup.respects-task-manager", () =>
        {
            const string executable = @"C:\Program Files\ScreenPrompt\ScreenPrompt.exe";
            var command = StartupRegistration.CommandFor(executable);
            Require(StartupRegistration.IsEnabled(executable, command, null), "Registration without a Windows choice");
            Require(StartupRegistration.IsEnabled(executable, command, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }), "Enabled in Task Manager");
            Require(!StartupRegistration.IsEnabled(executable, command, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }), "Disabled in Task Manager but reported as on");
            Require(!StartupRegistration.IsEnabled(executable, null, new byte[] { 2, 0, 0, 0 }) && !StartupRegistration.IsEnabled(executable, "\"C:\\other.exe\" --tray", null), "Missing or foreign registration");
        });
        Run("settings.invalid-enum-recovers", () =>
        {
            File.WriteAllText(AppPaths.Settings, "{\"Theme\":99}");
            Equal(ThemeChoice.System, AppSettings.Load().Theme, "Unknown theme must recover to System");
        });
        Run("clipboard.unsupported-file-is-rejected-before-copy", () => Throws<ArgumentException>(() => ClipboardService.CopyFile(Path.Combine(testRoot, "unsupported.txt"))));
        Run("hotkey.conflict-is-reported", () =>
        {
            using var first = new GlobalHotkey();
            if (!first.Registered) { Require(first.ErrorCode != 0, "Existing hotkey conflict has no error code"); return; }
            using var conflicting = new GlobalHotkey();
            Require(!conflicting.Registered && conflicting.ErrorCode != 0, "Conflicting registration was not reported");
        });
        VerifyTray(args, testRoot);
        var phase3 = args.Contains("--phase3", StringComparer.Ordinal) ? PreparePhase3(args, testRoot) : null;
        var snapshotReason = "Clipboard tests turned off with --no-clipboard.";
        using var snapshot = args.Contains("--no-clipboard") ? null : ClipboardSnapshot.Capture(out snapshotReason);
        clipboardUsable = snapshot is not null;
        expectedSequence = snapshot?.Sequence ?? GetClipboardSequenceNumber();
        try
        {
            ClipboardRun("clipboard.image-child-exit-and-formats", () =>
            {
                Adopt(Child("image", testRoot));
                var data = Clipboard.GetDataObject() ?? throw new InvalidOperationException("Missing clipboard data");
                Require(data.GetDataPresent("PNG", false) && data.GetDataPresent(DataFormats.Bitmap), "PNG/Bitmap formats missing");
                using (var bitmap = Settled(Clipboard.GetImage)) { Require(bitmap is Bitmap, "Bitmap unavailable"); AssertRedacted((Bitmap)bitmap!); }
                var value = data.GetData("PNG", false);
                using var png = value switch { MemoryStream ms => new MemoryStream(ms.ToArray()), byte[] bytes => new MemoryStream(bytes), _ => throw new InvalidOperationException("PNG stream unavailable") };
                using var decoded = new Bitmap(png); AssertRedacted(decoded);
            }, snapshotReason);
            if (args.Contains("--phase3", StringComparer.Ordinal)) VerifyPhase3Clipboard(phase3, snapshotReason);
            ClipboardRun("clipboard.image-file-contains-only-render", () =>
            {
                using var d = Document(); using var rendered = d.Render();
                Mutate(() => ClipboardService.CopyImageFile(rendered), out var lease);
                using var file = new Bitmap(lease!); AssertRedacted(file);
                Equal(lease, SingleFile(), "Copied file reference");
            }, snapshotReason);
            ClipboardRun("clipboard.file-child-exit-byte-identity", () =>
            {
                var source = Path.Combine(testRoot, "source.png");
                using (var d = Document()) using (var image = d.Render()) image.Save(source, ImageFormat.Png);
                var hash = SHA256.HashData(File.ReadAllBytes(source));
                var child = Child("file", source); Adopt(child);
                Require(child.Lease is not null && Path.GetFullPath(child.Lease) != Path.GetFullPath(source), "Original source exported");
                File.Delete(source);
                Equal(child.Lease, SingleFile(), "FileDrop after child exit");
                Require(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(child.Lease!))), "Lease bytes changed");
            }, snapshotReason);
            ClipboardRun("clipboard.stale-cleanup-protects-current-file", () =>
            {
                var current = SingleFile();
                File.SetLastWriteTimeUtc(current, DateTime.UtcNow.AddDays(-9));
                var old = Path.Combine(AppPaths.ClipboardCache, "clip-test-old.png"); File.WriteAllText(old, "synthetic cache"); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-9));
                ClipboardService.CleanStaleFiles();
                Require(File.Exists(current) && !File.Exists(old), "Cleanup removed active lease or retained stale file");
            }, snapshotReason);
            ClipboardRun("clipboard.text-roundtrip", () => { Mutate(() => { ClipboardService.CopyText("ScreenPrompt verifier synthetic text"); return (string?)null; }, out _); Equal("ScreenPrompt verifier synthetic text", Settled(() => Clipboard.GetText() is { Length: > 0 } text ? text : null), "Text roundtrip"); }, snapshotReason);
            var video = Argument(args, "--video-source");
            if (video is null) Results.Add(new("clipboard.video-file-child-exit", "skipped", "No synthetic video source supplied; PNG file identity tested separately."));
            else ClipboardRun("clipboard.video-file-child-exit", () =>
            {
                Require(File.Exists(video), "Video fixture missing");
                var before = SHA256.HashData(File.ReadAllBytes(video)); var child = Child("file", video); Adopt(child);
                Equal(child.Lease, SingleFile(), "Video FileDrop");
                Require(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(child.Lease!))), "Video copied bytes differ");
            }, snapshotReason);
        }
        finally
        {
            if (snapshot is null) Results.Add(new("clipboard.restore", "skipped", snapshotReason));
            else if (GetClipboardSequenceNumber() != expectedSequence) Results.Add(new("clipboard.restore", "skipped", "Clipboard changed externally; existing user content left untouched."));
            else Run("clipboard.restore", snapshot.Restore);
        }
        var loadedAssembly = typeof(AnnotationDocument).Assembly.Location;
        var report = new { TimestampUtc = DateTimeOffset.UtcNow, Runtime = RuntimeInformation.FrameworkDescription, LoadedProductAssembly = loadedAssembly, ProductAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(loadedAssembly))), TestDataRoot = testRoot, Checks = Results, Limits = new[] { "No user screen capture performed.", "No Claude/Codex UI or actual recipient paste tested.", "Mixed-DPI physical monitors and new-login autostart remain unverified.", "Video fixture structure must be verified by external media probe; this harness verifies copied bytes and lifetime.", "Clipboard restoration is best effort for materialized formats; external clipboard changes are preserved." } };
        File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var item in Results) Console.WriteLine($"{item.Status}: {item.Name} {item.Detail}");
        return Results.Any(c => c.Status == "failed") ? 1 : 0;
    }

    private static int Producer(string[] args)
    {
        if (GetClipboardSequenceNumber() != uint.Parse(args[3])) return 3;
        string? lease = null;
        IReadOnlyList<string>? leases = null;
        if (args[1] == "image") { using var d = Document(); using var image = d.Render(); ClipboardService.CopyImage(image); }
        else if (args[1] == "file") lease = ClipboardService.CopyFile(args[2]);
        else if (args[1] == "prompt-bundle")
        {
            var job = JsonSerializer.Deserialize<PromptBundleJob>(File.ReadAllText(args[2])) ?? throw new InvalidDataException("Missing prompt bundle job.");
            leases = ClipboardService.CopyPromptBundle(job.Text, job.ImagePaths);
            lease = leases.FirstOrDefault();
        }
        else throw new ArgumentException("Unknown producer mode");
        Console.WriteLine(JsonSerializer.Serialize(new ProducerResult(GetClipboardSequenceNumber(), lease, leases)));
        return 0;
    }
    private static ProducerResult Child(string mode, string argument)
    {
        Guard();
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("--producer"); start.ArgumentList.Add(mode); start.ArgumentList.Add(argument); start.ArgumentList.Add(expectedSequence.ToString());
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start producer");
        var stdoutTask = process.StandardOutput.ReadToEndAsync(); var stderrTask = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(15000)) { process.Kill(true); throw new InvalidOperationException("Producer timed out"); }
        if (process.ExitCode == 3) { clipboardUsable = false; throw new ClipboardChangedException(); }
        Require(process.ExitCode == 0, "Producer failed; no clipboard content printed");
        _ = stderrTask.GetAwaiter().GetResult();
        return JsonSerializer.Deserialize<ProducerResult>(stdoutTask.GetAwaiter().GetResult()) ?? throw new InvalidOperationException("Producer returned no result");
    }
    private static void Adopt(ProducerResult result) { expectedSequence = result.Sequence; Guard(); }
    private static void Guard() { if (!clipboardUsable || GetClipboardSequenceNumber() != expectedSequence) { clipboardUsable = false; throw new ClipboardChangedException(); } }
    private static void Mutate(Func<string?> action, out string? value) { Guard(); value = action(); expectedSequence = GetClipboardSequenceNumber(); }
    private static void ClipboardRun(string name, Action action, string reason)
    {
        if (!clipboardUsable) { Results.Add(new(name, "skipped", string.IsNullOrEmpty(reason) ? "Clipboard changed externally; no further mutations." : reason)); return; }
        try { Guard(); action(); Guard(); Results.Add(new(name, "passed", "")); }
        catch (ClipboardChangedException) { Results.Add(new(name, "skipped", "Clipboard changed externally; no further mutations or restoration.")); }
        catch (Exception error) { Results.Add(new(name, "failed", error.GetType().Name + ": " + error.Message)); }
    }
    private sealed class ClipboardChangedException : Exception;
    private static void Run(string name, Action action) { try { action(); Results.Add(new(name, "passed", "")); } catch (Exception e) { Results.Add(new(name, "failed", e.ToString())); } }
    private static Bitmap Solid(Color color) { var b = new Bitmap(64, 64); using var g = Graphics.FromImage(b); g.Clear(color); return b; }
    private static AnnotationDocument Document() { var d = new AnnotationDocument(Solid(Color.Red)); d.Add(new(AnnotationTool.Cover, [new(8, 8), new(40, 40)], Color.FromArgb(25, 0, 0, 0))); d.Add(new(AnnotationTool.Pen, [new(45, 50), new(60, 50)], Color.Blue, 4)); return d; }
    private static void AssertRedacted(Bitmap image) { Equal(64, image.Width, "Image width"); for (var y = 10; y < 38; y++) for (var x = 10; x < 38; x++) Equal(Color.Black.ToArgb(), image.GetPixel(x, y).ToArgb(), "Cover leaked source or alpha"); Equal(Color.Red.ToArgb(), image.GetPixel(2, 2).ToArgb(), "Uncovered source differs"); Require(image.GetPixel(52, 50).B > 200 && image.GetPixel(52, 50).R < 40, "Pen missing"); }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Equal<T>(T expected, T actual, string message) { Require(EqualityComparer<T>.Default.Equals(expected, actual), message); }
    private static void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    /// <summary>A read comes back empty while another program, such as the clipboard history, has the clipboard open.</summary>
    private static T? Settled<T>(Func<T?> read) where T : class
    {
        for (var attempt = 0; attempt < 20; attempt++) { if (read() is { } value) return value; Thread.Sleep(50); }
        return null;
    }
    private static string SingleFile() => Settled(() => Clipboard.GetFileDropList() is { Count: > 0 } files ? files : null)!.Cast<string>().Single();
    private static string? Argument(string[] args, string key) { var index = Array.IndexOf(args, key); return index < 0 ? null : args[index + 1]; }
    private static double Contrast(Color a, Color b) { static double L(Color c) { static double C(byte b) { var v = b / 255d; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); } return .2126 * C(c.R) + .7152 * C(c.G) + .0722 * C(c.B); } var x = L(a); var y = L(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }

    private sealed class ClipboardSnapshot : IDisposable
    {
        private readonly DataObject data = new();
        private readonly List<IDisposable> owned = [];
        private bool empty;
        public uint Sequence { get; private set; }
        public static ClipboardSnapshot? Capture(out string reason)
        {
            reason = ""; var copy = new ClipboardSnapshot(); var sequence = GetClipboardSequenceNumber();
            try
            {
                var source = Clipboard.GetDataObject(); copy.empty = source is null || source.GetFormats(false).Length == 0;
                if (source is not null) foreach (var format in source.GetFormats(false))
                {
                    var value = source.GetData(format, false);
                    // WinForms may expose CF_BITMAP through GetImage while GetData(autoConvert:false)
                    // cannot materialize it. Clone before the temporary recovered image is disposed.
                    using var recovered = value is null && format == DataFormats.Bitmap ? Clipboard.GetImage() : null;
                    value ??= recovered;
                    object materialized = value switch
                    {
                        string s => s,
                        byte[] bytes => (byte[])bytes.Clone(),
                        string[] strings => (string[])strings.Clone(),
                        StringCollection collection => CopyCollection(collection),
                        Bitmap bitmap => (Bitmap)bitmap.Clone(),
                        MemoryStream stream => new MemoryStream(stream.ToArray()),
                        int integer => integer,
                        long integer => integer,
                        bool boolean => boolean,
                        _ => throw new NotSupportedException($"Existing clipboard format cannot be safely snapshotted: {format} ({value?.GetType().Name ?? "unavailable"}).")
                    };
                    if (materialized is IDisposable disposable) copy.owned.Add(disposable);
                    copy.data.SetData(format, false, materialized);
                }
                if (GetClipboardSequenceNumber() != sequence) throw new InvalidOperationException("Clipboard changed while snapshotting.");
                copy.Sequence = sequence;
                return copy;
            }
            catch (Exception e) when (e is ExternalException or NotSupportedException or InvalidOperationException)
            { copy.Dispose(); reason = "Clipboard tests skipped: " + e.Message; return null; }
        }
        private static StringCollection CopyCollection(StringCollection source) { var copy = new StringCollection(); copy.AddRange(source.Cast<string>().ToArray()); return copy; }
        public void Restore() { if (empty) Clipboard.Clear(); else Clipboard.SetDataObject(data, true, 5, 80); }
        public void Dispose() { foreach (var item in owned) item.Dispose(); }
    }
}
