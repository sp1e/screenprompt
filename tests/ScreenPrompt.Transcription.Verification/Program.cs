using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

if (Path.GetFileName(Environment.ProcessPath) == EngineFreeProof.EngineName) { Environment.ExitCode = EngineFreeProof.ActAsEngine(args); return; }
if (args.Length > 0 && args[0] == "--orphan-host")
{
    var input = new TranscriptionAudio(args[3], (await WaveInput.InspectAsync(args[3], default)).Duration, new[] { "microphone" }, new string('a', 64));
    var worker = new WhisperTranscriber(args[1], args[2])
    {
        ProcessStarted = pid => { File.WriteAllText(args[4], pid.ToString()); Thread.Sleep(System.Threading.Timeout.Infinite); },
    };
    await worker.TranscribeAsync(input, "en");
    return;
}

var root = Option("--root") ?? FindRoot();
var runtimePath = Option("--runtime") ?? Path.Combine(root, "artifacts", "dependencies", "whisper.cpp-v1.9.2", "Release");
var modelPath = Option("--model") ?? Path.Combine(root, "artifacts", "dependencies", "models", WhisperPins.ModelName);
var speechPath = Option("--speech") ?? Path.Combine(root, "artifacts", "verification", "phase3-research", "generic-english.wav");
var output = Option("--output") ?? Path.Combine(root, "artifacts", "verification", "phase3-engine");
Directory.CreateDirectory(output);
var records = new List<object>();
var checks = 0;
var startedAt = DateTimeOffset.UtcNow;
if (args.Contains("--without-engine"))
{
    // Partial run for machines without the pinned engine. It never writes results.json, which the release check reads.
    await EngineFreeProof.RunAsync(output, Check, WriteWave);
    await File.WriteAllTextAsync(Path.Combine(output, "engine-free.json"), JsonSerializer.Serialize(new { passed = checks, startedAt, endedAt = DateTimeOffset.UtcNow, engineRun = false }, JsonOptions()));
    Console.WriteLine($"PASS: {checks} checks without the engine. The engine itself was not run.");
    return;
}
var enginePath = Path.Combine(runtimePath, "whisper-cli.exe");
var jobRoot = Path.Combine(Path.GetDirectoryName(modelPath)!, "jobs");
var initialSessions = Directory.Exists(jobRoot) ? Directory.EnumerateDirectories(jobRoot, "session-*").ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
var wave = await WaveInput.InspectAsync(speechPath, default);
var audio = new TranscriptionAudio(speechPath, wave.Duration, new[] { "microphone" }, new string('a', 64));
var silence = Path.Combine(output, "silence.wav");
WriteWave(silence, 160000, false);
var silentAudio = new TranscriptionAudio(silence, 10, new[] { "system" }, new string('b', 64));

