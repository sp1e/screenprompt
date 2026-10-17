using ScreenPrompt.Capture;
using ScreenRecorderLib;

namespace ScreenPrompt.CaptureWorker;

public static class CaptureCatalog
{
    public static List<CaptureTarget> ListDisplays()
    {
        List<CaptureTarget> result = [];
        foreach (RecordableDisplay display in Recorder.GetDisplays())
        {
            Screen? screen = Screen.AllScreens.FirstOrDefault(item => item.DeviceName.Equals(display.DeviceName, StringComparison.OrdinalIgnoreCase));
            Rectangle bounds = screen?.Bounds ?? Rectangle.Empty;
            result.Add(new CaptureTarget("display", display.DeviceName, X: bounds.X, Y: bounds.Y, Width: bounds.Width, Height: bounds.Height));
        }
        return result;
    }

    public static List<CaptureTarget> ListWindows() => Recorder.GetWindows()
        .Where(window => !string.IsNullOrWhiteSpace(window.Title))
        .Select(window => new CaptureTarget("window", window.Title, window.Handle.ToInt64()))
        .ToList();

    public static List<CaptureDevice> ListMicrophones() => Recorder.GetSystemAudioCaptureDevices()
        .Select(device => new CaptureDevice(device.DeviceName, device.FriendlyName, device.IsDefaultDevice)).ToList();

    public static List<CaptureDevice> ListSystemAudio() => Recorder.GetSystemAudioLoopbackDevices()
        .Select(device => new CaptureDevice(device.DeviceName, device.FriendlyName, device.IsDefaultDevice)).ToList();

    public static CatalogResult Read() => new()
    {
        Displays = ListDisplays(),
        Windows = ListWindows(),
        Microphones = ListMicrophones(),
        SystemAudio = ListSystemAudio(),
    };
}
