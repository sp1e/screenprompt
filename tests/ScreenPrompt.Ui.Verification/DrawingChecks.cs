using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using ScreenPrompt;

internal static partial class Program
{
    // Whole pixels, like the mouse: a quick arc, a slow shallow line, small loops and a zigzag.
    private static readonly PointF[][] Hands =
    [
        [.. Enumerable.Range(0, 14).Select(i => Pixel(40 + i * 26, 130 - 90 * Math.Sin(i * Math.PI / 13)))],
        [.. Enumerable.Range(0, 180).Select(i => Pixel(440 + i * 2, 60 + i * .35 + 6 * Math.Sin(i / 30.0)))],
        [.. Enumerable.Range(0, 60).Select(i => Pixel(140 + i * 3 + 45 * Math.Cos(i / 5.0), 240 + 45 * Math.Sin(i / 5.0)))],
        [.. Enumerable.Range(0, 81).Select(i => Pixel(440 + i * 4, 200 + (i % 20 < 10 ? i % 20 : 20 - i % 20) * 8))],
    ];
    private static PointF Pixel(double x, double y) => new((float)Math.Round(x), (float)Math.Round(y));

    private static void CheckDrawing(string? folder = null)
    {
        CheckPenCurve(); CheckPendingMarking(); CheckPointerTrail(); CheckCanvas(); CheckEraser(folder); CheckSelection(); CheckInkLayers();
    }

    private static void CheckPenCurve()
    {
        foreach (var (hand, name) in new[] { (Hands[0], "quick arc"), (Hands[1], "slow line") })
        {
            using var curve = PenCurve.Path(hand, new(0, 0, 900, 400))!;
            curve.Flatten(null, .01f);
            var line = curve.PathPoints;
            Record($"A {name} has no corners", LargestTurn(line) < 4 && LargestTurn(hand) > 10);
            Record($"A {name} starts and ends where the hand did", PenCurve.Distance(line[0], hand[0]) < .01f && PenCurve.Distance(line[^1], hand[^1]) < .01f);
        }
        using var zigzag = PenCurve.Path(Hands[3], new(0, 0, 900, 400))!; zigzag.Flatten();
        Record("A corner that the hand meant stays a corner", zigzag.PathPoints.Max(p => p.Y) > 274 && zigzag.PathPoints.Skip(20).SkipLast(20).Min(p => p.Y) < 206);
        Record("A line outside the visible area is not drawn", PenCurve.Path(Hands[0], new(600, 300, 50, 50)) is null);
    }
    private static double LargestTurn(PointF[] line)
    {
        var turns = line.Zip(line.Skip(1)).Where(p => p.First != p.Second).Select(p => Math.Atan2(p.Second.Y - p.First.Y, p.Second.X - p.First.X)).ToArray();
        return turns.Zip(turns.Skip(1)).Max(p => Math.Abs(Math.IEEERemainder(p.Second - p.First, Math.Tau))) * 180 / Math.PI;
    }

    // Only the reported area is drawn after every movement. It must end up like a picture that was drawn in one go.
    private static void CheckPendingMarking()
    {
        foreach (var tool in new[] { AnnotationTool.Pen, AnnotationTool.Arrow, AnnotationTool.Ellipse, AnnotationTool.Cover })
        {
            var marking = new PendingMarking(); var largest = 0f;
            using var stepwise = new Bitmap(900, 330);
            void Draw(Bitmap target, RectangleF area)
            {
                using var g = Graphics.FromImage(target);
                g.SetClip(Rectangle.Inflate(Rectangle.Ceiling(area), 2, 2)); g.Clear(Color.White);
                if (marking.Current is { } current) AnnotationDocument.DrawAnnotation(g, current);
            }
            Draw(stepwise, new(0, 0, 900, 330));
            Draw(stepwise, marking.Begin(tool, Color.Crimson, 6, Hands[2][0], AnnotationCanvas.Step));
            foreach (var point in Hands[2].Concat(Hands[3]).Skip(1))
            {
                var area = marking.Move([point]); Draw(stepwise, area);
                if (tool == AnnotationTool.Pen && marking.Current!.Points.Length is > 6 and < 55) largest = Math.Max(largest, area.Width * area.Height);
            }
            using var whole = new Bitmap(900, 330); Draw(whole, new(0, 0, 900, 330));
            Record($"{tool} drawn step by step equals the finished marking", Same(stepwise, whole));
            if (tool == AnnotationTool.Pen) Record("A movement of the pen redraws only its own end", largest is > 0 and < 10000);
            Draw(stepwise, marking.Cancel());
            Record($"Cancelling {tool} leaves nothing behind", OnlyWhite(stepwise));
        }
        var dot = new PendingMarking(); dot.Begin(AnnotationTool.Pen, Color.Crimson, 4, new(10, 10), 2.5f); dot.Move([new(11, 10)]);
        Record("A click that trembles is a dot", dot.End()!.Points.Length == 1 && !dot.Active);
    }

