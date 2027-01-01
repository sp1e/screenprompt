using ScreenPrompt;

internal static partial class Program
{
    private static TimelineView Sample()
    {
        var line = new TimelineView { Width = 906, Duration = 90 };
        line.SetMarks([new(0), new(30), new(90, false)]); line.SetCuts([new(40, 50), new(60, 70)]); line.SetCovers([new(10, 20), new(75, 80, true)]);
        return line;
    }
    // 900 pixels of track for 90 seconds: ten pixels per second from x = 3.
    private static Point Track(double time) => new(3 + (int)Math.Round(time * 10), 50);

    private static void CheckTimeline()
    {
        using var line = Sample(); using var stand = new Stand(line);
        int seeks = 0, selections = 0; line.Seek += (_, _) => seeks++; line.SelectionChanged += (_, _) => selections++;
        line.Position = 3;
        Record("Setting the position from code raises no seek", seeks == 0 && line.Position == 3);
        Click(line, Track(25));
        Record("Click on the track moves the playhead", seeks == 1 && line.Position == 25);
        MouseDown(line, Track(5)); MouseMove(line, Track(8)); MouseMove(line, new(5000, 50)); MouseUp(line, new(5000, 50));
        Record("Dragging the playhead follows the mouse and stops at the end", seeks == 4 && line.Position == 90);
        Press(line, Keys.Home); Press(line, Keys.Right); var small = line.Position; Press(line, Keys.Shift | Keys.Right); var large = line.Position; Press(line, Keys.Left);
        Record("Arrow keys step a tenth and Shift a whole second", small == 0.1 && large == 1.1 && line.Position == 1.0);
        Press(line, Keys.PageUp); var page = line.Position; Press(line, Keys.End);
        Record("Page Up moves a tenth of the video and End goes to the end", page == 10 && line.Position == 90);

        selections = 0; line.Selection = TimelineSelection.None;
        Click(line, Center(line.ItemBounds(1)));
        Record("Click on a flag selects the time and moves the playhead there", line.Selection == new TimelineSelection(TimelinePart.Mark, 1) && line.Position == 30 && selections == 1);
        Click(line, Track(65));
        Record("Click on a removed part selects it", line.Selection == new TimelineSelection(TimelinePart.Cut, 1) && line.SelectedRange == new TimelineRange(60, 70));
        var before = line.Position; Click(line, Center(line.ItemBounds(5)));
        Record("Click on a cover selects it without moving the playhead", line.Selection == new TimelineSelection(TimelinePart.Cover, 0) && line.Position == before);
        Click(line, Track(55));
        Record("Click on a kept part clears the selection", line.Selection == TimelineSelection.None);
        var order = new List<TimelineSelection>(); for (var i = 0; i < 8; i++) { Press(line, Keys.Down); order.Add(line.Selection); }
        Record("Down goes through all parts in time order and stops at the last", order.Take(7).SequenceEqual([new(TimelinePart.Mark, 0), new(TimelinePart.Cover, 0), new(TimelinePart.Mark, 1), new(TimelinePart.Cut, 0), new(TimelinePart.Cut, 1), new(TimelinePart.Cover, 1), new(TimelinePart.Mark, 2)]) && order[7] == order[6]);
        Press(line, Keys.Escape);
        Record("Esc clears the selection", line.Selection == TimelineSelection.None);
        line.Selection = new(TimelinePart.Cut, 1); line.SetCuts([new(40, 50)]);
        Record("Removing the selected part clears the selection", line.Selection == TimelineSelection.None);

        Rectangle first = line.ItemBounds(0), last = line.ItemBounds(2);
        Record("Flags at both ends stay inside the control", first.Left >= 0 && last.Right <= line.Width);
        line.Position = 12.8; var spoken = line.AccessibilityObject;
        Record("Screen readers hear the position and every part", spoken.Role == AccessibleRole.Slider && spoken.Value == "00:12,800 av 01:30,000" && spoken.GetChild(2)!.Name == "Tidpunkt 3, 01:30,000, ingen bild än" && spoken.GetChild(3)!.Name == "Borttaget, 00:40,000 till 00:50,000" && spoken.GetChild(5)!.Name == "Färgad ram, 01:15,000 till 01:20,000");
        Record("The axis uses round steps that keep the labels apart", TimelineView.AxisStep(42, 930, 74) == 5 && TimelineView.AxisStep(300, 930, 74) == 30 && TimelineView.AxisStep(2, 200, 74) == 1);

        using var empty = new TimelineView { Width = 300, Duration = double.NaN }; using var other = new Stand(empty); using var bitmap = new Bitmap(300, 120);
        empty.DrawToBitmap(bitmap, new(0, 0, 300, 120)); Press(empty, Keys.Down); Click(empty, new(150, 50)); empty.Width = 1; empty.Position = double.NaN;
        Record("An empty timeline without a duration works", empty.Position == 0 && empty.Selection == TimelineSelection.None);
    }

