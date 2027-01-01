using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ScreenPrompt;

public enum TextWeight { Regular, SemiBold, Bold }

/// <summary>Overpass from the program's own resources, with Segoe UI when a file is missing or damaged. Nothing is installed in Windows.</summary>
internal static class UiFonts
{
    [DllImport("gdi32.dll")] private static extern IntPtr AddFontMemResourceEx(IntPtr data, uint size, IntPtr reserved, out uint count);
    [DllImport("gdi32.dll")] private static extern bool RemoveFontMemResourceEx(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll", EntryPoint = "GetTextMetricsW")] private static extern bool GetTextMetrics(IntPtr dc, out TextMetrics metrics);
    [DllImport("gdi32.dll", EntryPoint = "GetGlyphOutlineW")] private static extern uint GetGlyphOutline(IntPtr dc, uint character, uint format, out GlyphMetrics metrics, uint size, IntPtr buffer, int[] matrix);
    /// <summary>The start of TEXTMETRICW. The rest is not read.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 60)] private struct TextMetrics { public int Height, Ascent; }
    [StructLayout(LayoutKind.Sequential)] private struct GlyphMetrics { public uint Width, Height; public Point Origin; public short StepX, StepY; }

    private static readonly string[] Files = ["Overpass-Regular.ttf", "Overpass-SemiBold.ttf", "Overpass-Bold.ttf"];
    private static readonly Dictionary<(TextWeight, int), Font> cache = [];
    private static readonly Dictionary<int, int> drops = [];
    private static readonly Dictionary<Font, char> widest = [];
    private static readonly FontSet current = Load(name => typeof(UiFonts).Assembly.GetManifestResourceStream("Fonts." + name));

    /// <summary>True when all text is drawn with the bundled typeface.</summary>
    public static bool Embedded => current.Embedded;

    /// <summary>How far text moves inside a fixed height, so that the middle of its capitals meets the middle of the height. Ui.Drop multiplies it by the type size.</summary>
    public static CapitalDrop Drop => default;

    /// <summary>The move in whole pixels for one font, down when positive. It comes from the line and the capital H as GDI draws them, so it holds for any typeface.
    /// Each size is rounded on its own, which a share of the type size cannot follow.</summary>
    internal static int DropOf(Font font)
    {
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        IntPtr dc = g.GetHdc(), handle = font.ToHfont(), before = SelectObject(dc, handle);
        try
        {
            const uint metricsOnly = 0, failed = uint.MaxValue;
            int[] unchanged = [0x10000, 0, 0, 0x10000]; // The identity matrix in 16.16 fixed point.
            if (!GetTextMetrics(dc, out var line) || GetGlyphOutline(dc, 'H', metricsOnly, out var capital, 0, IntPtr.Zero, unchanged) == failed) return 0;
            // Twice the distance from the middle of the line to the middle of the capitals. A half pixel stays below the middle,
            // since GDI places the line half a pixel higher where the space above and below cannot be equal.
            var below = 2 * (line.Ascent - capital.Origin.Y) + (int)capital.Height - line.Height;
            return -(below >> 1);
        }
        finally { SelectObject(dc, before); DeleteObject(handle); g.ReleaseHdc(dc); }
    }

    /// <summary>The digit that takes the most room, for text whose digits change while it is shown. Not every typeface has digits of equal width.</summary>
    public static char WidestDigit(Font font)
    {
        if (!widest.TryGetValue(font, out var digit)) widest[font] = digit = "0123456789".MaxBy(c => Ui.Measure(c.ToString(), font).Width);
        return digit;
    }

    public static Font Create(TextWeight weight, float size, GraphicsUnit unit = GraphicsUnit.Point) => current.Create(weight, size, unit);

    /// <summary>Font in physical pixels, shared for the app lifetime. The sizes come from a fixed scale, so the cache stays small.</summary>
    public static Font Pixels(TextWeight weight, int pixels)
    {
        if (!cache.TryGetValue((weight, pixels), out var font)) cache[(weight, pixels)] = font = Create(weight, pixels, GraphicsUnit.Pixel);
        return font;
    }

    /// <summary>GDI+ draws from the private collection. GDI, which paints native fields and TextRenderer text, needs its own registration.</summary>
    internal static FontSet Load(Func<string, Stream?> open)
    {
        var collection = new PrivateFontCollection();
        var registered = new List<IntPtr>();
        try
        {
            foreach (var file in Files)
            {
                using var stream = open(file) ?? throw new FileNotFoundException("Typsnittet saknas i programmet.", file);
                Register(stream, collection, registered);
            }
            var regular = collection.Families.First(f => f.Name == "Overpass");
            var semiBold = collection.Families.First(f => f.Name == "Overpass SemiBold");
            if (!regular.IsStyleAvailable(FontStyle.Bold)) throw new InvalidDataException("Overpass saknar fet stil.");
            return new(collection, regular, semiBold);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException or ExternalException)
        {
            System.Diagnostics.Debug.WriteLine($"Overpass kunde inte läsas, Segoe UI används: {e.Message}");
            foreach (var handle in registered) RemoveFontMemResourceEx(handle);
            collection.Dispose();
            return new(null, null, null);
        }
    }

    private static void Register(Stream stream, PrivateFontCollection collection, List<IntPtr> registered)
    {
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        HideGlyphClasses(bytes);
        // The collection reads from this memory for as long as the app runs, so it is not freed after success.
        var memory = Marshal.AllocCoTaskMem(bytes.Length);
        Marshal.Copy(bytes, 0, memory, bytes.Length);
        collection.AddMemoryFont(memory, bytes.Length);
        var handle = AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, out var count);
        if (handle == IntPtr.Zero || count == 0) throw new InvalidDataException("Windows kunde inte läsa typsnittet.");
        registered.Add(handle);
    }

