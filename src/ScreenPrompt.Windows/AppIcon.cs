using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ScreenPrompt;

/// <summary>The app's icon: yellow plate with frame corners and an arrow. ScreenPrompt.ico is written by --app-icon from the drawing here.</summary>
internal static class AppIcon
{
    private const string Resource = "ScreenPrompt.ico";
    internal static readonly int[] Sizes = [16, 32, 48, 64, 256];

    /// <summary>Shared by every window and never disposed.</summary>
    public static Icon Shared { get; } = Load(null);

    /// <summary>Own copy in the wanted size, for the notification area.</summary>
    public static Icon Load(Size? size)
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream(Resource) ?? throw new InvalidOperationException("Appens ikon saknas i programfilen.");
        return size is { } wanted ? new Icon(stream, wanted) : new Icon(stream);
    }

    public static Bitmap Draw(int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.ScaleTransform(size / 24f, size / 24f);
        using var plate = new SolidBrush(Color.FromArgb(0xff, 0xc6, 0x1a)); using var ink = new SolidBrush(Color.FromArgb(0x1b, 0x1a, 0x17));
        // Small sizes keep two corners and heavier lines, so that the shape survives 16 pixels.
        var small = size < 24;
        using var shape = UiIcons.Outline("M2 0H22A2 2 0 0 1 24 2V22A2 2 0 0 1 22 24H2A2 2 0 0 1 0 22V2A2 2 0 0 1 2 0Z");
        using var corners = UiIcons.Outline(small ? "M9 4H4v5M20 15v5h-5" : "M9 4H4v5m11-5h5v5M4 15v5h5m11-5v5h-5");
        using var arrow = UiIcons.Outline(small ? "M8 6.5v11l9-5.5Z" : "m9 7.6 7.4 4.4L9 16.4Z");
        using var pen = new Pen(ink, small ? 2.6f : 2);
        g.FillPath(plate, shape); g.DrawPath(pen, corners); g.FillPath(ink, arrow);
        return bitmap;
    }

    /// <summary>Writes the sizes as 32-bit pictures, and 256 as PNG, which is what Windows expects.</summary>
    public static void Write(string path)
    {
        var images = Sizes.Select(size => { using var bitmap = Draw(size); return size < 256 ? Dib(bitmap) : Png(bitmap); }).ToArray();
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((short)0); writer.Write((short)1); writer.Write((short)Sizes.Length);
        var offset = 6 + 16 * Sizes.Length;
        for (var i = 0; i < Sizes.Length; i++)
        {
            // 256 is written as zero.
            writer.Write((byte)Sizes[i]); writer.Write((byte)Sizes[i]); writer.Write((short)0);
            writer.Write((short)1); writer.Write((short)32); writer.Write(images[i].Length); writer.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images) writer.Write(image);
    }

    private static byte[] Png(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private static byte[] Dib(Bitmap bitmap)
    {
        var size = bitmap.Width;
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
        writer.Write(40); writer.Write(size); writer.Write(size * 2); writer.Write((short)1); writer.Write((short)32);
        for (var i = 0; i < 6; i++) writer.Write(0);
        for (var y = size - 1; y >= 0; y--)
            for (var x = 0; x < size; x++) writer.Write(bitmap.GetPixel(x, y).ToArgb());
        // Mask for programs without alpha: a set bit is transparent.
        var row = (size + 31) / 32 * 4;
        for (var y = size - 1; y >= 0; y--)
        {
            var mask = new byte[row];
            for (var x = 0; x < size; x++) if (bitmap.GetPixel(x, y).A < 128) mask[x / 8] |= (byte)(0x80 >> (x % 8));
            writer.Write(mask);
        }
        return stream.ToArray();
    }
}
