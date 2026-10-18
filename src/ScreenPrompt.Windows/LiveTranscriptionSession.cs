using System.Buffers.Binary;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

namespace ScreenPrompt;

/// <summary>Optional rolling local preview. Final after-stop transcription remains authoritative.</summary>
internal sealed class LiveTranscriptionSession : IAsyncDisposable
{
    private readonly CancellationTokenSource cancellation;
    private readonly Task running;
    public LiveTranscriptionSession(string directory, bool microphone, bool system, string language,
        Func<double> elapsed, Action<string> report, CancellationToken lifetime)
    {
        cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        running = RunAsync(directory, microphone, system, language, elapsed, report, cancellation.Token);
    }

    private static async Task RunAsync(string directory, bool microphone, bool system, string language,
        Func<double> elapsed, Action<string> report, CancellationToken token)
    {
        try
        {
            if (!microphone && !system) { report("Livetext: välj minst en ljudkälla för transkribering."); return; }
            report("Lokal livetext väntar på de första 20 sekunderna. Full utskrift görs efter stopp.");
            var root = Path.Combine(directory, "live-preview"); Directory.CreateDirectory(root);
            double previousEnd = 0;
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(20), token);
                var end = Math.Min(300, Math.Floor(elapsed()));
                var start = Math.Max(previousEnd, end - 20);
                if (end - start < 1) continue;
                var selectedNames = new[] { "microphone", "system" }.Where(name => name == "microphone" ? microphone : system).ToArray();
                if (selectedNames.Any(name => !File.Exists(Path.Combine(directory, name + ".wav")) || new FileInfo(Path.Combine(directory, name + ".wav")).Length < 44))
                { report("Lokal livetext väntar på ljuddata från de valda källorna…"); continue; }
                var files = new List<string>();
                try
                {
                    var tracks = new List<AudioTrack>();
                    foreach (var name in selectedNames)
                    {
                        var target = Path.Combine(root, name + "-" + Guid.NewGuid().ToString("N") + ".wav");
                        files.Add(target);
                        await SnapshotPcmChunkAsync(Path.Combine(directory, name + ".wav"), target, start, end - start, token);
                        tracks.Add(new(name, target));
                    }
                    var wave = Path.Combine(root, "mono-" + Guid.NewGuid().ToString("N") + ".wav"); files.Add(wave);
                    var project = new VideoProject { SourcePath = tracks[0].Path, DurationSeconds = end - start,
                        Width = 1, Height = 1, AudioTracks = tracks, TranscribeMicrophone = microphone, TranscribeSystemAudio = system };
                    var audio = await new MediaEngine().PrepareTranscriptionAudioAsync(project, wave, token);
                    report("Bearbetar lokal livetext… Ingen ljuduppladdning.");
                    var transcript = await new WhisperTranscriber(TranscriptionServices.Runtime.ExecutablePath, TranscriptionServices.Runtime.ModelPath)
                        .TranscribeAsync(audio, language, null, token);
                    token.ThrowIfCancellationRequested();
                    var gap = start > previousEnd + 1 ? " Äldre livebitar hoppades över; slututskriften täcker hela ditt valda underlag." : "";
                    var text = string.IsNullOrWhiteSpace(transcript.Text) ? "Inget tal identifierat i den senaste biten." : transcript.Text;
                    if (text.Length > 600) text = text[..600] + "…";
                    report($"Preliminär lokal livetext {start:0}–{end:0} s: {text}{gap}");
                    previousEnd = end;
                }
                finally
                {
                    foreach (var file in files)
                        try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or TimeoutException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
        { if (!token.IsCancellationRequested) report("Livetexten stannade. Inspelningen fortsätter; prova lokal transkribering efter stopp."); }
    }

    internal static async Task SnapshotPcmChunkAsync(string source, string target, double start, double seconds, CancellationToken token)
    {
        if (!double.IsFinite(start) || start < 0 || !double.IsFinite(seconds) || seconds <= 0 || seconds > 30 || start + seconds > 301)
            throw new ArgumentException("Ogiltigt liveintervall.");
        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, FileOptions.Asynchronous);
        var header = new byte[44]; await input.ReadExactlyAsync(header, token);
        if (!header.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !header.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8)
            || !header.AsSpan(36, 4).SequenceEqual("data"u8) || BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(20)) != 1
            || BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(22)) != 2 || BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(24)) != 48000
            || BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(34)) != 16)
            throw new InvalidDataException("Livetext kräver inspelarens egna PCM-sidofiler.");
        var bytes = checked((long)Math.Round(seconds * 48000) * 4);
        var offset = checked(44 + (long)Math.Round(start * 48000) * 4);
        var available = Math.Max(0, Math.Min(bytes, (input.Length - Math.Min(offset, input.Length)) / 4 * 4));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), checked((uint)(36 + bytes)));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), checked((uint)bytes));
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536, FileOptions.Asynchronous);
        await output.WriteAsync(header, token); input.Position = offset;
        var buffer = new byte[65536];
        while (available > 0)
        {
            int count = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, available)), token);
            if (count == 0) break;
            await output.WriteAsync(buffer.AsMemory(0, count), token); available -= count; bytes -= count;
        }
        Array.Clear(buffer);
        while (bytes > 0)
        {
            var count = (int)Math.Min(buffer.Length, bytes);
            await output.WriteAsync(buffer.AsMemory(0, count), token); bytes -= count;
        }
    }

    public async ValueTask DisposeAsync()
    {
        cancellation.Cancel();
        try { await running; }
        finally { cancellation.Dispose(); }
    }
}
