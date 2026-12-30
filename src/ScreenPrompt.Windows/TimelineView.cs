using System.ComponentModel;
using System.Globalization;

namespace ScreenPrompt;

/// <summary>Timeline in the original's time: numbered times, kept and removed parts, covers, playhead and axis. All times are seconds.
/// The owner supplies the data and hears about seeks, selections and moved edges; the control keeps no project of its own.</summary>
public sealed partial class TimelineView : UiItemControl
{
    private readonly List<TimelineMark> marks = [];
    private readonly List<TimelineRange> cuts = [];
    private readonly List<TimelineCover> covers = [];
    private double duration = 1, position;
    private TimelineRange kept = new(0, 1);
    private TimelineRange? interval;
    private TimelineSelection selection = TimelineSelection.None;

    /// <summary>The user moved the playhead. Position already has the new value.</summary>
    public event EventHandler? Seek;
    /// <summary>The user or the owner chose another part.</summary>
    public event EventHandler? SelectionChanged;
    /// <summary>An edge is being dragged. The data is still unchanged; use it to update time fields.</summary>
    public event EventHandler<TimelineRangeEventArgs>? RangeChanging;
    /// <summary>An edge was released or moved with the keyboard. The control has taken over the new range.</summary>
    public event EventHandler<TimelineRangeEventArgs>? RangeChanged;

    public TimelineView()
    {
        AccessibleName = "Tidslinje";
        Height = Ui.Scale(this, FullHeight);
    }

