using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using ScreenPrompt.Media;

internal static class ExportProof
{
    // Keep process handles open through exit so final CPU times include child shutdown.
    // Enumeration follows parent IDs; unrelated applications are never included.
    private sealed class ProcessTree : IDisposable
    {
        private readonly Dictionary<int, Process> members = [];
        private readonly Dictionary<int, double> cpu = [];
        public long PeakWorkingSet { get; private set; }
        public long PeakPrivateBytes { get; private set; }
        public int Samples { get; private set; }
        public int DescendantCount => members.Count - 1;
        public double CpuSeconds => cpu.Values.Sum();
        public ProcessTree()
        {
            var current = Process.GetCurrentProcess();
            _ = current.Handle;
            members.Add(current.Id, current);
        }
        public void Sample()
        {
            var entries = Entries();
            bool added;
            do
            {
                added = false;
                foreach (var entry in entries)
                {
                    int id = (int)entry.ProcessId;
                    if (members.ContainsKey(id) || !members.ContainsKey((int)entry.ParentProcessId)) continue;
                    try
                    {
                        var process = Process.GetProcessById(id);
                        _ = process.Handle;
                        members.Add(id, process); added = true;
                    }
                    catch (ArgumentException) { } // Child finished before first observation.
                    catch (System.ComponentModel.Win32Exception) { }
                }
            } while (added);
            long working = 0, privateBytes = 0;
            foreach (var (id, process) in members)
            {
                process.Refresh();
                cpu[id] = process.TotalProcessorTime.TotalSeconds;
                try
                {
                    if (!process.HasExited)
                    {
                        var resident = process.WorkingSet64;
                        var committed = process.PrivateMemorySize64;
                        working += resident; privateBytes += committed;
                    }
                }
                catch (InvalidOperationException) when (process.HasExited) { } // Exit can race the memory query.
            }
            PeakWorkingSet = Math.Max(PeakWorkingSet, working);
            PeakPrivateBytes = Math.Max(PeakPrivateBytes, privateBytes);
            Samples++;
        }
        public void Dispose() { foreach (var process in members.Values) process.Dispose(); }
    }

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length != 3 || !Path.IsPathFullyQualified(args[1]) || !Path.IsPathFullyQualified(args[2]))
            throw new ArgumentException("Provide --export-proof ABSOLUTE_SYNTHETIC_VIDEO ABSOLUTE_REPORT_JSON");
        var engine = new MediaEngine();
        var info = await engine.ProbeAsync(args[1]);
        if (info.DurationSeconds < 120) throw new ArgumentException("Use the five-minute synthetic capture proof.");
        var directory = Path.Combine(Path.GetDirectoryName(args[2])!, "export-proof-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var output = Path.Combine(directory, "edited.mp4");
        var project = new VideoProject
        {
            SourcePath = args[1], Width = info.Width, Height = info.Height,
            DurationSeconds = info.DurationSeconds, TrimStart = 1, TrimEnd = info.DurationSeconds - 1,
            IncludeMicrophone = false, IncludeSystemAudio = false
        };
        project.Cuts.Add(new(60, 90));
        project.Redactions.Add(new(20, 40, 20, 20, 80, 60));
        using var tree = new ProcessTree();
        tree.Sample();
        var cpuBefore = tree.CpuSeconds;
        var timer = Stopwatch.StartNew();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        var exportTask = engine.ExportAsync(project, output, cancellation.Token);
        try
        {
            do { tree.Sample(); await Task.Delay(50); } while (!exportTask.IsCompleted);
            await exportTask;
        }
        finally
        {
            if (!exportTask.IsCompleted)
            {
                cancellation.Cancel();
                try { await exportTask; } catch (OperationCanceledException) { }
            }
        }
        tree.Sample();
        var elapsed = timer.Elapsed.TotalSeconds;
        var cpuSeconds = tree.CpuSeconds - cpuBefore;
        var result = await engine.ProbeAsync(output);
        var report = new
        {
            generatedAtUtc = DateTimeOffset.UtcNow,
            scope = "Synthetic existing video, no audio. Benchmark host plus only its observed FFmpeg/ffprobe descendants. Minimum 50 ms delay between snapshots, final CPU from retained handles. Very short unobserved children can be missed.",
            source = args[1], output, input = info, result,
            expectedSeconds = Timeline.OutputDuration(project),
            encoder = engine.LastEncoder,
            elapsedSeconds = elapsed, cpuSeconds,
            logicalProcessors = Environment.ProcessorCount,
            averageCpuPercent = 100 * cpuSeconds / elapsed / Environment.ProcessorCount,
            peakWorkingSetMiB = tree.PeakWorkingSet / 1048576d,
            peakPrivateMiB = tree.PeakPrivateBytes / 1048576d,
            tree.Samples, tree.DescendantCount,
            averageSampleIntervalSeconds = elapsed / tree.Samples,
            outputBytes = new FileInfo(output).Length,
            mediaAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(MediaEngine).Assembly.Location))),
            durationPassed = Math.Abs(result.DurationSeconds - Timeline.OutputDuration(project)) < .12
        };
        await File.WriteAllTextAsync(args[2], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(report));
        return report.durationPassed ? 0 : 1;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId;
        public UIntPtr DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Executable;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ProcessFirst(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ProcessNext(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);
    private static List<ProcessEntry> Entries()
    {
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var result = new List<ProcessEntry>();
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>(), Executable = "" };
            if (ProcessFirst(snapshot, ref entry)) do { result.Add(entry); } while (ProcessNext(snapshot, ref entry));
            return result;
        }
        finally { CloseHandle(snapshot); }
    }
}
