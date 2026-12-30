using System.Collections.Specialized;
using System.Drawing.Imaging;
using ScreenPrompt.Media;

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
        var target = LeaseCopy(sourceFile, extension);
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

    private static string LeaseCopy(string sourceFile, string extension)
    {
        var target = Path.Combine(AppPaths.ClipboardCache, $"clip-{Guid.NewGuid():N}{extension}");
        File.Copy(sourceFile, target, false);
        // File.Copy keeps the source's time, but CleanStaleFiles counts seven days from the copy.
        File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
        return target;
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

    public static IReadOnlyList<string> CopyPromptBundle(string? text, IReadOnlyList<string> pngPaths)
    {
        ArgumentNullException.ThrowIfNull(pngPaths);
        if ((text?.Length ?? 0) > 131072 || pngPaths.Count > 64)
            throw new ArgumentException("Välj högst 64 bilder och en prompt under 131 072 tecken.");
        bool hasText = !string.IsNullOrWhiteSpace(text);
        if (!hasText && pngPaths.Count == 0) throw new ArgumentException("Skriv en prompt eller välj minst en bild.");
        foreach (var path in pngPaths)
            if (!File.Exists(path) || !Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
                throw new IOException("En vald PNG-bild saknas. Granska bildurvalet och försök igen.");
        Directory.CreateDirectory(AppPaths.ClipboardCache);
        CleanStaleFiles();
        var leases = new List<string>();
        try
        {
            foreach (var path in pngPaths)
            {
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var source = Image.FromStream(input, false, true);
                if (source.Width < 1 || source.Height < 1 || (long)source.Width * source.Height > 40_000_000)
                    throw new InvalidDataException("En vald bild är för stor. Beskär den i bildeditorn först.");
                // New pixels omit source metadata, alternate frames and embedded originals.
                // Keep only one decoded image at a time, regardless of selected image count.
                using var flattened = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(flattened))
                {
                    graphics.Clear(Color.Transparent);
                    // Explicit pixel rectangles avoid GDI+'s DPI-dependent physical-size conversion.
                    graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    graphics.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height),
                        0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
                }
                var lease = Path.Combine(AppPaths.ClipboardCache, $"clip-{Guid.NewGuid():N}.png");
                leases.Add(lease);
                flattened.Save(lease, ImageFormat.Png);
            }
            var data = new DataObject();
            if (hasText) data.SetData(DataFormats.UnicodeText, false, text!);
            if (leases.Count > 0)
            {
                var files = new StringCollection();
                files.AddRange(leases.ToArray()); data.SetFileDropList(files);
            }
            // One OLE transaction preserves text AND files; producer exit cannot invalidate the leases.
            Clipboard.SetDataObject(data, true, 5, 80);
            return leases;
        }
        catch
        {
            foreach (var lease in leases)
            {
                try { File.Delete(lease); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Own partial lease can expire later. */ }
            }
            throw;
        }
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
                || LinkGuard.IsLink(info.FullName, info.Attributes)
                || referenced.Contains(Path.GetFullPath(path))
                || info.LastWriteTimeUtc >= DateTime.UtcNow.AddDays(-7)) continue;
            try { info.Delete(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Retry next explicit copy/start. */ }
        }
    }
}
