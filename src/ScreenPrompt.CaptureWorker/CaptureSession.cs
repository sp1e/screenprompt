using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using ScreenPrompt.Capture;
using ScreenRecorderLib;

namespace ScreenPrompt.CaptureWorker;

internal sealed class CaptureSession : IDisposable
{
    private readonly CaptureRequest request;
    private readonly string directory;
    private readonly Recorder recorder;
    private readonly Action<WorkerEvent> emit;
    private readonly Stopwatch clock = new();
    private readonly TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<string, TimelinePcmWriter> writers = new(StringComparer.Ordinal);
    private readonly List<CapturedAudioTrack> tracks = [];
    private readonly ConcurrentQueue<string> snapshots = new();
    private readonly object audioGate = new();
    private System.Threading.Timer? maximumTimer;
    private System.Threading.Timer? stopDeadline;
    private System.Threading.Timer? targetTimer;
    private Exception? callbackFailure;
    private bool cancelled;
    private bool audioFinished;
    private bool disposed;
    private int stopping;
    private int ready;
    private double? stopElapsed;
    private string? failureMessage;

    public CaptureSession(CaptureRequest request, Action<WorkerEvent> emit)
    {
        CaptureValidation.Validate(request);
        this.request = request;
        this.emit = emit;
        directory = CaptureValidation.ValidateOutputDirectory(request.OutputDirectory);
        Directory.CreateDirectory(directory);
        foreach (string name in new[] { "recording.mp4", "microphone.wav", "system.wav", "capture-result.json" })
            if (File.Exists(Path.Combine(directory, name))) throw new ArgumentException("Arbetsmappen innehåller redan inspelningsfiler.");

        RecordingSourceBase source = CreateSource(request, out Size size);
        double scale = Math.Min(1, Math.Min(request.MaxWidth / (double)size.Width, request.MaxHeight / (double)size.Height));
        int width = Math.Max(2, (int)(size.Width * scale) / 2 * 2);
        int height = Math.Max(2, (int)(size.Height * scale) / 2 * 2);
        if (request.AlignEncoderDimensions)
        {
            width = Math.Max(16, width / 16 * 16);
            height = Math.Max(16, height / 16 * 16);
        }
        RecorderOptions options = RecorderOptions.Default;
        options.SourceOptions.RecordingSources = [source];
        options.OutputOptions.RecorderMode = RecorderMode.Video;
        options.OutputOptions.OutputFrameSize = new ScreenSize(width, height);
        options.OutputOptions.Stretch = StretchMode.Uniform;
        options.OutputOptions.IsVideoFramePreviewEnabled = false;
        options.VideoEncoderOptions.Encoder = request.LowLatencyEncoder
            ? new H264VideoEncoder { EncoderProfile = H264Profile.Baseline, BitrateMode = H264BitrateControlMode.CBR }
            : new H264VideoEncoder();
        options.VideoEncoderOptions.Framerate = request.Fps;
        options.VideoEncoderOptions.Quality = 75;
        if (request.LowLatencyEncoder) options.VideoEncoderOptions.Bitrate = 6_000_000;
        options.VideoEncoderOptions.IsHardwareEncodingEnabled = request.UseHardwareEncoder;
        options.VideoEncoderOptions.IsFixedFramerate = false;
        options.VideoEncoderOptions.IsThrottlingDisabled = false;
        options.VideoEncoderOptions.IsLowLatencyEnabled = request.LowLatencyEncoder;
        // Moving the index to the front rewrites the whole file at stop. The export does it for the shared copy.
        options.VideoEncoderOptions.IsMp4FastStartEnabled = false;
        options.LogOptions.IsLogEnabled = false;
        options.MouseOptions.IsMousePointerEnabled = true;
        options.SnapshotOptions.SnapshotsWithVideo = false;
        options.SnapshotOptions.SnapshotFormat = ScreenRecorderLib.ImageFormat.PNG;
        options.SnapshotOptions.SnapshotsDirectory = directory;
        options.AudioOptions.Channels = AudioChannels.Stereo;
        options.AudioOptions.IsAudioPacketPreviewEnabled = true;

        try
        {
            List<AudioSourceBase> audio = [];
            if (request.Microphone)
            {
                CaptureDevice device = ChooseDevice(CaptureCatalog.ListMicrophones(), request.MicrophoneDeviceId, "Ingen mikrofon är tillgänglig.");
                CaptureAudioSource microphone = new(device.Id);
                audio.Add(microphone);
                AddWriter(microphone.ID, "microphone");
            }
            if (request.SystemAudio)
            {
                CaptureDevice device = ChooseDevice(CaptureCatalog.ListSystemAudio(), request.SystemAudioDeviceId, "Ingen datorljudsenhet är tillgänglig.");
                LoopbackAudioSource system = new(device.Id);
                audio.Add(system);
                AddWriter(system.ID, "system");
            }
            options.AudioOptions.AudioSources = audio;
            options.AudioOptions.IsAudioEnabled = audio.Count > 0;
            recorder = Recorder.CreateRecorder(options);
            recorder.OnStatusChanged += OnStatusChanged;
            recorder.OnRecordingComplete += OnComplete;
            recorder.OnRecordingFailed += OnFailed;
            recorder.OnSnapshotSaved += OnSnapshotSaved;
            if (audio.Count > 0) recorder.OnAudioPacketRecorded += OnAudio;
        }
        catch
        {
            foreach (TimelinePcmWriter writer in writers.Values) writer.Dispose();
            throw;
        }
    }

