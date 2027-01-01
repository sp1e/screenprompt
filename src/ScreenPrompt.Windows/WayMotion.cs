using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ScreenPrompt;

/// <summary>Clock for the transitions in the band. The timer lives only while a transition runs, so that a band at rest costs nothing.</summary>
internal sealed class WayMotion(Action repaint) : IDisposable
{
    /// <summary>Lengths in milliseconds. The pause lets Windows finish opening the window before the band moves.</summary>
    public const int MoveLength = 300, WordLength = 200, ArrivalPause = 150;
    /// <summary>One track for the stops and one for each status word.</summary>
    public const int Move = 0, Word = 1;
    private const int Interval = 10, GetClientAreaAnimation = 0x1042;

    private readonly (double Start, int Length)?[] tracks = new (double, int)?[4];
    private System.Windows.Forms.Timer? timer;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(int action, int parameter, [MarshalAs(UnmanagedType.Bool)] out bool value, int change);

    /// <summary>Lets the proofs set the time and the choice in Windows.</summary>
    internal static Func<double>? Clock { get; set; }
    internal static bool? Forced { get; set; }
    private static double Now => Clock?.Invoke() ?? Stopwatch.GetTimestamp() * 1000d / Stopwatch.Frequency;

    /// <summary>False when animations are off in Windows. Then every change is drawn at once.</summary>
    public static bool Allowed => Forced ?? SystemInformation.UIEffectsEnabled && (!SystemParametersInfo(GetClientAreaAnimation, 0, out var on, 0) || on);

    /// <summary>True while the timer runs.</summary>
    public bool Running => timer is not null;

    public void Start(int track, int length, int pause = 0)
    {
        tracks[track] = (Now + pause, length);
        if (timer is not null) return;
        timer = new() { Interval = Interval };
        timer.Tick += (_, _) => Tick();
        timer.Start();
    }

    /// <summary>How much of the track has passed, from 0 to 1. A track that does not run has passed.</summary>
    public double Share(int track) => tracks[track] is { } run ? Math.Clamp((Now - run.Start) / run.Length, 0, 1) : 1;

    /// <summary>Goes straight to the end of every track.</summary>
    public void Stop() { Array.Clear(tracks); timer?.Dispose(); timer = null; }

    private void Tick()
    {
        // The last picture is drawn after the end, so the repaint comes before the stop.
        repaint();
        if (Enumerable.Range(0, tracks.Length).All(track => Share(track) >= 1)) Stop();
    }

    public void Dispose() => Stop();

    public static double EaseOut(double share) => 1 - Math.Pow(1 - share, 3);
    public static double EaseOutFast(double share) => 1 - Math.Pow(1 - share, 5);
}
