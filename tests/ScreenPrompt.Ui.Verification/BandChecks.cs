using System.Diagnostics;
using ScreenPrompt;

internal static partial class Program
{
    internal static void HoverStop(WayBand band, WayStop stop) => MouseMove(band, Center(band.ItemBounds((int)stop)), false);
    internal static void PressStop(WayBand band, WayStop stop) { HoverStop(band, stop); MouseDown(band, Center(band.ItemBounds((int)stop))); }

    private static byte[] BandPixels(WayBand band, bool print = false)
    {
        using var picture = print ? new Bitmap(band.Width, band.Height) : BandProof.Paint(band);
        if (print) band.DrawToBitmap(picture, new(Point.Empty, band.Size));
        using var stream = new MemoryStream(); picture.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
        return stream.ToArray();
    }

    private static WayBand StatusBand(WayStop current = WayStop.Record, bool compact = false)
    {
        var band = new WayBand { Width = 900, Current = current, Compact = compact };
        band.SetStatus(WayStop.Record, "42 s inspelat"); band.SetStatus(WayStop.Review, "3 bilder valda"); band.SetStatus(WayStop.HandOver, "Inte kopierad");
        return band;
    }

    /// <summary>The picture of a band that has been in the state from the start, to compare the end of a transition with.</summary>
    private static byte[] RestingBand(Action<WayBand> prepare, WayStop current, bool compact = false, bool print = false)
    {
        WayMotion.Forced = false;
        using var band = StatusBand(current, compact); prepare(band); using var stand = new Stand(band);
        return BandPixels(band, print);
    }

    /// <summary>A line between two stops that stand close together still reads as dashed: no hole of two dashes or more, and no dashes that run together.</summary>
    private static void CheckShortDashes()
    {
        var wrong = new List<string>();
        foreach (var dash in new[] { 8, 10, 12, 16 })
            for (var length = dash * 5 / 2; length <= dash * 40; length++)
            {
                var count = WayBand.DashCount(length, dash);
                var gap = count > 1 ? (length - count * dash) / (count - 1d) : double.NaN;
                if (!(gap >= dash / 2d && gap < dash * 2)) wrong.Add($"{length}/{dash}: {count}");
            }
        Record("A dashed line of any length has gaps between half a dash and two dashes " + string.Join(", ", wrong.Take(4)), wrong.Count == 0);
    }

    /// <summary>In the low band the stop's name and its status word share a line. The last letters of the name are compared, since round ones reach a pixel lower.</summary>
    private static void CheckLowBandLine()
    {
        var faults = AtScales(scale =>
        {
            WayMotion.Forced = false;
            using var band = StatusBand(WayStop.Review, true); band.SetStatus(WayStop.Review, "HHH"); using var stand = new Stand(band);
            using var picture = BandProof.Paint(band); var here = band.Colors.Here.ToArgb();
            var block = Enumerable.Range(0, picture.Width).Where(x => picture.GetPixel(x, 1).ToArgb() == here).ToArray();
            if (block.Length == 0) return ["blocket saknas"];
            using var inside = picture.Clone(new Rectangle(block[0], 0, block.Length, picture.Height), picture.PixelFormat);
            var low = LowestInk(inside, new(1, 1));
            return low.Length > 5 && Math.Abs(low[^4] - low[^1]) <= 1 ? [] : [$"rader {string.Join(" ", low)}"];
        });
        Record("The word in the low band stands on the line of the stop's name" + Told(faults), faults.Length == 0);
    }

    private static void CheckBandMotion()
    {
        try
        {
            CheckShortDashes(); CheckLowBandLine(); CheckTransitionEnd(); CheckInterruptedMove(); CheckArrival(); CheckQuietBand(); CheckRecordingClock(); CheckMotionOff();
        }
        finally { WayMotion.Clock = null; WayMotion.Forced = null; }
    }

    private static void CheckTransitionEnd()
    {
        var changes = new (string Name, WayStop End, bool Compact, Action<WayBand> Change)[]
        {
            ("A new current stop", WayStop.Review, false, band => band.Current = WayStop.Review),
            ("A new current stop in the low band", WayStop.HandOver, true, band => band.Current = WayStop.HandOver),
            ("A passed stop", WayStop.Record, false, band => band.SetPassed(WayStop.HandOver, true)),
            ("A new status word", WayStop.Record, false, band => band.SetStatus(WayStop.HandOver, "Bilden är kopierad")),
        };
        foreach (var (name, end, compact, change) in changes)
        {
            void Prepare(WayBand other) { if (end == WayStop.Record) change(other); }
            // A picture of the window goes another way through Windows than the screen does, so each is compared with its own kind.
            byte[] goal = RestingBand(Prepare, end, compact), printed = RestingBand(Prepare, end, compact, print: true);
            // The clock stands still until the first picture is taken, then it follows the real time.
            WayMotion.Forced = true; Stopwatch? watch = null; WayMotion.Clock = () => watch?.Elapsed.TotalMilliseconds ?? 0;
            using var band = StatusBand(WayStop.Record, compact); using var stand = new Stand(band);
            band.Refresh(); var start = BandPixels(band);
            Record($"{name} starts from a band at rest", !band.Moving);
            change(band);
            var first = BandPixels(band); var running = band.Moving; watch = Stopwatch.StartNew();
            Record($"{name} starts a transition from the picture that was shown", running && first.SequenceEqual(start));
            Record($"{name}: a picture of the window shows the end at once", BandPixels(band, print: true).SequenceEqual(printed));
            PumpUntil(() => !band.Moving, TimeSpan.FromSeconds(3));
            Record($"{name} ends in the right picture with the timer stopped", !band.Moving && BandPixels(band).SequenceEqual(goal));
            WayMotion.Clock = null;
        }
    }