    private static void CheckTimelineRanges()
    {
        using var line = Sample(); using var stand = new Stand(line);
        var moving = new List<TimelineRange>(); var changed = new List<(TimelineSelection Part, TimelineRange Range)>();
        line.RangeChanging += (_, e) => moving.Add(e.Range); line.RangeChanged += (_, e) => changed.Add((e.Selection, e.Range));
        var cut = new TimelineSelection(TimelinePart.Cut, 0); line.Selection = cut;
        line.Position = 1;
        MouseDown(line, Track(50)); MouseMove(line, Track(52)); MouseMove(line, Track(55));
        Record("Dragging an edge reports the way there and leaves the data", moving.SequenceEqual([new(40, 52), new(40, 55)]) && changed.Count == 0 && line.Cuts[0] == new TimelineRange(40, 50) && line.SelectedRange == new TimelineRange(40, 55));
        MouseUp(line, Track(55));
        Record("Releasing the edge changes the range once", changed.Count == 1 && changed[0] == (cut, new TimelineRange(40, 55)) && line.Cuts[0] == new TimelineRange(40, 55) && line.Position == 1);
        MouseDown(line, Track(55)); MouseMove(line, Track(68)); MouseUp(line, Track(68));
        Record("A removed part stops at the next one", line.Cuts[0] == new TimelineRange(40, 60));
        MouseDown(line, Track(40)); MouseMove(line, Track(80)); MouseUp(line, Track(80));
        Record("An edge cannot pass the other edge", line.Cuts[0] == new TimelineRange(59.9, 60));
        line.SetCuts([new(40, 50), new(60, 70)]); line.Selection = cut; changed.Clear();
        MouseDown(line, Track(50)); MouseMove(line, Track(55)); Press(line, Keys.Escape); MouseUp(line, Track(55));
        Record("Esc during a drag puts the edge back and keeps the selection", changed.Count == 0 && line.Cuts[0] == new TimelineRange(40, 50) && line.Selection == cut && line.SelectedRange == new TimelineRange(40, 50));
        MouseDown(line, Track(50)); MouseMove(line, Track(55)); Native.ReleaseCapture(); MouseUp(line, Track(55));
        Record("Losing the mouse during a drag puts the edge back", changed.Count == 0 && line.Cuts[0] == new TimelineRange(40, 50));
        MouseDown(line, Track(50)); MouseUp(line, Track(50));
        Record("Pressing an edge without moving changes nothing", changed.Count == 0);
        MouseMove(line, Track(50), false); var cursor = line.Cursor; MouseMove(line, Track(55), false);
        Record("The pointer shows where an edge can be dragged", cursor == Cursors.SizeWE && line.Cursor != Cursors.SizeWE);

        Press(line, Keys.Control | Keys.Right); Press(line, Keys.Alt | Keys.Shift | Keys.Left);
        Record("Ctrl moves the start and Alt the end from the keyboard", changed.Count == 2 && line.Cuts[0] == new TimelineRange(40.1, 49));
        line.Selection = new(TimelinePart.Cover, 0); changed.Clear();
        MouseDown(line, new(3 + 200, 84)); MouseMove(line, new(3 + 250, 84)); MouseUp(line, new(3 + 250, 84));
        Record("A cover's edge can be dragged and may pass a removed part's time", changed.Count == 1 && line.Covers[0].End == 25);
        line.Interval = new(5, 15); line.Selection = new(TimelinePart.Interval); Press(line, Keys.Control | Keys.Left);
        Record("The marked range changes from the keyboard", line.Interval == new TimelineRange(4.9, 15));
        line.Interval = null;
        Record("Clearing the marked range clears its selection", line.Selection == TimelineSelection.None);
        line.Selection = new(TimelinePart.Kept); changed.Clear(); MouseDown(line, Track(0)); MouseMove(line, Track(4)); MouseUp(line, Track(4));
        Record("Trimming drags the kept part's edges", line.Kept == new TimelineRange(4, 90) && changed.Count == 1 && changed[0].Part.Part == TimelinePart.Kept);
        line.Selection = TimelineSelection.None; changed.Clear(); Press(line, Keys.Control | Keys.Right);
        Record("Edge keys without a selection do nothing", changed.Count == 0);
        line.Enabled = false; line.Selection = cut; MouseMove(line, Track(50), false);
        Record("A disabled timeline offers no edge", line.Cursor != Cursors.SizeWE);
        using var faded = Picture(line); line.Enabled = true; using var ready = Picture(line);
        double Strength(Bitmap picture) => Enumerable.Range(0, picture.Width).Max(x => Enumerable.Range(0, picture.Height).Max(y => Contrast(picture.GetPixel(x, y), line.BackColor)));
        Record($"A disabled timeline is paler than one in use ({Strength(ready):0.0} to {Strength(faded):0.0})", Strength(faded) < Strength(ready) * 0.7);
    }
}
