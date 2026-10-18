using System.Net.Http.Headers;
using ScreenPrompt.Media;

namespace ScreenPrompt.Transcription;

public sealed class ExternalTranscriber : IDisposable
{
    private readonly Uri endpoint;
    private readonly string apiKey;
    private readonly string model;
    private readonly HttpClient client;
    private readonly bool ownsClient;

    public ExternalTranscriber(Uri endpoint, string apiKey, string model = "whisper-1", HttpClient? httpClient = null)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(endpoint.UserInfo) || !string.IsNullOrEmpty(endpoint.Fragment))
            throw new ArgumentException("Välj en fullständig HTTPS-adress utan inloggningsuppgifter.", nameof(endpoint));
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Length > 8192 || apiKey.Contains('\r') || apiKey.Contains('\n')) throw new ArgumentException("Ange en giltig API-nyckel.", nameof(apiKey));
        if (string.IsNullOrWhiteSpace(model) || model.Length > 200 || model.Any(char.IsControl)) throw new ArgumentException("Ange modellens namn.", nameof(model));
        this.endpoint = endpoint;
        this.apiKey = apiKey;
        this.model = model;
        // An injected client is a caller-owned trusted transport for isolated tests/custom configuration.
        client = httpClient ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(10) };
        ownsClient = httpClient is null;
    }

    public async Task<TranscriptDocument> TranscribeAsync(TranscriptionAudio audio, string language, bool explicitConsent, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        try { return await SendAsync(audio, language, explicitConsent, progress, cancellationToken).ConfigureAwait(false); }
        catch (HttpRequestException) { throw new InvalidOperationException("Den externa tjänsten kunde inte nås. Kontrollera adress och anslutning."); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw new TimeoutException("Den externa transkriberingen tog för lång tid och stoppades."); }
    }

    private async Task<TranscriptDocument> SendAsync(TranscriptionAudio audio, string language, bool explicitConsent, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (!explicitConsent) throw new InvalidOperationException("Godkänn extern överföring för detta jobb innan ljud skickas.");
        language = WaveInput.Language(language);
        WaveInput.ValidateMetadata(audio);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        var token = deadline.Token;
        // Lock the selected file against writers through both inspection and upload.
        await using var input = new FileStream(Path.GetFullPath(audio.Path), FileMode.Open, FileAccess.Read, FileShare.Read, 32768, true);
        if (input.Length > WaveInput.MaximumBytes) throw new InvalidDataException("Ljudfilen är för stor.");
        var details = await WaveInput.InspectAsync(audio.Path, token).ConfigureAwait(false);
        if (Math.Abs(details.Duration - audio.DurationSeconds) > 0.1) throw new InvalidDataException("Ljudlängden stämmer inte med tidslinjen.");
        if (details.IsSilent)
            return TranscriptJson.Empty(audio, details, language) with { Engine = "external:" + model, ModelSha256 = "" };
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var multipart = new MultipartFormDataContent();
        using var content = new StreamContent(input);
        content.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        multipart.Add(content, "file", "audio.wav");
        multipart.Add(new StringContent(model), "model");
        multipart.Add(new StringContent("verbose_json"), "response_format");
        if (language != "auto") multipart.Add(new StringContent(language), "language");
        request.Content = multipart;
        progress?.Report("Skickar de valda ljudkällorna till den valda externa tjänsten.");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Den externa tjänsten svarade med status {(int)response.StatusCode}.");
        if (response.RequestMessage?.RequestUri is Uri actual && actual != endpoint) throw new InvalidDataException("Den externa tjänsten försökte byta adress.");
        if (response.Content.Headers.ContentLength > TranscriptJson.MaximumResponseBytes) throw new InvalidDataException("Transkriberingssvaret är för stort.");
        await using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var bounded = new MemoryStream();
        var buffer = new byte[16384];
        int count;
        while ((count = await body.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            if (bounded.Length + count > TranscriptJson.MaximumResponseBytes) throw new InvalidDataException("Transkriberingssvaret är för stort.");
            bounded.Write(buffer, 0, count);
        }
        var document = TranscriptJson.Parse(bounded.ToArray(), audio, details, "external:" + model, "", external: true);
        progress?.Report("Det externa transkriptet är klart för granskning.");
        return document;
    }

    public void Dispose() { if (ownsClient) client.Dispose(); }
}
