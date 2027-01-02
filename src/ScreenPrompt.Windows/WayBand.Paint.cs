using System.Drawing.Drawing2D;

namespace ScreenPrompt;

// How the band looks at rest and on the way between two states. The block of the current stop glides over the band, and what it covers
// is drawn in the block's colors. The line behind it is filled in, and a stop that has been passed gets its check mark.
public sealed partial class WayBand
{
    private const int WmPrint = 0x0317, WmPrintClient = 0x0318;

    /// <summary>One stop as drawn. Hole is 1 for an open node and 0 for a filled one, Check is how much of the check mark is drawn and
    /// Solid how much of the line before the stop. Name is how clear the name is under the block. Beside the block it shows only when NamedOutside.</summary>
    private readonly record struct Look(RectangleF Block, float Node, float Hole, float Check, float Solid, float Inset, float Name, bool NamedOutside, bool Words);
    /// <summary>The whole band as drawn: the block, the stops and how red the recording node is.</summary>
    private sealed record Scene(RectangleF Here, Look[] Stops, float Red);

    private readonly string?[] before = new string?[3];
    private WayMotion? motion;
    private Scene? from;
    private bool drawn, still;

    private WayMotion Motion => motion ??= new(Invalidate);
    /// <summary>True while a transition runs.</summary>
    internal bool Moving => motion is { Running: true };
    private bool CanMove => drawn && Visible && IsHandleCreated && WayMotion.Allowed;
    private double Share(int track) => still || motion is null ? 1 : motion.Share(track);

    // ---- Transitions -------------------------------------------------------------------------------------------

    /// <summary>Called before a change of state. The transition starts from what is on the screen, also in the middle of another one.</summary>
    private void BeginMove()
    {
        if (!CanMove) { EndMotion(); return; }
        from = Shown();
        Motion.Start(WayMotion.Move, WayMotion.MoveLength);
    }

    private void BeginWord(WayStop stop)
    {
        if (!CanMove) { EndMotion(); return; }
        // The clock of a recording changes every second, and a transition each time would cost several per cent of a core. The digits change at once.
        if (recording && stop == current) return;
        BeginMove();
        before[(int)stop] = Share(WayMotion.Word + (int)stop) < WordTurn ? before[(int)stop] : status[(int)stop];
        Motion.Start(WayMotion.Word + (int)stop, WayMotion.WordLength);
    }

    /// <summary>The first picture of a window shows the way from the stop before, which is where the user came from.</summary>
    private void Arrive()
    {
        drawn = true;
        if (compact && !quiet || current == WayStop.Record || !CanMove) return;
        from = Target((int)current - 1);
        Motion.Start(WayMotion.Move, WayMotion.MoveLength, WayMotion.ArrivalPause);
    }

