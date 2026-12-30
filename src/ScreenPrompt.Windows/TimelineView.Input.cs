namespace ScreenPrompt;

public sealed partial class TimelineView
{
    private enum Edge { None, Start, End }
    private Edge dragging;
    private bool scrubbing;
    private TimelineRange? preview;

    /// <summary>The selected range's edge under the pointer.</summary>
    private Edge EdgeAt(Point point)
    {
        if (RangeOf(selection) is not { } range || !Enabled) return Edge.None;
        var box = Span(range, selection.Part == TimelinePart.Cover ? CoverRow : Track);
        if (point.Y < box.Top - S(4) || point.Y > box.Bottom + S(4)) return Edge.None;
        int left = Math.Abs(point.X - box.Left), right = Math.Abs(point.X - box.Right), reach = S(7);
        return Math.Min(left, right) > reach ? Edge.None : right <= left ? Edge.End : Edge.Start;
    }

    /// <summary>Moves one edge within the video, the shortest length and, for a removed part, its neighbours.</summary>
    private TimelineRange Moved(TimelineRange range, Edge edge, double time)
    {
        double low = 0, high = duration;
        if (selection.Part == TimelinePart.Cut)
        {
            low = kept.Start; high = kept.End;
            for (var i = 0; i < cuts.Count; i++)
            {
                if (i == selection.Index) continue;
                if (cuts[i].End <= range.Start) low = Math.Max(low, cuts[i].End);
                if (cuts[i].Start >= range.End) high = Math.Min(high, cuts[i].Start);
            }
        }
        time = Math.Round(time, 3);
        // A range that is already shorter than the limit may grow but not shrink.
        var shortest = Math.Min(MinimumLength, range.Length);
        return edge == Edge.Start
            ? range with { Start = Math.Clamp(time, Math.Min(low, range.Start), Math.Max(range.End - shortest, Math.Min(low, range.Start))) }
            : range with { End = Math.Clamp(time, Math.Min(range.Start + shortest, Math.Max(high, range.End)), Math.Max(high, range.End)) };
    }

    private void Commit(TimelineRange range)
    {
        var part = selection; var before = RangeOf(part);
        preview = null; Invalidate();
        if (before is null || before == range) return;
        switch (part.Part)
        {
            case TimelinePart.Cut: cuts[part.Index] = range; break;
            case TimelinePart.Cover: covers[part.Index] = covers[part.Index] with { Start = range.Start, End = range.End }; break;
            case TimelinePart.Interval: interval = range; break;
            case TimelinePart.Kept: kept = range; break;
        }
        RangeChanged?.Invoke(this, new(part, range));
    }

    private void CancelDrag()
    {
        if (dragging == Edge.None && !scrubbing) return;
        dragging = Edge.None; scrubbing = false; preview = null; Capture = false; Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        dragging = EdgeAt(e.Location);
        if (dragging != Edge.None) { Capture = true; return; }
        var hit = HitPart(e.Location);
        if (hit.Part is TimelinePart.Mark) { Activate(IndexOf(hit)); return; }
        Selection = hit;
        // A click on a cover only selects it; the playhead follows clicks on the track.
        if (hit.Part == TimelinePart.Cover) return;
        if (e.Y < Track.Top - S(4)) return;
        scrubbing = true; Capture = true; MoveTo(TimeAt(e.X));
    }

    private TimelineSelection HitPart(Point point)
    {
        for (var i = marks.Count - 1; i >= 0; i--) if (Flag(marks[i].Time).Contains(point)) return new(TimelinePart.Mark, i);
        for (var i = covers.Count - 1; i >= 0; i--) if (Span(Shown(new(TimelinePart.Cover, i)), CoverRow).Contains(point)) return new(TimelinePart.Cover, i);
        if (!Track.Contains(point)) return TimelineSelection.None;
        for (var i = 0; i < cuts.Count; i++) if (Span(cuts[i], Track).Contains(point)) return new(TimelinePart.Cut, i);
        return interval is { } marked && Span(marked, Track).Contains(point) ? new(TimelinePart.Interval) : TimelineSelection.None;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (scrubbing) { MoveTo(TimeAt(e.X)); return; }
        if (dragging == Edge.None)
        {
            Cursor = EdgeAt(e.Location) != Edge.None ? Cursors.SizeWE : HotItem >= 0 ? Cursors.Hand : Cursors.Default;
            return;
        }
        if (RangeOf(selection) is not { } range) { CancelDrag(); return; }
        var next = Moved(range, dragging, TimeAt(e.X));
        if (next == (preview ?? range)) return;
        preview = next; Invalidate();
        RangeChanging?.Invoke(this, new(selection, next));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var moved = dragging != Edge.None ? preview : null;
        dragging = Edge.None; scrubbing = false; Capture = false;
        if (moved is { } range) Commit(range); else preview = null;
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // Another window took the mouse: the range goes back to what the owner has.
        if (!Capture) CancelDrag();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown
        || keyData == Keys.Escape && (dragging != Edge.None || selection.Part != TimelinePart.None) || base.IsInputKey(keyData);

    /// <summary>Arrows seek, Shift goes ten times as far. Up and down choose a part. Ctrl moves the chosen range's start, Alt its end.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var direction = e.KeyCode switch { Keys.Left => -1, Keys.Right => 1, _ => 0 };
        var distance = direction * Step * (e.Shift ? 10 : 1);
        if (direction != 0 && (e.Control ^ e.Alt))
        {
            if (RangeOf(selection) is not { } range) return;
            Commit(e.Control ? Moved(range, Edge.Start, range.Start + distance) : Moved(range, Edge.End, range.End + distance));
        }
        else if (e.Control || e.Alt) return;
        else if (direction != 0) MoveTo(Math.Round(position + distance, 3));
        else if (!OtherKey(e.KeyCode)) return;
        e.Handled = e.SuppressKeyPress = true;
    }

    private bool OtherKey(Keys key)
    {
        switch (key)
        {
            case Keys.Home: MoveTo(0); return true;
            case Keys.End: MoveTo(duration); return true;
            case Keys.PageUp: MoveTo(position + duration / 10); return true;
            case Keys.PageDown: MoveTo(position - duration / 10); return true;
            case Keys.Down: Choose(1); return true;
            case Keys.Up: Choose(-1); return true;
            case Keys.Escape when dragging != Edge.None: CancelDrag(); return true;
            case Keys.Escape when selection.Part != TimelinePart.None: Selection = TimelineSelection.None; return true;
            case Keys.Enter when selection.Part != TimelinePart.None && ItemCount > 0: MoveTo(selection.Part == TimelinePart.Mark ? marks[selection.Index].Time : RangeOf(selection)!.Value.Start); return true;
            default: return false;
        }
    }

    /// <summary>The next or previous part in time order.</summary>
    private void Choose(int step)
    {
        if (ItemCount == 0) return;
        var order = Enumerable.Range(0, ItemCount).OrderBy(StartOf).ThenBy(i => i).ToArray();
        var now = Array.IndexOf(order, IndexOf(selection));
        var next = now < 0 ? step > 0 ? 0 : order.Length - 1 : Math.Clamp(now + step, 0, order.Length - 1);
        Selection = PartAt(order[next]);
    }
}
