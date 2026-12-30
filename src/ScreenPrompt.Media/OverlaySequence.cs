using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace ScreenPrompt.Media;

/// <summary>A single VFR PNG input avoids retaining and decoding every cumulative full-frame ink state at once.</summary>
internal sealed class OverlaySequence : IDisposable
{
    private readonly string directory;
    public string ManifestPath { get; }
    private OverlaySequence(string directory) { this.directory = directory; ManifestPath = Path.Combine(directory, "layers.ffconcat"); }

    public static async Task<OverlaySequence?> CreateAsync(VideoProject project, string outputDirectory, CancellationToken token)
    {
        if (project.Overlays.Count < 2) return null;
        var ordered = project.Overlays.OrderBy(o => o.Start).ToArray();
        var previousEnd = 0d;
        foreach (var item in ordered)
        {
            if (item.X != 0 || item.Y != 0 || item.Start < previousEnd || !IsFullFramePng(item.ImagePath, project.Width, project.Height)) return null;
            previousEnd = item.End;
        }
        var sequence = new OverlaySequence(Path.Combine(outputDirectory, ".screenprompt-layers-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(sequence.directory);
        try
        {
            var blank = Path.Combine(sequence.directory, "transparent.png"); WriteTransparentPng(blank, project.Width, project.Height);
            var text = new StringBuilder("ffconcat version 1.0\n"); var cursor = 0d; string last = blank;
            void Add(string path, double duration)
            {
                if (duration <= 0) return;
                var escaped = Path.GetFullPath(path).Replace('\\', '/').Replace("'", "'\\''", StringComparison.Ordinal);
                text.Append("file '").Append(escaped).Append("'\noption framerate 1000\nduration ").Append(MediaEngine.N(duration)).Append('\n'); last = path;
            }
            foreach (var item in ordered)
            {
                token.ThrowIfCancellationRequested(); Add(blank, item.Start - cursor); Add(item.ImagePath, item.End - item.Start); cursor = item.End;
            }
            Add(blank, project.DurationSeconds - cursor);
            var lastPath = Path.GetFullPath(last).Replace('\\', '/').Replace("'", "'\\''", StringComparison.Ordinal);
            text.Append("file '").Append(lastPath).Append("'\noption framerate 1000\n");
            await File.WriteAllTextAsync(sequence.ManifestPath, text.ToString(), token); return sequence;
        }
        catch { sequence.Dispose(); throw; }
    }

    internal static bool IsFullFramePng(string path, int width, int height)
    {
        MediaEngine.RequireFile(path);
        using var file = File.OpenRead(path); Span<byte> header = stackalloc byte[24];
        return file.Read(header) == header.Length && header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            && BinaryPrimitives.ReadInt32BigEndian(header[16..20]) == width && BinaryPrimitives.ReadInt32BigEndian(header[20..24]) == height;
    }

    private static void WriteTransparentPng(string path, int width, int height)
    {
        using var file = File.Create(path); file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width); BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height); header[8] = 8; header[9] = 6;
        Chunk(file, "IHDR", header);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, true))
        {
            var row = new byte[checked(width * 4 + 1)];
            for (int i = 0; i < height; i++) zlib.Write(row);
        }
        Chunk(file, "IDAT", compressed.ToArray()); Chunk(file, "IEND", []);
    }
    private static void Chunk(Stream output, string name, byte[] data)
    {
        Span<byte> integer = stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(integer, data.Length); output.Write(integer);
        var type = Encoding.ASCII.GetBytes(name); output.Write(type); output.Write(data);
        uint crc = 0xFFFFFFFF;
        void Update(byte value) { crc ^= value; for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1)); }
        foreach (var value in type) Update(value); foreach (var value in data) Update(value);
        BinaryPrimitives.WriteUInt32BigEndian(integer, crc ^ 0xFFFFFFFF); output.Write(integer);
    }
    public void Dispose() { try { if (Directory.Exists(directory)) Directory.Delete(directory, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
}