    // ---- Data --------------------------------------------------------------------------------------------------

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Duration
    {
        get => duration;
        set
        {
            duration = double.IsFinite(value) && value > 0 ? value : 1;
            kept = new(0, duration); position = Math.Min(position, duration); Invalidate();
        }
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Position
    {
        get => position;
        set
        {
            var next = double.IsFinite(value) ? Math.Clamp(value, 0, duration) : 0;
            if (next == position) return;
            position = next; Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }
    /// <summary>What trimming keeps. The rest is drawn as removed.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TimelineRange Kept { get => kept; set { kept = Ordered(value); Invalidate(); } }
    /// <summary>The marked range, drawn with a yellow outline. Null when nothing is marked.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TimelineRange? Interval
    {
        get => interval;
        set
        {
            interval = value is { } range ? Ordered(range) : null;
            if (interval is null && selection.Part == TimelinePart.Interval) Selection = TimelineSelection.None;
            Invalidate();
        }
    }
    public IReadOnlyList<TimelineMark> Marks => marks;
    public IReadOnlyList<TimelineRange> Cuts => cuts;
    public IReadOnlyList<TimelineCover> Covers => covers;
    public void SetMarks(IEnumerable<TimelineMark> values) => Replace(marks, values, TimelinePart.Mark);
    public void SetCuts(IEnumerable<TimelineRange> values) => Replace(cuts, values.Select(Ordered), TimelinePart.Cut);
    public void SetCovers(IEnumerable<TimelineCover> values) => Replace(covers, values, TimelinePart.Cover);

    private void Replace<T>(List<T> list, IEnumerable<T> values, TimelinePart part)
    {
        ArgumentNullException.ThrowIfNull(values);
        var next = values.ToArray();
        CancelDrag();
        list.Clear(); list.AddRange(next);
        if (selection.Part == part && selection.Index >= list.Count) Selection = TimelineSelection.None;
        Invalidate();
    }
    private TimelineRange Ordered(TimelineRange range)
    {
        var start = Math.Clamp(Math.Min(range.Start, range.End), 0, duration);
        return new(start, Math.Clamp(Math.Max(range.Start, range.End), start, duration));
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TimelineSelection Selection
    {
        get => selection;
        set
        {
            var count = value.Part switch { TimelinePart.Mark => marks.Count, TimelinePart.Cut => cuts.Count, TimelinePart.Cover => covers.Count, TimelinePart.Interval => interval is null ? 0 : 1, TimelinePart.Kept => 1, _ => 1 };
            if (value.Index < 0 || value.Index >= count) value = TimelineSelection.None;
            if (value == selection) return;
            CancelDrag();
            selection = value; Invalidate();
            if (IndexOf(value) is var item && item >= 0) FocusedItem = item;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    /// <summary>The range that the selection covers, including an edge that is being dragged. Null for a mark or no selection.</summary>
    public TimelineRange? SelectedRange => preview ?? RangeOf(selection);

    /// <summary>Keyboard step for the playhead and the edges, in seconds. Shift moves ten times as far.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Step { get; set; } = 0.1;
    /// <summary>Shortest range that an edge can leave, in seconds.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double MinimumLength { get; set; } = 0.1;

    private TimelineRange? RangeOf(TimelineSelection part) => part.Part switch
    {
        TimelinePart.Cut => cuts[part.Index],
        TimelinePart.Cover => new(covers[part.Index].Start, covers[part.Index].End),
        TimelinePart.Interval => interval,
        TimelinePart.Kept => kept,
        _ => null,
    };
    private TimelineRange Shown(TimelineSelection part) => part == selection && preview is { } moving ? moving : RangeOf(part)!.Value;

    /// <summary>Clock used on the axis and for screen readers: 00:12,800, or 00:12 without thousandths.</summary>
    public static string Clock(double seconds, bool thousandths = true)
    {
        var time = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, seconds) * 1000));
        var text = $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
        return thousandths ? text + "," + time.Milliseconds.ToString("000", CultureInfo.InvariantCulture) : text;
    }

    // ---- Parts for the keyboard and screen readers: marks, cuts, covers and the marked range ----------------------

    internal override int ItemCount => marks.Count + cuts.Count + covers.Count + (interval is null ? 0 : 1);
    private TimelineSelection PartAt(int item)
    {
        if (item < marks.Count) return new(TimelinePart.Mark, item);
        item -= marks.Count;
        if (item < cuts.Count) return new(TimelinePart.Cut, item);
        item -= cuts.Count;
        return item < covers.Count ? new(TimelinePart.Cover, item) : new(TimelinePart.Interval);
    }
    private int IndexOf(TimelineSelection part) => part.Part switch
    {
        TimelinePart.Mark => part.Index,
        TimelinePart.Cut => marks.Count + part.Index,
        TimelinePart.Cover => marks.Count + cuts.Count + part.Index,
        TimelinePart.Interval => ItemCount - 1,
        _ => -1,
    };
    private double StartOf(int item) => PartAt(item) is { Part: TimelinePart.Mark } mark ? marks[mark.Index].Time : RangeOf(PartAt(item))!.Value.Start;

    internal override AccessibleRole ItemRole => AccessibleRole.ListItem;
    protected override AccessibleRole ContainerRole => AccessibleRole.Slider;
    protected override string? ContainerValue => $"{Clock(position)} av {Clock(duration)}";
    internal override string ItemName(int index)
    {
        var part = PartAt(index);
        if (part.Part == TimelinePart.Mark) return $"Tidpunkt {part.Index + 1}, {Clock(marks[part.Index].Time)}" + (marks[part.Index].HasImage ? "" : ", ingen bild än");
        var range = Shown(part);
        var name = part.Part switch { TimelinePart.Cut => "Borttaget", TimelinePart.Cover => covers[part.Index].Text, _ => "Markerat tidsintervall" };
        return $"{name}, {Clock(range.Start)} till {Clock(range.End)}";
    }
    internal override AccessibleStates ItemState(int index) => AccessibleStates.Focusable | AccessibleStates.Selectable | (PartAt(index) == selection ? AccessibleStates.Selected : 0);
    internal override void Activate(int index)
    {
        var part = PartAt(index);
        Selection = part;
        if (part.Part == TimelinePart.Mark) MoveTo(marks[part.Index].Time);
    }

    private void MoveTo(double time)
    {
        var before = position; Position = time;
        if (position != before) Seek?.Invoke(this, EventArgs.Empty);
    }
}
