using System.Buffers.Binary;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ScreenPrompt;

/// <summary>The cuts of the two typefaces. Heading and HeadingSemiBold are Big Shoulders, the others are Barlow.</summary>
public enum TextWeight { Regular, SemiBold, Bold, HeadingSemiBold, Heading }

/// <summary>Barlow for text and Big Shoulders for headings from the program's own resources, with Segoe UI when a file is missing or damaged. Nothing is installed in Windows.</summary>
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

    /// <summary>The file of each cut, in the order of <see cref="Families"/>. Every file gets a collection of its own. With two files in one collection GDI+ draws
    /// the bold cut as a thickened regular one, and now and then it takes a later file for an earlier one (6 of 240 starts).</summary>
    private static readonly (string Family, string File)[] Sources =
    [
        ("Barlow", "Barlow-Regular.ttf"), ("Barlow SemiBold", "Barlow-SemiBold.ttf"), ("Barlow", "Barlow-Bold.ttf"),
        ("Big Shoulders Text SemiBold", "BigShouldersText-SemiBold.ttf"), ("Big Shoulders Text", "BigShouldersText-Bold.ttf"),
    ];
    /// <summary>Big Shoulders is narrow. A heading gets letters this much larger than its step in the scale, and still takes less width than Barlow.</summary>
    private const float HeadingScale = 1.25f;
    private static readonly Dictionary<(TextWeight, int), Font> cache = [];
    private static readonly Dictionary<Font, (int Drop, int Line, int Ascent)> places = [];
    private static readonly Dictionary<Font, char> widest = [];
    private static readonly FontSet current = Load(name => typeof(UiFonts).Assembly.GetManifestResourceStream("Fonts." + name));

    /// <summary>True when all text is drawn with the bundled typefaces.</summary>
    public static bool Embedded => current.Embedded;

    /// <summary>How far text moves inside a fixed height, so that the middle of its capitals meets the middle of the height. In whole pixels, down when positive.
    /// It comes from the line and the capital H as GDI draws them, so it holds for any typeface, weight and size.</summary>
    internal static int DropOf(Font font) => PlaceOf(font).Drop;
    /// <summary>The height of one line as GDI draws it.</summary>
    internal static int LineOf(Font font) => PlaceOf(font).Line;
    /// <summary>Distance from the top of the line to the one that the letters stand on.</summary>
    internal static int AscentOf(Font font) => PlaceOf(font).Ascent;
    private static (int Drop, int Line, int Ascent) PlaceOf(Font font)
    {
        if (!places.TryGetValue(font, out var place)) places[font] = place = MeasurePlace(font);
        return place;
    }
    private static (int Drop, int Line, int Ascent) MeasurePlace(Font font)
    {
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        IntPtr dc = g.GetHdc(), handle = font.ToHfont(), before = SelectObject(dc, handle);
        try
        {
            const uint metricsOnly = 0, failed = uint.MaxValue;
            int[] unchanged = [0x10000, 0, 0, 0x10000]; // The identity matrix in 16.16 fixed point.
            if (!GetTextMetrics(dc, out var line) || GetGlyphOutline(dc, 'H', metricsOnly, out var capital, 0, IntPtr.Zero, unchanged) == failed) return (0, 0, 0);
            // Twice the distance from the middle of the line to the middle of the capitals. A half pixel stays below the middle,
            // since GDI places the line half a pixel higher where the space above and below cannot be equal.
            var below = 2 * (line.Ascent - capital.Origin.Y) + (int)capital.Height - line.Height;
            return (-(below >> 1), line.Height, line.Ascent);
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
        var collections = new List<PrivateFontCollection>();
        var registered = new List<IntPtr>();
        try
        {
            var families = Sources.Select(source =>
            {
                var collection = new PrivateFontCollection();
                collections.Add(collection);
                using var stream = open(source.File) ?? throw new FileNotFoundException("Typsnittet saknas i programmet.", source.File);
                Register(stream, collection, registered);
                return collection.Families.First(f => f.Name == source.Family);
            }).ToArray();
            return new(collections, new(families[0], families[1], families[2], families[3], families[4]));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException or ExternalException)
        {
            System.Diagnostics.Debug.WriteLine($"Typsnitten kunde inte läsas, Segoe UI används: {e.Message}");
            foreach (var handle in registered) RemoveFontMemResourceEx(handle);
            foreach (var collection in collections) collection.Dispose();
            return new([], null);
        }
    }

    private static void Register(Stream stream, PrivateFontCollection collection, List<IntPtr> registered)
    {
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        TightenLine(bytes);
        // The collection reads from this memory for as long as the app runs, so it is not freed after success.
        var memory = Marshal.AllocCoTaskMem(bytes.Length);
        Marshal.Copy(bytes, 0, memory, bytes.Length);
        collection.AddMemoryFont(memory, bytes.Length);
        var handle = AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, out var count);
        if (handle == IntPtr.Zero || count == 0) throw new InvalidDataException("Windows kunde inte läsa typsnittet.");
        registered.Add(handle);
    }

    /// <summary>Big Shoulders asks for a line of 1.67 times its size. GDI obeys, and a heading of 35 pixels would take 59. This gives it 1.26 times, with room for the ring of the Å.
    /// Only the copy in memory changes. A file with a lower line, such as Barlow, is left as it is.</summary>
    private static void TightenLine(Span<byte> font)
    {
        const int unitsPerEm = 18, winAscent = 74, winDescent = 76;
        var head = Table(font, "head"u8); var os2 = Table(font, "OS/2"u8);
        if (head.Length < unitsPerEm + 2 || os2.Length < winDescent + 2) return;
        var em = BinaryPrimitives.ReadUInt16BigEndian(head[unitsPerEm..]);
        if (BinaryPrimitives.ReadUInt16BigEndian(os2[winAscent..]) + BinaryPrimitives.ReadUInt16BigEndian(os2[winDescent..]) <= em * 3 / 2) return;
        BinaryPrimitives.WriteUInt16BigEndian(os2[winAscent..], (ushort)(em * 1.04));
        BinaryPrimitives.WriteUInt16BigEndian(os2[winDescent..], (ushort)(em * 0.22));
    }
    private static Span<byte> Table(Span<byte> font, ReadOnlySpan<byte> name)
    {
        for (var at = 12; at + 16 <= font.Length && at < 12 + 16 * BinaryPrimitives.ReadUInt16BigEndian(font[4..]); at += 16)
        {
            if (!font.Slice(at, 4).SequenceEqual(name)) continue;
            uint start = BinaryPrimitives.ReadUInt32BigEndian(font[(at + 8)..]), length = BinaryPrimitives.ReadUInt32BigEndian(font[(at + 12)..]);
            return start + (long)length <= font.Length ? font.Slice((int)start, (int)length) : default;
        }
        return default;
    }

    internal sealed record Families(FontFamily Regular, FontFamily SemiBold, FontFamily Bold, FontFamily HeadingSemiBold, FontFamily Heading)
    {
        public FontFamily Of(TextWeight weight) => weight switch
        {
            TextWeight.SemiBold => SemiBold, TextWeight.Bold => Bold, TextWeight.HeadingSemiBold => HeadingSemiBold, TextWeight.Heading => Heading, _ => Regular,
        };
    }

    internal sealed record FontSet(IReadOnlyList<PrivateFontCollection> Collections, Families? Families)
    {
        public bool Embedded => Families is not null;
        public Font Create(TextWeight weight, float size, GraphicsUnit unit)
        {
            var semiBold = weight is TextWeight.SemiBold or TextWeight.HeadingSemiBold;
            var style = weight is TextWeight.Bold or TextWeight.Heading ? FontStyle.Bold : FontStyle.Regular;
            if (Families is null) return new(semiBold ? "Segoe UI Semibold" : "Segoe UI", size, style, unit);
            if (weight is not (TextWeight.Heading or TextWeight.HeadingSemiBold)) return new(Families.Of(weight), size, style, unit);
            // Whole pixels, since GDI has no others. Points are rescaled by Windows.
            var larger = unit == GraphicsUnit.Pixel ? MathF.Round(size * HeadingScale) : size * HeadingScale;
            return new(Families.Of(weight), larger, style, unit);
        }
    }
}
