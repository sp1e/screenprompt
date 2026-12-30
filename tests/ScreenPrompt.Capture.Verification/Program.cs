using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenPrompt.Capture;
using ScreenPrompt.CaptureWorker;

string reportPath = args.Length == 1 ? Path.GetFullPath(args[0]) : Path.GetFullPath("artifacts/verification/capture-tests.json");
string root = Path.Combine(Path.GetDirectoryName(reportPath)!, "capture-data-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
List<object> results = [];
int failures = 0;

void Check(string name, Action action)
{
    try { action(); results.Add(new { Name = name, Passed = true }); Console.WriteLine("PASS " + name); }
    catch (Exception error) { failures++; results.Add(new { Name = name, Passed = false, Error = error.GetType().Name + ": " + error.Message }); Console.WriteLine("FAIL " + name + ": " + error.Message); }
}

Check("WAV header and separate synthetic channels", () =>
{
    string path = Path.Combine(root, "channels.wav");
    byte[] samples = new byte[48_000 * 4];
    for (int frame = 0; frame < 48_000; frame++)
    {
        BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(frame * 4), 12_000);
        BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(frame * 4 + 2), -6_000);
    }
    using (TimelinePcmWriter writer = new(path, () => 1)) { writer.WritePacket(samples); writer.Complete(1); }
    byte[] bytes = File.ReadAllBytes(path);
    Require(bytes.Length == 44 + samples.Length);
    Require(Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF");
    Require(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) == bytes.Length - 8);
    Require(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(24)) == 48_000);
    Require(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(22)) == 2);
    Require(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(34)) == 16);
    Require(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40)) == samples.Length);
    Require(bytes.AsSpan(44).SequenceEqual(samples));
});

Check("Leading and middle silence keep source packets on timeline", () =>
{
    string path = Path.Combine(root, "gaps.wav");
    byte[] tone = Tone(0.25, 1000);
    double clock = 1.25;
    using (TimelinePcmWriter writer = new(path, () => clock))
    {
        writer.WritePacket(tone);
        clock = 2.25;
        writer.WritePacket(tone);
        writer.Complete(3);
    }
    byte[] bytes = File.ReadAllBytes(path);
    Require(bytes.Length == 44 + 3 * 48_000 * 4);
    Require(Sample(bytes, 0.5) == 0);
    Require(Sample(bytes, 1.1) == 1000);
    Require(Sample(bytes, 1.6) == 0);
    Require(Sample(bytes, 2.1) == 1000);
    Require(Sample(bytes, 2.7) == 0);
});

Check("Entirely silent input receives final bounded duration", () =>
{
    string path = Path.Combine(root, "silence.wav");
    using (TimelinePcmWriter writer = new(path, () => 2))
    {
        writer.WritePacket([]);
        writer.Complete(2);
    }
    byte[] bytes = File.ReadAllBytes(path);
    Require(bytes.Length == 44 + 2 * 48_000 * 4);
    Require(bytes.AsSpan(44).IndexOfAnyExcept((byte)0) < 0);
});

Check("Overlapping callbacks never overwrite prior PCM or grow beyond duration", () =>
{
    string path = Path.Combine(root, "overlap.wav");
    using (TimelinePcmWriter writer = new(path, () => 0, 1))
    {
        writer.WritePacket(Tone(0.5, 1000), 0.5);
        writer.WritePacket(Tone(0.5, 2000), 0.5);
        writer.WritePacket(Tone(0.5, 3000), 0.5);
        writer.Complete(1000);
        Require(writer.DataBytes == 48_000 * 4);
    }
    byte[] bytes = File.ReadAllBytes(path);
    Require(Sample(bytes, 0.25) == 1000);
    Require(Sample(bytes, 0.75) == 2000);
    Require(bytes.Length == 44 + 48_000 * 4);
});

Check("Invalid PCM and clocks fail before mutation", () =>
{
    string path = Path.Combine(root, "invalid-pcm.wav");
    using TimelinePcmWriter writer = new(path, () => 0);
    Throws<ArgumentException>(() => writer.WritePacket(new byte[3], 1));
    Throws<ArgumentOutOfRangeException>(() => writer.WritePacket(new byte[4], double.NaN));
    Throws<ArgumentOutOfRangeException>(() => writer.Complete(double.PositiveInfinity));
    Require(writer.DataBytes == 0);
});

Check("Completion and disposal are idempotent and seal the writer", () =>
{
    string path = Path.Combine(root, "sealed.wav");
    TimelinePcmWriter writer = new(path, () => 1);
    writer.Complete(1);
    writer.Complete(2);
    writer.WritePacket(Tone(0.5, 2000));
    Require(writer.DurationSeconds == 1);
    writer.Dispose();
    writer.Dispose();
    Throws<ObjectDisposedException>(() => writer.WritePacket(new byte[4], 1));
});

