using System.Security.Cryptography;
using System.Text.Json;

namespace ScreenPrompt.Media;

/// <summary>Encoder is null when the file was already there and nobody remembers what made it.</summary>
public sealed record EditedVideoFile(string Path, string? Encoder);

/// <summary>The exported video of a project. The same edits give the same file, so a video is rendered once however many times it is
/// played, copied or saved.</summary>
public sealed class EditedVideo(MediaEngine engine, string directory)
{
    private readonly Dictionary<string, string> encoders = new(StringComparer.OrdinalIgnoreCase);

    public async Task<EditedVideoFile> EnsureAsync(VideoProject project, CancellationToken cancellationToken = default)
    {
        if (Timeline.KeptDuration(project) <= 0) throw new InvalidOperationException("Ingen video återstår efter klippen.");
        var path = Path.Combine(directory, $"edited-{Fingerprint(project)}.mp4");
        if (!File.Exists(path))
        {
            await engine.ExportAsync(project, path, cancellationToken);
            encoders[path] = engine.LastEncoder ?? "okänd";
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new(path, encoders.GetValueOrDefault(path));
    }

    /// <summary>Everything in the project counts except what never reaches the video. A new project field therefore counts until it is
    /// listed here: an extra render costs time, a missed one would show old picture or sound.</summary>
    internal static string Fingerprint(VideoProject project)
    {
        var video = project.Snapshot();
        video.Prompt = new();
        video.SelectedImagePaths = []; video.TakenPictures = [];
        video.Bookmarks = [];
        video.TranscribeMicrophone = video.TranscribeSystemAudio = true;
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(video)));
    }
}
