using System.Buffers.Binary;
using ScreenPrompt.Capture;

namespace ScreenPrompt.CaptureWorker;

public static class CaptureFiles
{
    /// <summary>True when the file holds a complete index and complete media, so a player can open it.</summary>
    public static bool IsFinishedMp4(string path)
    {
        try
        {
            using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Span<byte> header = stackalloc byte[16];
            bool index = false, media = false;
            long position = 0;
            while (position < file.Length)
            {
                file.Position = position;
                int read = file.ReadAtLeast(header, 16, throwOnEndOfStream: false);
                if (read < 8) return false;
                long size = BinaryPrimitives.ReadUInt32BigEndian(header);
                if (size == 1 && read == 16) size = BinaryPrimitives.ReadInt64BigEndian(header[8..]);
                if (size < 8 || size > file.Length - position) return false;
                index |= header[4..8].SequenceEqual("moov"u8);
                media |= header[4..8].SequenceEqual("mdat"u8) && size > 16;
                position += size;
            }
            return index && media;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Gives a WAV that was cut off a header that matches the samples on disk. False when the file cannot be used.</summary>
    public static bool TryRepairWave(string path)
    {
        try
        {
            using FileStream file = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            long frames = Math.Max(0, file.Length - TimelinePcmWriter.HeaderBytes) / TimelinePcmWriter.BytesPerFrame;
            TimelinePcmWriter.WriteHeader(file, frames * TimelinePcmWriter.BytesPerFrame);
            file.SetLength(TimelinePcmWriter.HeaderBytes + frames * TimelinePcmWriter.BytesPerFrame);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Deletes every file it can. False when something is left on disk.</summary>
    public static bool TryDelete(IEnumerable<string> paths)
    {
        bool all = true;
        foreach (string path in paths)
        {
            try { File.Delete(path); }
            catch (DirectoryNotFoundException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { all = false; }
        }
        return all;
    }
}