    private static void CheckPointerTrail()
    {
        static PointerTrail.Position At(int x, int y, uint time) => new() { X = x & 0xFFFF, Y = y & 0xFFFF, Time = time };
        PointerTrail.Position[] history = [At(-5, 40, 30), At(-9, 30, 20), At(-14, 20, 12), At(-20, 10, 10)];
        Record("Merged mouse positions come back in order, also left of the main screen",
            PointerTrail.Between(history, 10, new(-5, 40)).SequenceEqual([new Point(-14, 20), new Point(-9, 30)]));
        Record("Positions from another movement are left out", PointerTrail.Between(history, 10, new(6, 40)).Count == 0 && PointerTrail.Between([], 10, new(6, 40)).Count == 0);
        Record("The clock of Windows may start over", PointerTrail.Between([At(3, 3, 5), At(2, 2, 2), At(1, 1, uint.MaxValue - 4)], uint.MaxValue - 1, new(3, 3)).SequenceEqual([new Point(2, 2)]));
    }

    private static void CheckCanvas()
    {
        using var document = new AnnotationDocument(White(600, 300));
        using var form = Offscreen(new Form { ClientSize = new(700, 400), FormBorderStyle = FormBorderStyle.None });
        var canvas = new AnnotationCanvas(document) { Bounds = new(0, 0, 600 + 2 * Ui.Scale(form, 16), 300 + 2 * Ui.Scale(form, 16)) };
        canvas.Initialize(); form.Controls.Add(canvas); Application.DoEvents();
        var edge = Ui.Scale(canvas, 16);
        void Mouse(string method, PointF at) => Call(canvas, method, new MouseEventArgs(MouseButtons.Left, 1, edge + (int)at.X, edge + (int)at.Y, 0));
        Mouse("OnMouseDown", Hands[0][0]); foreach (var point in Hands[0].Skip(1)) Mouse("OnMouseMove", point);
        using var before = Shot(canvas); Mouse("OnMouseUp", Hands[0][^1]); using var after = Shot(canvas);
        Record("A line looks the same before and after the button is released", Same(before, after));
        using var exported = document.Render(); using var seen = after.Clone(new Rectangle(edge, edge, 600, 300), PixelFormat.Format32bppArgb);
        Record("The editor shows the picture that is exported", Same(seen, exported) && !OnlyWhite(exported));
    }

