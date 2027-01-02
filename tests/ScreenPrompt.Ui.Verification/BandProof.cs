using System.Drawing.Imaging;
using ScreenPrompt;

/// <summary>Draws the band in every state and its transitions frame by frame in light, dark and a contrast theme, with --band and a directory. All content is made up.</summary>
internal static class BandProof
{
    private static readonly int[] Times = [0, 40, 80, 120, 180, 240, 300];

    public static void Write(string directory)
    {
        Directory.CreateDirectory(directory);
        try
        {
            foreach (var (name, palette) in new (string, Palette?)[] { ("ljust", Palette.For(ThemeChoice.Light)), ("morkt", Palette.For(ThemeChoice.Dark)), ("kontrast", Program.ContrastTheme(true)) })
            {
                Palette.Forced = palette;
                Save(States(), Path.Combine(directory, $"lagen-{name}.png"));
                Save(Transitions(), Path.Combine(directory, $"rorelse-{name}.png"));
            }
        }
        finally { Palette.Forced = null; WayMotion.Clock = null; WayMotion.Forced = null; }
    }

    private static WayBand Band(WayStop current, bool compact = false)
    {
        var band = new WayBand { Dock = DockStyle.None, Current = current, Compact = compact };
        band.SetStatus(WayStop.Record, "42 s inspelat"); band.SetStatus(WayStop.Review, "3 bilder valda"); band.SetStatus(WayStop.HandOver, "Inte kopierad");
        return band;
    }

    private static IEnumerable<Bitmap> States()
    {
        WayMotion.Forced = false;
        foreach (var width in new[] { 1200, 640 })
            foreach (var current in Enum.GetValues<WayStop>())
            {
                var look = new PromptAppearance(_ => { }); look.OnBand(true);
                yield return Draw(Band(current), width, band => { band.Trailing = look; look.OnBand(true); Palette.Apply(band, ThemeChoice.Light); });
            }
        yield return Draw(Band(WayStop.Review), 1200, band => Program.HoverStop(band, WayStop.Record));
        yield return Draw(Band(WayStop.Review), 1200, band => Program.PressStop(band, WayStop.Record));
        yield return Draw(Band(WayStop.Review), 1200, band => { band.FocusedItem = 0; band.PreviewFocus = true; });
        yield return Draw(Band(WayStop.Review), 1200, band => { band.PreviewFocus = true; band.SetStopEnabled(WayStop.HandOver, false); });
        foreach (var width in new[] { 640, 412, 280 })
            yield return Draw(Band(WayStop.Record, true), width, band => { band.SetStatus(WayStop.Record, width == 640 ? "00:27 av 05:00" : "00:27"); band.Recording = true; });
        yield return Draw(Band(WayStop.Review, true), 412, band => Program.HoverStop(band, WayStop.Record));
        yield return Draw(Band(WayStop.Review, true), 412, band => band.PreviewFocus = true);
        foreach (var (width, theme) in new[] { (1182, ThemeChoice.Light), (1182, ThemeChoice.Dark), (640, ThemeChoice.Light), (640, ThemeChoice.Dark) })
        {
            var quiet = new WayBand { Dock = DockStyle.None, Current = WayStop.Review, Quiet = true }; quiet.SetStatus(WayStop.Review, "3 markeringar");
            using var shown = WindowTheme.Show(theme);
            var look = new PromptAppearance(_ => { }) { ShowLabel = false }; look.List.Bare = true;
            yield return Draw(quiet, width, band => { band.Trailing = look; look.OnBand(true); Palette.Apply(band, theme); if (width == 640) Program.HoverStop(band, WayStop.HandOver); else band.PreviewFocus = theme == ThemeChoice.Dark; });
        }
    }

    private static IEnumerable<Bitmap> Transitions()
    {
        WayMotion.Forced = true;
        foreach (var (current, width, compact, change) in new (WayStop, int, bool, Action<WayBand>)[]
        {
            (WayStop.Record, 1200, false, band => band.Current = WayStop.Review),
            (WayStop.HandOver, 1200, false, band => band.Current = WayStop.Review),
            (WayStop.Review, 1200, false, band => { band.SetStatus(WayStop.HandOver, "Bilden är kopierad"); band.SetPassed(WayStop.HandOver, true); }),
            (WayStop.Record, 440, false, band => band.Current = WayStop.Review),
            (WayStop.Record, 412, true, band => band.Current = WayStop.HandOver),
            (WayStop.Record, 640, true, band => { band.Recording = true; band.SetStatus(WayStop.Record, "00:28 av 05:00"); }),
        })
            foreach (var time in Times)
            {
                var clock = 0d; WayMotion.Clock = () => clock;
                yield return Draw(Band(current, compact), width, band => { Paint(band).Dispose(); clock = 1000; Paint(band).Dispose(); change(band); clock += time; });
            }
    }

    /// <summary>The band in the middle of a transition, painted through a buffer as on the screen. Straight to a bitmap Windows draws rough text.</summary>
    internal static Bitmap Paint(WayBand band)
    {
        var bitmap = new Bitmap(band.Width, band.Height); using var g = Graphics.FromImage(bitmap); using var screen = band.CreateGraphics();
        using var buffer = BufferedGraphicsManager.Current.Allocate(screen, band.ClientRectangle);
        band.PaintBand(buffer.Graphics); buffer.Render(g); return bitmap;
    }

    private static Bitmap Draw(WayBand band, int width, Action<WayBand> prepare)
    {
        using var form = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0, ClientSize = new(width, 64) };
        band.Width = width; form.Controls.Add(band); Palette.Apply(form, ThemeChoice.Light);
        form.Show(); Application.DoEvents();
        prepare(band); band.PerformLayout();
        var picture = Paint(band);
        if (band.Trailing is { } trailing) trailing.DrawToBitmap(picture, trailing.Bounds);
        return picture;
    }

    private static void Save(IEnumerable<Bitmap> pictures, string path)
    {
        var all = pictures.ToArray();
        using var sheet = new Bitmap(all.Max(picture => picture.Width) + 24, all.Sum(picture => picture.Height + 8) + 16); using var g = Graphics.FromImage(sheet);
        g.Clear(Color.Gray); var y = 12;
        foreach (var picture in all) { g.DrawImage(picture, 12, y, picture.Width, picture.Height); y += picture.Height + 8; picture.Dispose(); }
        sheet.Save(path, ImageFormat.Png);
    }
}
