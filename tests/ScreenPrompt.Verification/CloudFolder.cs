using System.Runtime.InteropServices;

/// <summary>Marks a fixture folder the way OneDrive marks its root. No sync provider runs and the mark is removed on dispose.</summary>
internal sealed class CloudFolder : IDisposable
{
    private readonly string path;
    private CloudFolder(string path) => this.path = path;
    public static CloudFolder Register(string path)
    {
        var registration = new Registration { Size = (uint)Marshal.SizeOf<Registration>(), Name = "ScreenPrompt prov", Version = "1", Provider = new Guid("5f0f8a52-6d0a-4c39-8a51-0c8f0f6f7b11") };
        var policies = new Policies { Size = (uint)Marshal.SizeOf<Policies>(), Hydration = 3, Population = 3 };
        Marshal.ThrowExceptionForHR(CfRegisterSyncRoot(path, registration, policies, 0)); return new(path);
    }
    public static void ConvertFile(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        Marshal.ThrowExceptionForHR(CfConvertToPlaceholder(file.SafeFileHandle, 0, 0, 1, 0, 0));
    }
    /// <summary>Windows hides the cloud tag from most programs by default. Shows it in this process, so the check meets the harder case.</summary>
    public static IDisposable ShowTags() => new Restore(RtlSetProcessPlaceholderCompatibilityMode(2));
    private sealed class Restore(sbyte previous) : IDisposable { public void Dispose() => RtlSetProcessPlaceholderCompatibilityMode(previous); }
    public void Dispose() => Marshal.ThrowExceptionForHR(CfUnregisterSyncRoot(path));

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class Registration { public uint Size; public string? Name, Version; public nint Identity; public uint IdentityLength; public nint File; public uint FileLength; public Guid Provider; }
    [StructLayout(LayoutKind.Sequential)]
    private sealed class Policies { public uint Size; public ushort Hydration, HydrationModifier, Population, PopulationModifier; public uint InSync, HardLink, Placeholder; }
    [DllImport("ntdll.dll")]
    private static extern sbyte RtlSetProcessPlaceholderCompatibilityMode(sbyte mode);
    [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
    private static extern int CfRegisterSyncRoot(string path, Registration registration, Policies policies, uint flags);
    [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
    private static extern int CfUnregisterSyncRoot(string path);
    [DllImport("cldapi.dll")]
    private static extern int CfConvertToPlaceholder(SafeHandle file, nint identity, uint identityLength, uint flags, nint usn, nint overlapped);
}
