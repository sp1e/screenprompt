using System.IO.Compression;
using System.Security.Cryptography;

namespace ScreenPrompt.Transcription;

public sealed class WhisperRuntime
{
    private static readonly SemaphoreSlim InstallGate = new(1, 1);
    private readonly string runtimeDirectory;
    private readonly string modelDirectory;
    private readonly HttpClient? client;
    public string ExecutablePath => Path.Combine(runtimeDirectory, "whisper-cli.exe");
    public string ModelPath => Path.Combine(modelDirectory, WhisperPins.ModelName);
    public bool IsInstalled
    {
        get
        {
            try
            {
                return CheckFile(ModelPath, WhisperPins.ModelBytes, WhisperPins.ModelSha256) &&
                    WhisperPins.RuntimeFiles.All(file => CheckFile(Path.Combine(runtimeDirectory, file.Name), file.Bytes, file.Sha256));
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    public WhisperRuntime(string runtimeDirectory, string modelDirectory) : this(runtimeDirectory, modelDirectory, null) { }

    public WhisperRuntime(string runtimeDirectory, string modelDirectory, HttpClient? client)
    {
        this.runtimeDirectory = Path.GetFullPath(runtimeDirectory);
        this.modelDirectory = Path.GetFullPath(modelDirectory);
        this.client = client;
    }

    public async Task InstallAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        await InstallGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var staging = Path.Combine(modelDirectory, ".install-" + Guid.NewGuid().ToString("N"));
        HttpClient? ownedClient = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(staging);
            var http = client ?? (ownedClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromMinutes(15) });
            if (!WhisperPins.RuntimeFiles.All(file => CheckFile(Path.Combine(runtimeDirectory, file.Name), file.Bytes, file.Sha256)))
            {
                var zipPath = Path.Combine(staging, "runtime.zip");
                await DownloadAsync(http, WhisperPins.RuntimeUrl, zipPath, WhisperPins.ArchiveBytes, WhisperPins.ArchiveSha256, progress, cancellationToken).ConfigureAwait(false);
                using var archive = ZipFile.OpenRead(zipPath);
                foreach (var file in WhisperPins.RuntimeFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var entry = archive.GetEntry("Release/" + file.Name) ?? throw new InvalidDataException("Motorpaketet saknar en nödvändig fil.");
                    if (entry.Length != file.Bytes) throw new InvalidDataException("Motorfilen har fel storlek.");
                    var destination = Path.Combine(staging, file.Name);
                    await using (var input = entry.Open())
                    await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                    await VerifyFileAsync(destination, file.Bytes, file.Sha256, cancellationToken).ConfigureAwait(false);
                }
                Directory.CreateDirectory(runtimeDirectory);
                // Publishing each already-verified file is atomic. IsInstalled checks the complete set.
                foreach (var file in WhisperPins.RuntimeFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    File.Move(Path.Combine(staging, file.Name), Path.Combine(runtimeDirectory, file.Name), true);
                }
                await File.WriteAllTextAsync(Path.Combine(runtimeDirectory, "LICENSE-whisper.cpp.txt"), WhisperPins.EngineLicense, cancellationToken).ConfigureAwait(false);
            }
            if (!CheckFile(ModelPath, WhisperPins.ModelBytes, WhisperPins.ModelSha256))
            {
                var partial = Path.Combine(staging, WhisperPins.ModelName + ".partial");
                await DownloadAsync(http, WhisperPins.ModelUrl, partial, WhisperPins.ModelBytes, WhisperPins.ModelSha256, progress, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(partial, ModelPath, true);
            }
            await File.WriteAllTextAsync(Path.Combine(modelDirectory, "LICENSE-model.txt"), WhisperPins.ModelLicense, cancellationToken).ConfigureAwait(false);
            progress?.Report("Lokal motor och modell är kontrollerade och klara.");
        }
        finally
        {
            try { ownedClient?.Dispose(); DeleteFolder(staging); }
            finally { InstallGate.Release(); }
        }
    }

    /// <summary>A virus scanner or indexer can hold a file. A leftover folder must never replace the finished result.</summary>
    internal static void DeleteFolder(string? directory)
    {
        try { if (directory is not null && Directory.Exists(directory)) Directory.Delete(directory, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal static async Task DownloadAsync(HttpClient client, Uri uri, string destination, long expectedBytes, string expectedSha256, IProgress<string>? progress, CancellationToken token, TimeSpan? idleLimit = null)
    {
        // The client's own timeout ends with the response headers, so a silent connection would otherwise wait forever.
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
        try { await ReceiveAsync(client, uri, destination, expectedBytes, progress, idle, idleLimit ?? TimeSpan.FromSeconds(60)).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException("Nedladdningen stannade. Kontrollera anslutningen och försök igen."); }
        progress?.Report("Kontrollerar SHA-256 …");
        await VerifyFileAsync(destination, expectedBytes, expectedSha256, token).ConfigureAwait(false);
    }

    private static async Task ReceiveAsync(HttpClient client, Uri uri, string destination, long expectedBytes, IProgress<string>? progress, CancellationTokenSource idle, TimeSpan idleLimit)
    {
        var token = idle.Token;
        idle.CancelAfter(idleLimit);
        progress?.Report($"Hämtar {Path.GetFileName(uri.AbsolutePath)}: {expectedBytes:N0} byte. Nätverk behövs bara för installationen.");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException("Nedladdningen måste använda HTTPS.");
        if (response.Content.Headers.ContentLength is long length && length != expectedBytes) throw new InvalidDataException("Nedladdningen har fel storlek.");
        await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
        await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long total = 0;
            long nextReport = 0;
            int count;
            while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                idle.CancelAfter(idleLimit);
                total = checked(total + count);
                if (total > expectedBytes) throw new InvalidDataException("Nedladdningen är större än väntat.");
                await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                if (total >= nextReport) { progress?.Report($"Hämtat {total:N0} av {expectedBytes:N0} byte."); nextReport = total + 1_048_576; }
            }
            if (total != expectedBytes) throw new InvalidDataException("Nedladdningen är ofullständig.");
        }
    }

    internal static bool CheckFile(string path, long bytes, string sha256)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != bytes) return false;
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream)) == sha256;
    }

    internal static async Task VerifyFileAsync(string path, long bytes, string sha256, CancellationToken token)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != bytes) throw new InvalidDataException("Filens storlek stämmer inte med den låsta versionen.");
        await using var stream = File.OpenRead(path);
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
        if (hash != sha256) throw new InvalidDataException("Filens SHA-256 stämmer inte. Installera om den lokala motorn och modellen.");
    }
}
