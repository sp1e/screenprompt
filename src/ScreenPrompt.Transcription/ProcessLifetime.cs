using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ScreenPrompt.Transcription;

// The job closes all attached children if this owning app exits unexpectedly.
internal sealed class ProcessLifetime : IDisposable
{
    private readonly SafeFileHandle job;

    internal ProcessLifetime()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Den lokala motorn kräver Windows.");
        job = CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid) throw new InvalidOperationException("Kunde inte skapa en skyddad motorprocess.");
        var info = new ExtendedLimitInformation();
        info.Basic.LimitFlags = 0x00002000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (!SetInformationJobObject(job, 9, ref info, (uint)Marshal.SizeOf<ExtendedLimitInformation>()))
        {
            job.Dispose();
            throw new InvalidOperationException("Kunde inte begränsa motorprocessens livstid.");
        }
    }

    internal void Attach(Process process)
    {
        if (!AssignProcessToJobObject(job, process.Handle)) throw new InvalidOperationException("Kunde inte koppla motorprocessens livstid till appen.");
    }

    public void Dispose() => job.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimitInformation
    {
        public BasicLimitInformation Basic;
        public IoCounters Io;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int informationClass, ref ExtendedLimitInformation information, uint length);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
}