Check("Request validation rejects invalid target and unbounded recording settings", () =>
{
    CaptureRequest Valid() => new() { Target = new CaptureTarget("window", "synthetic", 1), OutputDirectory = Path.Combine(root, "capture") };
    CaptureValidation.Validate(Valid());
    CaptureRequest unknown = Valid(); unknown.Target = new CaptureTarget("desktop-all", ""); Throws<ArgumentException>(() => CaptureValidation.Validate(unknown));
    CaptureRequest noHandle = Valid(); noHandle.Target = noHandle.Target with { WindowHandle = 0 }; Throws<ArgumentException>(() => CaptureValidation.Validate(noHandle));
    CaptureRequest tooLong = Valid(); tooLong.MaximumSeconds = 301; Throws<ArgumentException>(() => CaptureValidation.Validate(tooLong));
    CaptureRequest fast = Valid(); fast.Fps = 1000; Throws<ArgumentException>(() => CaptureValidation.Validate(fast));
    CaptureRequest huge = Valid(); huge.MaxWidth = int.MaxValue; Throws<ArgumentException>(() => CaptureValidation.Validate(huge));
    CaptureRequest area = Valid(); area.Target = new CaptureTarget("area", "synthetic", Width: -1, Height: 100); Throws<ArgumentException>(() => CaptureValidation.Validate(area));
});

Check("Snapshot path cannot escape output directory or overwrite an existing file", () =>
{
    string output = Path.Combine(root, "snapshot-root");
    Directory.CreateDirectory(output);
    string allowed = Path.Combine(output, "frame.png");
    Require(CaptureValidation.SnapshotPath(output, allowed) == allowed);
    Require(CaptureValidation.SnapshotPath(output, "frame.png") == allowed);
    foreach (string name in new[] { "..", ".", "C:frame.png", @"sub\frame.png", "frame.png:stream", "frame.txt" })
        Throws<ArgumentException>(() => CaptureValidation.SnapshotPath(output, name));
    Throws<ArgumentException>(() => CaptureValidation.SnapshotPath(output, Path.Combine(output, "..", "outside.png")));
    Throws<ArgumentException>(() => CaptureValidation.SnapshotPath(output, Path.Combine(output + "-other", "outside.png")));
    Throws<ArgumentException>(() => CaptureValidation.SnapshotPath(output, Path.Combine(output, "media.mp4")));
    File.WriteAllBytes(allowed, []);
    Throws<ArgumentException>(() => CaptureValidation.SnapshotPath(output, allowed));
    Throws<ArgumentException>(() => CaptureValidation.ValidateOutputDirectory("relative"));
    Throws<ArgumentException>(() => CaptureValidation.ValidateOutputDirectory(Path.GetPathRoot(root)!));
});

Check("Capture contract JSON keeps independent recording and transcription choices", () =>
{
    CaptureRequest request = new()
    {
        Target = new CaptureTarget("area", "display", X: -1920, Y: -200, Width: 800, Height: 600),
        OutputDirectory = root,
        Microphone = true,
        SystemAudio = true,
        TranscribeMicrophone = true,
        TranscribeSystemAudio = false,
        LowLatencyEncoder = true,
    };
    CaptureRequest copy = JsonSerializer.Deserialize<CaptureRequest>(JsonSerializer.Serialize(request, CaptureJson.Options), CaptureJson.Options)!;
    Require(copy.Target == request.Target && copy.SystemAudio && !copy.TranscribeSystemAudio);
    Require(!copy.UseHardwareEncoder && copy.LowLatencyEncoder);
    CaptureValidation.Validate(copy);
});

Check("Stop deadline waits while files change and ends when they stand still", () =>
{
    string output = Path.Combine(root, "stop-deadline");
    Directory.CreateDirectory(output);
    string video = Path.Combine(output, "recording.mp4");
    File.WriteAllBytes(video, new byte[10]);
    static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);
    StopDeadline deadline = new(output, At(20), At(120));
    Require(!deadline.HasExpired(At(0)) && !deadline.HasExpired(At(19)));
    File.AppendAllText(video, "more");
    Require(!deadline.HasExpired(At(21)));
    Require(!deadline.HasExpired(At(40)));
    // The index at the front is rewritten without changing the length.
    File.SetLastWriteTimeUtc(video, DateTime.UtcNow.AddSeconds(5));
    Require(!deadline.HasExpired(At(42)));
    Require(deadline.HasExpired(At(62)));
    using FileStream open = new(video, FileMode.Append, FileAccess.Write, FileShare.Read);
    for (int second = 63; second < 120; second++) { open.WriteByte(1); open.Flush(); Require(!deadline.HasExpired(At(second))); }
    open.WriteByte(1); open.Flush();
    Require(deadline.HasExpired(At(120)));
});

