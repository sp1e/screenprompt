using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ScreenPrompt.Media;

public sealed class MediaEngine
{
    private readonly string ffmpeg;
    private readonly string ffprobe;
    private const string SizeMismatch = "Videobildens storlek stämmer inte med projektet. Inget sparades, eftersom övertäckningar kunde hamna fel.";
    public string? LastEncoder { get; private set; }
    public bool PreferHardwareEncoder { get; set; } = true;
    public TimeSpan JobTimeout { get; set; } = TimeSpan.FromMinutes(20);
    public MediaEngine(string? ffmpegPath = null, string? ffprobePath = null)
    {
        ffmpeg = ResolveTool(ffmpegPath, "ffmpeg"); ffprobe = ResolveTool(ffprobePath, "ffprobe");
    }

    public async Task<MediaInfo> ProbeAsync(string path, CancellationToken cancellationToken = default)
    {
        RequireFile(path);
        var json = await RunAsync(ffprobe, ["-v", "error", "-protocol_whitelist", "file,pipe", "-show_entries", "format=duration,start_time:stream=codec_type,width,height,duration:stream_side_data=rotation:stream_tags=rotate", "-of", "json", path], TimeSpan.FromSeconds(30), cancellationToken);
        using var data = JsonDocument.Parse(json);
        var root = data.RootElement;
        var streams = root.GetProperty("streams").EnumerateArray().ToArray();
        var video = streams.FirstOrDefault(s => s.TryGetProperty("codec_type", out var kind) && kind.GetString() == "video");
        var hasFormat = root.TryGetProperty("format", out var format);
        var duration = hasFormat ? Seconds(format, "duration") ?? await DurationFromPacketsAsync(path, Seconds(format, "start_time") ?? 0, cancellationToken) : 0;
        var width = video.ValueKind == JsonValueKind.Object && video.TryGetProperty("width", out var w) ? w.GetInt32() : 0;
        var height = video.ValueKind == JsonValueKind.Object && video.TryGetProperty("height", out var h) ? h.GetInt32() : 0;
        if (!double.IsFinite(duration) || duration <= 0) throw new InvalidDataException("Mediafilen saknar giltig längd.");
        // ffmpeg turns the picture before the filter graph, so projects and covers use the turned size.
        if (IsQuarterTurned(video)) (width, height) = (height, width);
        var audio = streams.Where(s => s.TryGetProperty("codec_type", out var kind) && kind.GetString() == "audio").ToArray();
        return new(duration, width, height, audio.Length) { AudioDurationSeconds = audio.Length > 0 ? Seconds(audio[0], "duration") : null };
    }