try
{
    var runtime = new WhisperRuntime(runtimePath, Path.GetDirectoryName(modelPath)!);
    Check("Pinned runtime and model are installed", runtime.IsInstalled);
    Check("Generic speech is valid non-silent 16k mono PCM", !wave.IsSilent && wave.Duration > 5);
    var malformed = Path.Combine(output, "malformed.wav");
    await File.WriteAllBytesAsync(malformed, new byte[44]);
    await Reject<InvalidDataException>("Malformed WAV rejected", () => WaveInput.InspectAsync(malformed, default));
    var stereo = Path.Combine(output, "wrong-format.wav");
    File.Copy(silence, stereo, true);
    await using (var stream = File.OpenWrite(stereo)) { stream.Position = 22; stream.WriteByte(2); }
    await Reject<InvalidDataException>("Stereo WAV rejected", () => WaveInput.InspectAsync(stereo, default));
    var tooLong = new TranscriptionAudio(speechPath, 301, new[] { "microphone" }, new string('a', 64));
    await Reject<InvalidDataException>("Overlong metadata rejected before CLI", () => new WhisperTranscriber(enginePath, modelPath).TranscribeAsync(tooLong, "en"));
    await Reject<ArgumentException>("Unsupported language rejected", () => new WhisperTranscriber(enginePath, modelPath).TranscribeAsync(audio, "de"));

    await EngineFreeProof.RunAsync(output, Check, WriteWave);

    var pid = 0;
    var measurements = new List<object>();
    var transcriber = new WhisperTranscriber(enginePath, modelPath) { ProcessStarted = value => pid = value };
    var timer = Stopwatch.StartNew();
    var job = transcriber.TranscribeAsync(audio, "auto");
    while (!job.IsCompleted)
    {
        if (pid != 0)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                measurements.Add(new { elapsedMs = timer.ElapsedMilliseconds, cpuSeconds = process.TotalProcessorTime.TotalSeconds, workingSet = process.WorkingSet64, privateBytes = process.PrivateMemorySize64, threads = process.Threads.Count, priority = process.PriorityClass.ToString() });
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
        }
        await Task.Delay(50);
    }
    var transcript = await job;
    Check("Real CLI returns original English", transcript.Text.Contains("Keep the original transcript separate from the editable prompt.", StringComparison.Ordinal));
    Check("Real CLI metadata and detected language", transcript.Language == "en" && transcript.Engine == "whisper.cpp 1.9.2" && transcript.ModelSha256 == WhisperPins.ModelSha256 && transcript.AudioSha256 == wave.Sha256);
    Check("Real CLI process released", pid > 0 && !Alive(pid));
    Check("Real CLI below-normal priority", measurements.Any(value => JsonSerializer.Serialize(value).Contains("BelowNormal", StringComparison.Ordinal)));
    records.Add(new { name = "real-local-auto", elapsedSeconds = timer.Elapsed.TotalSeconds, pid, measurements });
    await File.WriteAllTextAsync(Path.Combine(output, "real-transcript.json"), JsonSerializer.Serialize(transcript, JsonOptions()));
    var expectedPath = Path.Combine(root, "artifacts", "verification", "phase3-research", "generic-english-expected.txt");
    if (File.Exists(expectedPath)) Check("Real transcript exactly matches synthetic expected text after trim", transcript.Text.Trim() == await File.ReadAllTextAsync(expectedPath));

    var workspace = new PromptWorkspace { OriginalTranscript = transcript, Draft = PromptBuilder.Build(transcript, 2) };
    var original = workspace.OriginalTranscript;
    Check("Prompt preserves complete original including leading spacing", workspace.Draft.EndsWith(transcript.Text, StringComparison.Ordinal) && workspace.Draft.Contains("2", StringComparison.Ordinal));
    workspace.Draft = "Redigerad instruktion";
    workspace.SelectedImagePaths.Add("manually-selected.png");
    Check("Draft editing leaves original unchanged", ReferenceEquals(original, workspace.OriginalTranscript) && workspace.OriginalTranscript.Text == transcript.Text);
    Check("Empty prompt has empty workspace", PromptBuilder.Build(null, 0) == "");
    Check("Image-only prompt contains count and no invented goal", PromptBuilder.Build(null, 1) == "Valda markerade bilder: 1.\n\n");
    var maximumOriginal = transcript with { Text = new string('x', PromptWorkspace.MaximumTextCharacters) };
    Check("Maximum valid transcript remains complete in bounded draft", PromptBuilder.Build(maximumOriginal, 3) == maximumOriginal.Text);

    var silentStarts = 0;
    var noSpeech = await new WhisperTranscriber(enginePath, modelPath) { ProcessStarted = _ => silentStarts++ }.TranscribeAsync(silentAudio, "sv");
    Check("Digital silence starts no model and returns empty", silentStarts == 0 && noSpeech.Text == "" && noSpeech.Segments.Count == 0);
    var blankJson = Encoding.UTF8.GetBytes("{\"params\":{\"translate\":false},\"result\":{\"language\":\"en\"},\"transcription\":[{\"offsets\":{\"from\":0,\"to\":10000},\"text\":\" [BLANK_AUDIO]\"}]}");
    Check("Actual blank sentinel handled", TranscriptJson.Parse(blankJson, silentAudio, await WaveInput.InspectAsync(silence, default), "whisper.cpp 1.9.2", WhisperPins.ModelSha256).Text == "");
    await Reject<InvalidDataException>("Malformed JSON rejected", () => Task.FromResult(TranscriptJson.Parse(Encoding.UTF8.GetBytes("{}"), audio, wave, "test", "")));
    await Reject<InvalidDataException>("Translated JSON rejected", () => Task.FromResult(TranscriptJson.Parse(Encoding.UTF8.GetBytes("{\"params\":{\"translate\":true}}"), audio, wave, "test", "")));
    await Reject<InvalidDataException>("Out-of-bounds timestamps rejected", () => Task.FromResult(TranscriptJson.Parse(Encoding.UTF8.GetBytes("{\"params\":{\"translate\":false},\"result\":{\"language\":\"en\"},\"transcription\":[{\"offsets\":{\"from\":0,\"to\":999999},\"text\":\"bad\"}]}"), audio, wave, "test", "")));

    using (var cancel = new CancellationTokenSource())
    {
        pid = 0;
        var cancelled = new WhisperTranscriber(enginePath, modelPath) { ProcessStarted = value => { pid = value; cancel.Cancel(); } };
        await Reject<OperationCanceledException>("Real running CLI cancellation propagates", () => cancelled.TranscribeAsync(audio, "en", cancellationToken: cancel.Token));
        Check("Cancelled CLI process is gone", pid > 0 && !Alive(pid));
    }
    pid = 0;
    var timed = new WhisperTranscriber(enginePath, modelPath) { Timeout = TimeSpan.FromMilliseconds(750), ProcessStarted = value => pid = value };
    await Reject<TimeoutException>("CLI timeout terminates job", () => timed.TranscribeAsync(audio, "en"));
    Check("Timed-out CLI is gone", pid == 0 || !Alive(pid));

    var starts = new List<int>();
    var overlap = false;
    Action<int> onStart = value => { lock (starts) { overlap |= starts.Any(Alive); starts.Add(value); } };
    var one = new WhisperTranscriber(enginePath, modelPath) { ProcessStarted = onStart };
    var two = new WhisperTranscriber(enginePath, modelPath) { ProcessStarted = onStart };
    await Task.WhenAll(one.TranscribeAsync(audio, "en"), two.TranscribeAsync(audio, "en"));
    Check("Global queue permits one native model process", starts.Count == 2 && !overlap && starts.All(p => !Alive(p)));

    var corruptModel = Path.Combine(output, "corrupt-model.bin");
    await File.WriteAllTextAsync(corruptModel, "not a model");
    var corruptStarts = 0;
    await Reject<InvalidDataException>("Corrupt model rejected before native start", () => new WhisperTranscriber(enginePath, corruptModel) { ProcessStarted = _ => corruptStarts++ }.TranscribeAsync(audio, "en"));
    Check("Corrupt model starts no CLI", corruptStarts == 0);

    await ProveCutSpeech();
    await ProveSwedishPaths();
    await ProveInstaller();
    await ProveExternal();
    Check("Normal jobs leave no new session directories beside the model", !Directory.Exists(jobRoot) || initialSessions.SetEquals(Directory.EnumerateDirectories(jobRoot, "session-*")));
    await ProveOrphanCleanup();
    await File.WriteAllTextAsync(Path.Combine(output, "results.json"), JsonSerializer.Serialize(new { passed = checks, startedAt, endedAt = DateTimeOffset.UtcNow, enginePath, modelPath,
        transcriptionAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(WhisperTranscriber).Assembly.Location))),
        mediaAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(VideoProject).Assembly.Location))), records }, JsonOptions()));
    Console.WriteLine($"PASS: {checks} transcription checks. Proof: {output}");
}
catch (Exception error)
{
    await File.WriteAllTextAsync(Path.Combine(output, "failure.txt"), error.ToString());
    Console.Error.WriteLine(error);
    Environment.ExitCode = 1;
}

