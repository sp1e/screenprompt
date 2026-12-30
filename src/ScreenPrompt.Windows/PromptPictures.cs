using System.Drawing.Drawing2D;
using ScreenPrompt.Media;

namespace ScreenPrompt;

/// <summary>Reads a review picture within the app's limits.</summary>
internal static class PromptPicture
{
    public const int MaximumBytes = 32 * 1024 * 1024;
    public const long MaximumPixels = 40_000_000;

    /// <summary>Throws an error that ExpectedFailure.IsImage recognizes when the file is missing, a link, damaged or too large.</summary>
    public static Bitmap Load(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path) || new FileInfo(path).Length > MaximumBytes
            || LinkGuard.IsLink(path, File.GetAttributes(path))) throw new InvalidDataException();
        // Reading a thumbnail must not stop the review from replacing or removing the file.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var loaded = Image.FromStream(stream, false, true);
        if ((long)loaded.Width * loaded.Height > MaximumPixels) throw new InvalidDataException();
        return new Bitmap(loaded);
    }
}

/// <summary>Small pictures for a list. Each is empty at first and filled in when its file has been read, one file at a time outside the
/// window's thread. Nothing runs once every picture is read.</summary>
internal sealed class PromptThumbnails(Action changed) : IDisposable
{
    private const int Width = 192, Height = 108;
    private sealed record Entry(string Path, DateTime Written, Bitmap Picture) { public bool Dropped { get; set; } }
    private readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Entry> retired = [];
    private Task work = Task.CompletedTask;
    private bool disposed;

    /// <summary>Completed when every requested picture has been read.</summary>
    internal Task Work => work;

    /// <summary>The cache owns the picture. It stays valid until Keep is called without the path.</summary>
    public Image Get(string path)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var written = Written(path);
        if (entries.TryGetValue(path, out var known))
        {
            if (known.Written == written) return known.Picture;
            retired.Add(known);
        }
        var entry = new Entry(path, written, new Bitmap(Width, Height));
        entries[path] = entry;
        work = LoadAsync(work, entry);
        return entry.Picture;
    }

    /// <summary>Frees every picture that the list no longer shows.</summary>
    public void Keep(IEnumerable<string> paths)
    {
        var wanted = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in entries.Keys.Where(path => !wanted.Contains(path)).ToArray()) { retired.Add(entries[path]); entries.Remove(path); }
        foreach (var entry in retired) { entry.Dropped = true; entry.Picture.Dispose(); }
        retired.Clear();
    }

    private static DateTime Written(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); }
        catch (Exception e) when (ExpectedFailure.Is(e)) { return default; }
    }

    private async Task LoadAsync(Task previous, Entry entry)
    {
        await previous;
        if (disposed || entry.Dropped) return;
        try
        {
            using var small = await Task.Run(() => Shrink(entry.Path));
            if (disposed || entry.Dropped) return;
            using (var g = Graphics.FromImage(entry.Picture)) g.DrawImage(small, new Rectangle(0, 0, Width, Height));
            changed();
        }
        catch (Exception e) when (ExpectedFailure.IsImage(e))
        {
            // The row keeps an empty picture. Choosing it shows the explanation in the status line.
            System.Diagnostics.Debug.WriteLine($"Miniatyren kunde inte läsas: {entry.Path}: {e.Message}");
        }
    }

    private static Bitmap Shrink(string path)
    {
        using var full = PromptPicture.Load(path);
        var small = new Bitmap(Width, Height);
        var scale = Math.Min((double)Width / full.Width, (double)Height / full.Height);
        int width = Math.Max(1, (int)Math.Round(full.Width * scale)), height = Math.Max(1, (int)Math.Round(full.Height * scale));
        using var g = Graphics.FromImage(small);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(full, new Rectangle((Width - width) / 2, (Height - height) / 2, width, height));
        return small;
    }

    public void Dispose()
    {
        if (disposed) return;
        Keep([]);
        disposed = true;
    }
}
