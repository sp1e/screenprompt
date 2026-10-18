using System.Text.Json;
using ScreenPrompt.Media;

namespace ScreenPrompt.Transcription;

internal static class TranscriptJson
{
    internal const int MaximumResponseBytes = 4_194_304;
    internal const int MaximumTextCharacters = PromptWorkspace.MaximumTextCharacters - 1024;

    internal static TranscriptDocument Parse(ReadOnlyMemory<byte> bytes, TranscriptionAudio audio, WaveDetails details, string engine, string model, bool external = false)
    {
        if (bytes.Length > MaximumResponseBytes) throw new InvalidDataException("Transkriberingssvaret är för stort.");
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            var root = json.RootElement;
            var segments = new List<TranscriptSegment>();
            string language;
            string text;
            if (external)
            {
                text = root.GetProperty("text").GetString() ?? throw new InvalidDataException("Transkriptet saknar text.");
                language = root.TryGetProperty("language", out var lang) ? lang.GetString() ?? "auto" : "auto";
                if (root.TryGetProperty("segments", out var array))
                    ReadSegments(array, false);
            }
            else
            {
                if (root.GetProperty("params").GetProperty("translate").GetBoolean()) throw new InvalidDataException("Motorn översatte ljudet i stället för att transkribera det.");
                language = root.GetProperty("result").GetProperty("language").GetString() ?? "auto";
                ReadSegments(root.GetProperty("transcription"), true);
                text = string.Concat(segments.Select(s => s.Text));
            }
            if (text.Length > MaximumTextCharacters || string.IsNullOrWhiteSpace(language) || language.Length > 32) throw new InvalidDataException("Transkriptet är för stort eller har ogiltigt språk.");
            if (IsBlank(text)) { text = ""; segments.Clear(); }
            return new TranscriptDocument(text, Array.AsReadOnly(segments.ToArray()), language, engine, model, details.Sha256,
                Array.AsReadOnly(audio.SourceNames.ToArray()), audio.SourceFingerprint, DateTimeOffset.UtcNow);

            void ReadSegments(JsonElement array, bool milliseconds)
            {
                if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > PromptWorkspace.MaximumSegments) throw new InvalidDataException("Ogiltig segmentlista.");
                var totalText = 0;
                double previousStart = -1;
                foreach (var item in array.EnumerateArray())
                {
                    var from = milliseconds ? item.GetProperty("offsets").GetProperty("from").GetDouble() / 1000 : item.GetProperty("start").GetDouble();
                    var to = milliseconds ? item.GetProperty("offsets").GetProperty("to").GetDouble() / 1000 : item.GetProperty("end").GetDouble();
                    var value = item.GetProperty("text").GetString() ?? throw new InvalidDataException("Segmentet saknar text.");
                    totalText = checked(totalText + value.Length);
                    if (!double.IsFinite(from) || !double.IsFinite(to) || from < 0 || to < from || from < previousStart || to > details.Duration + 1 || totalText > MaximumTextCharacters)
                        throw new InvalidDataException("Transkriptets tider eller text är ogiltiga.");
                    segments.Add(new TranscriptSegment(from, to, value));
                    previousStart = from;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new InvalidDataException("Motorns transkriberingssvar är ogiltigt.", ex);
        }
    }

    internal static bool IsBlank(string text)
    {
        var remainder = text.Replace("[BLANK_AUDIO]", "", StringComparison.Ordinal).Replace("[_SILENCE_]", "", StringComparison.Ordinal);
        return string.IsNullOrWhiteSpace(remainder);
    }

    internal static TranscriptDocument Empty(TranscriptionAudio audio, WaveDetails details, string language) =>
        new("", Array.Empty<TranscriptSegment>(), language, "whisper.cpp " + WhisperPins.Version, WhisperPins.ModelSha256, details.Sha256,
            Array.AsReadOnly(audio.SourceNames.ToArray()), audio.SourceFingerprint, DateTimeOffset.UtcNow);
}