    private void EndMotion() { from = null; motion?.Stop(); }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) EndMotion(); }
    // The starting picture is measured in the old size, so a transition ends when the band changes size.
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); EndMotion(); }

    // A picture of the window, such as DrawToBitmap, shows the state and never the way to it.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg is not (WmPrint or WmPrintClient)) { base.WndProc(ref m); return; }
        // WM_PRINT sends WM_PRINTCLIENT to the same control, so the earlier value is put back.
        var was = still; still = true;
        try { base.WndProc(ref m); } finally { still = was; }
    }

    private Scene Target(int here)
    {
        var places = Places(here); var looks = new Look[3];
        for (var i = 0; i < 3; i++)
        {
            var (block, named, words) = places[i]; var state = StateOf(i, here);
            var node = named ? block.Left + S(i == here ? compact ? 12 : 20 : compact ? 0 : 4) : block.Left + (block.Width - Node) / 2;
            looks[i] = new(block, node, state == WayState.Remaining ? 1 : 0, state == WayState.Passed ? 1 : 0, state == WayState.Remaining ? 0 : 1, i == here && !compact ? S(4) : 0, named ? 1 : 0, named, words);
        }
        return new(places[here].Block, looks, recording ? 1 : 0);
    }

    private Scene Shown()
    {
        var to = Target((int)current);
        if (from is null || Share(WayMotion.Move) is var share && share >= 1) return to;
        return Between(from, to, share);
    }

    private static Scene Between(Scene a, Scene b, double share)
    {
        float even = (float)WayMotion.EaseOut(share), ahead = (float)WayMotion.EaseOutFast(share);
        // The edge in front leads, so the block stretches on the way and settles without a bounce.
        var right = b.Here.Left >= a.Here.Left;
        var here = RectangleF.FromLTRB(Blend(a.Here.Left, b.Here.Left, right ? even : ahead), b.Here.Top, Blend(a.Here.Right, b.Here.Right, right ? ahead : even), b.Here.Bottom);
        // An open node closes before its check mark is drawn. What goes away goes first.
        float early = Math.Min(1, even / 0.7f), late = Math.Max(0, (even - 0.7f) / 0.3f);
        var looks = a.Stops.Zip(b.Stops, (x, y) => new Look(
            RectangleF.FromLTRB(Blend(x.Block.Left, y.Block.Left, even), y.Block.Top, Blend(x.Block.Right, y.Block.Right, even), y.Block.Bottom),
            Blend(x.Node, y.Node, even), Blend(x.Hole, y.Hole, early), Blend(x.Check, y.Check, y.Check > x.Check ? late : early), Blend(x.Solid, y.Solid, even),
            Blend(x.Inset, y.Inset, even), y.Name > 0 ? 1 : Blend(x.Name, 0, early), x.NamedOutside && y.NamedOutside, y.Words)).ToArray();
        return new(here, looks, Blend(a.Red, b.Red, even));
    }
    private static float Blend(float a, float b, float share) => a + (b - a) * share;

    // ---- Painting ----------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!drawn && !still) Arrive();
        PaintBand(e.Graphics);
        base.OnPaint(e);
    }

    /// <summary>Paints the band as it looks right now.</summary>
    internal void PaintBand(Graphics g)
    {
        var p = Colors; var scene = Shown(); var here = Rectangle.Round(scene.Here);
        Ui.Fill(g, ClientRectangle, p.Band);
        for (var i = 0; i < 3; i++) if (i != (int)current) PaintGround(g, p, i, Rectangle.Round(scene.Stops[i].Block));
        var state = g.Save();
        g.SetClip(here, CombineMode.Exclude);
        PaintWay(g, p, scene, here, inside: false);
        g.Restore(state); state = g.Save();
        g.SetClip(here, CombineMode.Intersect);
        // In the quiet band the block is as tall and as round as a chosen tool in the row below.
        if (quiet) Ui.FillRounded(g, Rectangle.Inflate(here, 0, -S(4)), S(6), p.Here); else Ui.Fill(g, here, p.Here);
        if ((int)current == FocusedItem && ShowsFocus) Ui.FillRounded(g, Ui.FocusRing(g, this, p, Rectangle.Intersect(here, ClientRectangle), 4), S(2), p.Here);
        PaintWay(g, p, scene, here, inside: true);
        g.Restore(state);
    }

    /// <summary>Hover, pressed and keyboard focus behind a stop that can be chosen.</summary>
    private void PaintGround(Graphics g, Palette p, int index, Rectangle block)
    {
        var box = Rectangle.Intersect(Rectangle.Inflate(block, S(4), -S(compact ? 4 : 6)), ClientRectangle);
        var fill = Ground(p, index);
        if (index == FocusedItem && ShowsFocus) Ui.FillRounded(g, Ui.FocusRing(g, this, p, box, 4), S(2), fill);
        else if (fill != p.Band) Ui.FillRounded(g, box, S(6), fill);
    }
    // A contrast theme has one surface only. There the line under the name shows the hover.
    private Color Ground(Palette p, int index) => index != HotItem || index == (int)current || !ItemEnabled(index) || p.Contrast ? p.Band : Palette.Mix(p.Band, p.BandText, index == down ? 0.22 : 0.1);

    private void PaintWay(Graphics g, Palette p, Scene scene, Rectangle here, bool inside)
    {
        for (var i = 0; i < 3; i++)
        {
            var look = scene.Stops[i];
            if (i > 0) PaintLine(g, LineInk(p, inside), scene.Stops[i - 1], look);
            var covered = here.Contains((int)(look.Node + Node / 2f), Height / 2);
            var ground = inside ? p.Here : Ground(p, i);
            var ink = inside ? p.HereText : ItemEnabled(i) || i == (int)current ? p.BandText : Palette.Mix(p.BandText, p.Band, 0.35);
            PaintNode(g, p, i, look, ink, ground, inside ? scene.Red : 0);
            if (inside ? look.Name > 0 : look.NamedOutside) PaintNames(g, i, look, covered, inside, inside ? Palette.Mix(ground, ink, look.Name) : ink, ground);
        }
    }

    // The nodes say which stops are passed, so the line of the quiet band may stand back.
    private Color LineInk(Palette p, bool inside)
    {
        var ink = inside ? p.HereText : p.BandText;
        return quiet && !p.Contrast ? Palette.Mix(inside ? p.Here : p.Band, ink, 0.4) : ink;
    }

    /// <summary>Dashes of equal length with a whole one at each end. The part of the way that has been passed is drawn through.</summary>
    private void PaintLine(Graphics g, Color ink, Look last, Look next)
    {
        int left = (int)Math.Round(last.Block.Right + last.Inset) + LineMargin, right = (int)Math.Round(next.Block.Left - next.Inset) - LineMargin;
        int height = S(quiet ? 2 : compact ? 3 : 4), top = (Height - height) / 2, length = right - left;
        if (length <= 0) return;
        using var brush = new SolidBrush(ink);
        var solid = (int)Math.Round(length * next.Solid);
        if (solid > 0) g.FillRectangle(brush, left, top, solid, height);
        if (solid >= length) return;
        int dash = S(8), count = DashCount(length, dash);
        if (count <= 1) { dash = Math.Min(dash, length); g.FillRectangle(brush, left + (length - dash) / 2, top, dash, height); return; }
        var step = (length - dash) / (count - 1d);
        for (var i = 0; i < count; i++) g.FillRectangle(brush, left + (int)Math.Round(step * i), top, dash, height);
    }

    /// <summary>The number of dashes whose gaps come closest to the length of a dash. A gap is never less than half a dash, so a short line stays dashed.</summary>
    internal static int DashCount(int length, int dash)
    {
        var count = (length + dash * 2) / (dash * 2);
        return count > 1 && (length - count * dash) * 2 < dash * (count - 1) ? count - 1 : count;
    }

    private Rectangle NodeBox(Look look) => new((int)Math.Round(look.Node), (Height - Node) / 2, Node, Node);

    private void PaintNode(Graphics g, Palette p, int index, Look look, Color ink, Color ground, float red)
    {
        var node = NodeBox(look); var fill = ink;
        if (index == (int)current && red > 0) fill = Palette.Mix(ink, p.Recording, red);
        Ui.FillCircle(g, node, fill);
        if (look.Hole > 0)
        {
            var size = (Node - 2 * S(compact ? 2 : 3)) * look.Hole;
            Ui.FillCircle(g, new RectangleF(node.Left + (Node - size) / 2, node.Top + (Node - size) / 2, size, size), ground);
        }
        if (!compact && look.Check > 0) PaintCheck(g, node, ground, look.Check);
    }

    /// <summary>The check mark is drawn as by hand: the short stroke first, then the long one.</summary>
    private static void PaintCheck(Graphics g, Rectangle node, Color ink, float share)
    {
        PointF At(float x, float y) => new(node.Left + node.Width * x, node.Top + node.Height * y);
        PointF a = At(0.29f, 0.52f), b = At(0.44f, 0.67f), c = At(0.72f, 0.36f);
        const float turn = 0.35f;
        static PointF Toward(PointF a, PointF b, float share) => new(Blend(a.X, b.X, share), Blend(a.Y, b.Y, share));
        PointF[] points = share <= turn ? [a, Toward(a, b, share / turn)] : [a, b, Toward(b, c, (share - turn) / (1 - turn))];
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
        using var pen = new Pen(ink, node.Width / 11f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, points);
        g.Restore(state);
    }

    private void PaintNames(Graphics g, int index, Look look, bool here, bool inside, Color ink, Color ground)
    {
        Font name = NameFont(here), second = StatusFont(here);
        var x = (int)Math.Round(look.Node) + Node + NodeGap; var nameWidth = Ui.Measure(Names[index], name).Width + 1;
        var both = look.Words && !compact && status[index] is { Length: > 0 };
        // Two lines stand 21 and 17 pixels high around the middle of the band.
        var row = both ? new Rectangle(x, Height / 2 - S(20), nameWidth, S(22)) : new Rectangle(x, 0, nameWidth, Height);
        Ui.DrawText(g, Names[index], name, row, ink);
        if (index == HotItem && index != (int)current && ItemEnabled(index))
        {
            var middle = row.Top + row.Height / 2 + (int)(name.Size * 0.62f);
            using var line = new SolidBrush(ink); g.FillRectangle(line, x, middle, nameWidth - 1, S(2));
        }
        if (!look.Words) return;
        if (!compact) PaintWord(g, index, second, new(x, Height / 2 + S(2), 0, S(18)), ink, ground);
        // In the low band the word belongs to the block, so it never shows over the line while the block grows.
        else if (here && inside) PaintWord(g, index, second, Ui.OnLineOf(name, second, new(x + nameWidth - 1 + S(8), 0, 0, Height)), ink, ground);
    }

    private const double WordTurn = 0.4;

    /// <summary>The old word rises and fades out, then the new one rises into its place.</summary>
    private void PaintWord(Graphics g, int index, Font font, Rectangle row, Color ink, Color ground)
    {
        var share = Share(WayMotion.Word + index); var old = share < WordTurn;
        var text = old ? before[index] : status[index];
        if (text is not { Length: > 0 }) return;
        var seen = share >= 1 ? 1 : old ? 1 - share / WordTurn : WayMotion.EaseOut((share - WordTurn) / (1 - WordTurn));
        row.Offset(0, (int)Math.Round(S(4) * (1 - seen)) * (old ? -1 : 1));
        var color = Palette.Mix(ground, ink, seen);
        if (!recording || index != (int)current) { Ui.DrawText(g, text, font, row with { Width = Ui.Measure(text, font).Width + 2 }, color); return; }
        foreach (var piece in Pieces(text, font))
        {
            var room = piece.Digit ? (piece.Width - Ui.Measure(piece.Text, font).Width) / 2 : 0;
            Ui.DrawText(g, piece.Text, font, row with { X = row.X + room, Width = piece.Width + 2 }, color);
            row.X += piece.Width;
        }
    }
}