    // Three lines beside each other, a cover to the right of them and a line that the cover hides.
    private static void CheckEraser(string? folder)
    {
        using var document = new AnnotationDocument(White(600, 300));
        void Add(AnnotationTool tool, params PointF[] points) => document.Add(new(tool, points, Color.Crimson, 4));
        foreach (var x in new[] { 60, 120, 180 }) Add(AnnotationTool.Pen, new(x, 40), new(x, 260));
        Add(AnnotationTool.Pen, new(300, 150), new(400, 150)); Add(AnnotationTool.Cover, new(260, 100), new(460, 200));
        var all = document.Markings.ToArray();
        using var form = Offscreen(new Form { ClientSize = new(700, 400), FormBorderStyle = FormBorderStyle.None });
        var canvas = new AnnotationCanvas(document) { Bounds = new(0, 0, 600 + 2 * Ui.Scale(form, 16), 300 + 2 * Ui.Scale(form, 16)) };
        canvas.Initialize(); form.Controls.Add(canvas); Application.DoEvents();
        int edge = Ui.Scale(canvas, 16), changes = 0; canvas.Changed += () => changes++;
        void Mouse(string method, int x, int y, MouseButtons button = MouseButtons.Left) => Call(canvas, method, new MouseEventArgs(button, 1, edge + x, edge + y, 0));
        void Drag(int from, int to, int y) { Mouse("OnMouseDown", from, y); for (var x = from; x <= to; x += 20) Mouse("OnMouseMove", x, y); }
        canvas.Erasing = true;

        using (var calm = Shot(canvas))
        {
            Mouse("OnMouseMove", 61, 150, MouseButtons.None); using var hot = Shot(canvas);
            Mouse("OnMouseMove", 90, 20, MouseButtons.None); using var left = Shot(canvas);
            Record("The eraser frames the marking under the pointer", !Same(calm, hot) && Same(calm, left));
            if (folder is not null) hot.Save(Path.Combine(folder, "sudda-under-pekaren.png"), ImageFormat.Png);
        }
        Mouse("OnMouseDown", 90, 150); Mouse("OnMouseUp", 90, 150);
        Record("A click beside the markings erases nothing", document.Count == 5 && changes == 0);
        Mouse("OnMouseDown", 120, 150); Mouse("OnMouseMove", 121, 151); Mouse("OnMouseUp", 121, 151);
        Record("A click erases one marking", document.Markings.SequenceEqual([all[0], all[2], all[3], all[4]]) && changes == 1);
        document.Undo();
        Drag(40, 420, 150); Mouse("OnMouseUp", 420, 150);
        Record("A drag erases every line it crosses but never a cover or what it hides", document.Markings.SequenceEqual([all[3], all[4]]));
        Record("One undo brings back a whole drag", document.Undo() && document.Markings.SequenceEqual(all));
        Mouse("OnMouseDown", 40, 150); Mouse("OnMouseMove", 220, 150); Mouse("OnMouseUp", 220, 150);
        Record("A quick drag does not jump over a line", document.Markings.SequenceEqual([all[3], all[4]]) && document.Undo());
        using (var full = Shot(canvas))
        {
            int redo = document.RedoCount, before = changes;
            Drag(40, 140, 150); using var during = Shot(canvas); var cancelled = canvas.CancelPending(); Mouse("OnMouseUp", 140, 150); Mouse("OnMouseMove", 90, 20, MouseButtons.None); using var after = Shot(canvas);
            Record("Esc during a drag leaves the picture and the history as they were", !Same(full, during) && Same(full, after) && cancelled && document.Markings.SequenceEqual(all) && redo > 0 && document.RedoCount == redo && changes == before && !canvas.CancelPending());
            Drag(40, 140, 150); canvas.Capture = false; Mouse("OnMouseUp", 140, 150);
            Record("A drag that loses the pointer erases nothing", document.Markings.SequenceEqual(all) && changes == before);
            Drag(40, 140, 150); canvas.Erasing = false; Mouse("OnMouseUp", 140, 150); canvas.Erasing = true;
            Record("Another tool in the middle of a drag erases nothing", document.Markings.SequenceEqual(all) && changes == before);
        }
        Mouse("OnMouseDown", 350, 120); Mouse("OnMouseUp", 350, 120);
        Record("A click takes a cover away", document.Markings.SequenceEqual(all[..4]));
        canvas.Erasing = false; Drag(40, 220, 20); Mouse("OnMouseUp", 220, 20);
        Record("Another tool draws again after the eraser", document.Count == 5 && document.Markings[^1].Tool == AnnotationTool.Pen);
    }
    private static Bitmap Shot(Control control)
    {
        var picture = new Bitmap(control.Width, control.Height); control.DrawToBitmap(picture, new(Point.Empty, control.Size)); return picture;
    }

