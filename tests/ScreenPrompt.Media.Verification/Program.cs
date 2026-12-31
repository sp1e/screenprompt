using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using ScreenPrompt.Media;

internal static partial class Program
{
    private sealed record Check(string Name, string Status, string Detail);
    private static readonly List<Check> Checks = [];
    private static string root = "";
    private static readonly MediaEngine Engine = new() { PreferHardwareEncoder = false };
    private static async Task<int> Main(string[] args)
    {
        if (args.FirstOrDefault() == "--export-proof") return await ExportProof.RunAsync(args);
        if (Environment.GetEnvironmentVariable("SCREENPROMPT_TEST_FAKE_MEDIA") is { Length: > 0 } marker && args.FirstOrDefault() == "-nostdin")
        {
            await File.WriteAllTextAsync(marker, Environment.ProcessId.ToString());
            if (args.LastOrDefault() is { } partial) await File.WriteAllTextAsync(partial, "synthetic partial output");
            await Task.Delay(TimeSpan.FromMinutes(1)); return 0;
        }
        var index = Array.IndexOf(args, "--output");
        if (index < 0 || index + 1 >= args.Length || !Path.IsPathFullyQualified(args[index + 1])) throw new ArgumentException("Provide --output ABSOLUTE_JSON");
        var output = args[index + 1]; Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        root = Path.Combine(Path.GetDirectoryName(output)!, "media-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        await Run("timeline.normalize-merge-and-map", () =>
        {
            var p = Model(); p.TrimStart = .25; p.TrimEnd = 2.75;
            p.Cuts = [new(1.25, 2), new(1, 1.5), new(.5, .75)];
            var ranges = Timeline.KeepRanges(p);
            Require(ranges.SequenceEqual(new[] { new TimeRange(.25, .5), new TimeRange(.75, 1), new TimeRange(2, 2.75) }), "Keep ranges differ");
            Require(Timeline.SourceToOutput(p, 1.25) is null && Timeline.SourceToOutput(p, 2.25) == .75, "Source/output time mapping");
            foreach (var bad in new[] { double.NaN, double.PositiveInfinity, -1d }) { var clone = p.Snapshot(); clone.TrimStart = bad; Throws<ArgumentException>(() => Timeline.KeepRanges(clone)); }
            var removed = p.Snapshot(); removed.Cuts = [new(0, 3)]; Throws<ArgumentException>(() => Timeline.KeepRanges(removed));
            var invalid = p.Snapshot(); invalid.Redactions = [new(0, 1, 150, 0, 20, 10)]; Throws<ArgumentException>(() => Timeline.Validate(invalid));
            return Task.CompletedTask;
        });
        var source = Path.Combine(root, "source.mp4");
        await Run("fixtures.synthetic-video-and-tones", async () =>
        {
            await Tool("ffmpeg", ["-nostdin", "-v", "error", "-y", "-f", "lavfi", "-i", "color=c=red:s=160x96:r=30:d=1", "-f", "lavfi", "-i", "color=c=lime:s=160x96:r=30:d=1", "-f", "lavfi", "-i", "color=c=blue:s=160x96:r=30:d=1", "-f", "lavfi", "-i", "sine=frequency=330:sample_rate=48000:duration=3", "-filter_complex_threads", "2", "-filter_complex", "[0:v][1:v][2:v]concat=n=3:v=1:a=0[v]", "-map", "[v]", "-map", "3:a", "-c:v", "libx264", "-threads", "2", "-pix_fmt", "yuv420p", "-c:a", "aac", "-metadata", "comment=synthetic-source-comment-not-for-export", source]);
            WriteWave(Path.Combine(root, "microphone.wav"), 440, 3);
            WriteWave(Path.Combine(root, "system.wav"), 880, 2.5, 44100, true);
            using var image = new Bitmap(160, 96); using var g = Graphics.FromImage(image); g.Clear(Color.Transparent); g.FillRectangle(Brushes.Magenta, 10, 10, 30, 20); image.Save(Path.Combine(root, "overlay.png"), ImageFormat.Png);
            var info = await Engine.ProbeAsync(source); Require(info.Width == 160 && info.Height == 96 && Math.Abs(info.DurationSeconds - 3) < .04 && info.AudioStreamCount == 1, "Synthetic source probe");
        });
        await Run("export.cut-order-redaction-overlay-and-audio", async () =>
        {
            var p = Model(); p.Cuts = [new(1, 2)]; p.Redactions = [new(.4, .8, 60, 20, 30, 30), new(2.2, 2.5, 110, 20, 20, 20)]; p.Overlays = [new(.2, .9, Path.Combine(root, "overlay.png")), new(2.2, 2.5, Path.Combine(root, "overlay.png"))];
            var target = Path.Combine(root, "edited.mp4"); await Engine.ExportAsync(p, target);
            var info = await Engine.ProbeAsync(target); Require(Math.Abs(info.DurationSeconds - 2) < .04 && info.AudioStreamCount == 1, "Edited duration/audio stream count");
            using var before = await Frame(target, .1); using var during = await Frame(target, .6); using var after = await Frame(target, .95); using var second = await Frame(target, 1.3);
            Require(IsRed(before.GetPixel(70, 30)) && IsDark(during.GetPixel(70, 30)) && IsRed(after.GetPixel(70, 30)), "Timed cover does not match source timeline");
            var magenta = during.GetPixel(20, 15); Require(magenta.R > 170 && magenta.B > 170 && magenta.G < 70, "Overlay missing");
            Require(second.GetPixel(70, 30).B > 170 && second.GetPixel(70, 30).G < 70, "Cut ordering includes removed green segment");
            Require(IsDark(second.GetPixel(115, 30)) && second.GetPixel(20, 15).R > 170 && second.GetPixel(20, 15).B > 170, "Effects after middle cut lost original-time mapping");
            var json = await Tool("ffprobe", ["-v", "error", "-show_entries", "stream=codec_type:format_tags", "-of", "json", target]);
            Require(!json.Contains("synthetic-source-comment", StringComparison.Ordinal) && !json.Contains("subtitle", StringComparison.Ordinal) && !json.Contains("data", StringComparison.Ordinal), "Original metadata or extra streams survived");
            var audio = await DecodeAudio(target); Require(Amplitude(audio, 330, .2, .5) > .03, "Native AAC lost after cuts");
        });
        await Run("frame-extract-source-time-effects-and-cut-rejection", async () =>
        {
            var p = Model(); p.Cuts = [new(1, 2)]; p.Redactions = [new(.4, .8, 60, 20, 30, 30)]; p.Overlays = [new(.2, .9, Path.Combine(root, "overlay.png"))];
            var outputFrame = Path.Combine(root, "frame.png"); await Engine.ExtractFrameAsync(p, .6, outputFrame);
            using var image = new Bitmap(outputFrame); Require(IsDark(image.GetPixel(70, 30)), "Frame redaction missing"); var pixel = image.GetPixel(20, 15); Require(pixel.R > 170 && pixel.B > 170 && pixel.G < 70, "Frame overlay missing");
            await ThrowsAsync<ArgumentException>(() => Engine.ExtractFrameAsync(p, 1.5, outputFrame));
        });
        await Run("timeline.non-frame-aligned-cuts-do-not-accumulate-drift", async () =>
        {
            var p = Model(); p.Cuts = [new(.215, .645), new(1.135, 1.555), new(2.125, 2.555)];
            var target = Path.Combine(root, "fractional-cuts.mp4"); await Engine.ExportAsync(p, target);
            var info = await Engine.ProbeAsync(target); Require(Math.Abs(info.DurationSeconds - Timeline.OutputDuration(p)) < .04, "Fractional-cut duration drift");
            var json = await Tool("ffprobe", ["-v", "error", "-select_streams", "v:0", "-show_frames", "-show_entries", "frame=best_effort_timestamp_time", "-of", "json", target]);
            using var parsed = JsonDocument.Parse(json);
            var times = parsed.RootElement.GetProperty("frames").EnumerateArray().Select(f => double.Parse(f.GetProperty("best_effort_timestamp_time").GetString()!, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var colorsPath = Path.Combine(root, "fractional-colors.rgb");
            await Tool("ffmpeg", ["-nostdin", "-v", "error", "-y", "-threads", "2", "-i", target, "-vf", "crop=2:2:80:48,format=rgb24", "-fps_mode", "passthrough", "-f", "rawvideo", colorsPath]);
            var colors = await File.ReadAllBytesAsync(colorsPath); Require(colors.Length == times.Length * 12, "Decoded frame/PTS count differs");
            var green = Enumerable.Range(0, times.Length).First(i => colors[i * 12 + 1] > 170);
            var blue = Enumerable.Range(0, times.Length).First(i => colors[i * 12 + 2] > 170);
            Require(Math.Abs(times[green] - .57) <= 1d / 30 + .003 && Math.Abs(times[blue] - 1.15) <= 1d / 30 + .003, "Video transitions accumulated cut rounding instead of exact source-time mapping");
        });
        foreach (var irregular in new[] { false, true }) await Run(irregular ? "vfr.irregular-held-frame-cut-and-privacy" : "vfr.one-fps-held-frame-cut-and-privacy", async () =>
        {
            var lowSource = Path.Combine(root, irregular ? "irregular-five-seconds.mp4" : "one-fps-five-seconds.mp4");
            var filters = "drawbox=x=0:y=0:w=iw:h=ih:color=blue:t=fill:enable='gte(t,3)'" + (irregular ? ",select='not(eq(n,1)+eq(n,3))'" : "");
            await Tool("ffmpeg", ["-nostdin", "-v", "error", "-y", "-f", "lavfi", "-i", "color=c=red:s=160x96:r=1:d=5", "-f", "lavfi", "-i", "sine=frequency=330:sample_rate=48000:duration=5", "-vf", filters, "-fps_mode:v", "vfr", "-c:v", "libx264", "-g", "1", "-threads", "2", "-c:a", "aac", lowSource]);
            var p = new VideoProject { SourcePath = lowSource, DurationSeconds = 5, Width = 160, Height = 96, TrimStart = .2, TrimEnd = 4.8, Cuts = [new(1.8, 2.1)], Redactions = [new(4.4, 4.8, 60, 20, 30, 30)] };
            var target = Path.Combine(root, irregular ? "irregular-edited.mp4" : "one-fps-edited.mp4"); await Engine.ExportAsync(p, target);
            var info = await Engine.ProbeAsync(target); Require(Math.Abs(info.DurationSeconds - 4.3) < .04, "Sparse/VFR export failed requested4.3s duration");
            var last = Path.Combine(root, irregular ? "irregular-last.png" : "one-fps-last.png");
            await Engine.ExtractFrameAsync(p, 4.7, last);
            using (var image = new Bitmap(last)) { Require(IsDark(image.GetPixel(70, 30)), "Held-last-frame source-time redaction missing"); Require(image.GetPixel(10, 10).B > 170, "Wrong held-last frame extracted"); }
            await Engine.ExtractFrameAsync(p, 4.3, last);
            using (var image = new Bitmap(last)) Require(image.GetPixel(70, 30).B > 170, "Earlier unredacted held frame changed");
            using var masked = await Frame(target, 4.1); Require(IsDark(masked.GetPixel(70, 30)), "Privacy mask changed between sparse source frames but export did not update");
            using var first = await Frame(target, .1); Require(IsRed(first.GetPixel(70, 30)), "Sparse trim selected a future frame");
        });
        await Run("audio.sidecars-source-choice-offset-and-silence", async () =>
        {
            var p = Model(); p.AudioTracks = [new("microphone", Path.Combine(root, "microphone.wav")), new("system", Path.Combine(root, "system.wav"), .5)];
            p.IncludeMicrophone = false; p.IncludeSystemAudio = true;
            var onlySystem = Path.Combine(root, "system-only.mp4"); await Engine.ExportAsync(p, onlySystem); var pcm = await DecodeAudio(onlySystem);
            Require(Rms(pcm, .1, .25) < .005, "System start offset was not silent");
            Require(Rms(pcm, 1.6, .2) < .005, "Interior source silence was not preserved");
            Require(Amplitude(pcm, 880, .7, .4) > .03 && Amplitude(pcm, 440, .7, .4) < .006, "System-only contains wrong source");
            p.IncludeMicrophone = true; p.IncludeSystemAudio = false;
            var onlyMic = Path.Combine(root, "microphone-only.mp4"); await Engine.ExportAsync(p, onlyMic); pcm = await DecodeAudio(onlyMic);
            Require(Amplitude(pcm, 440, .5, .4) > .03 && Amplitude(pcm, 880, .5, .4) < .006, "Microphone-only contains wrong source");
            p.IncludeSystemAudio = true; var native = Path.Combine(root, "native-mix.mp4"); await Engine.ExportAsync(p, native); pcm = await DecodeAudio(native);
            Require(Amplitude(pcm, 330, .5, .4) > .03 && Amplitude(pcm, 440, .5, .4) < .006, "Unchanged selection did not preserve native A/V audio");
            p.IncludeMicrophone = p.IncludeSystemAudio = false; var silent = Path.Combine(root, "no-audio.mp4"); await Engine.ExportAsync(p, silent);
            Require((await Engine.ProbeAsync(silent)).AudioStreamCount == 0, "Unselected audio survived");
        });
        await Run("export.actual-encoder-identity", async () =>
        {
            var engine = new MediaEngine(); await engine.ExportAsync(Model(), Path.Combine(root, "encoder-check.mp4"));
            Require(engine.LastEncoder is { Length: > 0 }, "Actual encoder identity missing");
            Checks.Add(new("export.encoder-selected", "passed", engine.LastEncoder!));
        });
        await Run("overlay.maximum-states-with-sidecar-remix", async () =>
        {
            var p = Model();
            p.Overlays = Enumerable.Range(0, 48).Select(i => new TimedOverlay(i * 3d / 48, (i + 1) * 3d / 48, Path.Combine(root, "overlay.png"))).ToList();
            p.AudioTracks = [new("microphone", Path.Combine(root, "microphone.wav")), new("system", Path.Combine(root, "system.wav"), .5)];
            p.IncludeMicrophone = false;
            var target = Path.Combine(root, "48-states.mp4"); await Engine.ExportAsync(p, target);
            using var frame = await Frame(target, 2.6); Require(frame.GetPixel(20, 15).R > 170 && frame.GetPixel(20, 15).B > 170, "Final cumulative state missing");
            var pcm = await DecodeAudio(target); Require(Amplitude(pcm, 880, .7, .3) > .03 && Amplitude(pcm, 330, .7, .3) < .006, "VFR overlay input displaced sidecar source index");
            Require(!Directory.EnumerateDirectories(root, ".screenprompt-layers-*").Any(), "Overlay sequence temporary directory survived export");
            p.Overlays.Add(new(0, 1, Path.Combine(root, "overlay.png"))); Throws<ArgumentException>(() => Timeline.Validate(p));
        });
        await Run("export.failure-and-cancel-preserve-existing-output", async () =>
        {
            var target = Path.Combine(root, "existing.mp4"); await File.WriteAllTextAsync(target, "existing artifact"); var hash = SHA256.HashData(await File.ReadAllBytesAsync(target));
            var invalid = Model(); invalid.Overlays = [new(0, 1, Path.Combine(root, "missing.png"))];
            await ThrowsAsync<InvalidDataException>(() => Engine.ExportAsync(invalid, target));
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); await ThrowsAsync<OperationCanceledException>(() => Engine.ExportAsync(Model(), target, cancelled.Token));
            Require(Enumerable.SequenceEqual(hash, SHA256.HashData(await File.ReadAllBytesAsync(target))), "Failure replaced prior output");
            Require(!Directory.EnumerateFiles(root, ".screenprompt-*.partial*").Any(), "Partial exports retained");
        });
        await Run("process.running-cancel-timeout-and-child-release", async () =>
        {
            var marker = Path.Combine(root, "fake-process.pid");
            var old = Environment.GetEnvironmentVariable("SCREENPROMPT_TEST_FAKE_MEDIA");
            Environment.SetEnvironmentVariable("SCREENPROMPT_TEST_FAKE_MEDIA", marker);
            try
            {
                var engine = new MediaEngine(Environment.ProcessPath) { JobTimeout = TimeSpan.FromSeconds(3) };
                var target = Path.Combine(root, "protected-frame.png"); await File.WriteAllTextAsync(target, "existing image");
                using var cancel = new CancellationTokenSource();
                var job = engine.ExtractFrameAsync(Model(), .5, target, cancel.Token);
                await WaitForMarker(marker); cancel.Cancel();
                await ThrowsAsync<OperationCanceledException>(() => job); RequireProcessExited(marker);
                Require(await File.ReadAllTextAsync(target) == "existing image", "Cancelled running job replaced prior file");
                File.Delete(marker); engine.JobTimeout = TimeSpan.FromMilliseconds(500);
                await ThrowsAsync<TimeoutException>(() => engine.ExtractFrameAsync(Model(), .5, target));
                RequireProcessExited(marker);
                Require(!Directory.EnumerateFiles(root, ".screenprompt-*.partial*").Any(), "Cancelled/timeout partial files survived");
            }
            finally { Environment.SetEnvironmentVariable("SCREENPROMPT_TEST_FAKE_MEDIA", old); }
        });
        await Run("local-only.protocol-boundary-blocks-playlist-network", async () =>
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var playlist = Path.Combine(root, "remote-playlist.m3u8");
            await File.WriteAllTextAsync(playlist, $"#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:1\n#EXT-X-MEDIA-SEQUENCE:0\n#EXTINF:1,\nhttp://127.0.0.1:{port}/segment.ts\n#EXT-X-ENDLIST\n");
            try { _ = await Engine.ProbeAsync(playlist); throw new InvalidOperationException("Network playlist probe unexpectedly succeeded"); }
            catch (MediaProcessException e) { Require(e.Diagnostic.Contains("whitelist", StringComparison.OrdinalIgnoreCase), "Probe rejection did not enforce protocol whitelist"); }
            var p = Model(); p.SourcePath = playlist;
            try { await Engine.ExtractFrameAsync(p, .2, Path.Combine(root, "remote-frame.png")); throw new InvalidOperationException("Network playlist decode unexpectedly succeeded"); }
            catch (MediaProcessException e) { Require(e.Diagnostic.Contains("whitelist", StringComparison.OrdinalIgnoreCase), "Decode rejection did not enforce protocol whitelist"); }
            Require(!listener.Pending(), "Media helper attempted to connect to a playlist network address");
        });
        await Run("project.portable-roundtrip-keeps-edits-and-originals", async () =>
        {
            var p = Model(); p.Cuts = [new(1, 2)]; p.Redactions = [new(.2, .8, 20, 20, 20, 20)]; p.Overlays = [new(0, 1, Path.Combine(root, "overlay.png"))]; p.Bookmarks = [.4]; p.SelectedImagePaths = [Path.Combine(root, "overlay.png")];
            p.AudioTracks = [new("microphone", Path.Combine(root, "microphone.wav")), new("system", Path.Combine(root, "system.wav"), .5)]; p.TranscribeSystemAudio = false;
            var file = Path.Combine(root, "saved.screenprompt"); await ProjectStore.SaveAsync(p, file); var opened = await ProjectStore.OpenAsync(file, Path.Combine(root, "opened"));
            Require(opened.Cuts.SequenceEqual(p.Cuts) && opened.Redactions.SequenceEqual(p.Redactions) && opened.Bookmarks.SequenceEqual(p.Bookmarks), "Edits changed");
            Require(opened.AudioTracks.Count == 2 && opened.AudioTracks[1].OffsetSeconds == .5 && !opened.TranscribeSystemAudio, "Audio/transcription selection changed");
            Require(File.Exists(opened.SourcePath) && File.Exists(opened.Overlays[0].ImagePath) && File.Exists(opened.SelectedImagePaths[0]), "Portable assets missing");
            Require(Enumerable.SequenceEqual(SHA256.HashData(await File.ReadAllBytesAsync(p.SourcePath)), SHA256.HashData(await File.ReadAllBytesAsync(opened.SourcePath))), "Saved editable original changed");
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); var before = SHA256.HashData(await File.ReadAllBytesAsync(file));
            await ThrowsAsync<OperationCanceledException>(() => ProjectStore.SaveAsync(p, file, cancelled.Token)); Require(Enumerable.SequenceEqual(before, SHA256.HashData(await File.ReadAllBytesAsync(file))), "Cancelled save corrupted prior project");
        });
        await Run("project.rejects-traversal-duplicates-and-version", async () =>
        {
            foreach (var name in new[] { "../escape", "media/../../escape", "C:/escape", "media\\escape", "/absolute", "media/test:stream" })
            {
                var archive = Path.Combine(root, Guid.NewGuid() + ".zip"); using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create)) { var e = zip.CreateEntry(name); using var writer = new StreamWriter(e.Open()); writer.Write("test"); }
                await ThrowsAsync<InvalidDataException>(() => ProjectStore.OpenAsync(archive, Path.Combine(root, "invalid-open")));
            }
            var badVersion = Path.Combine(root, "bad-version.zip"); using (var zip = ZipFile.Open(badVersion, ZipArchiveMode.Create)) { using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()); writer.Write("{\"Version\":999,\"Project\":{}}"); }
            await ThrowsAsync<InvalidDataException>(() => ProjectStore.OpenAsync(badVersion, Path.Combine(root, "invalid-open")));
            var duplicate = Path.Combine(root, "duplicate.zip"); using (var zip = ZipFile.Open(duplicate, ZipArchiveMode.Create)) { zip.CreateEntry("manifest.json"); zip.CreateEntry("manifest.json"); }
            await ThrowsAsync<InvalidDataException>(() => ProjectStore.OpenAsync(duplicate, Path.Combine(root, "invalid-open")));
            Require(!Directory.EnumerateDirectories(Path.Combine(root, "invalid-open")).Any(), "Failed open retained extraction files");
        });
        await Run("project.rejects-broken-references-links-and-expansion", async () =>
        {
            var badReference = Path.Combine(root, "bad-reference.zip");
            var p = Model(); p.SourcePath = "media/missing.mp4";
            using (var zip = ZipFile.Open(badReference, ZipArchiveMode.Create)) { using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()); writer.Write(JsonSerializer.Serialize(new { Version = 1, Project = p })); }
            await ThrowsAsync<InvalidDataException>(() => ProjectStore.OpenAsync(badReference, Path.Combine(root, "invalid-open")));
            var link = Path.Combine(root, "symlink.zip"); using (var zip = ZipFile.Open(link, ZipArchiveMode.Create)) { var e = zip.CreateEntry("media/link"); e.ExternalAttributes = unchecked((int)0xA0000000); }
            await ThrowsAsync<InvalidDataException>(() => ProjectStore.OpenAsync(link, Path.Combine(root, "invalid-open")));
            var oversized = Path.Combine(root, "oversized.zip");
            using (var zip = ZipFile.Open(oversized, ZipArchiveMode.Create)) { foreach (var name in new[] { "media/a", "media/b" }) { using var writer = new StreamWriter(zip.CreateEntry(name).Open()); writer.Write("small compressed fixture"); } }
            var bytes = await File.ReadAllBytesAsync(oversized);
            for (var i = 0; i < bytes.Length - 46; i++) if (BitConverter.ToUInt32(bytes, i) == 0x02014b50) BitConverter.GetBytes(0xF0000000u).CopyTo(bytes, i + 24);
            await File.WriteAllBytesAsync(oversized, bytes);
            await ThrowsAsync<InvalidDataException>(() => ProjectStore.OpenAsync(oversized, Path.Combine(root, "invalid-open")));
        });
        await Run("workcache-active-protection-ownership-and-budget", () =>
        {
            var cache = Path.Combine(root, "work"); using var active = new WorkSession(cache); File.WriteAllBytes(Path.Combine(active.DirectoryPath, "video.mp4"), new byte[100]);
            string inactive; using (var session = new WorkSession(cache)) { inactive = session.DirectoryPath; File.WriteAllBytes(Path.Combine(inactive, "video.mp4"), new byte[100]); }
            var unrelated = Path.Combine(cache, "session-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(unrelated); File.WriteAllText(Path.Combine(unrelated, "unowned.txt"), "keep");
            WorkSession.Cleanup(cache, TimeSpan.Zero, 0);
            Require(Directory.Exists(active.DirectoryPath) && !Directory.Exists(inactive) && Directory.Exists(unrelated), "Cache ownership/active protection failed");
            return Task.CompletedTask;
        });
        await Run("workcache-new-session-cleans-expired-work", () =>
        {
            var cache = Path.Combine(root, "constructor-cache"); string stale;
            using (var session = new WorkSession(cache)) { stale = session.DirectoryPath; File.WriteAllText(Path.Combine(stale, "old.mp4"), "synthetic stale content"); }
            Directory.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddDays(-8));
            using var next = new WorkSession(cache);
            Require(!Directory.Exists(stale) && Directory.Exists(next.DirectoryPath), "New session did not clean expired inactive work");
            return Task.CompletedTask;
        });
        await RunEditedProjectProofs();
        await RunTranscriptionProofs();
        await RunImportProofs();
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(new { timestampUtc = DateTimeOffset.UtcNow, source = "Generated color segments, PNG layers and PCM sine waves only; no user audio or screen capture", mediaAssemblySha256 = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(typeof(MediaEngine).Assembly.Location))), checks = Checks, fixtureDirectory = root }, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var result in Checks) Console.WriteLine($"{result.Status}: {result.Name} {result.Detail}");
        return Checks.Any(c => c.Status != "passed") ? 1 : 0;
    }

    private static VideoProject Model() => new() { SourcePath = Path.Combine(root, "source.mp4"), Width = 160, Height = 96, DurationSeconds = 3 };
    private static async Task Run(string name, Func<Task> action) { try { await action(); Checks.Add(new(name, "passed", "")); } catch (Exception e) { Checks.Add(new(name, "failed", e.GetType().Name + ": " + e.Message + (e is MediaProcessException media ? " " + media.Diagnostic : ""))); } }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    private static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception { try { await action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    private static async Task<string> Tool(string tool, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!; var text = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try { await process.WaitForExitAsync(timeout.Token); } catch { if (!process.HasExited) process.Kill(true); throw; }
        Require(process.ExitCode == 0, "Fixture/probe tool failed: " + await error); return await text;
    }
    private static async Task<Bitmap> Frame(string source, double seconds)
    {
        var path = Path.Combine(root, Guid.NewGuid() + ".png");
        await Tool("ffmpeg", ["-nostdin", "-v", "error", "-y", "-ss", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture), "-threads", "2", "-i", source, "-frames:v", "1", "-threads", "2", path]);
        using var image = new Bitmap(path); return new Bitmap(image);
    }
    private static bool IsRed(Color color) => color.R > 170 && color.G < 70 && color.B < 70;
    private static bool IsDark(Color color) => color.R < 25 && color.G < 25 && color.B < 25;
    private static void WriteWave(string path, int hz, double duration, int sampleRate = 48000, bool gap = false)
    {
        var samples = (int)(sampleRate * duration);
        using var writer = new BinaryWriter(File.Create(path)); writer.Write("RIFF"u8); writer.Write(36 + samples * 2); writer.Write("WAVEfmt "u8); writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(sampleRate); writer.Write(sampleRate * 2); writer.Write((short)2); writer.Write((short)16); writer.Write("data"u8); writer.Write(samples * 2);
        for (int i = 0; i < samples; i++) writer.Write(gap && i >= sampleRate && i < sampleRate * 1.5 ? (short)0 : (short)(Math.Sin(2 * Math.PI * hz * i / sampleRate) * 7000));
    }
    private static async Task<short[]> DecodeAudio(string path)
    {
        var raw = Path.Combine(root, Guid.NewGuid() + ".s16"); await Tool("ffmpeg", ["-nostdin", "-v", "error", "-y", "-threads", "2", "-i", path, "-vn", "-ac", "1", "-ar", "48000", "-f", "s16le", raw]);
        var bytes = await File.ReadAllBytesAsync(raw); var samples = new short[bytes.Length / 2]; Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length); return samples;
    }
    private static double Amplitude(short[] samples, int hz, double start, double seconds)
    {
        var first = (int)(start * 48000); var count = Math.Min((int)(seconds * 48000), samples.Length - first); double real = 0, imaginary = 0;
        for (int i = 0; i < count; i++) { var value = samples[first + i] / 32768d; real += value * Math.Cos(2 * Math.PI * hz * i / 48000); imaginary += value * Math.Sin(2 * Math.PI * hz * i / 48000); }
        return 2 * Math.Sqrt(real * real + imaginary * imaginary) / count;
    }
    private static double Rms(short[] samples, double start, double seconds)
    {
        var first = (int)(start * 48000); var count = Math.Min((int)(seconds * 48000), samples.Length - first); double total = 0;
        for (int i = 0; i < count; i++) total += Math.Pow(samples[first + i] / 32768d, 2); return Math.Sqrt(total / count);
    }
    private static async Task WaitForMarker(string path)
    {
        var limit = Stopwatch.StartNew(); while (!File.Exists(path) && limit.Elapsed < TimeSpan.FromSeconds(2)) await Task.Delay(20);
        Require(File.Exists(path), "Synthetic child did not start");
    }
    private static void RequireProcessExited(string marker)
    {
        Require(File.Exists(marker), "Child marker missing"); var pid = int.Parse(File.ReadAllText(marker));
        try { using var process = Process.GetProcessById(pid); Require(process.HasExited, "Media child survived cancellation/timeout"); }
        catch (ArgumentException) { }
    }
}