async Task ProveCutSpeech()
{
    var samples = (await File.ReadAllBytesAsync(speechPath))[^(int)(wave.Duration * 32000)..];
    // Both cuts end inside a sentence. The engine ends the first one at 2 seconds, long after the audio.
    foreach (var (seconds, words) in new[] { (0.7, "Please make"), (5.5, "Keep the original") })
    {
        var cut = Path.Combine(output, "cut-speech.wav");
        WriteWave(cut, (int)(seconds * 16000), false);
        await using (var stream = File.OpenWrite(cut)) { stream.Position = 44; await stream.WriteAsync(samples.AsMemory(0, (int)(seconds * 16000) * 2)); }
        var kept = await new WhisperTranscriber(enginePath, modelPath).TranscribeAsync(new TranscriptionAudio(cut, seconds, new[] { "microphone" }, new string('a', 64)), "en");
        Check($"Real CLI keeps the text of speech cut after {seconds} s", kept.Text.Contains(words, StringComparison.Ordinal) && kept.Segments.All(s => s.End <= seconds));
    }
}

async Task ProveSwedishPaths()
{
    var folder = Path.Combine(output, "åäö-" + Guid.NewGuid().ToString("N")[..8]);
    try
    {
        var engine = Path.Combine(folder, "motor å"); Directory.CreateDirectory(engine);
        foreach (var file in WhisperPins.RuntimeFiles) File.Copy(Path.Combine(runtimePath, file.Name), Path.Combine(engine, file.Name));
        var model = Path.Combine(folder, "modell ä", WhisperPins.ModelName); Directory.CreateDirectory(Path.GetDirectoryName(model)!); File.Copy(modelPath, model);
        var speech = Path.Combine(folder, "ljud ö.wav"); File.Copy(speechPath, speech);
        var result = await new WhisperTranscriber(Path.Combine(engine, "whisper-cli.exe"), model).TranscribeAsync(audio with { Path = speech }, "en");
        Check("Real CLI works when engine, model and audio lie in folders with å, ä and ö", result.Text.Contains("Keep the original transcript separate", StringComparison.Ordinal));
    }
    finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
}

