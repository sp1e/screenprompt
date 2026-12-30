using System.Text.Json;
using ScreenPrompt.Media;

namespace ScreenPrompt.Transcription;

internal static class TranscriptJson
{
    internal const int MaximumResponseBytes = 4_194_304;
    internal const int MaximumTextCharacters = PromptWorkspace.MaximumTextCharacters - 1024;
    // The engine works in 30 second windows and can end the last segment after the audio: 0.7 seconds of speech gave an end at 2 seconds.
    private const double WindowSeconds = 30;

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
                if (root.TryGetProperty("segments", out var array) && array.ValueKind != JsonValueKind.Null)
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
                    // An external answer carries its full text separately, so a segment without usable times is only left out.
                    if (!milliseconds && !(HasNumber(item, "start") && HasNumber(item, "end"))) continue;
                    var from = milliseconds ? item.GetProperty("offsets").GetProperty("from").GetDouble() / 1000 : item.GetProperty("start").GetDouble();
                    var to = milliseconds ? item.GetProperty("offsets").GetProperty("to").GetDouble() / 1000 : item.GetProperty("end").GetDouble();
                    var value = item.GetProperty("text").GetString() ?? throw new InvalidDataException("Segmentet saknar text.");
                    totalText = checked(totalText + value.Length);
                    var validTimes = double.IsFinite(from) && double.IsFinite(to) && from >= 0 && to >= from && from >= previousStart && to <= details.Duration + WindowSeconds + 1;
                    if (!validTimes && !milliseconds) continue;
                    if (!validTimes || totalText > MaximumTextCharacters)
                        throw new InvalidDataException("Transkriptets tider eller text är ogiltiga.");
                    from = Math.Min(from, details.Duration); to = Math.Min(to, details.Duration);
                    segments.Add(new TranscriptSegment(from, to, value));
                    previousStart = from;
                }
            }

            static bool HasNumber(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var number) && number.ValueKind == JsonValueKind.Number;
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