    private static void CheckInterruptedMove()
    {
        var goal = RestingBand(_ => { }, WayStop.Record);
        WayMotion.Forced = true; var clock = 0d; WayMotion.Clock = () => clock;
        using var band = StatusBand(); using var stand = new Stand(band); band.Refresh();
        band.Current = WayStop.HandOver; clock = 120;
        var halfway = BandPixels(band);
        band.Current = WayStop.Record;
        Record("A change in the middle of a transition goes on from what is shown", BandPixels(band).SequenceEqual(halfway) && band.StateOf(WayStop.Record) == WayState.Here);
        Record("The state is new before the picture is", band.AccessibilityObject.GetChild(0)!.Name == "Spela in, du är här, 42 s inspelat" && band.ItemAt(Center(band.ItemBounds(0))) == 0);
        clock = 120 + WayMotion.MoveLength;
        Record("The way back ends where it began", BandPixels(band).SequenceEqual(goal));
        band.Current = WayStop.Review; band.Visible = false;
        Record("A hidden band stops its timer", !band.Moving);
        band.Visible = true; WayMotion.Clock = null;
        band.Current = WayStop.HandOver; var moving = band.Moving; band.Dispose();
        Record("A closed band stops its timer", moving && !band.Moving);
    }

    private static void CheckArrival()
    {
        var goal = RestingBand(_ => { }, WayStop.Review);
        WayMotion.Forced = true;
        using var band = StatusBand(WayStop.Review); using var stand = new Stand(band); band.Refresh();
        Record("A window that opens shows the way from the stop before", band.Moving && band.Current == WayStop.Review && !BandPixels(band).SequenceEqual(goal));
        PumpUntil(() => !band.Moving, TimeSpan.FromSeconds(3));
        Record("The opened window ends at its own stop with the timer stopped", BandPixels(band).SequenceEqual(goal));
        band.Visible = false; band.Visible = true; band.Refresh();
        Record("The way is shown once for each window", !band.Moving);
    }

    /// <summary>The image editor's band: low and without a surface of its own, but with the same arrival as the high one. The quick panel's low band stays still.</summary>
    private static void CheckQuietBand()
    {
        static WayBand Quiet() { var band = new WayBand { Width = 900, Current = WayStop.Review, Quiet = true }; band.SetStatus(WayStop.Review, "3 markeringar"); return band; }
        WayMotion.Forced = false; byte[] goal;
        using (var still = Quiet()) using (new Stand(still))
        {
            goal = BandPixels(still); var p = still.Colors;
            Record("The quiet band is low and has the color of the window", still.Height == Ui.Scale(still, 44) && p.Band == p.Background && p == Palette.For(ThemeChoice.Light).Quiet);
        }
        WayMotion.Forced = true;
        using (var low = StatusBand(WayStop.Review, true)) using (new Stand(low)) { low.Refresh(); Record("The low band of the quick panel shows no way when it opens", !low.Moving); }
        using var band = Quiet(); using var stand = new Stand(band); band.Refresh();
        Record("The quiet band shows the way when its window opens", band.Moving && !BandPixels(band).SequenceEqual(goal));
        PumpUntil(() => !band.Moving, TimeSpan.FromSeconds(3));
        Record("The quiet band comes to rest at its own stop", BandPixels(band).SequenceEqual(goal));
    }

    private static void CheckRecordingClock()
    {
        WayMotion.Forced = true;
        using var band = new WayBand { Width = 640, Compact = true, Recording = true }; band.SetStatus(WayStop.Record, "00:27 av 05:00");
        using var stand = new Stand(band); band.Refresh();
        band.SetStatus(WayStop.Record, "00:28 av 05:00");
        Record("The clock of a recording changes at once and starts no timer", !band.Moving);
        var places = Enumerable.Range(0, 60).Select(second => { band.SetStatus(WayStop.Record, $"00:{second:00} av 05:00"); return (band.ItemBounds(0), band.ItemBounds(1), band.ItemBounds(2)); }).Distinct().Count();
        Record($"The stops stand still while the clock counts a minute ({places} placering)", places == 1);
        // Everything to the right of the digit that changes: "av 05:00" and the line.
        (byte[] All, byte[] After) Shown(string text) { band.SetStatus(WayStop.Record, text); return (InkFrom(band, 0), InkFrom(band, band.ItemBounds(0).Left + band.ItemBounds(0).Width * 3 / 4)); }
        var narrow = Shown("01:11 av 05:00"); var wide = Shown("01:18 av 05:00");
        Record("The text after the clock stands still when a wide digit follows a narrow one", narrow.After.SequenceEqual(wide.After) && !narrow.All.SequenceEqual(wide.All));
        band.Recording = false; var moving = band.Moving; PumpUntil(() => !band.Moving, TimeSpan.FromSeconds(3));
        Record("A stopped recording fades out the red once", moving && !band.Moving);
    }