async Task ProveInstaller()
{
    var target = Path.Combine(output, "installation-" + Guid.NewGuid().ToString("N"));
    var archive = Path.Combine(root, "artifacts", "dependencies", "whisper-bin-x64-v1.9.2.zip");
    var requestCount = 0;
    using var http = new HttpClient(new Handler((request, _) =>
    {
        requestCount++;
        var source = request.RequestUri == WhisperPins.RuntimeUrl ? archive : request.RequestUri == WhisperPins.ModelUrl ? modelPath : throw new InvalidOperationException("Unexpected URI");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new StreamContent(File.OpenRead(source)) });
    }));
    var installed = new WhisperRuntime(Path.Combine(target, "runtime"), Path.Combine(target, "models"), http);
    await installed.InstallAsync();
    Check("Local fixture install verifies runtime archive + all files + model", installed.IsInstalled && requestCount == 2);
    await installed.InstallAsync();
    Check("Verified reinstallation requires no transport", requestCount == 2);
    await using (var model = new FileStream(installed.ModelPath, FileMode.Open, FileAccess.ReadWrite)) { model.Position = 100; var previous = model.ReadByte(); model.Position = 100; model.WriteByte((byte)(previous ^ 0xff)); }
    Check("Same-size model corruption detected", !installed.IsInstalled);
    using var corruptHttp = new HttpClient(new Handler((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent(new byte[] { 1, 2, 3 }) })));
    var broken = new WhisperRuntime(Path.Combine(target, "runtime"), Path.Combine(target, "models"), corruptHttp);
    await Reject<InvalidDataException>("Corrupt model download never installs", () => broken.InstallAsync());
    Check("Corrupt install has no partial directory", !broken.IsInstalled && !Directory.EnumerateDirectories(Path.Combine(target, "models"), ".install-*").Any());
    var sample = Path.Combine(output, "download.partial");
    var expectedHash = Convert.ToHexStringLower(SHA256.HashData(new byte[] { 4, 5, 6 }));
    await Reject<InvalidDataException>("Same-length wrong SHA rejected", () => WhisperRuntime.DownloadAsync(corruptHttp, WhisperPins.ModelUrl, sample, 3, expectedHash, null, default));
    File.Delete(sample);
    using var stalled = new HttpClient(new Handler(async (_, token) => { await Task.Delay(10000, token); return new HttpResponseMessage(HttpStatusCode.OK); }));
    using var cancel = new CancellationTokenSource(50);
    var cancelInstall = new WhisperRuntime(Path.Combine(output, "cancel-install-runtime"), Path.Combine(output, "cancel-install-model"), stalled);
    await Reject<OperationCanceledException>("Model installation cancellable", () => cancelInstall.InstallAsync(cancellationToken: cancel.Token));
    Check("Cancelled install leaves no installed state or partial folder", !cancelInstall.IsInstalled && !Directory.EnumerateDirectories(Path.Combine(output, "cancel-install-model"), ".install-*").Any());
}

