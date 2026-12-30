using System.Diagnostics;
using System.Text;
using ScreenPrompt.Media;

namespace ScreenPrompt.Transcription;

public sealed class WhisperTranscriber(string executablePath, string modelPath)
{
    private static readonly SemaphoreSlim ProcessGate = new(1, 1);
    private readonly string executablePath = Path.GetFullPath(executablePath);
    private readonly string modelPath = Path.GetFullPath(modelPath);
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);
    internal Action<int>? ProcessStarted { get; init; }
    // Tests replace the pins to run a synthetic engine. The app always uses the locked files.
    internal IReadOnlyList<RuntimeFile> RequiredFiles { get; init; } = WhisperPins.RuntimeFiles;
    internal RuntimeFile RequiredModel { get; init; } = new(WhisperPins.ModelName, WhisperPins.ModelBytes, WhisperPins.ModelSha256);

    public async Task<TranscriptDocument> TranscribeAsync(TranscriptionAudio audio, string language, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        WaveInput.ValidateMetadata(audio);
        language = WaveInput.Language(language);
        if (Timeout <= TimeSpan.Zero || Timeout > TimeSpan.FromHours(1)) throw new ArgumentOutOfRangeException(nameof(Timeout));
        await ProcessGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? directory = null;
        WorkSession? session = null;
        using var timeout = new CancellationTokenSource(Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var token = linked.Token;
        try
        {
            progress?.Report("Kontrollerar lokal motor, modell och ljudkälla …");
            var runtimeDirectory = Path.GetDirectoryName(executablePath)!;
            if (Path.GetFileName(executablePath) != "whisper-cli.exe") throw new InvalidDataException("Motorfilens namn stämmer inte med den låsta versionen.");
            foreach (var file in RequiredFiles)
                await WhisperRuntime.VerifyFileAsync(Path.Combine(runtimeDirectory, file.Name), file.Bytes, file.Sha256, token).ConfigureAwait(false);
            await WhisperRuntime.VerifyFileAsync(modelPath, RequiredModel.Bytes, RequiredModel.Sha256, token).ConfigureAwait(false);
            // Native file APIs can reject deeply nested capture paths. Keep CLI work shallow
            // beside the installed model, with the same owned/locked bounded-cache policy.
            session = new WorkSession(Path.Combine(Path.GetDirectoryName(modelPath)!, "jobs"));
            directory = session.DirectoryPath;
            var inputPath = Path.Combine(directory, "input.wav");
            // Snapshot prevents changes to the caller's audio while CLI is reading it.
            await using (var input = new FileStream(Path.GetFullPath(audio.Path), FileMode.Open, FileAccess.Read, FileShare.Read, 32768, true))
            {
                if (input.Length > WaveInput.MaximumBytes) throw new InvalidDataException("Ljudfilen är för stor.");
                await using var output = new FileStream(inputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 32768, true);
                await input.CopyToAsync(output, token).ConfigureAwait(false);
            }
            var details = await WaveInput.InspectAsync(inputPath, token).ConfigureAwait(false);
            if (Math.Abs(details.Duration - audio.DurationSeconds) > 0.1) throw new InvalidDataException("Ljudlängden stämmer inte med den förberedda tidslinjen.");
            if (details.IsSilent)
            {
                progress?.Report("Ljudet innehåller bara digital tystnad. Ingen motor behöver startas.");
                return TranscriptJson.Empty(audio, details, language);
            }
            var outputBase = Path.Combine(directory, "transcript");
            var info = new ProcessStartInfo(executablePath)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = directory, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            // The engine loses characters such as å, ä and ö in arguments. Paths relative to the job folder never contain the data folder's name.
            foreach (var argument in new[] { "-m", Path.GetRelativePath(directory, modelPath), "-f", Path.GetFileName(inputPath), "-l", language, "-t", "2", "-p", "1", "-ng", "-bs", "1", "-bo", "1", "-ojf", "-of", Path.GetFileName(outputBase) })
                info.ArgumentList.Add(argument);
            info.Environment["OMP_NUM_THREADS"] = "2";
            info.Environment["OPENBLAS_NUM_THREADS"] = "2";
            // Never search the caller's working directory for dynamically loaded ggml backends.
            info.Environment.Remove("GGML_BACKEND_PATH");
            using var process = new Process { StartInfo = info };
            using var lifetime = new ProcessLifetime();
            Task stdout = Task.CompletedTask, stderr = Task.CompletedTask;
            try
            {
                token.ThrowIfCancellationRequested();
                if (!process.Start()) throw new InvalidOperationException("Den lokala motorn kunde inte starta.");
                lifetime.Attach(process);
                process.PriorityClass = ProcessPriorityClass.BelowNormal;
                stdout = DrainAsync(process.StandardOutput, token);
                stderr = DrainAsync(process.StandardError, token);
                ProcessStarted?.Invoke(process.Id);
                progress?.Report("Transkriberar lokalt med två CPU-trådar. Ljudet stannar på datorn.");
                var exit = process.WaitForExitAsync(token);
                var drains = Task.WhenAll(stdout, stderr);
                if (await Task.WhenAny(exit, drains).ConfigureAwait(false) == drains) await drains.ConfigureAwait(false);
                await exit.ConfigureAwait(false);
                await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
                if (process.ExitCode != 0) throw new InvalidOperationException("Den lokala motorn kunde inte transkribera ljudet.");
                token.ThrowIfCancellationRequested();
                var jsonPath = outputBase + ".json";
                if (!File.Exists(jsonPath) || new FileInfo(jsonPath).Length > TranscriptJson.MaximumResponseBytes)
                    throw new InvalidDataException("Motorn gav inget giltigt transkriberingssvar.");
                var bytes = await File.ReadAllBytesAsync(jsonPath, token).ConfigureAwait(false);
                var document = TranscriptJson.Parse(bytes, audio, details, "whisper.cpp " + WhisperPins.Version, WhisperPins.ModelSha256);
                progress?.Report(string.IsNullOrWhiteSpace(document.Text) ? "Inget tal hittades i ljudet." : "Transkriptet är klart för granskning.");
                return document;
            }
            finally
            {
                try { if (process.Id != 0 && !process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                // The kill-on-close job is a second cleanup boundary, including any child processes.
                lifetime.Dispose();
                try { if (process.Id != 0) await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); }
                catch (InvalidOperationException) { }
                try { await Task.WhenAll(stdout, stderr).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (IOException) { }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            throw new TimeoutException("Den lokala transkriberingen tog för lång tid och stoppades.");
        }
        finally
        {
            try { session?.Dispose(); WhisperRuntime.DeleteFolder(directory); }
            finally { ProcessGate.Release(); }
        }
    }

    private static async Task DrainAsync(StreamReader reader, CancellationToken token)
    {
        // Drain continuously without retaining transcript/path/error output in application logs.
        var buffer = new char[4096];
        long count = 0;
        int read;
        while ((read = await reader.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            count += read;
            if (count > 4_194_304) throw new InvalidDataException("Motorn gav för stor diagnostikutdata.");
        }
    }
}
