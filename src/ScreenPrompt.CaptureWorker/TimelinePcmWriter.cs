using System.Buffers.Binary;

namespace ScreenPrompt.Capture;

/// <summary>
/// Streams SRL source PCM to a bounded WAV. The callback clock reconstructs silent gaps;
/// it is approximate arrival time, not the native AAC sample clock or video PTS.
/// </summary>
public sealed class TimelinePcmWriter : IDisposable
{
    public const int SampleRate = 48_000;
    public const int Channels = 2;
    public const int BytesPerFrame = Channels * sizeof(short);
    internal const int HeaderBytes = 44;
    private static readonly byte[] Silence = new byte[8192];
    private readonly object gate = new();
    private readonly FileStream stream;
    private readonly Func<double> clock;
    private readonly long maximumFrames;
    private long framesWritten;
    private bool disposed;
    private bool completed;

    public TimelinePcmWriter(string path, Func<double> elapsedClock, int maximumSeconds = 300)
    {
        ArgumentNullException.ThrowIfNull(elapsedClock);
        if (maximumSeconds is < 1 or > 300) throw new ArgumentOutOfRangeException(nameof(maximumSeconds));
        clock = elapsedClock;
        maximumFrames = (long)maximumSeconds * SampleRate;
        stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 64 * 1024);
        WriteHeader(0);
    }

    public double DurationSeconds { get { lock (gate) return framesWritten / (double)SampleRate; } }
    public long DataBytes { get { lock (gate) return framesWritten * BytesPerFrame; } }

    public void WritePacket(ReadOnlySpan<byte> pcm) => WritePacket(pcm, clock());

    public void WritePacket(ReadOnlySpan<byte> pcm, double packetEndSeconds)
    {
        if (!double.IsFinite(packetEndSeconds) || packetEndSeconds < 0) throw new ArgumentOutOfRangeException(nameof(packetEndSeconds));
        if (pcm.Length % BytesPerFrame != 0) throw new ArgumentException("PCM-paketet innehåller en ofullständig stereobildruta.", nameof(pcm));
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (completed || pcm.IsEmpty) return;
            long packetFrames = pcm.Length / BytesPerFrame;
            long requestedEnd = (long)Math.Min(maximumFrames, Math.Round(packetEndSeconds * SampleRate));
            long expectedStart = Math.Max(0, requestedEnd - packetFrames);
            // Ignore sub-20 ms arrival jitter. Larger gaps preserve silence instead of collapsing it.
            if (expectedStart - framesWritten > SampleRate / 50) PadTo(expectedStart);
            long writableFrames = Math.Min(packetFrames, maximumFrames - framesWritten);
            if (writableFrames <= 0) return;
            stream.Write(pcm[..checked((int)(writableFrames * BytesPerFrame))]);
            framesWritten += writableFrames;
        }
    }

    public void Complete(double durationSeconds)
    {
        if (!double.IsFinite(durationSeconds) || durationSeconds < 0) throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (completed) return;
            long finalFrames = (long)Math.Min(maximumFrames, Math.Round(durationSeconds * SampleRate));
            if (framesWritten > finalFrames)
            {
                framesWritten = finalFrames;
                stream.SetLength(44 + framesWritten * BytesPerFrame);
                stream.Position = stream.Length;
            }
            else PadTo(finalFrames);
            WriteHeader(framesWritten * BytesPerFrame);
            stream.Flush(true);
            completed = true;
        }
    }

    private void PadTo(long targetFrames)
    {
        long remainingBytes = (Math.Min(targetFrames, maximumFrames) - framesWritten) * BytesPerFrame;
        while (remainingBytes > 0)
        {
            int chunk = (int)Math.Min(Silence.Length, remainingBytes);
            stream.Write(Silence.AsSpan(0, chunk));
            remainingBytes -= chunk;
            framesWritten += chunk / BytesPerFrame;
        }
    }

    private void WriteHeader(long dataBytes)
    {
        long savedPosition = stream.Position;
        WriteHeader(stream, dataBytes);
        stream.Position = Math.Max(HeaderBytes, savedPosition);
    }

    internal static void WriteHeader(FileStream target, long dataBytes)
    {
        Span<byte> header = stackalloc byte[HeaderBytes];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], checked((uint)(36 + dataBytes)));
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header[20..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[22..], Channels);
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..], SampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(header[28..], SampleRate * BytesPerFrame);
        BinaryPrimitives.WriteUInt16LittleEndian(header[32..], BytesPerFrame);
        BinaryPrimitives.WriteUInt16LittleEndian(header[34..], 16);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[40..], checked((uint)dataBytes));
        target.Position = 0;
        target.Write(header);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            try
            {
                if (!completed) WriteHeader(framesWritten * BytesPerFrame);
            }
            finally
            {
                disposed = true;
                stream.Dispose();
            }
        }
    }
}