async Task ProveExternal()
{
    var sent = 0;
    var expected = "Original external text.\nKeep spacing.";
    using var transport = new HttpClient(new Handler(async (request, token) =>
    {
        sent++;
        Check("External explicit HTTPS endpoint and bearer", request.RequestUri == new Uri("https://example.invalid/audio/transcriptions") && request.Headers.Authorization?.Parameter == "fixture-key");
        var parts = (MultipartFormDataContent)request.Content!;
        var fields = new Dictionary<string, string>();
        foreach (var part in parts)
        {
            var name = part.Headers.ContentDisposition!.Name!.Trim('"');
            if (name == "file")
            {
                var received = await part.ReadAsByteArrayAsync(token);
                var expectedBytes = await File.ReadAllBytesAsync(speechPath, token);
                Check("External uploads selected WAV bytes with generic filename", part.Headers.ContentDisposition.FileName!.Trim('"') == "audio.wav" && received.SequenceEqual(expectedBytes));
            }
            else fields[name] = await part.ReadAsStringAsync(token);
        }
        Check("External language/model/format explicit", fields["language"] == "en" && fields["model"] == "fixture-model" && fields["response_format"] == "verbose_json");
        return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new StringContent(JsonSerializer.Serialize(new { text = expected, language = "en", segments = new[] { new { start = 0, end = 1, text = expected } } })) };
    }));
    using var external = new ExternalTranscriber(new Uri("https://example.invalid/audio/transcriptions"), "fixture-key", "fixture-model", transport);
    await Reject<InvalidOperationException>("No external upload without consent", () => external.TranscribeAsync(audio, "en", false));
    Check("Denied external job touched no transport", sent == 0);
    var result = await external.TranscribeAsync(audio, "en", true);
    Check("External original text preserved; unknown model hash stays blank", result.Text == expected && result.ModelSha256 == "" && result.Engine == "external:fixture-model" && sent == 1);
    using var failedTransport = new HttpClient(new Handler((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { RequestMessage = request, Content = new StringContent("secret body"), Headers = { Location = new Uri("https://another.invalid/") } })));
    using var redirected = new ExternalTranscriber(new Uri("https://example.invalid/upload"), "fixture-secret", httpClient: failedTransport);
    try { await redirected.TranscribeAsync(audio, "en", true); throw new Exception("Redirect accepted"); }
    catch (InvalidOperationException e) { Check("Redirect status rejected with no key/body in error", !e.Message.Contains("secret", StringComparison.Ordinal) && e.Message.Contains("302", StringComparison.Ordinal)); }
    try { using var invalid = new ExternalTranscriber(new Uri("http://example.invalid"), "key"); throw new Exception("HTTP accepted"); }
    catch (ArgumentException) { Check("HTTP endpoint rejected", true); }
    using var oversizedTransport = new HttpClient(new Handler((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent(new byte[TranscriptJson.MaximumResponseBytes + 1]) })));
    using var oversized = new ExternalTranscriber(new Uri("https://example.invalid/upload"), "key", httpClient: oversizedTransport);
    await Reject<InvalidDataException>("Oversized external response rejected", () => oversized.TranscribeAsync(audio, "auto", true));
    using var cancelledTransport = new HttpClient(new Handler(async (_, token) => { await Task.Delay(10000, token); return new HttpResponseMessage(HttpStatusCode.OK); }));
    using var cancelledExternal = new ExternalTranscriber(new Uri("https://example.invalid/upload"), "key", httpClient: cancelledTransport);
    using var cancel = new CancellationTokenSource(200);
    await Reject<OperationCanceledException>("External transport respects cancellation", () => cancelledExternal.TranscribeAsync(audio, "en", true, cancellationToken: cancel.Token));
    using var failingTransport = new HttpClient(new Handler((_, _) => throw new HttpRequestException("fixture-secret endpoint error")));
    using var failedExternal = new ExternalTranscriber(new Uri("https://example.invalid/upload"), "key", httpClient: failingTransport);
    try { await failedExternal.TranscribeAsync(audio, "en", true); throw new Exception("Network failure accepted"); }
    catch (InvalidOperationException ex) { Check("Transport failure does not expose exception body or key", !ex.ToString().Contains("fixture-secret", StringComparison.Ordinal)); }
    var silentExternal = await external.TranscribeAsync(silentAudio, "sv", true);
    Check("External silence returns valid provenance without upload", sent == 1 && silentExternal.Text == "" && silentExternal.Engine == "external:fixture-model");
}

