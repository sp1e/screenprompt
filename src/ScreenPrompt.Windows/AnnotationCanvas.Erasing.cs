using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>The eraser takes whole markings. A click takes the top one. A drag takes every line on its way as one step to undo,
/// but no cover: that needs a click of its own, so that what it hides is not shown by mistake.
/// The document changes when the button is released, so a drag that is cancelled leaves no trace in it.</summary>
public sealed partial class AnnotationCanvas
{
    /// <summary>The marking that a click would take, framed in the picture.</summary>
    private Annotation? pointed;
    /// <summary>Where the button went down, while it is held.</summary>
    private Point? pressed;
    private PointF reached;
    private bool dragging;
    /// <summary>What the drag has taken so far. It is out of sight but still in the document.</summary>
    private readonly List<Annotation> wiped = [];
    private IReadOnlyList<Annotation> Shown => wiped.Count == 0 ? document.Markings : [.. document.Markings.Where(marking => !wiped.Contains(marking, ReferenceEqualityComparer.Instance))];

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Erasing { get; set { if (field == value) return; CancelPending(); field = value; PointAt(null); Cursor = value ? Cursors.Default : Cursors.Cross; } }

    /// <summary>How far beside a line the eraser takes it, in pixels of the picture.</summary>
    private float EraserReach => Ui.Scale(this, 7) / Transform().Scale;
    private IEnumerable<Annotation> Under(PointF at) => AnnotationHit.At(Shown, at, EraserReach);

    private void BeginErasing(Point at)
    {
        pressed = at; reached = ToPicture(at); dragging = false;
        trail.Start();
        Capture = true;
    }

    private void Erase(Point at)
    {
        if (pressed is not { } start) { PointAt(Under(ToPicture(at)).FirstOrDefault()); return; }
        // A hand that trembles is still a click.
        var still = Ui.Scale(this, 4);
        if (!dragging && Math.Abs(at.X - start.X) < still && Math.Abs(at.Y - start.Y) < still) return;
        dragging = true;
        PointAt(null);
        foreach (var point in trail.Follow(this, at)) Wipe(ToPicture(point));
    }

    /// <summary>Takes the lines between the last position and this one, close enough together that no line slips between.</summary>
    private void Wipe(PointF to)
    {
        var from = reached; reached = to;
        var parts = Math.Max(1, (int)MathF.Ceiling(PenCurve.Distance(from, to) / EraserReach));
        for (var i = 0; i <= parts; i++)
        {
            var at = new PointF(from.X + (to.X - from.X) * i / parts, from.Y + (to.Y - from.Y) * i / parts);
            foreach (var marking in Under(at).Where(marking => marking.Tool != AnnotationTool.Cover).ToArray()) { wiped.Add(marking); Invalidate(); }
        }
    }

    private void EndErasing(Point at)
    {
        Erase(at);
        var clicked = dragging ? null : Under(ToPicture(pressed!.Value)).FirstOrDefault();
        Annotation[] taken = clicked is null ? [.. wiped] : [clicked];
        pressed = null; wiped.Clear(); Capture = false;
        if (document.Erase(taken)) { Changed?.Invoke(); Invalidate(); }
        PointAt(Erasing ? Under(ToPicture(at)).FirstOrDefault() : null);
    }

    private void DropErasing()
    {
        pressed = null;
        if (wiped.Count == 0) return;
        wiped.Clear();
        Invalidate();
    }

    private void PointAt(Annotation? marking)
    {
        if (ReferenceEquals(marking, pointed)) return;
        foreach (var changed in new[] { pointed, marking }) if (changed is not null) Invalidate(Rectangle.Inflate(Frame(changed), Ui.Scale(this, 4), Ui.Scale(this, 4)));
        pointed = marking;
        if (Erasing) Cursor = marking is null ? Cursors.Default : Cursors.Hand;
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); PointAt(null); }

    private Rectangle Frame(Annotation marking)
    {
        var (scale, offset) = Transform();
        var area = AnnotationHit.Extent(marking);
        return Rectangle.Inflate(Rectangle.Ceiling(new RectangleF(offset.X + area.X * scale, offset.Y + area.Y * scale, area.Width * scale, area.Height * scale)), Ui.Scale(this, 5), Ui.Scale(this, 5));
    }

    // Dark below yellow, so that the frame is seen on a picture of any color.
    private void DrawPointed(Graphics g)
    {
        if (pointed is null || !document.Markings.Contains(pointed)) return;
        var colors = Palette.For(ThemeChoice.Light);
        using var under = new Pen(colors.FocusOuter, Ui.Scale(this, 4)); using var over = new Pen(colors.FocusInner, Ui.Scale(this, 2));
        g.DrawRectangle(under, Frame(pointed)); g.DrawRectangle(over, Frame(pointed));
    }
}
