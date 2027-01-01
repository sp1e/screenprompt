namespace ScreenPrompt;

public sealed partial class TimelineView
{
    // Heights at 100 %: flags 32, track 36, gap 5, covers 20, gap 5, axis 20.
    private const int FullHeight = 120;

    private int S(int value) => Ui.Scale(this, value);
    private Rectangle Track => new(S(3), S(33), Math.Max(1, Width - S(6)), S(36));
    private Rectangle CoverRow => Track with { Y = Track.Bottom + S(5), Height = S(20) };
    private int X(double time) => Track.Left + (int)Math.Round(time / duration * Track.Width);
    private double TimeAt(int x) => Math.Clamp((double)(x - Track.Left) / Track.Width * duration, 0, duration);

    private Rectangle Span(TimelineRange range, Rectangle row)
    {
        int left = X(range.Start), right = X(range.End);
        return new(left, row.Top, Math.Max(S(4), right - left), row.Height);
    }
    // Flags at the ends stay inside the control; the stem still points at the right time.
    private Rectangle Flag(double time) => new(Math.Clamp(X(time) - S(13), 0, Math.Max(0, Width - S(26))), S(1), S(26), S(26));
    private Rectangle BoundsOf(TimelineSelection part) => part.Part switch
    {
        TimelinePart.Mark => Flag(marks[part.Index].Time),
        TimelinePart.Cover => Span(Shown(part), CoverRow),
        _ => Span(Shown(part), Track),
    };
    internal override Rectangle ItemBounds(int index) => BoundsOf(PartAt(index));
    public override Size GetPreferredSize(Size proposedSize) => new(Width, S(FullHeight));
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Height = S(FullHeight); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Height = S(FullHeight); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        PaintTrack(g, p);
        for (var i = 0; i < covers.Count; i++) PaintCover(g, p, i);
        PaintAxis(g, p);
        PaintOutline(g, p);
        PaintPlayhead(g, p);
        // The chosen flag lies above its neighbours.
        for (var i = 0; i < marks.Count; i++) if (selection != new TimelineSelection(TimelinePart.Mark, i)) PaintFlag(g, p, i);
        if (selection.Part == TimelinePart.Mark) PaintFlag(g, p, selection.Index);
        if (ShowsFocus) PaintFocus(g, p);
        // A contrast theme has its own color for what is disabled and no colors in between.
        if (!Enabled && !p.Contrast) Ui.Fill(g, ClientRectangle, Color.FromArgb(120, BackColor));
    }

    private void PaintTrack(Graphics g, Palette p)
    {
        Ui.FillRounded(g, Track, S(3), Enabled ? p.Track : p.Border);
        var kept = Shown(new(TimelinePart.Kept));
        if (kept.Start > 0) PaintRemoved(g, p, new(0, kept.Start));
        if (kept.End < duration) PaintRemoved(g, p, new(kept.End, duration));
        for (var i = 0; i < cuts.Count; i++) PaintRemoved(g, p, Shown(new(TimelinePart.Cut, i)));
    }

    private void PaintRemoved(Graphics g, Palette p, TimelineRange range)
    {
        if (range.Length <= 0) return;
        var box = Span(range, Track);
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, box);
        var width = S(2);
        using (var pen = new Pen(p.ControlBorder, width) { DashPattern = [3f, 2f], Alignment = System.Drawing.Drawing2D.PenAlignment.Inset })
        using (var path = Ui.Rounded(new(box.Left + width / 2, box.Top + width / 2, Math.Max(1, box.Width - width), box.Height - width), S(3)))
            g.DrawPath(pen, path);
        var font = Ui.FontFor(this, TextStep.Strong13);
        if (Ui.Measure("Borttaget", font).Width + S(12) <= box.Width) Ui.DrawText(g, "Borttaget", font, box, p.Foreground, HorizontalAlignment.Center);
    }

    private void PaintCover(Graphics g, Palette p, int index)
    {
        var part = new TimelineSelection(TimelinePart.Cover, index);
        var cover = covers[index]; var box = Span(Shown(part), CoverRow);
        var frame = Color.FromArgb(0xe5, 0x35, 0x2b);
        if (cover.Frame) Ui.DrawBox(g, box, S(3), p.Surface, frame, S(3));
        else
        {
            if (p.Dark) Ui.FillRounded(g, Rectangle.Inflate(box, 1, 1), S(4), p.ControlBorder);
            Ui.FillRounded(g, box, S(3), Color.Black);
        }
        var font = Ui.FontFor(this, TextStep.Strong12);
        if (Ui.Measure(cover.Text, font).Width + S(14) <= box.Width)
            Ui.DrawText(g, cover.Text, font, new(box.Left + S(8), box.Top, box.Width - S(12), box.Height), cover.Frame ? p.Foreground : Color.White);
    }

    private void PaintOutline(Graphics g, Palette p)
    {
        if (interval is not null && selection.Part != TimelinePart.Interval) Outline(g, p, Span(interval.Value, Track));
        if (SelectedRange is not { } range) return;
        var box = Span(range, selection.Part == TimelinePart.Cover ? CoverRow : Track);
        Outline(g, p, box);
        // Handles show that both edges can be dragged.
        foreach (var x in new[] { box.Left, box.Right })
        {
            var grip = new Rectangle(x - S(4), box.Top + box.Height / 2 - S(8), S(8), S(16));
            Ui.DrawBox(g, grip, S(3), p.Accent, p.AccentText, Math.Max(1, S(1)));
        }
    }
    private void Outline(Graphics g, Palette p, Rectangle box)
    {
        using var dark = new Pen(p.AccentText, 1); using var yellow = new Pen(p.Accent, S(3)) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
        var outside = Rectangle.Inflate(box, S(3), S(3));
        g.DrawRectangle(yellow, outside.Left, outside.Top, outside.Width, outside.Height);
        g.DrawRectangle(dark, outside.Left - 1, outside.Top - 1, outside.Width + 1, outside.Height + 1);
    }

    private void PaintPlayhead(Graphics g, Palette p)
    {
        var x = Math.Clamp(X(position), S(3), Math.Max(S(3), Width - S(3)));
        var bar = new Rectangle(x - S(3), S(27), S(6), CoverRow.Bottom + S(4) - S(27));
        Ui.DrawBox(g, bar, S(3), p.Accent, p.AccentText, Math.Max(1, S(1)));
    }

    private void PaintFlag(Graphics g, Palette p, int index)
    {
        var mark = marks[index]; var box = Flag(mark.Time);
        var part = new TimelineSelection(TimelinePart.Mark, index);
        bool chosen = selection == part, over = Enabled && !p.Contrast && HotItem >= 0 && PartAt(HotItem) == part;
        var fill = chosen ? over ? p.AccentHover : p.Accent : mark.HasImage ? over ? Palette.Mix(p.Foreground, p.Surface, 0.2) : p.Foreground : over ? p.Sunken : p.Surface;
        var edge = chosen ? p.AccentText : p.Foreground;
        using (var stem = new SolidBrush(p.Foreground)) g.FillRectangle(stem, Math.Clamp(X(mark.Time), S(1), Width - S(1)) - S(1), box.Bottom, S(2), S(6));
        Ui.DrawBox(g, box, S(4), fill, edge, S(2));
        Ui.DrawText(g, (index + 1).ToString(), Ui.FontFor(this, TextStep.Bold14), box, chosen ? p.AccentText : mark.HasImage ? p.Surface : p.Foreground, HorizontalAlignment.Center);
    }

    private void PaintAxis(Graphics g, Palette p)
    {
        var font = Ui.FontFor(this, TextStep.Small13);
        var row = new Rectangle(0, CoverRow.Bottom + S(5), Width, S(20));
        var last = Clock(duration, false); var lastWidth = Ui.Measure(last, font).Width + 1;
        Ui.DrawText(g, last, font, row, p.Muted, HorizontalAlignment.Right);
        var step = AxisStep(duration, Track.Width, lastWidth + S(40));
        for (var time = 0d; time < duration; time += step)
        {
            var text = Clock(time, false); var width = Ui.Measure(text, font).Width + 1;
            var left = time == 0 ? 0 : X(time) - width / 2;
            if (left + width + S(16) > Width - lastWidth) break;
            Ui.DrawText(g, text, font, new(left, row.Top, width, row.Height), p.Muted);
        }
    }

    /// <summary>The closest round distance between labels that keeps them apart.</summary>
    internal static double AxisStep(double duration, int width, int spacing)
    {
        foreach (var step in new double[] { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600 }) if (step / duration * width >= spacing) return step;
        return Math.Max(600, duration);
    }

    private void PaintFocus(Graphics g, Palette p)
    {
        // The playhead owns the focus until a part is chosen.
        var target = selection.Part == TimelinePart.None ? Rectangle.Inflate(Track, S(2), S(2)) : Rectangle.Inflate(BoundsOf(selection), S(2), S(2));
        target.Intersect(new(0, 0, Width - 1, Height - 1));
        using var outer = new Pen(p.FocusOuter, S(2)) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
        g.DrawRectangle(outer, target);
    }
}
