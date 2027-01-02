using System.IO.Compression;
using System.Text.Json;

namespace ScreenPrompt.Media;

public static class ProjectStore
{
    public const long MaximumExpandedBytes = 5L * 1024 * 1024 * 1024;
    public const int MaximumEntries = 8192;
    public const int MaximumManifestBytes = 4 * 1024 * 1024;
    private sealed record Manifest(int Version, VideoProject Project);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, MaxDepth = 32 };

    public static async Task SaveAsync(VideoProject project, string destination, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); Timeline.Validate(project); _ = Timeline.KeepRanges(project);
        if (!Path.IsPathFullyQualified(destination)) throw new ArgumentException("Projektfilen behöver en fullständig lokal sökväg.");
        var source = project.Snapshot(); var portable = source.Snapshot();
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string Register(string path, string category)
        {
            MediaEngine.RequireFile(path); WorkSession.EnsureNoLinks(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var full = Path.GetFullPath(path);
            if (string.Equals(full, Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Projektet får inte ersätta sitt källmaterial.");
            if (files.TryGetValue(full, out var existing)) return existing;
            var extension = Path.GetExtension(full).ToLowerInvariant();
            if (extension.Length > 12 || extension.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '.')) extension = ".bin";
            var entry = $"media/{category}-{files.Count:D5}{extension}"; files.Add(full, entry); return entry;
        }
        portable.SourcePath = Register(source.SourcePath, "video");
        portable.AudioTracks = source.AudioTracks.Select(a => a with { Path = Register(a.Path, a.Name) }).ToList();
        portable.Overlays = source.Overlays.Select(o => o with { ImagePath = Register(o.ImagePath, "overlay") }).ToList();
        portable.SelectedImagePaths = source.SelectedImagePaths.Select(p => Register(p, "image")).ToList();
        portable.TakenPictures = source.TakenPictures.Select(t => t with { Path = Register(t.Path, "image") }).ToList();
        portable.Prompt.SelectedImagePaths = source.Prompt.SelectedImagePaths.Select(p => Register(p, "image")).ToList();
        Timeline.Validate(portable);
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(new Manifest(2, portable), JsonOptions);
        if (manifestBytes.Length > MaximumManifestBytes) throw new InvalidDataException("Projektmanifestet är för stort.");
        if (files.Count + 1 > MaximumEntries || files.Keys.Sum(p => new FileInfo(p).Length) + manifestBytes.Length > MaximumExpandedBytes) throw new InvalidDataException("Projektet överskrider fil- eller storleksgränsen.");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".screenprompt-" + Guid.NewGuid().ToString("N") + ".partial.zip");
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 128 * 1024, FileOptions.Asynchronous))
            {
                using var archive = new ZipArchive(file, ZipArchiveMode.Create, true);
                var manifest = archive.CreateEntry("manifest.json", CompressionLevel.Fastest);
                await using (var stream = manifest.Open()) await stream.WriteAsync(manifestBytes, cancellationToken);
                foreach (var pair in files)
                {
                    cancellationToken.ThrowIfCancellationRequested(); var entry = archive.CreateEntry(pair.Value, CompressionLevel.NoCompression);
                    await using var output = entry.Open();
                    await using var input = new FileStream(pair.Key, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await input.CopyToAsync(output, cancellationToken);
                }
            }
            cancellationToken.ThrowIfCancellationRequested(); File.Move(temporary, destination, true);
        }
        finally { MediaEngine.DeleteTemporary(temporary); }
    }

    public static async Task<VideoProject> OpenAsync(string archivePath, string extractionRoot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); MediaEngine.RequireFile(archivePath);
        extractionRoot = Path.GetFullPath(extractionRoot); Directory.CreateDirectory(extractionRoot); WorkSession.EnsureNoLinks(extractionRoot);
        var destination = Path.Combine(extractionRoot, "project-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination);
        try
        {
            await using var input = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var archive = new ZipArchive(input, ZipArchiveMode.Read);
            if (archive.Entries.Count == 0 || archive.Entries.Count > MaximumEntries) throw new InvalidDataException("Projektarkivet har ett ogiltigt antal filer.");
            long expanded = 0; var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested(); ValidateEntryName(entry.FullName);
                if (!names.Add(entry.FullName) || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException("Projektarkivet innehåller dubbletter eller länkar.");
                expanded = checked(expanded + entry.Length);
                if (expanded > MaximumExpandedBytes || entry.FullName == "manifest.json" && entry.Length > MaximumManifestBytes)
                    throw new InvalidDataException("Projektarkivet överskrider storleksgränsen.");
            }
            var manifestEntry = archive.GetEntry("manifest.json") ?? throw new InvalidDataException("Projektmanifest saknas.");
            Manifest manifest;
            await using (var stream = manifestEntry.Open()) manifest = await JsonSerializer.DeserializeAsync<Manifest>(stream, JsonOptions, cancellationToken) ?? throw new InvalidDataException("Projektmanifest är tomt.");
            if (manifest.Version is not (1 or 2) || manifest.Project is null) throw new InvalidDataException("Projektversionen stöds inte.");
            var p = manifest.Project;
            if (manifest.Version == 1) p.Prompt = new();
            Timeline.Validate(p); _ = Timeline.KeepRanges(p);
            string Resolve(string path)
            {
                ValidateEntryName(path);
                if (!path.StartsWith("media/", StringComparison.Ordinal) || !names.Contains(path)) throw new InvalidDataException("Projektet refererar en fil som saknas i arkivet.");
                var target = Path.GetFullPath(Path.Combine(destination, path.Replace('/', Path.DirectorySeparatorChar)));
                if (!target.StartsWith(destination + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Projektfilen lämnar extraktionsmappen.");
                return target;
            }
            p.SourcePath = Resolve(p.SourcePath);
            p.AudioTracks = p.AudioTracks.Select(a => a with { Path = Resolve(a.Path) }).ToList();
            p.Overlays = p.Overlays.Select(o => o with { ImagePath = Resolve(o.ImagePath) }).ToList();
            p.SelectedImagePaths = p.SelectedImagePaths.Select(Resolve).ToList();
            p.TakenPictures = p.TakenPictures.Select(t => t with { Path = Resolve(t.Path) }).ToList();
            p.Prompt.SelectedImagePaths = p.Prompt.SelectedImagePaths.Select(Resolve).ToList();
            Timeline.Validate(p);
            var referenced = new HashSet<string>(new[] { p.SourcePath }.Concat(p.AudioTracks.Select(a => a.Path)).Concat(p.Overlays.Select(o => o.ImagePath)).Concat(p.SelectedImagePaths), StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries.Where(e => e.FullName != "manifest.json"))
            {
                var target = Resolve(entry.FullName);
                if (!referenced.Contains(target)) throw new InvalidDataException("Projektarkivet innehåller en orefererad fil.");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.Asynchronous);
                await using var source = entry.Open();
                var buffer = new byte[128 * 1024]; long bytes = 0; int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    bytes = checked(bytes + read); if (bytes > entry.Length) throw new InvalidDataException("Arkivfilen expanderar mer än deklarerat.");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
                if (bytes != entry.Length) throw new InvalidDataException("Arkivfilen är avbruten.");
            }
            cancellationToken.ThrowIfCancellationRequested(); return p;
        }
        catch
        {
            if (Directory.Exists(destination)) Directory.Delete(destination, true);
            throw;
        }
    }

    private static void ValidateEntryName(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 220 || path.Contains('\\') || path.Contains(':') || Path.IsPathFullyQualified(path)
            || path.Split('/').Any(p => p is "" or "." or ".." || p.EndsWith('.') || p.EndsWith(' ') || p.Any(c => char.IsControl(c)))
            || path != "manifest.json" && !path.StartsWith("media/", StringComparison.Ordinal))
            throw new InvalidDataException("Projektarkivet innehåller en ogiltig filsökväg.");
    }
}