async Task ProveOrphanCleanup()
{
    var pidFile = Path.Combine(output, "orphan-pid.txt");
    File.Delete(pidFile);
    var orphanScope = Path.Combine(output, "orphan-" + Guid.NewGuid().ToString("N")[..10]);
    Directory.CreateDirectory(orphanScope);
    var orphanAudio = Path.Combine(orphanScope, "audio.wav");
    File.Copy(speechPath, orphanAudio);
    var orphanModel = Path.Combine(orphanScope, "model.bin");
    File.Copy(modelPath, orphanModel);
    var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
    if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase)) info.ArgumentList.Add(typeof(Program).Assembly.Location);
    foreach (var argument in new[] { "--orphan-host", enginePath, orphanModel, orphanAudio, pidFile }) info.ArgumentList.Add(argument);
    using var host = Process.Start(info) ?? throw new InvalidOperationException("Child proof did not start");
    var timer = Stopwatch.StartNew();
    var childPid = 0;
    try
    {
        while (!File.Exists(pidFile) && !host.HasExited && timer.Elapsed < TimeSpan.FromSeconds(15)) await Task.Delay(25);
        Check("Crash-cleanup helper launched actual CLI", File.Exists(pidFile) && int.TryParse(await File.ReadAllTextAsync(pidFile), out childPid) && Alive(childPid));
        host.Kill(entireProcessTree: false);
        await host.WaitForExitAsync();
        for (var i = 0; i < 100 && Alive(childPid); i++) await Task.Delay(25);
        Check("Kill-on-close job releases CLI after host termination", !Alive(childPid));
    }
    finally
    {
        if (!host.HasExited) { host.Kill(entireProcessTree: true); await host.WaitForExitAsync(); }
        if (Alive(childPid)) { using var cleanup = Process.GetProcessById(childPid); cleanup.Kill(entireProcessTree: true); await cleanup.WaitForExitAsync(); }
        Directory.Delete(orphanScope, recursive: true);
    }
}

void Check(string name, bool condition)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    checks++;
    Console.WriteLine("PASS: " + name);
}

async Task Reject<T>(string name, Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { Check(name, true); return; }
    throw new InvalidOperationException("FAIL: " + name + " did not reject");
}

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static string FindRoot()
{
    for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        if (Directory.Exists(Path.Combine(directory.FullName, ".planning"))) return directory.FullName;
    throw new InvalidOperationException("Specify --root ScreenPromptDirectory");
}

static bool Alive(int pid)
{
    if (pid <= 0) return false;
    try { using var process = Process.GetProcessById(pid); return !process.HasExited; }
    catch (ArgumentException) { return false; }
}

static JsonSerializerOptions JsonOptions() => new() { WriteIndented = true };

static void WriteWave(string path, int samples, bool tone)
{
    using var stream = File.Create(path);
    using var writer = new BinaryWriter(stream);
    writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(samples * 2 + 36); writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
    writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(16000); writer.Write(32000); writer.Write((short)2); writer.Write((short)16);
    writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(samples * 2);
    for (var i = 0; i < samples; i++) writer.Write(tone ? (short)(Math.Sin(i * 0.1) * 1000) : (short)0);
}

sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
}
