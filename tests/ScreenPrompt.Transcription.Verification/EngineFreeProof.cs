using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

/// <summary>Checks that need neither the pinned engine nor the model. A copy of this program stands in for the engine.</summary>
internal static class EngineFreeProof
{
    internal const string EngineName = "whisper-cli.exe";
    private static readonly byte[] Model = Encoding.ASCII.GetBytes("synthetic model");

    /// <summary>Reads arguments like the native engine: only ASCII survives, and files are opened from the working directory.</summary>
    internal static int ActAsEngine(string[] args)
    {
        string Value(string name) => args[Array.IndexOf(args, name) + 1];
        if (args.Any(a => !a.All(char.IsAscii))) return 3;
        if (!File.ReadAllBytes(Value("-m")).SequenceEqual(Model) || !File.Exists(Value("-f"))) return 4;
        // The real engine can end a segment after the audio. The end of its 30 second window is the furthest it can reach.
        File.WriteAllText(Value("-of") + ".json", Local("[{\"offsets\":{\"from\":0,\"to\":30000},\"text\":\" Mitt i en mening\"}]"));
        return 0;
    }

    internal static async Task RunAsync(string output, Action<string, bool> check, Action<string, int, bool> writeWave)
    {
        var root = Path.Combine(output, "engine-free-" + Guid.NewGuid().ToString("N")[..8] + " åäö"); Directory.CreateDirectory(root);
        var speech = Path.Combine(root, "speech.wav"); writeWave(speech, 80000, true);
        var silent = Path.Combine(root, "silent.wav"); writeWave(silent, 80000, false);
        var audio = Audio(speech, 5); var details = await WaveInput.InspectAsync(speech, default);

        var capped = TranscriptJson.Parse(Encoding.UTF8.GetBytes(Local("[{\"offsets\":{\"from\":0,\"to\":2000},\"text\":\" Ett.\"},{\"offsets\":{\"from\":2000,\"to\":30000},\"text\":\" Två\"},{\"offsets\":{\"from\":29000,\"to\":30000},\"text\":\" tre\"}]")), audio, details, "test", "");
        check("Segment past the audio end is cut to the audio and keeps its text", capped.Text == " Ett. Två tre" && capped.Segments.Select(s => (s.Start, s.End)).SequenceEqual(new[] { (0d, 2d), (2d, 5d), (5d, 5d) }));
        foreach (var bad in new[] { "{\"from\":-1000,\"to\":2000}", "{\"from\":3000,\"to\":2000}", "{\"from\":0,\"to\":36001}" })
            check("Local timestamps outside one engine window stay rejected " + bad, Rejects(() => TranscriptJson.Parse(Encoding.UTF8.GetBytes(Local("[{\"offsets\":" + bad + ",\"text\":\"bad\"}]")), audio, details, "test", "")));
        var external = TranscriptJson.Parse(Encoding.UTF8.GetBytes("{\"text\":\"Hela svaret.\",\"language\":\"sv\",\"segments\":[{\"start\":0,\"end\":30,\"text\":\"Hela\"},{\"start\":4,\"end\":2,\"text\":\"fel\"},{\"text\":\"utan tid\"},{\"start\":-1,\"end\":2,\"text\":\"fel\"}]}"), audio, details, "external:test", "", external: true);
        check("Paid answer keeps its text when segment times are invalid", external.Text == "Hela svaret." && external.Segments.Count == 1 && external.Segments[0].End == 5);
        check("Paid answer without a segment list keeps its text", TranscriptJson.Parse(Encoding.UTF8.GetBytes("{\"text\":\"Hela svaret.\",\"segments\":null}"), audio, details, "external:test", "", external: true).Text == "Hela svaret.");

        WaveInput.ValidateMetadata(Audio(speech, 300.034));
        check("Last video frame past five minutes is accepted", true);
        var longWave = Path.Combine(root, "five-minutes.wav"); writeWave(longWave, (int)(300.034 * 16000), false);
        check("Audio data for the last video frame is accepted", Math.Abs((await WaveInput.InspectAsync(longWave, default)).Duration - 300.034) < .001);
        check("Too long audio says how to go on", Message(() => WaveInput.ValidateMetadata(Audio(speech, 600))).Contains("Klipp ned", StringComparison.Ordinal));
        check("Invalid length is not described as too long", !Message(() => WaveInput.ValidateMetadata(Audio(speech, double.NaN))).Contains("fem minuter", StringComparison.Ordinal));
        var video = new VideoProject { SourcePath = speech, DurationSeconds = 600, Width = 16, Height = 16 };
        check("Kept length is checked before any audio is prepared", Message(() => TranscriptionLimits.RequireLength(video)) == TranscriptionLimits.TooLong);
        video.TrimEnd = 300; TranscriptionLimits.RequireLength(video);
        check("Video cut down to five minutes is accepted", true);

        await ProveLocalJob(root, audio, Audio(silent, 5), check);
        await ProveInstallation(root, check);
        Directory.Delete(root, true);
    }

