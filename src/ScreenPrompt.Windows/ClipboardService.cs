using System.Collections.Specialized;
using System.Drawing.Imaging;

namespace ScreenPrompt;

public static class ClipboardService
{
    public static void CopyImage(Bitmap rendered)
    {
        using var png = new MemoryStream();
        rendered.Save(png, ImageFormat.Png);
        png.Position = 0;
        var data = new DataObject();
        data.SetData(DataFormats.Bitmap, true, rendered);
        data.SetData("PNG", false, png);
        // Flush OLE data before returning so it survives editor AND producer process exit.
        Clipboard.SetDataObject(data, true, 5, 80);
    }

    public static void CopyText(string text) => Clipboard.SetDataObject(text, true, 5, 80);

    public static string CopyFile(string sourceFile)
    {
        var extension = Path.GetExtension(sourceFile).ToLowerInvariant();
        if (extension is not (".png" or ".mp4" or ".webm" or ".mov" or ".mkv"))
            throw new ArgumentException("Välj en PNG-bild eller en videofil (MP4, WebM, MOV, MKV).");
        Directory.CreateDirectory(AppPaths.ClipboardCache);
        CleanStaleFiles();
        var target = Path.Combine(AppPaths.ClipboardCache, $"clip-{Guid.NewGuid():N}{extension}");
        File.Copy(sourceFile, target, false);
        try
        {
            var files = new StringCollection { target };
            var data = new DataObject();
            data.SetFileDropList(files);
            Clipboard.SetDataObject(data, true, 5, 80);
            return target;
        }
        catch { File.Delete(target); throw; }
    }

    public static string CopyImageFile(Bitmap rendered)
    {
        Directory.CreateDirectory(AppPaths.ClipboardCache);
        CleanStaleFiles();
        var image = Path.Combine(AppPaths.ClipboardCache, $"clip-{Guid.NewGuid():N}.png");
        rendered.Save(image, ImageFormat.Png);
        // This file is itself the lease: do not copy a second version or remove it on editor close.
        try
        {
            var data = new DataObject();
            data.SetFileDropList(new StringCollection { image });
            Clipboard.SetDataObject(data, true, 5, 80);
            return image;
        }
        catch { File.Delete(image); throw; }
    }

    public static void CleanStaleFiles()
    {
        if (!Directory.Exists(AppPaths.ClipboardCache)) return;
        HashSet<string> referenced;
        try { referenced = Clipboard.GetFileDropList().Cast<string>().Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase); }
        catch (System.Runtime.InteropServices.ExternalException) { return; }
        var cache = Path.GetFullPath(AppPaths.ClipboardCache) + Path.DirectorySeparatorChar;
        foreach (var path in Directory.EnumerateFiles(AppPaths.ClipboardCache, "clip-*", SearchOption.TopDirectoryOnly))
        {
            var info = new FileInfo(path);
            if (!Path.GetFullPath(path).StartsWith(cache, StringComparison.OrdinalIgnoreCase)
                || info.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || referenced.Contains(Path.GetFullPath(path))
                || info.LastWriteTimeUtc >= DateTime.UtcNow.AddDays(-7)) continue;
            try { info.Delete(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Retry next explicit copy/start. */ }
        }
    }
}
