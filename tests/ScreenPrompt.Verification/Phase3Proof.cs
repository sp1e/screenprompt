using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenPrompt;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

internal static partial class Program
{
    private sealed record PromptBundleJob(string Text, IReadOnlyList<string> ImagePaths);
    private sealed record Phase3State(string JobPath, string Draft, string OriginalText, IReadOnlyList<string> Images,
        IReadOnlyList<int> BackgroundColors, string ProjectPath, string PreparedAudioPath);

    private static Phase3State? PreparePhase3(string[] args, string root)
    {
        Run("phase3.clipboard.empty-and-missing-bundles-reject-before-mutation", () =>
        {
            var sequence = GetClipboardSequenceNumber();
            Throws<ArgumentException>(() => ClipboardService.CopyPromptBundle("", []));
            Equal(sequence, GetClipboardSequenceNumber(), "Empty bundle touched the clipboard");
            Throws<IOException>(() => ClipboardService.CopyPromptBundle("Synthetic draft", [Path.Combine(root, "not-present.png")]));
            Equal(sequence, GetClipboardSequenceNumber(), "Missing image touched the clipboard");
        });
        VerifyLivePcmSnapshots(root);
        Phase3State? state = null;
        VideoProject? portable = null;
        Run("phase3.pipeline.selected-pcm-real-whisper-edited-draft-portable-project", () =>
        {
            var speech = Path.GetFullPath(Argument(args, "--speech-source") ?? throw new ArgumentException("--phase3 requires --speech-source for an app-generated synthetic voice WAV."));
            var runtime = Path.GetFullPath(Argument(args, "--runtime") ?? throw new ArgumentException("--phase3 requires --runtime pointing to the pinned CLI or Release directory."));
            var model = Path.GetFullPath(Argument(args, "--model") ?? throw new ArgumentException("--phase3 requires --model pointing to the pinned multilingual model."));
            var executable = Directory.Exists(runtime) ? Path.Combine(runtime, "whisper-cli.exe") : runtime;
            Require(File.Exists(speech) && File.Exists(executable) && File.Exists(model), "A synthetic speech or pinned dependency fixture is missing");
            var directory = Path.Combine(root, "phase3-pipeline"); Directory.CreateDirectory(directory);
            var ffmpeg = Tool("ffmpeg");
            var ffprobe = Tool("ffprobe");
            var media = new MediaEngine(ffmpeg, ffprobe);
            var speechInfo = WaitPhase3(media.ProbeAsync(speech));
            var duration = speechInfo.DurationSeconds + 2;
            var microphone = Path.Combine(directory, "microphone.wav");
            RunFfmpeg(ffmpeg, ["-i", speech, "-af", "adelay=1000:all=1,apad=pad_dur=1", "-ar", "48000", "-ac", "2", "-c:a", "pcm_s16le", "-t", Number(duration), microphone]);
            var system = Path.Combine(directory, "system.wav");
            RunFfmpeg(ffmpeg, ["-f", "lavfi", "-i", $"sine=frequency=997:sample_rate=48000:duration={Number(duration)}", "-ac", "2", "-c:a", "pcm_s16le", system]);
            var video = Path.Combine(directory, "source.mp4");
            RunFfmpeg(ffmpeg, ["-f", "lavfi", "-i", $"color=c=navy:s=160x90:r=2:d={Number(duration)}", "-i", microphone,
                "-map", "0:v:0", "-map", "1:a:0", "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-threads", "2", "-c:a", "aac", "-shortest", video]);
            var project = new VideoProject
            {
                SourcePath = video, DurationSeconds = duration, Width = 160, Height = 90,
                TrimStart = .5, TrimEnd = duration - .5, Cuts = [new(.5, 1)],
                AudioTracks = [new("microphone", microphone), new("system", system)],
                TranscribeMicrophone = true, TranscribeSystemAudio = false,
                IncludeMicrophone = false, IncludeSystemAudio = true,
            };
            var prepared = WaitPhase3(media.PrepareTranscriptionAudioAsync(project, Path.Combine(directory, "selected-16k.wav")));
            Require(prepared.SourceNames.SequenceEqual(["microphone"]), "Prepared audio selected the export mix instead of the STT microphone");
            Require(Math.Abs(prepared.DurationSeconds - (speechInfo.DurationSeconds + .5)) < .003, "Kept timeline was not reflected in prepared audio");
            var pcm = ReadPcm(prepared.Path);
            Require(pcm.Rate == 16000 && pcm.Channels == 1 && pcm.Bits == 16, "Prepared waveform is not mono 16 kHz PCM16");
            var expected = Path.Combine(directory, "expected-selected.wav");
            // State the equal-power stereo coefficients explicitly: default -ac 1 uses different headroom.
            RunFfmpeg(ffmpeg, ["-i", microphone, "-af", $"pan=mono|c0=0.70710678*c0+0.70710678*c1,aresample=16000,atrim=start=1:end={Number(duration - .5)},asetpts=PTS-STARTPTS", "-ar", "16000", "-ac", "1", "-c:a", "pcm_s16le", expected]);
            var expectedPcm = ReadPcm(expected);
            Require(pcm.Data.Length == expectedPcm.Data.Length, "Prepared PCM length differs from selected microphone reference");
            long difference = 0;
            for (var offset = 0; offset < pcm.Data.Length; offset += 2)
                difference += Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(pcm.Data.AsSpan(offset)) - BinaryPrimitives.ReadInt16LittleEndian(expectedPcm.Data.AsSpan(offset)));
            Require((double)difference / (pcm.Data.Length / 2) < 2, "Prepared PCM includes an excluded source or wrong timeline");

            var engine = new WhisperTranscriber(executable, model);
            var transcript = WaitPhase3(engine.TranscribeAsync(prepared, "auto"));
            foreach (var word in new[] { "recording", "screenshot", "calendar", "transcript", "prompt" })
                Require(transcript.Text.Contains(word, StringComparison.OrdinalIgnoreCase), "Real local engine missed expected synthetic keyword: " + word);
            Require(transcript.Engine.Contains("1.9.2", StringComparison.Ordinal) && transcript.Language == "en", "Real engine identity or language differs");
            Equal("422F1AE452ADE6F30A004D7E5C6A43195E4433BC370BF23FAC9CC591F01A8898", transcript.ModelSha256.ToUpperInvariant(), "Pinned model identity");
            Equal(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(prepared.Path))), transcript.AudioSha256.ToUpperInvariant(), "Transcribed audio identity");
            Equal(prepared.SourceFingerprint, transcript.SourceFingerprint, "Transcribed source/timeline fingerprint");
            Require(transcript.SourceNames.SequenceEqual(["microphone"]), "Original transcript has the wrong actual source");
            project.Prompt.OriginalTranscript = transcript;
            project.Prompt.Draft = PromptBuilder.Build(transcript, 0);
            project.Prompt.Draft = "Please adjust the highlighted calendar settings. Use only my two selected annotated images.";
            var originalText = transcript.Text;
            var backgrounds = new[] { Color.Red, Color.Lime, Color.Purple };
            foreach (var index in Enumerable.Range(0, 3))
            {
                var path = Path.Combine(directory, $"annotated-{index + 1}.png");
                using var document = new AnnotationDocument(Solid(backgrounds[index]));
                document.Add(new(AnnotationTool.Cover, [new(8, 8), new(40, 40)], Color.FromArgb(25, 0, 0, 0)));
                document.Add(new(AnnotationTool.Pen, [new(45, 50), new(60, 50)], Color.Blue, 4));
                using var rendered = document.Render(); rendered.Save(path, ImageFormat.Png);
                project.SelectedImagePaths.Add(path);
            }
            project.Prompt.SelectedImagePaths = [project.SelectedImagePaths[2], project.SelectedImagePaths[0]];
            var destination = Path.Combine(directory, "reviewed.screenprompt");
            WaitPhase3(ProjectStore.SaveAsync(project, destination));
            var reopened = WaitPhase3(ProjectStore.OpenAsync(destination, Path.Combine(directory, "opened")));
            Equal(originalText, reopened.Prompt.OriginalTranscript!.Text, "Portable original transcript changed after a draft edit");
            Equal(project.Prompt.Draft, reopened.Prompt.Draft, "Portable edited draft changed");
            Require(reopened.Prompt.SelectedImagePaths.Count == 2 && reopened.SelectedImagePaths.Count == 3, "Portable image subset changed");
            var selectedColors = new[] { Color.Purple.ToArgb(), Color.Red.ToArgb() };
            for (var i = 0; i < 2; i++) AssertPromptImage(reopened.Prompt.SelectedImagePaths[i], selectedColors[i]);
            File.Delete(reopened.SelectedImagePaths[1]); // The deliberately excluded image is not needed for copying.
            var job = Path.Combine(directory, "bundle-job.json");
            File.WriteAllText(job, JsonSerializer.Serialize(new PromptBundleJob(reopened.Prompt.Draft, reopened.Prompt.SelectedImagePaths.ToArray())));
            state = new(job, reopened.Prompt.Draft, originalText, reopened.Prompt.SelectedImagePaths.ToArray(), selectedColors, destination, prepared.Path);
            portable = project;
            File.WriteAllText(Path.Combine(directory, "pipeline-evidence.json"), JsonSerializer.Serialize(new
            {
                Engine = transcript.Engine, transcript.Language, transcript.ModelSha256, transcript.AudioSha256, transcript.SourceNames,
                transcript.SourceFingerprint, PreparedDurationSeconds = prepared.DurationSeconds, OriginalText = originalText, EditedDraft = reopened.Prompt.Draft,
                SourceSpeechSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(speech))),
                ExecutableSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable))),
                InstalledModelSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(model))),
            }, new JsonSerializerOptions { WriteIndented = true }));
        });
        if (portable is not null)
        {
            Run("phase3.integration.video-undo-keeps-current-prompt-and-parent-close-releases-session", () => VerifyVideoPromptLifetime(portable, root));
            Run("phase3.live.real-local-chunks-skip-old-preview-and-cancel-cleanly", () => VerifyLiveSession(portable, root, args));
        }
        return state;
    }

    private static void VerifyPhase3Clipboard(Phase3State? state, string reason)
    {
        ClipboardRun("phase3.clipboard.reviewed-bundle-survives-producer-project-and-source-lifetime", () =>
        {
            Require(state is not null, "The real local pipeline did not produce a bundle job");
            var proof = state!;
            var child = Child("prompt-bundle", proof.JobPath); Adopt(child);
            Require(child.Leases is { Count: 2 }, "Producer did not return exactly two independent PNG leases");
            var leases = child.Leases!;
            var drop = Clipboard.GetFileDropList().Cast<string>().ToArray();
            Require(drop.SequenceEqual(leases), "FileDrop order differs from reviewed image order");
            var data = Clipboard.GetDataObject() ?? throw new InvalidOperationException("Prompt bundle has no clipboard object");
            Require(data.GetDataPresent(DataFormats.UnicodeText, false) && data.GetDataPresent(DataFormats.FileDrop, false), "Combined clipboard object lost text or files");
            Equal(proof.Draft, Clipboard.GetText(TextDataFormat.UnicodeText), "Clipboard must contain the edited draft exactly");
            foreach (var format in new[] { DataFormats.Text, DataFormats.UnicodeText, DataFormats.OemText })
                if (data.GetDataPresent(format, true)) Equal(proof.Draft, Convert.ToString(data.GetData(format, true)), "A clipboard text fallback differs from the reviewed draft");
            Require(!data.GetDataPresent(DataFormats.Html, false) && !data.GetDataPresent(DataFormats.Rtf, false), "Bundle unexpectedly contains an alternate rich text original");
            Require(!Clipboard.GetText().Contains(proof.OriginalText, StringComparison.Ordinal), "Original transcript leaked as a clipboard fallback");
            foreach (var path in proof.Images) File.Delete(path);
            File.Delete(proof.ProjectPath);
            for (var index = 0; index < 2; index++)
            {
                Require(!proof.Images.Contains(leases[index], StringComparer.OrdinalIgnoreCase), "A project image was exposed instead of an independent lease");
                Require(Path.GetFullPath(leases[index]).StartsWith(Path.GetFullPath(AppPaths.ClipboardCache) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "Lease left the app-owned clipboard cache");
                AssertPromptImage(leases[index], proof.BackgroundColors[index]);
            }
            Require(Clipboard.GetFileDropList().Cast<string>().SequenceEqual(leases), "Leases did not survive producer exit and project image removal");
            Equal(proof.Draft, Clipboard.GetText(TextDataFormat.UnicodeText), "Text did not survive producer exit");
        }, reason);
    }

    private static void VerifyLivePcmSnapshots(string root)
    {
        var directory = Path.Combine(root, "growing-pcm"); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "microphone-growing.wav");
        WriteGrowingWave(source, 3);
        var initial = SHA256.HashData(File.ReadAllBytes(source));
        Run("phase3.live-growing-pcm.crop-ignores-unfinalized-zero-header", () =>
        {
            var target = Path.Combine(directory, "crop.wav");
            WaitPhase3(SnapshotLive(source, target, .75, 1.5, CancellationToken.None));
            var pcm = ReadPcm(target);
            Require(pcm.Rate == 48000 && pcm.Channels == 2 && pcm.Bits == 16 && pcm.Data.Length == 72000 * 4, "Live crop has wrong waveform metadata or length");
            foreach (var pair in new[] { (0, 1000), (11999, 1000), (12000, 2000), (59999, 2000), (60000, 3000), (71999, 3000) })
                Equal((short)pair.Item2, BinaryPrimitives.ReadInt16LittleEndian(pcm.Data.AsSpan(pair.Item1 * 4)), "Live crop selected the wrong source interval");
            Require(initial.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source))), "Live snapshot mutated its growing source");
        });
        Run("phase3.live-growing-pcm.unavailable-tail-is-silence", () =>
        {
            var target = Path.Combine(directory, "padded.wav");
            WaitPhase3(SnapshotLive(source, target, 2.5, 2, CancellationToken.None));
            var pcm = ReadPcm(target);
            Equal(96000 * 4, pcm.Data.Length, "Live padding length");
            Equal((short)3000, BinaryPrimitives.ReadInt16LittleEndian(pcm.Data.AsSpan(23999 * 4)), "Available tail was discarded");
            Require(pcm.Data.AsSpan(24000 * 4).IndexOfAnyExcept((byte)0) < 0, "Unavailable tail contains uninitialized or foreign audio");
            Require(initial.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source))), "Padding changed its source");
        });
        Run("phase3.live-growing-pcm.newly-appended-samples-become-readable", () =>
        {
            using (var append = new FileStream(source, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) WriteStereoSecond(append, 4000);
            var before = SHA256.HashData(File.ReadAllBytes(source));
            var target = Path.Combine(directory, "appended.wav");
            WaitPhase3(SnapshotLive(source, target, 3, 1, CancellationToken.None));
            var pcm = ReadPcm(target);
            Equal(48000 * 4, pcm.Data.Length, "Newly appended interval length");
            for (var offset = 0; offset < pcm.Data.Length; offset += 2) Equal((short)4000, BinaryPrimitives.ReadInt16LittleEndian(pcm.Data.AsSpan(offset)), "New samples were lost or replaced");
            var bytes = File.ReadAllBytes(source);
            Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40)), "Snapshot finalized the producer's still-open data header");
            Require(before.SequenceEqual(SHA256.HashData(bytes)), "Appended snapshot changed its source");
        });
        Run("phase3.live-growing-pcm.invalid-range-format-and-cancel-preserve-source", () =>
        {
            var before = SHA256.HashData(File.ReadAllBytes(source));
            Throws<ArgumentException>(() => WaitPhase3(SnapshotLive(source, Path.Combine(directory, "invalid-range.wav"), 0, 31, CancellationToken.None)));
            var invalid = Path.Combine(directory, "wrong-format.wav"); File.Copy(source, invalid);
            var content = File.ReadAllBytes(invalid); BinaryPrimitives.WriteUInt16LittleEndian(content.AsSpan(22), 1); File.WriteAllBytes(invalid, content);
            Throws<InvalidDataException>(() => WaitPhase3(SnapshotLive(invalid, Path.Combine(directory, "invalid-format.wav"), 0, 1, CancellationToken.None)));
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            Throws<OperationCanceledException>(() => WaitPhase3(SnapshotLive(source, Path.Combine(directory, "cancelled.wav"), 0, 1, cancelled.Token)));
            Require(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source))), "Failure or cancellation mutated the active source");
        });
    }

    private static Task SnapshotLive(string source, string target, double start, double duration, CancellationToken token)
    {
        var type = typeof(VideoReviewForm).Assembly.GetType("ScreenPrompt.LiveTranscriptionSession") ?? throw new InvalidOperationException("Live PCM snapshot implementation is missing");
        var method = type.GetMethod("SnapshotPcmChunkAsync", BindingFlags.NonPublic | BindingFlags.Static) ?? throw new InvalidOperationException("Live PCM snapshot method is missing");
        return (Task)(method.Invoke(null, [source, target, start, duration, token]) ?? throw new InvalidOperationException("No live PCM snapshot task"));
    }

    private static void VerifyVideoPromptLifetime(VideoProject fixture, string root)
    {
        using var session = new WorkSession(Path.Combine(root, "ui-work"));
        var active = Path.Combine(session.DirectoryPath, ".active");
        VideoReviewForm? review = null;
        PromptReviewForm? prompt = null;
        var cancellationObserved = false;
        try
        {
            var project = fixture.Snapshot();
            review = new(project, session) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 };
            SetDiagnostic(review);
            var projectField = typeof(VideoReviewForm).GetField("project", BindingFlags.Instance | BindingFlags.NonPublic)!;
            VideoProject Current() => (VideoProject)projectField.GetValue(review)!;
            var workspace = project.Prompt;
            review.Show();
            var prior = project.Snapshot(); prior.TrimStart = 0;
            var undo = (Stack<string>)typeof(VideoReviewForm).GetField("undo", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(review)!;
            undo.Push(JsonSerializer.Serialize(prior));
            typeof(VideoReviewForm).GetMethod("Undo", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(review, null);
            Require(!ReferenceEquals(project, Current()) && ReferenceEquals(workspace, Current().Prompt), "Video undo lost the current prompt workspace");
            typeof(VideoReviewForm).GetMethod("Redo", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(review, null);
            Require(ReferenceEquals(workspace, Current().Prompt), "Video redo lost the current prompt workspace");
            async Task<TranscriptDocument> Pending(VideoProject input, string directory, string language, string provider, bool consent, IProgress<string>? progress, CancellationToken token)
            {
                try { await Task.Delay(Timeout.Infinite, token); }
                catch (OperationCanceledException)
                {
                    Require(IsLeaseLocked(active), "Parent released its work lease before prompt cancellation completed");
                    await Task.Delay(30); cancellationObserved = true; throw;
                }
                throw new InvalidOperationException("Unreachable synthetic transcription completion");
            }
            prompt = new(Current, session.DirectoryPath, Pending)
            { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 };
            SetDiagnostic(prompt);
            typeof(VideoReviewForm).GetField("promptReview", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(review, prompt);
            prompt.Show();
            var text = prompt.Controls.Find("promptDraft", true).OfType<TextBox>().Single();
            text.Text = "Editing through the current video project's provider.";
            Equal(text.Text, Current().Prompt.Draft, "Prompt form getter writes to an obsolete video project");
            prompt.Controls.Find("transcribe", true).OfType<Button>().Single().PerformClick();
            Require(IsLeaseLocked(active), "Active parent work lease is missing");
            var close = (Task<bool>)typeof(VideoReviewForm).GetMethod("CloseForApplicationExitAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(review, null)!;
            WaitPhase3(close);
            Require(close.Result && review.IsDisposed && prompt.IsDisposed && cancellationObserved, "Actual parent close failed to cancel and await its prompt child");
            Require(!IsLeaseLocked(active), "Actual parent close did not release its work session");
        }
        finally
        {
            if (prompt is not null && !prompt.IsDisposed) WaitPhase3(prompt.CloseForParentAsync());
            review?.Dispose(); prompt?.Dispose();
        }
    }

    private static void SetDiagnostic(Form form) => form.GetType().GetProperty("DiagnosticMode", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, true);
    private static void VerifyLiveSession(VideoProject fixture, string root, string[] args)
    {
        var runtime = Argument(args, "--runtime")!;
        var engineDirectory = Path.Combine(AppContext.BaseDirectory, "transcription"); Directory.CreateDirectory(engineDirectory);
        foreach (var pin in WhisperPins.RuntimeFiles) File.Copy(Path.Combine(runtime, pin.Name), Path.Combine(engineDirectory, pin.Name), true);
        var models = Path.Combine(AppPaths.Root, "models"); Directory.CreateDirectory(models);
        File.Copy(Argument(args, "--model")!, Path.Combine(models, WhisperPins.ModelName), true);
        var directory = Path.Combine(root, "live-session"); Directory.CreateDirectory(directory);
        var sourcePcm = ReadPcm(fixture.AudioTracks.Single(track => track.Name == "microphone").Path);
        var ownPcm = Path.Combine(directory, "microphone.wav");
        WriteGrowingWave(ownPcm, 0); // The capture writer has a fixed 44-byte header, unlike FFmpeg's LIST chunks.
        using (var append = new FileStream(ownPcm, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) append.Write(sourcePcm.Data);
        var liveRoot = Path.Combine(directory, "live-preview"); Directory.CreateDirectory(liveRoot);
        var preflight = Path.Combine(liveRoot, "microphone-" + Guid.NewGuid().ToString("N") + ".wav");
        WaitPhase3(SnapshotLive(ownPcm, preflight, 0, 20, CancellationToken.None));
        var input = WaitPhase3(new MediaEngine().PrepareTranscriptionAudioAsync(new VideoProject { SourcePath = preflight,
            DurationSeconds = 20, Width = 1, Height = 1, AudioTracks = [new("microphone", preflight)], TranscribeMicrophone = true,
            TranscribeSystemAudio = false }, Path.Combine(liveRoot, "mono-" + Guid.NewGuid().ToString("N") + ".wav")));
        var configured = TranscriptionServices.Runtime;
        _ = WaitPhase3(new WhisperTranscriber(configured.ExecutablePath, configured.ModelPath).TranscribeAsync(input, "auto"));
        File.Delete(preflight); File.Delete(input.Path);
        var messages = new List<string>();
        var finished = new TaskCompletionSource();
        double elapsed = 20;
        void Status(string message)
        {
            messages.Add(message);
            Console.WriteLine("Synthetic live proof: " + message);
            if (message.StartsWith("Preliminär lokal livetext", StringComparison.Ordinal))
            {
                if (elapsed == 20) elapsed = 80;
                else finished.TrySetResult();
            }
            if (message.StartsWith("Livetexten stannade", StringComparison.Ordinal)) finished.TrySetException(new InvalidOperationException(message));
        }
        var type = typeof(VideoReviewForm).Assembly.GetType("ScreenPrompt.LiveTranscriptionSession")!;
        var session = (IAsyncDisposable)Activator.CreateInstance(type, [directory, true, false, "auto", (Func<double>)(() => elapsed), (Action<string>)Status, CancellationToken.None])!;
        try { WaitPhase3(finished.Task.WaitAsync(TimeSpan.FromSeconds(70))); }
        catch (Exception error) { throw new InvalidOperationException("Live proof messages: " + string.Join(" | ", messages), error); }
        finally { WaitPhase3(session.DisposeAsync().AsTask()); }
        Require(messages.Any(text => text.Contains("0–20 s:", StringComparison.Ordinal) && text.Contains("transcript", StringComparison.OrdinalIgnoreCase)), "First actual live chunk did not produce synthetic speech");
        Require(messages.Any(text => text.Contains("60–80 s:", StringComparison.Ordinal) && text.Contains("hoppades över", StringComparison.Ordinal)), "Live preview queued old chunks instead of skipping with a notice");
        Require(!Directory.EnumerateFiles(Path.Combine(directory, "live-preview")).Any(), "Live chunk files survived cancellation");
        File.Delete(Path.Combine(directory, "microphone.wav"));
    }
    private static bool IsLeaseLocked(string path)
    {
        try { using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return false; }
        catch (IOException) { return true; }
    }
    private static void AssertPromptImage(string path, int background)
    {
        using var stream = File.OpenRead(path);
        using var image = new Bitmap(stream);
        Equal(new Size(64, 64), image.Size, "Prompt image dimensions");
        Equal(background, image.GetPixel(2, 2).ToArgb(), "Prompt image order or identity");
        for (var y = 10; y < 38; y++) for (var x = 10; x < 38; x++) Equal(Color.Black.ToArgb(), image.GetPixel(x, y).ToArgb(), "Prompt image exposed covered original pixels");
        Require(image.GetPixel(52, 50).B > 200 && image.GetPixel(52, 50).R < 40, "Prompt image lost its reviewed pen mark");
        Require(image.FrameDimensionsList.All(dimension => image.GetFrameCount(new(dimension)) == 1), "Prompt image retained alternate source frames");
    }
    private static string Tool(string name)
    {
        var local = Path.Combine(AppContext.BaseDirectory, "tools", name + ".exe");
        return File.Exists(local) ? local : name + ".exe";
    }
    private static string Number(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);
    private static void RunFfmpeg(string executable, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-threads", "2" }.Concat(arguments)) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Could not start synthetic fixture renderer");
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000)) { process.Kill(true); process.WaitForExit(); throw new TimeoutException("Synthetic fixture rendering timed out"); }
        _ = stdout.GetAwaiter().GetResult(); var detail = stderr.GetAwaiter().GetResult();
        Require(process.ExitCode == 0, "Synthetic fixture rendering failed: " + detail[..Math.Min(detail.Length, 1000)]);
    }
    private static T WaitPhase3<T>(Task<T> task) { WaitPhase3((Task)task); return task.GetAwaiter().GetResult(); }
    private static void WaitPhase3(Task task)
    {
        var watch = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (watch.Elapsed > TimeSpan.FromMinutes(2)) throw new TimeoutException("Phase 3 proof operation timed out");
            Application.DoEvents(); Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }
    private static void WriteGrowingWave(string path, int seconds)
    {
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
        var header = new byte[44];
        "RIFF"u8.CopyTo(header); "WAVEfmt "u8.CopyTo(header.AsSpan(8)); "data"u8.CopyTo(header.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(22), 2);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(24), 48000);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(28), 192000);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(32), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(34), 16);
        output.Write(header);
        for (var second = 1; second <= seconds; second++) WriteStereoSecond(output, (short)(second * 1000));
    }
    private static void WriteStereoSecond(Stream output, short sample)
    {
        var bytes = new byte[48000 * 4];
        for (var offset = 0; offset < bytes.Length; offset += 2) BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset), sample);
        output.Write(bytes);
    }
    private sealed record Pcm(int Rate, int Channels, int Bits, byte[] Data);
    private static Pcm ReadPcm(string path)
    {
        using var input = File.OpenRead(path); using var reader = new BinaryReader(input, Encoding.ASCII);
        Require(new string(reader.ReadChars(4)) == "RIFF", "PCM fixture RIFF header"); _ = reader.ReadUInt32();
        Require(new string(reader.ReadChars(4)) == "WAVE", "PCM fixture WAVE header");
        int rate = 0, channels = 0, bits = 0;
        while (input.Position + 8 <= input.Length)
        {
            var name = new string(reader.ReadChars(4)); var bytes = reader.ReadUInt32(); var start = input.Position;
            Require(bytes <= input.Length - start, "PCM chunk exceeds file");
            if (name == "fmt ") { Require(reader.ReadUInt16() == 1, "PCM codec"); channels = reader.ReadUInt16(); rate = reader.ReadInt32(); _ = reader.ReadInt32(); _ = reader.ReadUInt16(); bits = reader.ReadUInt16(); }
            else if (name == "data") return new(rate, channels, bits, reader.ReadBytes(checked((int)bytes)));
            input.Position = start + bytes + (bytes & 1);
        }
        throw new InvalidDataException("PCM data chunk missing");
    }
}
