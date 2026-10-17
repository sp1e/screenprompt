namespace ScreenPrompt.Media;

/// <summary>Only app-created session directories are eligible for cleanup. The open lock protects live work.</summary>
public sealed class WorkSession : IDisposable
{
    private FileStream? lease;
    public string DirectoryPath { get; }
    public WorkSession(string root)
    {
        root = Path.GetFullPath(root); Directory.CreateDirectory(root); EnsureNoLinks(root);
        Cleanup(root);
        DirectoryPath = Path.Combine(root, "session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(Path.Combine(DirectoryPath, ".screenprompt-session"), "ScreenPrompt work session v1");
        lease = new FileStream(Path.Combine(DirectoryPath, ".active"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    }

    public void Dispose()
    {
        var current = Interlocked.Exchange(ref lease, null); current?.Dispose();
        // Inactive work is cleaned by the bounded cache policy, never by destroying a clipboard lease.
        GC.SuppressFinalize(this);
    }

    /// <summary>The size budget is soft while active leases alone exceed it; live work is never evicted.</summary>
    public static void Cleanup(string root, TimeSpan? maxAge = null, long maxBytes = 5L * 1024 * 1024 * 1024)
    {
        var age = maxAge ?? TimeSpan.FromDays(7);
        if (age < TimeSpan.Zero || maxBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        root = Path.GetFullPath(root); if (!Directory.Exists(root)) return; EnsureNoLinks(root);
        List<(string Path, DateTime Stamp, long Bytes)> inactive = [];
        long activeBytes = 0;
        foreach (var folder in Directory.EnumerateDirectories(root, "session-*", SearchOption.TopDirectoryOnly))
        {
            try
            {
                if (HasLinks(folder) || !IsOwnedSession(folder)) continue;
                var bytes = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
                if (!CanLock(folder)) { activeBytes = checked(activeBytes + bytes); continue; }
                inactive.Add((folder, Directory.GetLastWriteTimeUtc(folder), bytes));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OverflowException) { }
        }
        var total = inactive.Aggregate(activeBytes, (n, item) => checked(n + item.Bytes));
        foreach (var item in inactive.OrderBy(i => i.Stamp))
        {
            if (DateTime.UtcNow - item.Stamp <= age && total <= maxBytes) continue;
            try
            {
                // Re-check ownership and exclusive lock immediately before deletion.
                if (HasLinks(item.Path) || !IsOwnedSession(item.Path) || !CanLock(item.Path)) continue;
                Directory.Delete(item.Path, true); total -= item.Bytes;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static void EnsureNoLinks(string path)
    {
        for (var current = new DirectoryInfo(Path.GetFullPath(path)); current is not null; current = current.Parent)
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Arbetsmappen får inte ligga i en kataloglänk.");
    }
    private static bool IsOwnedSession(string path) => Guid.TryParseExact(Path.GetFileName(path)["session-".Length..], "N", out _)
        && File.Exists(Path.Combine(path, ".screenprompt-session")) && File.ReadAllText(Path.Combine(path, ".screenprompt-session")) == "ScreenPrompt work session v1";
    private static bool CanLock(string folder)
    {
        try { using var stream = new FileStream(Path.Combine(folder, ".active"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
    private static bool HasLinks(string folder)
    {
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return true;
        var pending = new Stack<string>(); pending.Push(folder);
        while (pending.TryPop(out var directory)) foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0) return true;
            if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
        }
        return false;
    }
}
