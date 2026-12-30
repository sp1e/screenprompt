using ScreenPrompt.Capture;
using ScreenPrompt.Media;

namespace ScreenPrompt.CaptureWorker;

public static class CaptureValidation
{
    public static void Validate(CaptureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Target is null || request.Target.Kind is not ("display" or "window" or "area"))
            throw new ArgumentException("Välj skärm, fönster eller område.");
        if (request.Target.Name is null || request.Target.Name.Length > 512)
            throw new ArgumentException("Inspelningsmålet är ogiltigt.");
        if (request.Target.Kind == "window" && request.Target.WindowHandle == 0)
            throw new ArgumentException("Fönstret saknas.");
        if (request.Target.Kind is "display" or "area" && string.IsNullOrWhiteSpace(request.Target.Name))
            throw new ArgumentException("Skärmen saknas.");
        if (request.Target.Kind == "area" && (request.Target.Width < 2 || request.Target.Height < 2 || request.Target.Width > 16_384 || request.Target.Height > 16_384))
            throw new ArgumentException("Områdets storlek är ogiltig.");
        if (request.Fps is < 1 or > 60 || request.MaxWidth is < 64 or > 7680 || request.MaxHeight is < 64 or > 4320)
            throw new ArgumentException("Bildfrekvensen eller bildstorleken är ogiltig.");
        if (request.MaximumSeconds is < 1 or > 300)
            throw new ArgumentException("Inspelningen får vara högst fem minuter.");
        if (request.MicrophoneDeviceId?.Length > 1024 || request.SystemAudioDeviceId?.Length > 1024)
            throw new ArgumentException("Ljudenheten är ogiltig.");
        ValidateOutputDirectory(request.OutputDirectory);
    }

    public static string ValidateOutputDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 512 || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Arbetsmappen måste ha en fullständig lokal sökväg.");
        string full = Path.GetFullPath(path);
        if (full.StartsWith("\\\\", StringComparison.Ordinal) || Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar) == full.TrimEnd(Path.DirectorySeparatorChar))
            throw new ArgumentException("Arbetsmappen är ogiltig.");
        for (DirectoryInfo? item = new(full); item is not null; item = item.Parent)
        {
            if (item.Exists && LinkGuard.IsLink(item.FullName, item.Attributes))
                throw new ArgumentException("Arbetsmappen får inte innehålla en omdirigerad länk.");
        }
        return full;
    }

    public static string SnapshotPath(string outputDirectory, string requestedPath)
    {
        // A bare file name lands in the recording folder, so the folder's own name never has to pass through the command stream.
        if (!string.IsNullOrWhiteSpace(requestedPath) && Path.GetFileName(requestedPath) == requestedPath) requestedPath = Path.Combine(outputDirectory, requestedPath);
        if (string.IsNullOrWhiteSpace(requestedPath) || requestedPath.Length > 768 || !Path.IsPathFullyQualified(requestedPath))
            throw new ArgumentException("Bildens sökväg är ogiltig.");
        string full = Path.GetFullPath(requestedPath);
        string root = ValidateOutputDirectory(outputDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !Path.GetExtension(full).Equals(".png", StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(full).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Bilden måste ligga i inspelningens arbetsmapp och vara PNG.");
        ValidateOutputDirectory(Path.GetDirectoryName(full)!);
        if (File.Exists(full)) throw new ArgumentException("Bildfilen finns redan.");
        return full;
    }
}