Check("Finished video is told apart from a file that was cut off", () =>
{
    string path = Path.Combine(root, "boxes.mp4");
    byte[] finished = [.. Box("ftyp", 16), .. Box("mdat", 2000), .. Box("moov", 300)];
    bool Finished(byte[] bytes) { File.WriteAllBytes(path, bytes); return CaptureFiles.IsFinishedMp4(path); }
    Require(Finished(finished));
    Require(!Finished(finished[..^10]));
    Require(!Finished([.. Box("ftyp", 16), .. Box("mdat", 2000)]));
    Require(!Finished([.. Box("ftyp", 16), .. Box("mdat", 0), .. Box("moov", 300)]));
    Require(!Finished([.. finished, 0, 0, 0]));
    Require(!Finished([]));
    byte[] large = [.. Box("mdat", 2000), .. Box("moov", 300)];
    BinaryPrimitives.WriteUInt32BigEndian(large, 1);
    BinaryPrimitives.WriteUInt64BigEndian(large.AsSpan(8), 2008);
    Require(Finished(large));
    Require(!CaptureFiles.IsFinishedMp4(Path.Combine(root, "missing.mp4")));
});

Check("Interrupted WAV keeps the samples that reached the disk", () =>
{
    string path = Path.Combine(root, "interrupted.wav");
    using (TimelinePcmWriter writer = new(path, () => 1)) { writer.WritePacket(Tone(1, 1000)); writer.Complete(1); }
    using (FileStream file = new(path, FileMode.Open)) file.SetLength(44 + 24_000 * 4 + 3);
    Require(CaptureFiles.TryRepairWave(path));
    byte[] bytes = File.ReadAllBytes(path);
    Require(bytes.Length == 44 + 24_000 * 4 && BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40)) == 24_000 * 4 && Sample(bytes, 0.4) == 1000);
    Require(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) == bytes.Length - 8);
    File.WriteAllBytes(path, []);
    Require(CaptureFiles.TryRepairWave(path) && new FileInfo(path).Length == 44);
    Require(!CaptureFiles.TryRepairWave(Path.Combine(root, "missing.wav")));
});

Check("Discarded files are removed and a failure is reported", () =>
{
    string held = Path.Combine(root, "held.mp4"), picture = Path.Combine(root, "snapshot-1.png");
    File.WriteAllBytes(picture, [1]);
    using (new FileStream(held, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        Require(!CaptureFiles.TryDelete([held, picture, Path.Combine(root, "missing", "never.png")]) && !File.Exists(picture));
    Require(CaptureFiles.TryDelete([held, picture]) && !File.Exists(held));
});

Check("Result without a warning stays readable in both directions", () =>
{
    Require(JsonSerializer.Deserialize<CaptureResult>("{\"VideoPath\":\"a\"}", CaptureJson.Options)!.Warning is null);
    CaptureResult copy = JsonSerializer.Deserialize<CaptureResult>(JsonSerializer.Serialize(new CaptureResult { Warning = "Ljudet är kortare." }, CaptureJson.Options), CaptureJson.Options)!;
    Require(copy.Warning == "Ljudet är kortare.");
});

Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
File.WriteAllText(reportPath, JsonSerializer.Serialize(new
{
    Passed = results.Count - failures,
    Failed = failures,
    Scope = "Synthetic PCM, JSON and path validation; no desktop, microphone or loopback capture",
    WorkerAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(CaptureValidation).Assembly.Location))),
    Results = results,
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Capture verification: {results.Count - failures} passed; {failures} failed.");
return failures == 0 ? 0 : 1;

static void Require(bool condition) { if (!condition) throw new InvalidOperationException("Assertion failed."); }
static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name);
}
static byte[] Box(string type, int content)
{
    byte[] box = new byte[8 + content];
    BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
    Encoding.ASCII.GetBytes(type, box.AsSpan(4));
    return box;
}
static byte[] Tone(double seconds, short amplitude)
{
    byte[] result = new byte[(int)(seconds * 48_000) * 4];
    for (int index = 0; index < result.Length; index += 2) BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(index), amplitude);
    return result;
}
static short Sample(byte[] bytes, double seconds) => BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(44 + (int)(seconds * 48_000) * 4));
