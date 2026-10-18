using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScreenPrompt.Media;

internal static partial class Program
{
    private static async Task RunTranscriptionProofs()
    {
        await Run("stt.selected-sidecars-independent-from-export-mix", async () =>
        {
            var p = SttModel(); p.IncludeMicrophone = false; p.IncludeSystemAudio = true;
            p.TranscribeMicrophone = true; p.TranscribeSystemAudio = false;
            var mic = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "stt-mic.wav"));
            var pcm = await DecodeAudio(mic.Path);
            Require(mic.SourceNames.SequenceEqual(new[] { "microphone" }) && Amplitude(pcm, 440, .3, .2) > .1 && Amplitude(pcm, 880, .3, .2) < .006, "STT follows wrong source");
            p.IncludeMicrophone = true; p.IncludeSystemAudio = false;
            var second = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "stt-mic-again.wav"));
            Require(mic.SourceFingerprint == second.SourceFingerprint, "Export-only choices changed STT fingerprint");
            p.TranscribeMicrophone = false; p.TranscribeSystemAudio = true;
            var system = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "stt-system.wav"));
            pcm = await DecodeAudio(system.Path);
            Require(Amplitude(pcm, 880, .7, .3) > .1 && Amplitude(pcm, 440, .7, .3) < .006, "Wrong isolated STT tone");
            Require(mic.SourceFingerprint != system.SourceFingerprint, "Source choice not fingerprinted");
        });
        await Run("stt.trim-cuts-offsets-silence-and-pcm-format", async () =>
        {
            var p = SttModel(); p.TrimStart = .25; p.TrimEnd = 2.75; p.Cuts = [new(.75, 1.25)]; p.TranscribeMicrophone = false;
            var audio = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "stt-cut.wav"));
            var pcm = await DecodeAudio(audio.Path);
            Require(Math.Abs(audio.DurationSeconds - 2) < .0001 && Math.Abs(pcm.Length / 48000d - 2) < .002, "Kept duration differs");
            Require(Rms(pcm, .03, .15) < .003 && Rms(pcm, .9, .2) < .003, "Leading/internal silence changed");
            Require(Amplitude(pcm, 880, .3, .15) > .1 && Amplitude(pcm, 880, 1.5, .2) > .1, "Source-time offsets lost");
            using var json = JsonDocument.Parse(await Tool("ffprobe", ["-v", "error", "-show_entries", "stream=codec_name,sample_rate,channels,bits_per_sample", "-of", "json", audio.Path]));
            var stream = json.RootElement.GetProperty("streams")[0];
            Require(stream.GetProperty("codec_name").GetString() == "pcm_s16le" && stream.GetProperty("sample_rate").GetString() == "16000"
                && stream.GetProperty("channels").GetInt32() == 1 && stream.GetProperty("bits_per_sample").GetInt32() == 16, "Wrong STT PCM format");
            p.TranscribeMicrophone = true; p.TranscribeSystemAudio = false; p.AudioTracks[0] = p.AudioTracks[0] with { OffsetSeconds = -.5 };
            var negative = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "stt-negative.wav"));
            pcm = await DecodeAudio(negative.Path);
            Require(Amplitude(pcm, 440, .1, .2) > .1 && Rms(pcm, 1.8, .15) < .003, "Negative offset/trailing padding differs");
        });
        await Run("stt.both-sources-and-silence-have-no-native-mix", async () =>
        {
            var p = SttModel(); p.IncludeMicrophone = p.IncludeSystemAudio = false;
            var both = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "stt-both.wav"));
            var pcm = await DecodeAudio(both.Path);
            Require(both.SourceNames.SequenceEqual(new[] { "microphone", "system" }), "Missing source declaration");
            Require(Amplitude(pcm, 440, .7, .2) > .04 && Amplitude(pcm, 880, .7, .2) > .04 && Amplitude(pcm, 330, .7, .2) < .006, "Native AAC entered STT");
            var silent = Path.Combine(root, "stt-silent-source.wav");
            await Tool("ffmpeg", ["-nostdin", "-v", "error", "-y", "-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo", "-t", "3", "-c:a", "pcm_s16le", silent]);
            p.AudioTracks = [new("microphone", silent)]; p.TranscribeSystemAudio = false;
            var silence = await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "stt-silence.wav"));
            Require(Rms(await DecodeAudio(silence.Path), .2, 2.5) < .001, "Silence gained sound");
        });
        await Run("stt.missing-none-and-imported-mixed-boundaries", async () =>
        {
            var p = SttModel(); var target = Path.Combine(root, "stt-boundary.wav"); p.AudioTracks.RemoveAt(0);
            await ThrowsAsync<InvalidDataException>(() => Engine.PrepareTranscriptionAudioAsync(p, target));
            p = SttModel(); p.AudioTracks[0] = new("microphone", Path.Combine(root, "missing.wav"));
            await ThrowsAsync<InvalidDataException>(() => Engine.PrepareTranscriptionAudioAsync(p, target));
            Require(!File.Exists(target), "Missing sidecar published output");
            p = SttModel(); p.TranscribeMicrophone = p.TranscribeSystemAudio = false;
            await ThrowsAsync<InvalidOperationException>(() => Engine.PrepareTranscriptionAudioAsync(p, target));
            p = Model(); p.TranscribeMicrophone = true; p.TranscribeSystemAudio = false;
            await ThrowsAsync<InvalidDataException>(() => Engine.PrepareTranscriptionAudioAsync(p, target));
            p.TranscribeSystemAudio = true; var mixed = await Engine.PrepareTranscriptionAudioAsync(p, target);
            Require(mixed.SourceNames.SequenceEqual(new[] { "mixed" }) && Amplitude(await DecodeAudio(target), 330, .4, .3) > .03, "Imported mix must be explicit");
        });
        await Run("stt.fingerprint-tracks-timeline-offset-and-source-length", async () =>
        {
            var p = SttModel(); p.TranscribeSystemAudio = false;
            async Task<string> Fingerprint() => (await Engine.PrepareTranscriptionAudioAsync(p, Path.Combine(root, "fingerprint.wav"))).SourceFingerprint;
            var baseline = await Fingerprint(); p.TrimStart = .1; var trim = await Fingerprint(); p.TrimStart = 0;
            p.AudioTracks[0] = p.AudioTracks[0] with { OffsetSeconds = .2 }; var offset = await Fingerprint();
            var alternate = Path.Combine(root, "alternate-microphone.wav"); WriteWave(alternate, 660, 2.8); p.AudioTracks[0] = new("microphone", alternate);
            Require(new[] { baseline, trim, offset, await Fingerprint() }.Distinct().Count() == 4, "Fingerprint misses selected content/timeline");
        });
        await Run("stt.real-ffmpeg-cancel-preserves-output-and-sources", async () =>
        {
            var p = SttModel(); p.DurationSeconds = 3600; var target = Path.Combine(root, "stt-cancel.wav"); await File.WriteAllTextAsync(target, "previous output");
            var before = await File.ReadAllBytesAsync(target);
            await ThrowsAsync<ArgumentException>(() => Engine.PrepareTranscriptionAudioAsync(p, p.AudioTracks[0].Path));
            using var cancellation = new CancellationTokenSource();
            var active = Engine.PrepareTranscriptionAudioAsync(p, target, cancellation.Token); var clock = Stopwatch.StartNew();
            while (!Directory.EnumerateFiles(root, ".screenprompt-*.partial.wav").Any(f => new FileInfo(f).Length > 44) && !active.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(1);
            Require(!active.IsCompleted, "Preparation finished before cancellation");
            cancellation.Cancel(); await ThrowsAsync<OperationCanceledException>(() => active);
            Require(Enumerable.SequenceEqual(before, await File.ReadAllBytesAsync(target)), "Cancellation replaced previous output");
            Require(!Directory.EnumerateFiles(root, ".screenprompt-*.partial*").Any(), "Partial STT file survived");
        });
        await Run("prompt.snapshot-isolation-and-bounds", () =>
        {
            var p = SttModel(); var original = Transcript(); p.Prompt.OriginalTranscript = original; p.Prompt.Draft = "Edited prompt";
            p.SelectedImagePaths = [Path.Combine(root, "overlay.png")]; p.Prompt.SelectedImagePaths = [p.SelectedImagePaths[0]];
            var copy = p.Snapshot(); copy.Prompt.Draft = "Changed"; copy.Prompt.SelectedImagePaths.Clear();
            Require(p.Prompt.Draft == "Edited prompt" && p.Prompt.SelectedImagePaths.Count == 1 && p.Prompt.OriginalTranscript.Text == original.Text, "Snapshot aliases workspace");
            Require(!ReferenceEquals(copy.Prompt.OriginalTranscript!.Segments, original.Segments) && !ReferenceEquals(copy.Prompt.OriginalTranscript.SourceNames, original.SourceNames), "Snapshot aliases transcript lists");
            var bad = p.Snapshot(); bad.Prompt.SelectedImagePaths.Add(Path.Combine(root, "unreviewed.png")); Throws<ArgumentException>(() => Timeline.Validate(bad));
            bad = p.Snapshot(); bad.Prompt.Draft = new string('x', PromptWorkspace.MaximumTextCharacters + 1); Throws<ArgumentException>(() => Timeline.Validate(bad));
            bad = p.Snapshot(); bad.Prompt.OriginalTranscript = original with { Segments = [new(double.NaN, 1, "Invalid")] }; Throws<ArgumentException>(() => Timeline.Validate(bad));
            return Task.CompletedTask;
        });
        await Run("prompt.original-input-freeze-and-external-model-identity", () =>
        {
            var segments = new[] { new TranscriptSegment(0, 1, "Original") }; var sources = new[] { "microphone" };
            var p = SttModel(); p.Prompt.OriginalTranscript = Transcript() with { Segments = segments, SourceNames = sources };
            segments[0] = new(0, 1, "Changed"); sources[0] = "system";
            Require(p.Prompt.OriginalTranscript.Segments[0].Text == "Original" && p.Prompt.OriginalTranscript.SourceNames[0] == "microphone", "Caller changed preserved original");
            Require(((IList<TranscriptSegment>)p.Prompt.OriginalTranscript.Segments).IsReadOnly, "Preserved segment collection is mutable");
            p.Prompt.OriginalTranscript = Transcript() with { Engine = "external:test-model", ModelSha256 = "" }; Timeline.Validate(p);
            p.Prompt.OriginalTranscript = Transcript() with { Engine = "local:whisper", ModelSha256 = "" };
            Throws<ArgumentException>(() => Timeline.Validate(p));
            return Task.CompletedTask;
        });
        await Run("prompt.manifest-and-text-size-rejection-preserve-project", async () =>
        {
            var p = SttModel(); var saved = Path.Combine(root, "prompt-size.screenprompt"); await ProjectStore.SaveAsync(p, saved);
            var before = await File.ReadAllBytesAsync(saved); p.Prompt.Draft = new string('x', PromptWorkspace.MaximumTextCharacters + 1);
            await ThrowsAsync<ArgumentException>(() => ProjectStore.SaveAsync(p, saved));
            Require(Enumerable.SequenceEqual(before, await File.ReadAllBytesAsync(saved)), "Invalid prompt replaced saved project");
            var huge = Path.Combine(root, "huge-manifest.screenprompt");
            using (var archive = ZipFile.Open(huge, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open()))
                writer.Write(new string(' ', ProjectStore.MaximumManifestBytes + 1));
            await ThrowsAsync<InvalidDataException>(() => ProjectStore.OpenAsync(huge, Path.Combine(root, "huge-manifest-open")));
            Require(!Directory.EnumerateDirectories(Path.Combine(root, "huge-manifest-open")).Any(), "Oversized manifest left extracted files");
        });
        await Run("prompt.project-v2-roundtrip-and-v1-empty-workspace", async () =>
        {
            var p = SttModel(); p.SelectedImagePaths = [Path.Combine(root, "overlay.png")];
            p.Prompt.OriginalTranscript = Transcript(); p.Prompt.Draft = "Edited draft"; p.Prompt.SelectedImagePaths = [p.SelectedImagePaths[0]];
            p.Prompt.Language = "sv"; var archive = Path.Combine(root, "prompt-v2.screenprompt"); await ProjectStore.SaveAsync(p, archive);
            var opened = await ProjectStore.OpenAsync(archive, Path.Combine(root, "prompt-opened"));
            Require(opened.Prompt.Draft == p.Prompt.Draft && opened.Prompt.OriginalTranscript!.Text == p.Prompt.OriginalTranscript.Text
                && opened.Prompt.OriginalTranscript.Segments.SequenceEqual(p.Prompt.OriginalTranscript.Segments), "Workspace text changed");
            Require(MediaEngine.GetTranscriptionFingerprint(opened) == MediaEngine.GetTranscriptionFingerprint(p), "Portable project changed logical source fingerprint");
            Require(opened.Prompt.SelectedImagePaths.SequenceEqual(opened.SelectedImagePaths) && File.Exists(opened.Prompt.SelectedImagePaths[0]), "Image not remapped");
            var legacy = Path.Combine(root, "prompt-v1.screenprompt");
            await RewriteManifest(archive, legacy, node => { node["Version"] = 1; node["Project"]!.AsObject().Remove("Prompt"); });
            var old = await ProjectStore.OpenAsync(legacy, Path.Combine(root, "legacy-opened"));
            Require(old.Prompt.OriginalTranscript is null && old.Prompt.Draft == "" && old.Prompt.SelectedImagePaths.Count == 0, "V1 invented transcript");
            var invalid = Path.Combine(root, "prompt-invalid.screenprompt");
            await RewriteManifest(archive, invalid, node => node["Project"]!["Prompt"]!["SelectedImagePaths"] = new JsonArray("media/not-reviewed.png"));
            await ThrowsAsync<ArgumentException>(() => ProjectStore.OpenAsync(invalid, Path.Combine(root, "prompt-invalid-open")));
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); var before = await File.ReadAllBytesAsync(archive);
            await ThrowsAsync<OperationCanceledException>(() => ProjectStore.SaveAsync(p, archive, cancellation.Token));
            Require(Enumerable.SequenceEqual(before, await File.ReadAllBytesAsync(archive)), "Cancelled save damaged project");
        });
    }
    private static VideoProject SttModel()
    {
        var p = Model(); p.AudioTracks = [new("microphone", Path.Combine(root, "microphone.wav")), new("system", Path.Combine(root, "system.wav"), .5)]; return p;
    }
    private static TranscriptDocument Transcript() => new(" Original transcript. ", new[] { new TranscriptSegment(0, 1, " Original transcript. ") },
        "en", "synthetic-verification", new string('a', 64), new string('b', 64), new[] { "microphone" }, new string('c', 64), DateTimeOffset.UtcNow);
    private static async Task RewriteManifest(string source, string destination, Action<JsonNode> edit)
    {
        using var input = ZipFile.OpenRead(source); using var output = ZipFile.Open(destination, ZipArchiveMode.Create);
        foreach (var entry in input.Entries)
        {
            var target = output.CreateEntry(entry.FullName); await using var to = target.Open(); await using var from = entry.Open();
            if (entry.FullName == "manifest.json") { var node = await JsonNode.ParseAsync(from) ?? throw new InvalidDataException(); edit(node); await JsonSerializer.SerializeAsync(to, node); }
            else await from.CopyToAsync(to);
        }
    }
}
