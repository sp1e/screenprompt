namespace ScreenPrompt.CaptureWorker;

/// <summary>A long recording on a slow disk can need more time to finish. Time runs out only when the files stop changing.</summary>
public sealed class StopDeadline(string directory, TimeSpan idleLimit, TimeSpan maximum)
{
    // The first check reads the files, so a slow disk never delays the stop command itself.
    private (long Bytes, long Stamp) last = (-1, -1);
    private TimeSpan changedAt;

    public bool HasExpired(TimeSpan elapsed)
    {
        // Checked first, so an unreachable disk cannot hold the worker alive.
        if (elapsed >= maximum) return true;
        var state = ReadState(directory);
        if (state != last) { last = state; changedAt = elapsed; }
        return elapsed - changedAt >= idleLimit;
    }

    private static (long Bytes, long Stamp) ReadState(string directory)
    {
        long bytes = 0, stamp = 0;
        try
        {
            foreach (string path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                FileInfo file = new(path);
                bytes += file.Length;
                stamp = Math.Max(stamp, file.LastWriteTimeUtc.Ticks);
            }
        }
        // Files may come and go while the recorder finishes. The next check reads them again.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return (bytes, stamp);
    }
}