    /// <summary>Overpass classes the middle dot as a combining mark in its GDEF table. GDI then gives it no width, and "1.24.0 · Stänger" loses a space.
    /// Under another name the table is ignored. The name still sorts in the same place, and only the copy in memory changes.</summary>
    private static void HideGlyphClasses(Span<byte> font)
    {
        if (font.Length < 12) return;
        var tables = font[12..Math.Min(font.Length, 12 + 16 * (font[4] << 8 | font[5]))];
        for (var at = 0; at + 16 <= tables.Length; at += 16)
            if (tables.Slice(at, 4).SequenceEqual("GDEF"u8)) tables[at + 3] = (byte)'Z';
    }

    /// <summary>Stands for the share of the type size that text moves. The product is the measured number of whole pixels at that size.</summary>
    internal readonly struct CapitalDrop
    {
        public static float operator *(CapitalDrop drop, float size)
        {
            var pixels = Math.Max(1, (int)Math.Round(size));
            if (!drops.TryGetValue(pixels, out var move)) drops[pixels] = move = DropOf(Pixels(TextWeight.Regular, pixels));
            return move;
        }
    }

    internal sealed record FontSet(PrivateFontCollection? Collection, FontFamily? Regular, FontFamily? SemiBold)
    {
        public bool Embedded => Regular is not null && SemiBold is not null;
        public Font Create(TextWeight weight, float size, GraphicsUnit unit) => weight switch
        {
            TextWeight.Bold => Regular is null ? new("Segoe UI", size, FontStyle.Bold, unit) : new(Regular, size, FontStyle.Bold, unit),
            TextWeight.SemiBold => SemiBold is null ? new("Segoe UI Semibold", size, FontStyle.Regular, unit) : new(SemiBold, size, FontStyle.Regular, unit),
            _ => Regular is null ? new("Segoe UI", size, FontStyle.Regular, unit) : new(Regular, size, FontStyle.Regular, unit),
        };
    }
}
