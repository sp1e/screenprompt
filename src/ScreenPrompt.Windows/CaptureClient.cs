using System.Diagnostics;
using System.Text.Json;
using ScreenPrompt.Capture;
using ScreenPrompt.Media;

namespace ScreenPrompt;

// Native capture libraries stay in the disposable worker, never in the tray process.
public sealed class CaptureClient : IAsyncDisposable
{
    private readonly Process process;
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<CaptureResult> completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Stopwatch clock = new();
    private readonly string directory;
    private readonly Task pump;
    private readonly Task errors;
    private readonly SemaphoreSlim commands = new(1);
    // The worker has its own stop deadline of two minutes and reports it. This limit is only for a worker that no longer answers at all.
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(150);
    private string? cancelNotice;
    public double ElapsedSeconds => clock.Elapsed.TotalSeconds;
    public Task<CaptureResult> Completion => completed.Task;
    public event Action<string>? SnapshotSaved;
    public event Action<string>? Warning;
    public static string WorkerPath => Path.Combine(AppContext.BaseDirectory, "capture", "ScreenPrompt.CaptureWorker.exe");

    private CaptureClient(Process process, string directory)
    {
        this.process = process;
        this.directory = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
        errors = DrainErrorsAsync(process);
        pump = PumpAsync();
    }

    private static ProcessStartInfo StartInfo() => new(WorkerPath)
    {
        UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
    };

    public static async Task<CatalogResult> CatalogAsync(string directory, CancellationToken ct = default)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "catalog-" + Guid.NewGuid().ToString("N") + ".json");
        var info = StartInfo(); info.ArgumentList.Add("--catalog"); info.ArgumentList.Add(path);
        using var process = Process.Start(info) ?? throw new IOException("Inspelningsmotorn kunde inte starta.");
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var errors = DrainErrorsAsync(process);
        try
        {
            await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(45), ct);
            await output; await errors;
            if (process.ExitCode != 0) throw new IOException("Kunde inte läsa skärmar eller ljudenheter. Kontrollera inspelningsmotorns installation.");
            return JsonSerializer.Deserialize<CatalogResult>(await File.ReadAllTextAsync(path, ct), CaptureJson.Options)
                ?? throw new IOException("Listan över inspelningskällor saknas.");
        }
        finally
        {
            if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(CancellationToken.None); }
            if (File.Exists(path)) File.Delete(path);
        }
    }

    public static async Task<CaptureClient> StartAsync(CaptureRequest request, CancellationToken ct = default)
    {
        Directory.CreateDirectory(request.OutputDirectory);
        var path = Path.Combine(request.OutputDirectory, "capture-request.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(request, CaptureJson.Options), ct);
        var info = StartInfo(); info.ArgumentList.Add("--record"); info.ArgumentList.Add(path);
        var process = Process.Start(info) ?? throw new IOException("Inspelningsmotorn kunde inte starta.");
        var client = new CaptureClient(process, request.OutputDirectory);
        try { await client.ready.Task.WaitAsync(TimeSpan.FromSeconds(60), ct); return client; }
        catch { await client.DisposeAsync(); throw; }
    }

    private bool IsOwnedPath(string path) => Path.GetFullPath(path).StartsWith(directory, StringComparison.OrdinalIgnoreCase)
        && !LinkGuard.IsLink(path, File.GetAttributes(path));

    private async Task PumpAsync()
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                if (line.Length > 65536) throw new IOException("Ogiltigt svar från inspelningsmotorn.");
                WorkerEvent? message;
                try { message = JsonSerializer.Deserialize<WorkerEvent>(line, CaptureJson.Options); }
                catch (JsonException) { continue; }
                if (message is null) continue;
                switch (message.Kind.ToLowerInvariant())
                {
                    case "ready": clock.Start(); ready.TrySetResult(); break;
                    case "snapshot":
                        if (message.Path is { } image && IsOwnedPath(image)) SnapshotSaved?.Invoke(image);
                        break;
                    case "warning":
                        if (message.Message is { Length: > 0 } warning) Warning?.Invoke(warning);
                        break;
                    case "completed":
                        clock.Stop();
                        if (message.Path is not { } resultPath || !IsOwnedPath(resultPath)) throw new IOException("Inspelningens resultat saknas.");
                        var result = JsonSerializer.Deserialize<CaptureResult>(await File.ReadAllTextAsync(resultPath), CaptureJson.Options)
                            ?? throw new IOException("Inspelningen kunde inte läsas.");
                        if (!IsOwnedPath(result.VideoPath) || result.AudioTracks.Any(a => !IsOwnedPath(a.Path))) throw new IOException("Inspelningen har en ogiltig filreferens.");
                        completed.TrySetResult(result);
                        break;
                    case "cancelled":
                        clock.Stop(); cancelNotice = message.Message;
                        completed.TrySetCanceled();
                        break;
                    case "failed": throw new IOException(message.Message ?? "Inspelningen misslyckades.");
                }
            }
            await process.WaitForExitAsync();
            if (!completed.Task.IsCompleted) throw new IOException("Inspelningsmotorn stängdes innan videon blev klar.");
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException)
        { ready.TrySetException(e); completed.TrySetException(e); }
    }

    // Drain continuously without retaining potentially large native diagnostic output.
    private static async Task DrainErrorsAsync(Process process)
    { while (await process.StandardError.ReadLineAsync() is not null) { } }

    public async Task CommandAsync(string command)
    {
        await commands.WaitAsync();
        try { if (!process.HasExited) { await process.StandardInput.WriteLineAsync(command); await process.StandardInput.FlushAsync(); } }
        finally { commands.Release(); }
    }
    // The worker adds its own folder. The two processes use different code pages, so a folder name with other letters than a-z would not arrive intact.
    public Task SnapshotAsync(string fileName) => CommandAsync("snapshot " + fileName);

    public async Task<CaptureResult> StopAsync()
    {
        await EndAsync("stop");
        return await completed.Task.WaitAsync(EndLimit);
    }
    /// <summary>Waits until the worker has let go of its files. Returns its message when it could not remove them all.</summary>
    public async Task<string?> CancelAsync()
    {
        await EndAsync("cancel");
        try { await completed.Task.WaitAsync(EndLimit); }
        catch (Exception e) when (ExpectedFailure.Is(e)) { /* The recording is discarded, so how it ended does not matter. */ }
        return cancelNotice;
    }
    private async Task EndAsync(string command)
    {
        if (completed.Task.IsCompleted) return;
        try { await CommandAsync(command); }
        catch (IOException) { /* The worker is already finishing by itself and has closed its pipe. Its own answer decides the outcome. */ }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!process.HasExited)
            {
                try { process.StandardInput.Close(); }
                catch (IOException) { /* An unsent command remains for a worker that has closed its pipe. */ }
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8)); }
                catch (TimeoutException) { process.Kill(true); await process.WaitForExitAsync(); }
            }
            await pump; await errors;
        }
        finally { process.Dispose(); commands.Dispose(); }
    }
}