    private static byte[] InkFrom(WayBand band, int left)
    {
        using var picture = Picture(band); using var part = picture.Clone(new Rectangle(left, 0, picture.Width - left, picture.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var stream = new MemoryStream(); part.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp); return stream.ToArray();
    }

    private static void CheckMotionOff()
    {
        WayMotion.Forced = false;
        using var band = StatusBand(WayStop.Review); using var stand = new Stand(band); band.Refresh();
        var opened = band.Moving;
        band.Current = WayStop.HandOver; band.SetPassed(WayStop.Record, false); band.SetStatus(WayStop.HandOver, "Text klar"); band.Recording = true;
        Record("Without animations in Windows nothing moves", !opened && !band.Moving);
        var goal = RestingBand(other => { other.SetPassed(WayStop.Record, false); other.SetStatus(WayStop.HandOver, "Text klar"); other.Recording = true; }, WayStop.HandOver);
        Record("Without animations the new state is drawn at once", BandPixels(band).SequenceEqual(goal));
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool QueryProcessCycleTime(nint process, out ulong cycles);
    private static ulong Cycles() => QueryProcessCycleTime(Process.GetCurrentProcess().Handle, out var cycles) ? cycles : throw new System.ComponentModel.Win32Exception();

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern uint MsgWaitForMultipleObjectsEx(uint count, nint handles, uint milliseconds, uint wake, uint flags);

    /// <summary>Handles messages for a while and sleeps between them as the message loop does. Polling would count as processor time of its own.</summary>
    private static void Rest(int ms)
    {
        const uint allInput = 0x04FF, inputAvailable = 4;
        var clock = Stopwatch.StartNew();
        while (ms - clock.Elapsed.TotalMilliseconds is var left and > 0) { _ = MsgWaitForMultipleObjectsEx(0, 0, (uint)Math.Ceiling(left), allInput, inputAvailable); Application.DoEvents(); }
    }

    /// <summary>Processor time in per cent of one core over 20 seconds. Cycles are counted, since the clock of the process moves in steps of 16 ms.</summary>
    private static double Processor(double cyclesPerMs, Action<int> second)
    {
        var before = Cycles(); var clock = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) { second(i); Rest(1000); }
        return 100 * (Cycles() - before) / cyclesPerMs / clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>Measures the band in a window on the screen for --band-cost: time between pictures, time to paint and processor time at rest and while recording.</summary>
    private static void MeasureBand()
    {
        // The measurement needs the transitions also when animations are off in Windows. The process ends after it.
        WayMotion.Forced = true;
        using var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.CenterScreen, ClientSize = new(1900, 64), TopMost = true };
        using var band = StatusBand(); band.Dock = DockStyle.Top; form.Controls.Add(band); Palette.Apply(form, ThemeChoice.Light); form.Show();
        var times = new List<double>(); var clock = Stopwatch.StartNew(); band.Paint += (_, _) => times.Add(clock.Elapsed.TotalMilliseconds);
        Rest(500); times.Clear();
        for (var i = 0; i < 20; i++) { band.Current = (WayStop)((i + 1) % 3); Rest(500); }
        var steps = times.Zip(times.Skip(1), (a, b) => b - a).Where(step => step < 150).Order().ToArray();
        Console.WriteLine($"Bilder per övergång: {times.Count / 20d:0.0}. Tid mellan bilder: median {steps[steps.Length / 2]:0.0} ms, 95 % {steps[(int)(steps.Length * 0.95)]:0.0} ms.");
        var started = Cycles(); var paint = Stopwatch.StartNew();
        for (var i = 0; i < 300; i++) BandProof.Paint(band).Dispose();
        var perMs = (Cycles() - started) / paint.Elapsed.TotalMilliseconds;
        Console.WriteLine($"Tid att rita bandet, 1900 px: {paint.Elapsed.TotalMilliseconds / 300:0.00} ms.");
        band.Current = WayStop.Record; Rest(500);
        Console.WriteLine($"Processor utan band: {Without(form, band, perMs):0.000} % av en kärna.");
        Console.WriteLine($"Processor i vila: {Processor(perMs, _ => { }):0.000} % av en kärna.");
        band.Compact = true; band.Recording = true; Rest(500);
        Console.WriteLine($"Processor vid inspelning: {Processor(perMs, i => band.SetStatus(WayStop.Record, $"00:{i:00} av 05:00")):0.000} % av en kärna.");
    }

    private static double Without(Form form, WayBand band, double perMs)
    {
        form.Controls.Remove(band); var cost = Processor(perMs, _ => { }); form.Controls.Add(band); Rest(500); return cost;
    }
}
