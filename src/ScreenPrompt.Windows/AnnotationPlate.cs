using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ScreenPrompt;

/// <summary>The picture with its finished markings, kept in the pixels of the surface that shows it. Scaling the picture takes many
/// times longer than copying the result, so it is done once per size and not for every movement of the mouse.</summary>
internal sealed class AnnotationPlate(AnnotationDocument document) : IDisposable
{
    private readonly List<Annotation> drawn = [];
    private Bitmap? picture, plate;
    private (Size Size, float Scale, PointF Offset, Color Back) view;

    /// <summary>The finished surface. It belongs to the plate and is only valid until the next call.</summary>
    /// <param name="shown">The markings to draw, when some of those in the document are to be left out.</param>
    public Bitmap Get(Size size, float scale, PointF offset, Color back, IReadOnlyList<Annotation>? shown = null)
    {
        var wanted = (size, scale, offset, back);
        if (picture is null || view != wanted) { Clear(); view = wanted; picture = DrawPicture(); }
        var markings = shown ?? document.Markings;
        // Undo takes the last marking away, and then the rest is drawn again from the clean picture.
        if (plate is null || drawn.Count > markings.Count || drawn.Where((marking, i) => !ReferenceEquals(marking, markings[i])).Any())
        {
            plate?.Dispose(); drawn.Clear();
            plate = picture.Clone(new Rectangle(Point.Empty, size), PixelFormat.Format32bppPArgb);
        }
        if (drawn.Count < markings.Count)
        {
            using var graphics = Graphics.FromImage(plate);
            Enter(graphics, view.Scale, view.Offset, document.Source.Size);
            for (var i = drawn.Count; i < markings.Count; i++) { AnnotationDocument.DrawAnnotation(graphics, markings[i]); drawn.Add(markings[i]); }
        }
        return plate;
    }

    /// <summary>Draws in the coordinates of the picture, and never outside it.</summary>
    public static void Enter(Graphics graphics, float scale, PointF offset, Size picture)
    {
        graphics.TranslateTransform(offset.X, offset.Y);
        graphics.ScaleTransform(scale, scale);
        graphics.SetClip(new Rectangle(Point.Empty, picture), CombineMode.Intersect);
    }

    private Bitmap DrawPicture()
    {
        var result = new Bitmap(view.Size.Width, view.Size.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(result);
        graphics.Clear(view.Back);
        Enter(graphics, view.Scale, view.Offset, document.Source.Size);
        graphics.InterpolationMode = view.Scale == 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        // Mirrored edges keep the outermost pixels from fading into the background.
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        var source = document.Source;
        graphics.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
        return result;
    }

    private void Clear()
    {
        picture?.Dispose(); plate?.Dispose();
        picture = plate = null; drawn.Clear();
    }
    public void Dispose() => Clear();
}