    private static double? Seconds(JsonElement item, string name) => item.TryGetProperty(name, out var value)
        && double.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var seconds) ? seconds : null;

    private static bool IsQuarterTurned(JsonElement video)
    {
        if (video.ValueKind != JsonValueKind.Object) return false;
        double degrees = 0;
        if (video.TryGetProperty("side_data_list", out var list))
            foreach (var item in list.EnumerateArray()) if (item.TryGetProperty("rotation", out var turned)) degrees = turned.GetDouble();
        if (degrees == 0 && video.TryGetProperty("tags", out var tags)) degrees = Seconds(tags, "rotate") ?? 0;
        return Math.Abs(Math.Abs(degrees) % 180 - 90) < 1;
    }

    /// <summary>Browser recordings are written as a live stream and never get a length in the header.</summary>
    private async Task<double> DurationFromPacketsAsync(string path, double start, CancellationToken cancellationToken)
    {
        var text = await RunAsync(ffprobe, ["-v", "error", "-protocol_whitelist", "file,pipe", "-show_entries", "packet=pts_time,duration_time", "-of", "csv=p=0", path], JobTimeout, cancellationToken, keepEnd: true);
        double first = double.PositiveInfinity, last = double.NegativeInfinity, end = 0;
        foreach (var line in text.Split('\n'))
        {
            var fields = line.Trim().Split(',');
            if (!double.TryParse(fields[0], CultureInfo.InvariantCulture, out var time)) continue;
            var length = fields.Length > 1 && double.TryParse(fields[1], CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            first = Math.Min(first, time); last = Math.Max(last, time); end = Math.Max(end, time + length);
        }
        // A single instant is a still picture, not a video with a length.
        return last > first ? end - start : 0;
    }

    public async Task ExtractFrameAsync(VideoProject project, double sourceSeconds, string outputPng, CancellationToken cancellationToken = default)
    {
        Timeline.Validate(project); var p = project.Snapshot();
        if (Timeline.SourceToOutput(p, sourceSeconds) is null) throw new ArgumentException("Bildrutan är bortklippt eller ligger utanför trimningen.");
        // Seek before decoding and keep only effects active at the requested SOURCE instant.
        // The decoded frame starts at t=0, so active effects are rebased to that single frame.
        p.Overlays = p.Overlays.Where(o => o.Start <= sourceSeconds && sourceSeconds < o.End).Select(o => o with { Start = 0, End = 1 }).ToList();
        p.Redactions = p.Redactions.Where(r => r.Start <= sourceSeconds && sourceSeconds < r.End).Select(r => r with { Start = 0, End = 1 }).ToList();
        var seek = Math.Max(0, sourceSeconds - 2);
        RequireDistinctOutput(p, outputPng);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPng))!);
        var temporary = TemporaryNear(outputPng, ".png");
        var script = TemporaryNear(outputPng, ".filters");
        try
        {
            List<string> args = ["-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-threads", "2", "-filter_complex_threads", "2", "-ss", N(seek), "-noaccurate_seek", "-protocol_whitelist", "file,pipe", "-i", p.SourcePath];
            var graph = AddVideoEffects(p, args, out var video, out _, frameOffset: sourceSeconds - seek);
            graph.Append($"[{video}]null[vout]");
            await File.WriteAllTextAsync(script, graph.ToString(), cancellationToken);
            args.AddRange(["-/filter_complex", script, "-map", "[vout]", "-frames:v", "1", "-an", "-map_metadata", "-1", "-threads", "2", temporary]);
            await RunAsync(ffmpeg, args, JobTimeout, cancellationToken);
            if (!File.Exists(temporary) || new FileInfo(temporary).Length == 0) throw new InvalidDataException("Ingen bildruta kunde hämtas.");
            if (!OverlaySequence.IsFullFramePng(temporary, p.Width, p.Height)) throw new InvalidDataException(SizeMismatch);
            cancellationToken.ThrowIfCancellationRequested(); File.Move(temporary, outputPng, true);
        }
        finally { DeleteTemporary(temporary); DeleteTemporary(script); }
    }

    public async Task ExportAsync(VideoProject project, string outputMp4, CancellationToken cancellationToken = default)
    {
        Timeline.Validate(project); var p = project.Snapshot(); var keep = Timeline.KeepRanges(p); RequireDistinctOutput(p, outputMp4);
        var info = await ProbeAsync(p.SourcePath, cancellationToken);
        if (info.Width != p.Width || info.Height != p.Height || Math.Abs(info.DurationSeconds - p.DurationSeconds) > Math.Max(.25, info.DurationSeconds * .001))
            throw new InvalidDataException("Projektets videodata stämmer inte med originalfilen.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputMp4))!);
        var temporary = TemporaryNear(outputMp4, ".mp4"); var script = TemporaryNear(outputMp4, ".filters");
        using var sequence = await OverlaySequence.CreateAsync(p, Path.GetDirectoryName(Path.GetFullPath(outputMp4))!, cancellationToken);
        try
        {
            List<string> args = ["-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-threads", "2", "-filter_complex_threads", "2", "-protocol_whitelist", "file,pipe", "-i", p.SourcePath];
            var graph = AddVideoEffects(p, args, out var video, out var nextInput, sequence?.ManifestPath);
            var audio = AddAudio(p, info.AudioStreamCount, args, graph, nextInput);
            // Retiming against SOURCE PTS avoids per-segment frame rounding accumulating
            // as A/V drift. Audio concatenates exact samples independently of video frames.
            var selection = string.Join("+", keep.Select(r => $"gte(t,{N(r.Start)})*lt(t,{N(r.End)})"));
            var removed = new StringBuilder(N(keep[0].Start));
            for (int i = 1; i < keep.Count; i++) removed.Append($"+gte(PTS*TB,{N(keep[i].Start)})*{N(keep[i].Start - keep[i - 1].End)}");
            graph.Append($"[{video}]settb=AVTB,select='{selection}',setpts='PTS-({removed})/TB',pad=ceil(iw/2)*2:ceil(ih/2)*2,setsar=1,format=yuv420p[vout]");
            if (audio is not null)
            {
                graph.Append(';');
                if (keep.Count > 1) { graph.Append($"[{audio}]asplit={keep.Count}"); for (int i = 0; i < keep.Count; i++) graph.Append($"[ai{i}]"); graph.Append(';'); }
                for (int i = 0; i < keep.Count; i++)
                {
                    var range = keep[i]; var inputAudio = keep.Count > 1 ? $"ai{i}" : audio;
                    graph.Append($"[{inputAudio}]atrim=start={N(range.Start)}:end={N(range.End)},asetpts=PTS-STARTPTS[a{i}];");
                }
                if (keep.Count == 1) graph.Append("[a0]anull[aout]");
                else { for (int i = 0; i < keep.Count; i++) graph.Append($"[a{i}]"); graph.Append($"concat=n={keep.Count}:v=0:a=1[aout]"); }
            }
            await File.WriteAllTextAsync(script, graph.ToString(), cancellationToken);
            args.AddRange(["-/filter_complex", script, "-map", "[vout]"]);
            if (audio is not null) args.AddRange(["-map", "[aout]", "-c:a", "aac", "-b:a", "192k"]); else args.Add("-an");
            args.AddRange(["-map_metadata", "-1", "-map_chapters", "-1", "-sn", "-dn", "-threads", "2", "-fps_mode:v", "vfr", "-enc_time_base:v", "1:1000000", "-t", N(keep.Sum(r => r.End - r.Start)), "-movflags", "+faststart"]);
            var encoder = PreferHardwareEncoder ? "h264_amf" : "libx264";
            try { await EncodeAsync(args, temporary, encoder, cancellationToken); LastEncoder = encoder; }
            catch (MediaProcessException) when (PreferHardwareEncoder)
            {
                DeleteTemporary(temporary);
                await EncodeAsync(args, temporary, "libx264", cancellationToken); LastEncoder = "libx264 (reserv efter misslyckad h264_amf)";
            }
            var result = await ProbeAsync(temporary, cancellationToken);
            if (Math.Abs(result.DurationSeconds - keep.Sum(r => r.End - r.Start)) > .12 || result.AudioStreamCount != (audio is null ? 0 : 1))
                throw new InvalidDataException("Exportens längd eller ljudspår stämmer inte med redigeringen.");
            if (result.AudioDurationSeconds is { } heard && Math.Abs(heard - keep.Sum(r => r.End - r.Start)) > .12)
                throw new InvalidDataException("Exportens ljud är inte lika långt som bilden.");
            if (result.Width != p.Width + p.Width % 2 || result.Height != p.Height + p.Height % 2) throw new InvalidDataException(SizeMismatch);
            await RunAsync(ffmpeg, ["-nostdin", "-v", "error", "-threads", "2", "-protocol_whitelist", "file,pipe", "-i", temporary, "-map", "0:v:0", "-map", "0:a?", "-f", "null", "-"], JobTimeout, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested(); File.Move(temporary, outputMp4, true);
        }
        finally { DeleteTemporary(temporary); DeleteTemporary(script); }
    }

    /// <summary>Cheap identity for current source selection and kept timeline; PCM bytes are identified separately by AudioSha256.</summary>
    public static string GetTranscriptionFingerprint(VideoProject project)
    {
        Timeline.Validate(project);
        var keep = Timeline.KeepRanges(project);
        object Identity(string path)
        {
            var full = Path.GetFullPath(path);
            var info = new FileInfo(full);
            return new { Length = info.Exists ? info.Length : -1L };
        }
        var names = new List<string>();
        if (project.TranscribeMicrophone) names.Add("microphone");
        if (project.TranscribeSystemAudio) names.Add("system");
        var sources = names.Select(name =>
        {
            var track = project.AudioTracks.SingleOrDefault(t => t.Name == name);
            return new { Name = name, File = track is null ? null : Identity(track.Path), Offset = track?.OffsetSeconds ?? 0 };
        }).ToArray();
        var json = JsonSerializer.Serialize(new
        {
            Version = 1, project.DurationSeconds, Keep = keep, Sources = sources,
            Mixed = project.AudioTracks.Count == 0 ? Identity(project.SourcePath) : null,
        });
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>Render only explicitly selected STT sources onto the kept timeline. Export mix choices never enter this graph.</summary>
    public async Task<TranscriptionAudio> PrepareTranscriptionAudioAsync(VideoProject project, string outputWav, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Timeline.Validate(project); var p = project.Snapshot(); var keep = Timeline.KeepRanges(p);
        RequireDistinctOutput(p, outputWav);
        if (!p.TranscribeMicrophone && !p.TranscribeSystemAudio) throw new InvalidOperationException("Välj minst en ljudkälla för transkribering.");
        var selected = new List<AudioTrack>();
        if (p.AudioTracks.Count == 0)
        {
            if (!p.TranscribeMicrophone || !p.TranscribeSystemAudio)
                throw new InvalidDataException("Importen har bara blandat originalljud. Välj båda källorna eller använd separata ljudfiler.");
            RequireFile(p.SourcePath);
            if ((await ProbeAsync(p.SourcePath, cancellationToken)).AudioStreamCount == 0)
                throw new InvalidDataException("Den importerade videon saknar ljud.");
            selected.Add(new("mixed", p.SourcePath));
        }
        else
        {
            foreach (var name in new[] { "microphone", "system" })
            {
                if (!(name == "microphone" ? p.TranscribeMicrophone : p.TranscribeSystemAudio)) continue;
                var track = p.AudioTracks.SingleOrDefault(t => t.Name == name)
                    ?? throw new InvalidDataException("En vald transkriberingskälla saknas. Välj en tillgänglig källa.");
                RequireFile(track.Path); WorkSession.EnsureNoLinks(Path.GetDirectoryName(Path.GetFullPath(track.Path))!);
                selected.Add(track);
            }
        }
        var fingerprint = GetTranscriptionFingerprint(p);
        var duration = keep.Sum(r => r.End - r.Start);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputWav))!);
        var temporary = TemporaryNear(outputWav, ".wav"); var script = TemporaryNear(outputWav, ".filters");
        try
        {
            List<string> args = ["-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-filter_complex_threads", "2"];
            var graph = new StringBuilder();
            for (int i = 0; i < selected.Count; i++)
            {
                var track = selected[i];
                args.AddRange(["-threads", "2", "-protocol_whitelist", "file,pipe", "-i", track.Path]);
                // Imported audio may start after the picture. Fill the gap before the clock is reset.
                graph.Append($"[{i}:a:0]aresample=16000{(track.Name == "mixed" ? ":async=1:first_pts=0" : "")},aformat=sample_fmts=fltp:channel_layouts=mono,");
                if (track.OffsetSeconds < 0) graph.Append($"atrim=start={N(-track.OffsetSeconds)},");
                graph.Append("asetpts=PTS-STARTPTS,");
                if (track.OffsetSeconds > 0) graph.Append($"adelay={N(track.OffsetSeconds * 1000)}:all=1,");
                graph.Append($"apad,atrim=duration={N(p.DurationSeconds)}[st{i}];");
            }
            for (int i = 0; i < selected.Count; i++) graph.Append($"[st{i}]");
            graph.Append($"amix=inputs={selected.Count}:duration=longest:dropout_transition=0:normalize=1[base];");
            if (keep.Count > 1)
            {
                graph.Append($"[base]asplit={keep.Count}");
                for (int i = 0; i < keep.Count; i++) graph.Append($"[split{i}]");
                graph.Append(';');
            }
            for (int i = 0; i < keep.Count; i++)
            {
                var label = keep.Count > 1 ? $"split{i}" : "base";
                graph.Append($"[{label}]atrim=start={N(keep[i].Start)}:end={N(keep[i].End)},asetpts=PTS-STARTPTS[part{i}];");
            }
            for (int i = 0; i < keep.Count; i++) graph.Append($"[part{i}]");
            graph.Append(keep.Count > 1 ? $"concat=n={keep.Count}:v=0:a=1[out]" : "anull[out]");
            await File.WriteAllTextAsync(script, graph.ToString(), cancellationToken);
            args.AddRange(["-/filter_complex", script, "-map", "[out]", "-vn", "-sn", "-dn", "-map_metadata", "-1",
                "-map_chapters", "-1", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", "-threads", "2", "-t", N(duration), temporary]);
            await RunAsync(ffmpeg, args, JobTimeout, cancellationToken);
            var prepared = await ProbeAsync(temporary, cancellationToken);
            if (prepared.AudioStreamCount != 1 || prepared.Width != 0 || Math.Abs(prepared.DurationSeconds - duration) > .002)
                throw new InvalidDataException("Transkriberingsljudets längd eller format stämmer inte.");
            if (GetTranscriptionFingerprint(p) != fingerprint)
                throw new IOException("Ljudkällan ändrades under förberedelsen. Försök igen när inspelningen är avslutad.");
            cancellationToken.ThrowIfCancellationRequested(); File.Move(temporary, outputWav, true);
            return new(outputWav, prepared.DurationSeconds, Array.AsReadOnly(selected.Select(t => t.Name).ToArray()), fingerprint);
        }
        finally { DeleteTemporary(temporary); DeleteTemporary(script); }
    }

    private Task<string> EncodeAsync(List<string> args, string output, string encoder, CancellationToken token)
    {
        var actual = new List<string>(args); actual.AddRange(["-c:v", encoder]);
        if (encoder == "libx264") actual.AddRange(["-preset", "veryfast", "-crf", "20"]);
        else actual.AddRange(["-quality", "speed", "-b:v", "6M"]);
        actual.Add(output); return RunAsync(ffmpeg, actual, JobTimeout, token);
    }

    private static StringBuilder AddVideoEffects(VideoProject p, List<string> args, out string label, out int nextInput, string? sequencePath = null, double? frameOffset = null)
    {
        // Native recording stays sparse/VFR. Normalize only this on-demand rendering job
        // so a static held frame exists at every cut, layer and privacy-mask boundary.
        var initial = frameOffset is { } offset
            ? $"[0:v:0]fps=30:start_time=0,tpad=stop_mode=clone:stop_duration=2,trim=start={N(offset)},setpts=PTS-STARTPTS[vbase];"
            : $"[0:v:0]fps=30:start_time=0,tpad=stop_mode=clone:stop_duration={N(p.DurationSeconds)},trim=duration={N(p.DurationSeconds)},setpts=PTS-STARTPTS[vbase];";
        var graph = new StringBuilder(initial); label = "vbase";
        var input = 1;
        if (sequencePath is not null)
        {
            args.AddRange(["-f", "concat", "-safe", "0", "-threads", "2", "-protocol_whitelist", "file,pipe", "-i", sequencePath]);
            graph.Append("[vbase][1:v:0]overlay=x=0:y=0:shortest=1:eof_action=repeat[vsequence];");
            label = "vsequence"; input++;
        }
        else foreach (var o in p.Overlays)
        {
            RequireFile(o.ImagePath);
            args.AddRange(["-loop", "1", "-threads", "2", "-protocol_whitelist", "file,pipe", "-i", o.ImagePath]);
            var next = $"vo{input}";
            graph.Append($"[{label}][{input}:v:0]overlay=x={o.X}:y={o.Y}:enable='gte(t,{N(o.Start)})*lt(t,{N(o.End)})':shortest=1:eof_action=repeat[{next}];");
            label = next; input++;
        }
        var index = 0;
        foreach (var r in p.Redactions)
        {
            var next = $"vr{index++}";
            graph.Append($"[{label}]drawbox=x={r.X}:y={r.Y}:w={r.Width}:h={r.Height}:color=black:t=fill:enable='gte(t,{N(r.Start)})*lt(t,{N(r.End)})'[{next}];");
            label = next;
        }
        nextInput = input; return graph;
    }

    private static string? AddAudio(VideoProject p, int nativeAudioCount, List<string> args, StringBuilder graph, int firstInput)
    {
        if (!p.IncludeMicrophone && !p.IncludeSystemAudio) return null;
        var selected = p.AudioTracks.Where(a => a.Name == "microphone" ? p.IncludeMicrophone : p.IncludeSystemAudio).ToArray();
        // The recorder's native AAC mix carries the authoritative A/V clock. Preserve it
        // when all actually recorded sources remain selected; remix sidecars only for a changed selection.
        if (nativeAudioCount > 0 && (p.AudioTracks.Count > 0 && selected.Length == p.AudioTracks.Count
            || p.AudioTracks.Count == 0 && p.IncludeMicrophone && p.IncludeSystemAudio))
        {
            graph.Append($"[0:a:0]aresample=48000:async=1:first_pts=0,aformat=sample_fmts=fltp:channel_layouts=stereo,apad,atrim=duration={N(p.DurationSeconds)}[abase];"); return "abase";
        }
        if (p.AudioTracks.Count == 0)
        {
            if (nativeAudioCount == 0) return null;
            throw new InvalidDataException("Separata ljudfiler saknas. Den blandade originalkällan kan inte delas upp.");
        }
        if (selected.Length == 0) return null;
        var input = firstInput;
        for (int i = 0; i < selected.Length; i++)
        {
            var track = selected[i]; RequireFile(track.Path); args.AddRange(["-threads", "2", "-protocol_whitelist", "file,pipe", "-i", track.Path]);
            graph.Append($"[{input + i}:a:0]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo,");
            if (track.OffsetSeconds < 0) graph.Append($"atrim=start={N(-track.OffsetSeconds)},");
            graph.Append("asetpts=PTS-STARTPTS,");
            if (track.OffsetSeconds > 0) graph.Append($"adelay={N(track.OffsetSeconds * 1000)}:all=1,");
            graph.Append($"apad,atrim=duration={N(p.DurationSeconds)}[at{i}];");
        }
        for (int i = 0; i < selected.Length; i++) graph.Append($"[at{i}]");
        graph.Append($"amix=inputs={selected.Length}:duration=longest:dropout_transition=0:normalize=1,atrim=duration={N(p.DurationSeconds)}[abase];");
        return "abase";
    }

    internal static async Task<string> RunAsync(string executable, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken cancellationToken, bool keepEnd = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromHours(24)) throw new ArgumentOutOfRangeException(nameof(timeout));
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Medieverktyget kunde inte startas.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); deadline.CancelAfter(timeout);
        var stdout = ReadBoundedAsync(process.StandardOutput, 2 * 1024 * 1024, keepEnd);
        var stderr = ReadBoundedAsync(process.StandardError, 64 * 1024);
        try { await process.WaitForExitAsync(deadline.Token); }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { }
            await process.WaitForExitAsync(CancellationToken.None); await Task.WhenAll(stdout, stderr);
            cancellationToken.ThrowIfCancellationRequested(); throw new TimeoutException("Mediejobbet tog för lång tid och avslutades.");
        }
        var output = await stdout; var error = await stderr;
        if (process.ExitCode != 0) throw new MediaProcessException(process.ExitCode, error);
        return output;
    }
    private static async Task<string> ReadBoundedAsync(StreamReader stream, int maximum, bool keepEnd = false)
    {
        var text = new StringBuilder(); var buffer = new char[4096]; int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            if (keepEnd) { text.Append(buffer, 0, read); if (text.Length > 2 * maximum) text.Remove(0, text.Length - maximum); continue; }
            var remaining = maximum - text.Length; if (remaining > 0) text.Append(buffer, 0, Math.Min(read, remaining));
        }
        return text.ToString();
    }
    internal static void RequireFile(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path) || LinkGuard.IsLink(path, File.GetAttributes(path)))
            throw new InvalidDataException("En nödvändig lokal mediafil saknas eller är en länk.");
    }
    private static void RequireDistinctOutput(VideoProject p, string output)
    {
        if (!Path.IsPathFullyQualified(output)) throw new ArgumentException("Exporten behöver en fullständig lokal filsökväg.");
        var target = Path.GetFullPath(output);
        foreach (var source in new[] { p.SourcePath }.Concat(p.AudioTracks.Select(a => a.Path)).Concat(p.Overlays.Select(o => o.ImagePath)).Concat(p.SelectedImagePaths))
            if (string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Exporten får inte ersätta projektets källmaterial.");
    }
    private static string TemporaryNear(string output, string extension) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, $".screenprompt-{Guid.NewGuid():N}.partial{extension}");
    internal static void DeleteTemporary(string path) { try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    internal static string N(double value) => value.ToString("0.#########", CultureInfo.InvariantCulture);
    private static string ResolveTool(string? requested, string name)
    {
        if (!string.IsNullOrWhiteSpace(requested)) return requested;
        var extension = OperatingSystem.IsWindows() ? ".exe" : "";
        var local = Path.Combine(AppContext.BaseDirectory, "tools", name + extension);
        return File.Exists(local) ? local : name + extension;
    }
}

public sealed class MediaProcessException(int exitCode, string diagnostic) : IOException(
    diagnostic.Contains("Unrecognized option", StringComparison.Ordinal) ? "Den installerade versionen av FFmpeg är för gammal. Installera version 7 eller senare."
        : "Medieverktyget misslyckades. Kontrollera källfiler och tillgängliga kodare.")
{
    public int ExitCode { get; } = exitCode;
    public string Diagnostic { get; } = diagnostic;
}
