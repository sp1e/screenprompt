using System.Text.Json;

namespace ScreenPrompt.Capture;

public sealed record CaptureTarget(string Kind, string Name, long WindowHandle = 0, int X = 0, int Y = 0, int Width = 0, int Height = 0);

public sealed record CaptureDevice(string Id, string Name, bool IsDefault = false);

public sealed class CatalogResult
{
    public List<CaptureTarget> Displays { get; set; } = [];
    public List<CaptureTarget> Windows { get; set; } = [];
    public List<CaptureDevice> Microphones { get; set; } = [];
    public List<CaptureDevice> SystemAudio { get; set; } = [];
}

public sealed class CaptureRequest
{
    public CaptureTarget Target { get; set; } = new("display", "");
    public string OutputDirectory { get; set; } = "";
    public int Fps { get; set; } = 30;
    public int MaxWidth { get; set; } = 1920;
    public int MaxHeight { get; set; } = 1080;
    public bool Microphone { get; set; } = true;
    public bool SystemAudio { get; set; } = true;
    public string? MicrophoneDeviceId { get; set; }
    public string? SystemAudioDeviceId { get; set; }
    public bool TranscribeMicrophone { get; set; } = true;
    public bool TranscribeSystemAudio { get; set; } = true;
    // Native MFT hardware output produced corrupt pixels on the verified AMD machine.
    // Keep hardware opt-in at the job boundary; the product uses the verified CPU path.
    public bool UseHardwareEncoder { get; set; }
    public bool LowLatencyEncoder { get; set; } = true;
    public bool AlignEncoderDimensions { get; set; }
    public int MaximumSeconds { get; set; } = 300;
}

public sealed record CapturedAudioTrack(string Name, string Path, double OffsetSeconds = 0);

public sealed class CaptureResult
{
    public string VideoPath { get; set; } = "";
    public List<CapturedAudioTrack> AudioTracks { get; set; } = [];
    public double ElapsedSeconds { get; set; }
    public string EncoderRequested { get; set; } = "";
    public bool HardwareVerified { get; set; }
    public bool TranscribeMicrophone { get; set; }
    public bool TranscribeSystemAudio { get; set; }
    /// <summary>Set when the video is complete but something else in the recording is not. Shown to the user as is.</summary>
    public string? Warning { get; set; }
    public string AudioTimelineNote { get; set; } = "Separata WAV använder monoton callbacktid; native AAC-mix är ljudets och videons gemensamma tidslinje.";
}

public sealed class WorkerEvent
{
    public string Kind { get; set; } = "";
    public string? Message { get; set; }
    public string? Path { get; set; }
    public double? ElapsedSeconds { get; set; }
}

public static class CaptureJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        MaxDepth = 16,
    };
}