    public async Task<int> RunAsync()
    {
        string videoPath = Path.Combine(directory, "recording.mp4");
        // Initialization does not consume the requested recording duration. The same
        // timer becomes the duration guard only when native recording actually starts.
        maximumTimer = new System.Threading.Timer(_ =>
        {
            if (Volatile.Read(ref ready) == 0)
            {
                failureMessage = "Inspelningsmotorn startade inte inom 30 sekunder.";
                emit(new WorkerEvent { Kind = "warning", Message = failureMessage });
            }
            RequestStop();
        }, null, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan);
        if (request.Target.Kind == "window")
            targetTimer = new System.Threading.Timer(_ => CheckTarget(), null, 1000, 1000);
        recorder.Record(videoPath);
        bool success = await completion.Task.ConfigureAwait(false);
        maximumTimer.Dispose();
        targetTimer?.Dispose();
        double duration = Math.Min(request.MaximumSeconds, stopElapsed ?? clock.Elapsed.TotalSeconds);
        clock.Stop();
        lock (audioGate)
        {
            audioFinished = true;
            foreach (TimelinePcmWriter writer in writers.Values)
            {
                try { writer.Complete(duration); }
                catch (Exception error) { callbackFailure ??= error; }
                // A full disk can fail again when the last buffer is written.
                try { writer.Dispose(); }
                catch (Exception error) { callbackFailure ??= error; }
            }
        }
        if (cancelled)
        {
            bool deleted = CaptureFiles.TryDelete([videoPath, .. tracks.Select(track => track.Path), .. snapshots]);
            emit(new WorkerEvent { Kind = "cancelled", ElapsedSeconds = duration, Message = deleted ? null : "Alla filer från den kastade inspelningen kunde inte tas bort." });
            return 0;
        }
        bool audioDamaged = callbackFailure is not null;
        if (!success || audioDamaged && !(CaptureFiles.IsFinishedMp4(videoPath) && RepairTracks()) || !File.Exists(videoPath) || new FileInfo(videoPath).Length < 512)
        {
            emit(new WorkerEvent { Kind = "failed", Message = failureMessage ?? "Inspelningen kunde inte slutföras. Kontrollera valt mål, ljudenheter och ledigt diskutrymme." });
            return 3;
        }
        CaptureResult result = new()
        {
            VideoPath = videoPath,
            AudioTracks = tracks,
            ElapsedSeconds = duration,
            EncoderRequested = request.UseHardwareEncoder ? "Media Foundation H.264: hårdvara begärd; faktiskt MFT-läge ej verifierat" : "Media Foundation H.264: programvara begärd",
            HardwareVerified = false,
            TranscribeMicrophone = request.TranscribeMicrophone && request.Microphone,
            TranscribeSystemAudio = request.TranscribeSystemAudio && request.SystemAudio,
            Warning = audioDamaged ? "Videon är sparad, men ljudet kan sluta tidigare än bilden. Kontrollera ledigt diskutrymme." : null,
        };
        if (result.Warning is not null) emit(new WorkerEvent { Kind = "warning", Message = result.Warning });
        string resultPath = Path.Combine(directory, "capture-result.json");
        File.WriteAllText(resultPath, JsonSerializer.Serialize(result, CaptureJson.Options));
        emit(new WorkerEvent { Kind = "completed", Path = resultPath, ElapsedSeconds = duration });
        return 0;
    }

