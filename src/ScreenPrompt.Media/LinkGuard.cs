using System.Runtime.InteropServices;

namespace ScreenPrompt.Media;

/// <summary>Cloud folders such as OneDrive carry a reparse tag without pointing anywhere else. Only tags that redirect a name are links.</summary>
internal static class LinkGuard
{
    // Set for symbolic links, junctions, volume mount points and WSL links.
    private const uint NameSurrogate = 0x20000000;

    internal static bool IsLink(string path, FileAttributes attributes)
    {
        if ((attributes & FileAttributes.ReparsePoint) == 0) return false;
        // An unreadable tag counts as a link, so the protection never fails open.
        return !OperatingSystem.IsWindows() || ReadTag(path) is not { } tag || (tag & NameSurrogate) != 0;
    }

    private static uint? ReadTag(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!full.StartsWith(@"\\", StringComparison.Ordinal)) full = @"\\?\" + full;
        var handle = FindFirstFileW(full, out var data);
        if (handle == -1) return null;
        FindClose(handle);
        return (data.Attributes & (uint)FileAttributes.ReparsePoint) != 0 ? data.Tag : null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct FindData
    {
        public uint Attributes;
        public long Created, Accessed, Written;
        public uint SizeHigh, SizeLow, Tag, Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindFirstFileW(string path, out FindData data);
    [DllImport("kernel32.dll")]
    private static extern bool FindClose(nint handle);
}