    private static async Task ProveLocalJob(string root, TranscriptionAudio audio, TranscriptionAudio silent, Action<string, bool> check)
    {
        var engine = Path.Combine(root, "motor å"); Directory.CreateDirectory(engine);
        var name = typeof(EngineFreeProof).Assembly.GetName().Name!;
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory).Where(f => Path.GetFileName(f).StartsWith("ScreenPrompt.", StringComparison.Ordinal)))
            File.Copy(file, Path.Combine(engine, Path.GetFileName(file) == name + ".exe" ? EngineName : Path.GetFileName(file)));
        var executable = Path.Combine(engine, EngineName);
        var models = Path.Combine(root, "modell ö"); Directory.CreateDirectory(models);
        var model = Path.Combine(models, "model.bin"); await File.WriteAllBytesAsync(model, Model);
        WhisperTranscriber Transcriber() => new(executable, model) { RequiredFiles = [Pin(executable)], RequiredModel = Pin(model) };

        var transcript = await Transcriber().TranscribeAsync(audio, "sv");
        check("Local job works from a data folder with å, ä and ö", transcript.Text == " Mitt i en mening" && transcript.Segments.Single().End == 5);
        check("Local job leaves no work folder", !Directory.EnumerateDirectories(Path.Combine(models, "jobs")).Any());

        // A read-only file gives the same denied access as a file held by a virus scanner.
        var locked = new Reaction(text => { if (text.Contains("tystnad", StringComparison.Ordinal)) LockFile(Directory.EnumerateDirectories(Path.Combine(models, "jobs")).Single()); });
        var result = await Transcriber().TranscribeAsync(silent, "sv", locked);
        check("Finished transcript survives a work folder that cannot be deleted", result.Text == "" && Directory.EnumerateDirectories(Path.Combine(models, "jobs")).Any());
        await Transcriber().TranscribeAsync(silent, "sv").WaitAsync(TimeSpan.FromSeconds(10));
        check("Next transcription starts after a failed cleanup", true);
        Unlock(models);
    }

    private static async Task ProveInstallation(string root, Action<string, bool> check)
    {
        var models = Path.Combine(root, "install-models");
        using var small = new HttpClient(new Handler((request, _) =>
        {
            LockFile(Directory.EnumerateDirectories(models, ".install-*").Single(d => !File.Exists(Path.Combine(d, "locked.txt"))));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent([1, 2, 3]) });
        }));
        var runtime = new WhisperRuntime(Path.Combine(root, "install-runtime"), models, small);
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            Exception? failure = null;
            try { await runtime.InstallAsync().WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception e) { failure = e; }
            check($"Installation attempt {attempt} reports the real error and releases the queue", failure is InvalidDataException);
        }
        Unlock(models);

        using var stalled = new HttpClient(new Handler((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new StreamContent(new StalledStream()) })));
        Exception? stop = null;
        try { await WhisperRuntime.DownloadAsync(stalled, WhisperPins.ModelUrl, Path.Combine(root, "stalled.partial"), 10, "", null, default, TimeSpan.FromMilliseconds(300)).WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (Exception e) { stop = e; }
        check("Download that stops halfway ends with a readable error", stop is TimeoutException && stop.Message.Contains("Nedladdningen stannade", StringComparison.Ordinal));
        using var cancel = new CancellationTokenSource(200); stop = null;
        try { await WhisperRuntime.DownloadAsync(stalled, WhisperPins.ModelUrl, Path.Combine(root, "cancelled.partial"), 10, "", null, cancel.Token).WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (Exception e) { stop = e; }
        check("User cancellation of a stalled download stays a cancellation", stop is OperationCanceledException);
    }

    private static TranscriptionAudio Audio(string path, double seconds) => new(path, seconds, new[] { "microphone" }, new string('a', 64));
    private static string Local(string segments) => "{\"params\":{\"translate\":false},\"result\":{\"language\":\"sv\"},\"transcription\":" + segments + "}";
    private static RuntimeFile Pin(string path) => new(Path.GetFileName(path), new FileInfo(path).Length, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))));
    private static bool Rejects(Action action) => Message(action).Length > 0;
    private static string Message(Action action) { try { action(); return ""; } catch (InvalidDataException e) { return e.Message; } }
    private static void LockFile(string directory) { var path = Path.Combine(directory, "locked.txt"); File.WriteAllText(path, "synthetic"); File.SetAttributes(path, FileAttributes.ReadOnly); }
    private static void Unlock(string directory) { foreach (var file in Directory.EnumerateFiles(directory, "locked.txt", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal); }

    private sealed class Reaction(Action<string> action) : IProgress<string> { public void Report(string value) => action(value); }

    private sealed class StalledStream : Stream
    {
        private bool started;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (!started) { started = true; buffer.Span[0] = 1; return 1; }
            await Task.Delay(System.Threading.Timeout.Infinite, token); return 0;
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => ReadAsync(buffer.AsMemory(offset, count), token).AsTask();
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