    public void Command(string command)
    {
        if (command == "stop") RequestStop();
        else if (command == "cancel") RequestStop(true);
        else if (command.StartsWith("snapshot ", StringComparison.Ordinal))
        {
            if (Volatile.Read(ref stopping) != 0) return;
            try
            {
                string path = CaptureValidation.SnapshotPath(directory, command[9..].Trim().Trim('"'));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                snapshots.Enqueue(path);
                if (!recorder.TakeSnapshot(path)) emit(new WorkerEvent { Kind = "warning", Message = "Bilden kunde inte tas just nu." });
            }
            catch (ArgumentException) { emit(new WorkerEvent { Kind = "warning", Message = "Bildens filplats är ogiltig." }); }
            catch (Exception error) { SafeDiagnostic(error); emit(new WorkerEvent { Kind = "warning", Message = "Bilden kunde inte tas." }); }
        }
    }

    public void RequestStop(bool cancel = false)
    {
        if (cancel) cancelled = true;
        if (Interlocked.Exchange(ref stopping, 1) != 0) return;
        lock (audioGate)
        {
            clock.Stop();
            stopElapsed = clock.Elapsed.TotalSeconds;
        }
        StopDeadline deadline = new(directory, TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(2));
        Stopwatch stopClock = Stopwatch.StartNew();
        stopDeadline = new System.Threading.Timer(_ =>
        {
            if (!deadline.HasExpired(stopClock.Elapsed)) return;
            emit(new WorkerEvent { Kind = "failed", Message = "Inspelningsmotorn svarade inte vid stopp och har avslutats." });
            Environment.Exit(4);
        }, null, 1000, 1000);
        _ = Task.Run(() =>
        {
            try { recorder.Stop(); }
            catch (Exception error) { SafeDiagnostic(error); completion.TrySetResult(false); }
        });
    }

    private void CheckTarget()
    {
        if (Volatile.Read(ref stopping) != 0) return;
        if (!IsWindow(new IntPtr(request.Target.WindowHandle)))
        {
            failureMessage = "Fönstret som spelades in har stängts. Inspelningen har stoppats.";
            emit(new WorkerEvent { Kind = "warning", Message = failureMessage });
            RequestStop();
        }
    }

    private void OnStatusChanged(object? sender, RecordingStatusEventArgs args)
    {
        if (args.Status == RecorderStatus.Recording && Interlocked.Exchange(ref ready, 1) == 0)
        {
            lock (audioGate)
            {
                if (Volatile.Read(ref stopping) != 0) return;
                clock.Restart();
                maximumTimer?.Change(TimeSpan.FromSeconds(request.MaximumSeconds), Timeout.InfiniteTimeSpan);
            }
            emit(new WorkerEvent
            {
                Kind = "ready", ElapsedSeconds = 0,
                Message = request.UseHardwareEncoder
                    ? "Inspelning pågår. Hårdvarukodning har begärts; faktiskt kodarläge är ännu inte verifierat."
                    : "Inspelning pågår med den provade kodningen.",
            });
        }
    }

    private void OnComplete(object? sender, RecordingCompleteEventArgs args) => completion.TrySetResult(true);
    private void OnFailed(object? sender, RecordingFailedEventArgs args)
    {
        // Native messages may include private device IDs or media paths; keep them out of diagnostics.
        failureMessage = "Inspelningsmotorn kunde inte spela in valt mål eller vald ljudenhet.";
        completion.TrySetResult(false);
    }
    private void OnSnapshotSaved(object? sender, SnapshotSavedEventArgs args) =>
        emit(new WorkerEvent { Kind = "snapshot", Path = args.SnapshotPath, ElapsedSeconds = clock.Elapsed.TotalSeconds });

