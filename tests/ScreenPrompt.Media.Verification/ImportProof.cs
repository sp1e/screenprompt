using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ScreenPrompt.Media;

internal static partial class Program
{
    private static async Task RunImportProofs()
    {
        await Run("ffmpeg.installed-version-renders-frame-export-and-stt", async () =>
        {
            var version = (await Tool("ffmpeg", ["-hide_banner", "-version"])).Split('\n')[0].Trim();
            Checks.Add(new("ffmpeg.installed-version", "passed", version));
            var p = SttModel(); p.Redactions = [new(.4, .8, 60, 20, 30, 30)];
            var frame = Path.Combine(root, "installed-frame.png"); await Engine.ExtractFrameAsync(p, .6, frame);
            using (var image = new Bitmap(frame)) Require(image.Width == 160 && image.Height == 96 && IsDark(image.GetPixel(70, 30)) && IsRed(image.GetPixel(10, 10)), "Installed ffmpeg did not render the preview");
            var video = Path.Combine(root, "installed-export.mp4"); await Engine.ExportAsync(p, video);
            Require(Math.Abs((await Engine.ProbeAsync(video)).DurationSeconds - 3) < .04, "Installed ffmpeg did not export");
            var audio = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "installed-stt.wav"));
            Require(Amplitude(await DecodeAudio(audio.Path), 440, .7, .2) > .04, "Installed ffmpeg did not prepare speech audio");
        });
        await Run("ffmpeg.rejected-option-names-the-version", () =>
        {
            var old = new MediaProcessException(8, "Unrecognized option '/filter_complex'.\nError splitting the argument list: Option not found");
            Require(old.Message.Contains("version 7", StringComparison.Ordinal), "Unsupported ffmpeg is reported as a source or encoder problem");
            Require(!new MediaProcessException(1, "Invalid data found when processing input").Message.Contains("version", StringComparison.Ordinal), "Ordinary failures blame the ffmpeg version");
            return Task.CompletedTask;
        });
        foreach (var rotation in new[] { 90, -90, 180 }) await Run($"import.rotation-{rotation}-keeps-cover-on-displayed-picture", async () =>
        {
            var rotated = Path.Combine(root, $"rotated{rotation}.mp4");
            await Tool("ffmpeg", ["-nostdin", "-v", "error", "-y", "-display_rotation", rotation.ToString(), "-i", Path.Combine(root, "source.mp4"), "-c", "copy", rotated]);
            var portrait = Math.Abs(rotation) == 90; var info = await Engine.ProbeAsync(rotated);
            Require(info.Width == (portrait ? 96 : 160) && info.Height == (portrait ? 160 : 96), $"Probe gives stored size {info.Width}x{info.Height} instead of displayed size");
            // The cover sits below the stored height, where the unrotated coordinates cannot reach.
            var cover = portrait ? new TimedRedaction(.2, .8, 30, 110, 40, 40) : new TimedRedaction(.2, .8, 110, 30, 40, 40);
            var p = new VideoProject { SourcePath = rotated, DurationSeconds = info.DurationSeconds, Width = info.Width, Height = info.Height, Redactions = [cover] };
            var target = Path.Combine(root, $"rotated{rotation}-export.mp4"); await Engine.ExportAsync(p, target);
            using var exported = await Frame(target, .5); using var open = await Frame(target, .9);
            Require(exported.Width == info.Width && exported.Height == info.Height, "Export lost the displayed size");
            Require(IsDark(exported.GetPixel(cover.X + 20, cover.Y + 20)) && IsRed(exported.GetPixel(cover.X - 10, cover.Y + 20)) && IsRed(open.GetPixel(cover.X + 20, cover.Y + 20)), "Cover missed the displayed place in the export");
            var frame = Path.Combine(root, $"rotated{rotation}.png"); await Engine.ExtractFrameAsync(p, .5, frame);
            using var image = new Bitmap(frame); Require(image.Width == info.Width && image.Height == info.Height && IsDark(image.GetPixel(cover.X + 20, cover.Y + 20)), "Cover missed the displayed place in the frame");
        });
        await Run("import.picture-size-mismatch-publishes-nothing", async () =>
        {
            var p = Model(); p.Width = 96; p.Height = 160; p.Redactions = [new(0, 1, 30, 110, 40, 40)];
            var frame = Path.Combine(root, "size-mismatch.png");
            await ThrowsAsync<InvalidDataException>(() => Engine.ExtractFrameAsync(p, .5, frame));
            Require(!File.Exists(frame) && !Directory.EnumerateFiles(root, ".screenprompt-*.partial*").Any(), "Frame with misplaced covers was published");
        });
        await Run("import.late-audio-keeps-its-start-in-export-and-stt", async () =>
        {
            var late = Path.Combine(root, "late-audio.mkv");
            await Tool("ffmpeg", ["-nostdin", "-v", "error", "-y", "-f", "lavfi", "-i", "color=c=red:s=160x96:r=30:d=5", "-itsoffset", "1", "-f", "lavfi", "-i", "sine=frequency=330:sample_rate=48000:duration=4", "-map", "0:v", "-map", "1:a", "-c:v", "libx264", "-threads", "2", "-pix_fmt", "yuv420p", "-c:a", "aac", late]);
            var info = await Engine.ProbeAsync(late);
            var p = new VideoProject { SourcePath = late, DurationSeconds = info.DurationSeconds, Width = 160, Height = 96, Cuts = [new(3, 3.5)] };
            var target = Path.Combine(root, "late-export.mp4"); await Engine.ExportAsync(p, target); var pcm = await DecodeAudio(target);
            Require(Rms(pcm, .1, .8) < .003 && Amplitude(pcm, 330, 1.1, .3) > .03, "Export moved late audio to the start");
            Require(Math.Abs(pcm.Length / 48000d - (info.DurationSeconds - .5)) < .05, "Exported audio is shorter than the picture");
            var audio = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "late-stt.wav")); pcm = await DecodeAudio(audio.Path);
            Require(Rms(pcm, .1, .8) < .003 && Amplitude(pcm, 330, 1.1, .3) > .03, "Transcription audio moved late audio to the start");
        });
        await Run("import.webm-without-length-uses-last-packet", async () =>
        {
            var live = Path.Combine(root, "live.webm");
            // A pipe cannot be rewound, so the muxer leaves the length out like a browser recording.
            await using (var file = File.Create(live)) await ToolTo(file, "ffmpeg", ["-nostdin", "-v", "error", "-i", Path.Combine(root, "source.mp4"), "-c:v", "libvpx", "-deadline", "realtime", "-c:a", "libopus", "-threads", "2", "-f", "webm", "-"]);
            Require((await Tool("ffprobe", ["-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", live])).Trim() == "N/A", "Fixture has a length");
            var info = await Engine.ProbeAsync(live); Require(Math.Abs(info.DurationSeconds - 3) < .06 && info.Width == 160 && info.AudioStreamCount == 1, $"Length {info.DurationSeconds} from packets differs");
            var p = new VideoProject { SourcePath = live, DurationSeconds = info.DurationSeconds, Width = 160, Height = 96, Cuts = [new(1, 2)], Redactions = [new(2.2, 2.6, 60, 20, 30, 30)] };
            var target = Path.Combine(root, "live-export.mp4"); await Engine.ExportAsync(p, target);
            using (var cover = await Frame(target, 1.4)) Require(IsDark(cover.GetPixel(70, 30)) && cover.GetPixel(10, 10).B > 170, "Export of a file without length differs");
            var frame = Path.Combine(root, "live.png"); await Engine.ExtractFrameAsync(p, 2.4, frame);
            using (var image = new Bitmap(frame)) Require(IsDark(image.GetPixel(70, 30)) && image.GetPixel(10, 10).B > 170, "Frame of a file without length differs");
            var still = Path.Combine(root, "still.png"); using (var image = new Bitmap(16, 16)) image.Save(still, ImageFormat.Png);
            await ThrowsAsync<InvalidDataException>(() => Engine.ProbeAsync(still));
        });
        await Run("workcache-discard-removes-everything-or-says-so", () =>
        {
            var cache = Path.Combine(root, "discard-cache"); var work = new WorkSession(cache); var pictures = Path.Combine(work.DirectoryPath, "pictures"); Directory.CreateDirectory(pictures);
            foreach (var name in new[] { "recording.mp4", "selected-1.png", @"pictures\snapshot-1.png" }) File.WriteAllText(Path.Combine(work.DirectoryPath, name), "synthetic");
            Require(work.TryDiscard() && !Directory.Exists(work.DirectoryPath) && work.TryDiscard(), "Discarded work is still on disk");
            var held = new WorkSession(cache); var video = Path.Combine(held.DirectoryPath, "recording.mp4"); var picture = Path.Combine(held.DirectoryPath, "snapshot-1.png");
            File.WriteAllText(picture, "synthetic");
            using (new FileStream(video, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                Require(!held.TryDiscard() && File.Exists(video) && !File.Exists(picture), "Failed discard was silent or kept the pictures");
            WorkSession.Cleanup(cache, TimeSpan.Zero, 0); Require(!Directory.Exists(held.DirectoryPath), "Next cleanup could not finish the discard");
            return Task.CompletedTask;
        });
        await Run("project.links-are-still-rejected", async () =>
        {
            var real = Path.Combine(root, "real-folder"); Directory.CreateDirectory(real); File.Copy(Path.Combine(root, "source.mp4"), Path.Combine(real, "source.mp4"));
            var junction = Path.Combine(root, "junction"); await Tool("cmd.exe", ["/d", "/c", "mklink", "/J", junction, real]);
            try
            {
                var p = Model(); p.SourcePath = Path.Combine(junction, "source.mp4"); var saved = Path.Combine(root, "through-link.screenprompt");
                await ThrowsAsync<InvalidDataException>(() => ProjectStore.SaveAsync(p, saved));
                Require(!File.Exists(saved), "Project was saved through a junction");
                Throws<InvalidDataException>(() => new WorkSession(Path.Combine(junction, "work")).Dispose());
                var cache = Path.Combine(root, "linked-cache"); string session;
                using (var work = new WorkSession(cache)) session = work.DirectoryPath;
                await Tool("cmd.exe", ["/d", "/c", "mklink", "/J", Path.Combine(session, "link"), real]);
                WorkSession.Cleanup(cache, TimeSpan.Zero, 0);
                var linked = new WorkSession(cache); await Tool("cmd.exe", ["/d", "/c", "mklink", "/J", Path.Combine(linked.DirectoryPath, "link"), real]);
                Require(!linked.TryDiscard() && Directory.Exists(linked.DirectoryPath), "Discard removed a linked session");
                Directory.Delete(Path.Combine(linked.DirectoryPath, "link"));
                Require(Directory.Exists(session) && File.Exists(Path.Combine(real, "source.mp4")), "Cleanup followed or removed a linked session");
                Directory.Delete(Path.Combine(session, "link"));
            }
            finally { Directory.Delete(junction); }
        });
        await Run("project.cloud-folder-is-not-a-link", async () =>
        {
            var cloud = Path.Combine(root, "cloud"); Directory.CreateDirectory(cloud); var source = Path.Combine(cloud, "source.mp4"); File.Copy(Path.Combine(root, "source.mp4"), source);
            // Windows hides the cloud tag from most programs by default. Show it, so the guard meets the harder case.
            using var visible = CloudFolder.ShowTags(); using var registration = CloudFolder.Register(cloud); CloudFolder.ConvertFile(source);
            Require((File.GetAttributes(cloud) & FileAttributes.ReparsePoint) != 0, "Fixture folder has no cloud tag");
            var p = Model(); p.SourcePath = source; var saved = Path.Combine(cloud, "saved.screenprompt"); await ProjectStore.SaveAsync(p, saved);
            var opened = await ProjectStore.OpenAsync(saved, Path.Combine(cloud, "opened")); Require(File.Exists(opened.SourcePath), "Project in a cloud folder did not open");
            string expired; using (var work = new WorkSession(Path.Combine(cloud, "work"))) expired = work.DirectoryPath;
            WorkSession.Cleanup(Path.Combine(cloud, "work"), TimeSpan.Zero, 0); Require(!Directory.Exists(expired), "Expired work in a cloud folder was kept");
        });
    }

    private static async Task ToolTo(Stream target, string tool, IEnumerable<string> arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(start)!; var error = process.StandardError.ReadToEndAsync();
        await process.StandardOutput.BaseStream.CopyToAsync(target); await process.WaitForExitAsync();
        Require(process.ExitCode == 0, "Fixture tool failed: " + await error);
    }

    /// <summary>Marks a fixture folder the way OneDrive marks its root. No sync provider runs and the mark is removed on dispose.</summary>
    private sealed class CloudFolder : IDisposable
    {
        private readonly string path;
        private CloudFolder(string path) => this.path = path;
        public static CloudFolder Register(string path)
        {
            var registration = new Registration { Size = (uint)Marshal.SizeOf<Registration>(), Name = "ScreenPrompt prov", Version = "1", Provider = new Guid("5f0f8a52-6d0a-4c39-8a51-0c8f0f6f7b11") };
            var policies = new Policies { Size = (uint)Marshal.SizeOf<Policies>(), Hydration = 3, Population = 3 };
            Marshal.ThrowExceptionForHR(CfRegisterSyncRoot(path, registration, policies, 0)); return new(path);
        }
        public static void ConvertFile(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            Marshal.ThrowExceptionForHR(CfConvertToPlaceholder(file.SafeFileHandle, 0, 0, 1, 0, 0));
        }
        public static IDisposable ShowTags() { var previous = RtlSetProcessPlaceholderCompatibilityMode(2); return new Restore(previous); }
        private sealed class Restore(sbyte previous) : IDisposable { public void Dispose() => RtlSetProcessPlaceholderCompatibilityMode(previous); }
        public void Dispose() => Marshal.ThrowExceptionForHR(CfUnregisterSyncRoot(path));

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private sealed class Registration { public uint Size; public string? Name, Version; public nint Identity; public uint IdentityLength; public nint File; public uint FileLength; public Guid Provider; }
        [StructLayout(LayoutKind.Sequential)]
        private sealed class Policies { public uint Size; public ushort Hydration, HydrationModifier, Population, PopulationModifier; public uint InSync, HardLink, Placeholder; }
        [DllImport("ntdll.dll")]
        private static extern sbyte RtlSetProcessPlaceholderCompatibilityMode(sbyte mode);
        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
        private static extern int CfRegisterSyncRoot(string path, Registration registration, Policies policies, uint flags);
        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
        private static extern int CfUnregisterSyncRoot(string path);
        [DllImport("cldapi.dll")]
        private static extern int CfConvertToPlaceholder(SafeHandle file, nint identity, uint identityLength, uint flags, nint usn, nint overlapped);
    }
}