    private static void CheckSelection()
    {
        using var overlay = new CaptureOverlay(White(1200, 700), new(-31000, -31000, 1200, 700), true);
        _ = overlay.Handle;
        using var clean = new Bitmap(Field<Bitmap>(overlay, "frame"));
        void Mouse(string method, int x, int y) => Call(overlay, method, new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
        Mouse("OnMouseDown", 500, 300);
        foreach (var (x, y) in new[] { (520, 310), (900, 620), (700, 500), (300, 120), (20, 5), (480, 280), (1190, 30), (760, 460) }) Mouse("OnMouseMove", x, y);
        using var stepwise = new Bitmap(Field<Bitmap>(overlay, "frame")); Call(overlay, "DrawAll"); using var whole = new Bitmap(Field<Bitmap>(overlay, "frame"));
        Record("The chosen area drawn step by step equals a full drawing", Same(stepwise, whole) && !Same(stepwise, clean));
        Mouse("OnMouseMove", 503, 302); Mouse("OnMouseUp", 503, 302);
        using var released = new Bitmap(Field<Bitmap>(overlay, "frame"));
        Record("A click without an area leaves the screen as it was", Same(released, clean) && overlay.SelectionBounds.IsEmpty);
    }

    private static void CheckInkLayers()
    {
        var folder = Directory.CreateTempSubdirectory("screenprompt-ink-").FullName; var now = 1.0;
        try
        {
            using var ink = new RecordingInkOverlay(new(-31000, -31000, 640, 360), folder, () => now);
            ink.Show(); ink.SetDrawing(true); Application.DoEvents();
            Record("The drawing surface stays out of the video", ink.CanExcludeFromCapture && OutOfVideo(ink.Handle));
            void Line(int y)
            {
                void Mouse(string method, int x) => Call(ink, method, new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
                Mouse("OnMouseDown", 100); for (var x = 110; x <= 300; x += 10) Mouse("OnMouseMove", x); Mouse("OnMouseUp", 300);
            }
            Line(50); now = 2; Line(150);
            Record("Nothing is written to the disk while you draw", Directory.GetFiles(folder).Length == 0);
            now = 3; ink.ClearInk(); now = 4; Line(250);
            var layers = ink.SealAsync(5, new(320, 180)); PumpUntil(layers, TimeSpan.FromSeconds(10)); var sealedLayers = layers.Result;
            Record("Every state of the drawing gets its own time", sealedLayers.Select(l => (l.Start, l.End)).SequenceEqual([(1.0, 2.0), (2.0, 3.0), (4.0, 5.0)]));
            bool[] Drawn(int layer) { using var picture = new Bitmap(sealedLayers[layer].ImagePath); return [.. new[] { 25, 75, 125 }.Select(y => picture.GetPixel(100, y).A > 200)]; }
            Record("Every state holds the lines that were on the screen", Drawn(0).SequenceEqual([true, false, false]) && Drawn(1).SequenceEqual([true, true, false]) && Drawn(2).SequenceEqual([false, false, true]));
            CheckFullInk(folder);
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void CheckFullInk(string folder)
    {
        var now = 1.0; var full = 0;
        using var ink = new RecordingInkOverlay(new(-31000, -31000, 640, 360), folder, () => now);
        ink.Full += () => full++; ink.Show(); ink.SetDrawing(true); Application.DoEvents();
        void Line(int y) { foreach (var (method, x) in new[] { ("OnMouseDown", 100), ("OnMouseMove", 200), ("OnMouseUp", 200) }) Call(ink, method, new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)); }
        for (var i = 0; i < 48; i++, now++) Line(10 + i * 7);
        var quiet = full == 0; using var before = ink.CurrentInk(); Line(355); using var after = ink.CurrentInk();
        Record("A recording that holds no more drawing says so instead of ignoring the mouse", quiet && full == 1 && Same(before, after));
    }

    private static Bitmap White(int width, int height)
    {
        var picture = new Bitmap(width, height, PixelFormat.Format32bppPArgb); using var g = Graphics.FromImage(picture); g.Clear(Color.White); return picture;
    }
    private static bool OnlyWhite(Bitmap picture) { using var white = White(picture.Width, picture.Height); return Same(picture, white); }
    private static bool Same(Bitmap first, Bitmap second)
    {
        if (first.Size != second.Size) return false;
        for (var y = 0; y < first.Height; y++) for (var x = 0; x < first.Width; x++) if (first.GetPixel(x, y) != second.GetPixel(x, y)) return false;
        return true;
    }

    /// <summary>The same hand as straight lines, as before, and as the app draws it now.</summary>
    private static void WriteDrawing(string folder)
    {
        Directory.CreateDirectory(folder);
        using var document = new AnnotationDocument(White(900, 330)); using var picture = White(900, 660);
        using (var g = Graphics.FromImage(picture)) using (var pen = new Pen(Color.Crimson, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var hand in Hands)
            {
                g.DrawLines(pen, hand);
                var marking = new PendingMarking(); marking.Begin(AnnotationTool.Pen, Color.Crimson, 4, hand[0], AnnotationCanvas.Step); marking.Move(hand.Skip(1)); document.Add(marking.End()!);
            }
            using var now = document.Render(); g.DrawImageUnscaled(now, 0, 330);
        }
        picture.Save(Path.Combine(folder, "penna-fore-och-nu.png"), ImageFormat.Png);
    }
}