    private void OnAudio(object? sender, AudioDataRecordedEventArgs args)
    {
        lock (audioGate)
        {
            if (audioFinished || Volatile.Read(ref ready) == 0 || Volatile.Read(ref stopping) != 0 || callbackFailure is not null || args.AudioData?.Sources is null) return;
            double timestamp = Math.Min(request.MaximumSeconds, clock.Elapsed.TotalSeconds);
            try
            {
                foreach (AudioPacketSource source in args.AudioData.Sources)
                    if (source.Data is not null && writers.TryGetValue(source.Id, out TimelinePcmWriter? writer)) writer.WritePacket(source.Data, timestamp);
            }
            catch (Exception error)
            {
                callbackFailure = error;
                SafeDiagnostic(error);
                RequestStop();
            }
        }
    }

    private void AddWriter(string id, string name)
    {
        string path = Path.Combine(directory, name + ".wav");
        writers.Add(id, new TimelinePcmWriter(path, () => clock.Elapsed.TotalSeconds, request.MaximumSeconds));
        tracks.Add(new CapturedAudioTrack(name, path));
    }

    private static CaptureDevice ChooseDevice(List<CaptureDevice> devices, string? requestedId, string missingMessage)
    {
        CaptureDevice? selected = string.IsNullOrWhiteSpace(requestedId)
            ? devices.FirstOrDefault(device => device.IsDefault) ?? devices.FirstOrDefault()
            : devices.FirstOrDefault(device => device.Id == requestedId);
        return selected ?? throw new ArgumentException(missingMessage);
    }

    private static RecordingSourceBase CreateSource(CaptureRequest request, out Size size)
    {
        CaptureTarget target = request.Target;
        if (target.Kind == "window")
        {
            IntPtr handle = new(target.WindowHandle);
            if (!IsWindow(handle) || !GetWindowRect(handle, out WindowRectangle rectangle) || rectangle.Right <= rectangle.Left || rectangle.Bottom <= rectangle.Top)
                throw new ArgumentException("Fönstret finns inte längre eller kan inte spelas in.");
            size = new Size(rectangle.Right - rectangle.Left, rectangle.Bottom - rectangle.Top);
            return new WindowRecordingSource(handle) { IsCursorCaptureEnabled = true, IsBorderRequired = true, IsVideoFramePreviewEnabled = false };
        }
        Screen? screen = Screen.AllScreens.FirstOrDefault(item => item.DeviceName.Equals(target.Name, StringComparison.OrdinalIgnoreCase));
        if (screen is null) throw new ArgumentException("Den valda skärmen finns inte längre.");
        DisplayRecordingSource display = new(target.Name) { IsVideoFramePreviewEnabled = false, IsCursorCaptureEnabled = true };
        if (target.Kind == "area")
        {
            long right = (long)target.X + target.Width, bottom = (long)target.Y + target.Height;
            if (target.X < screen.Bounds.Left || target.Y < screen.Bounds.Top || right > screen.Bounds.Right || bottom > screen.Bounds.Bottom)
                throw new ArgumentException("Välj ett område som ligger helt på en bildskärm.");
            display.SourceRect = new ScreenRect(target.X - screen.Bounds.X, target.Y - screen.Bounds.Y, target.Width, target.Height);
            size = new Size(target.Width, target.Height);
        }
        else size = screen.Bounds.Size;
        return display;
    }

    private bool RepairTracks()
    {
        bool usable = true;
        foreach (CapturedAudioTrack track in tracks) usable &= CaptureFiles.TryRepairWave(track.Path);
        return usable;
    }

    private static void SafeDiagnostic(Exception error) => Console.Error.WriteLine("capture: " + error.GetType().Name);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        maximumTimer?.Dispose();
        targetTimer?.Dispose();
        // Keep the deadline alive while native disposal joins recording tasks.
        try { recorder.Dispose(); }
        finally
        {
            stopDeadline?.Dispose();
            lock (audioGate)
            {
                audioFinished = true;
                foreach (TimelinePcmWriter writer in writers.Values) writer.Dispose();
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRectangle { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr handle, out WindowRectangle rectangle);
}
