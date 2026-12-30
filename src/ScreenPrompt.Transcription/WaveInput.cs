using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using ScreenPrompt.Media;

namespace ScreenPrompt.Transcription;

internal sealed record WaveDetails(double Duration, bool IsSilent, string Sha256);

internal static class WaveInput
{
    private const long MaximumDataBytes = (long)(TranscriptionLimits.AcceptedSeconds * 32_000);
    internal const long MaximumBytes = MaximumDataBytes + 65_536;

    internal static string Language(string language) => language is "auto" or "sv" or "en" ? language : throw new ArgumentException("Välj automatiskt språk, svenska eller engelska.", nameof(language));

    internal static void ValidateMetadata(TranscriptionAudio audio)
    {
        ArgumentNullException.ThrowIfNull(audio);
        if (!double.IsFinite(audio.DurationSeconds) || audio.DurationSeconds <= 0) throw new InvalidDataException("Ljudets längd är ogiltig.");
        if (audio.DurationSeconds > TranscriptionLimits.AcceptedSeconds) throw new InvalidDataException(TranscriptionLimits.TooLong);
        if (audio.SourceNames.Count is < 1 or > 2 || audio.SourceNames.Any(s => s is not ("microphone" or "system" or "mixed")) ||
            audio.SourceNames.Distinct(StringComparer.Ordinal).Count() != audio.SourceNames.Count || audio.SourceNames.Contains("mixed") && audio.SourceNames.Count != 1 ||
            audio.SourceFingerprint is not { Length: 64 } || !audio.SourceFingerprint.All(char.IsAsciiHexDigit))
            throw new InvalidDataException("Ljudkällan saknar giltig information.");
    }

    internal static async Task<WaveDetails> InspectAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read, 32768, true);
        if (stream.Length is < 44 or > MaximumBytes) throw new InvalidDataException("Ljudfilen är tom eller för stor.");
        var header = new byte[12];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        if (Encoding.ASCII.GetString(header, 0, 4) != "RIFF" || Encoding.ASCII.GetString(header, 8, 4) != "WAVE" || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4, 4)) != stream.Length - 8)
            throw new InvalidDataException("Ljudfilens WAV-huvud är ogiltigt.");
        long dataOffset = -1, dataBytes = 0;
        var haveFormat = false;
        var chunk = new byte[8];
        while (stream.Position < stream.Length)
        {
            if (stream.Length - stream.Position < 8) throw new InvalidDataException("Ofullständig WAV-fil.");
            await stream.ReadExactlyAsync(chunk, token).ConfigureAwait(false);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(4));
            var end = checked(stream.Position + size);
            if (end > stream.Length) throw new InvalidDataException("WAV-filen är avklippt.");
            var name = Encoding.ASCII.GetString(chunk, 0, 4);
            if (name == "fmt ")
            {
                if (haveFormat || size < 16 || size > 4096) throw new InvalidDataException("Ogiltigt WAV-format.");
                var fmt = new byte[16];
                await stream.ReadExactlyAsync(fmt, token).ConfigureAwait(false);
                if (BinaryPrimitives.ReadUInt16LittleEndian(fmt) != 1 || BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(2)) != 1 ||
                    BinaryPrimitives.ReadUInt32LittleEndian(fmt.AsSpan(4)) != 16000 || BinaryPrimitives.ReadUInt32LittleEndian(fmt.AsSpan(8)) != 32000 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(12)) != 2 || BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(14)) != 16)
                    throw new InvalidDataException("Ljudet måste vara 16 kHz mono PCM16.");
                haveFormat = true;
            }
            else if (name == "data")
            {
                if (dataOffset >= 0 || size == 0 || size > MaximumDataBytes || size % 2 != 0) throw new InvalidDataException("Ogiltig WAV-ljuddata.");
                dataOffset = stream.Position;
                dataBytes = size;
            }
            stream.Position = end + (size & 1);
            if (stream.Position > stream.Length) throw new InvalidDataException("WAV-filens utfyllnad saknas.");
        }
        if (!haveFormat || dataOffset < 0) throw new InvalidDataException("WAV-filen saknar format eller ljuddata.");
        stream.Position = dataOffset;
        var buffer = new byte[32768];
        var remaining = dataBytes;
        var silent = true;
        while (remaining > 0)
        {
            var count = (int)Math.Min(remaining, buffer.Length);
            await stream.ReadExactlyAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            // Only digital zero / one quantization step is suppressed; this is not a speech detector.
            for (var i = 0; i < count; i += 2)
                if (Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(buffer.AsSpan(i, 2))) > 1) silent = false;
            remaining -= count;
        }
        stream.Position = 0;
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
        return new WaveDetails(dataBytes / 32000d, silent, hash);
    }
}
