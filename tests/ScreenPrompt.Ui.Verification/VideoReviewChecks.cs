using System.Diagnostics;
using ScreenPrompt;
using ScreenPrompt.Media;

// The redesigned video review: the band, the timeline's connection to the project, the lists, the panels, the job state and the questions.
internal static partial class Program
{
    private static void CheckVideoReview(string source, string root)
    {
        var context = SynchronizationContext.Current;
        WindowsFormsSynchronizationContext.AutoInstall = false;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            Group("Review band", () => CheckReviewBand(source, root));
            Group("Review timeline", () => CheckReviewTimeline(source, root));
            Group("Review timeline keys", () => CheckReviewTimelineKeys(source, root));
            Group("Review new times", () => CheckReviewNewTimes(source, root));
            Group("Review lists", () => CheckReviewLists(source, root));
            Group("Review marked times", () => CheckReviewMarks(source, root));
            Group("Review picture", () => CheckReviewPicture(source, root));
            Group("Review job state", () => CheckReviewJobState(source, root));
            Group("Review questions", () => CheckReviewQuestions(source, root));
            Group("Review layout", () => CheckReviewLayout(source, root));
            Group("Review themes", () => CheckReviewThemes(source, root));
            Record("Video review checks do not activate a verification window", !OwnForeground());
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
            WindowsFormsSynchronizationContext.AutoInstall = true;
        }
    }

    // ---- Helpers -----------------------------------------------------------------------------------------------

    private static VideoProject CurrentProject(VideoReviewForm review) => Field<EditedProject>(review, "edited").Current;
    private static TimelineView Line(VideoReviewForm review) => Field<TimelineView>(review, "timeline");
    private static NumericUpDown Number(VideoReviewForm review, string name) => Field<NumericUpDown>(review, name);
    private static int UndoSteps(VideoReviewForm review) => Field<EditedProject>(review, "edited").UndoCount;
    private static UiStatus Status(VideoReviewForm review) => Field<UiStatus>(review, "message");
    private static StatusKind Kind(VideoReviewForm review) => Status(review).Kind;
    private static UiComboBox Themes(VideoReviewForm review) => Field<PromptAppearance>(review, "appearance").List;
    private static string? Says(WayBand band, WayStop stop) => Field<string?[]>(band, "status")[(int)stop];
    /// <summary>The place of a time on the review's timeline, which spans the track between three pixels at each side.</summary>
    private static Point At(TimelineView line, double time, int y = 50) => new(3 + (int)Math.Round(time / line.Duration * (line.Width - 6)), y);
    private static void Drag(TimelineView line, double from, double to, int y = 50)
    {
        MouseDown(line, At(line, from, y)); MouseMove(line, At(line, (from + to) / 2, y)); MouseMove(line, At(line, to, y)); MouseUp(line, At(line, to, y));
    }
    private static bool Near(double value, double wanted) => Math.Abs(value - wanted) < 0.011;
    private static VideoProject EditedProject(string source)
    {
        var project = NewProject(source);
        project.Cuts = [new(0.5, 0.75), new(1.5, 1.75)]; project.Redactions = [new(0.25, 1, 100, 50, 200, 80)]; project.Bookmarks = [0.3, 1.2];
        return project;
    }

    // ---- The band ----------------------------------------------------------------------------------------------

    private static void CheckReviewBand(string source, string root)
    {
        using var review = OpenReview(NewProject(source), root);
        var band = Field<WayBand>(review, "band");
        Record("The band stands at Granska and says how far the work has come", band.Current == WayStop.Review && Says(band, WayStop.Record) == "Video öppnad" && Says(band, WayStop.Review) == "Inga bilder valda" && Says(band, WayStop.HandOver) == "Inget transkript");
        Record("Spela in is closed until the recording's owner has connected it", !band.IsStopEnabled(WayStop.Record) && band.IsStopEnabled(WayStop.HandOver));
        var asked = 0;
        Set(review, "RecordRequested", (Action)(() => asked++));
        Press(band, Keys.Home); Press(band, Keys.Enter);
        Record("Spela in leads to the recording's owner", band.IsStopEnabled(WayStop.Record) && asked == 1);
        CurrentProject(review).SelectedImagePaths.Add("bild.png"); CurrentProject(review).Prompt.SelectedImagePaths.Add("bild.png"); CurrentProject(review).Prompt.Draft = "Formuläret nollställs.";
        Call(review, "SyncControls");
        Record("The band follows the chosen images and the text", Says(band, WayStop.Review) == "1 bild vald" && Says(band, WayStop.HandOver) == "Text klar");
        CurrentProject(review).SelectedImagePaths.Clear(); CurrentProject(review).Prompt.SelectedImagePaths.Clear(); Call(review, "SyncControls");
        Press(band, Keys.End); Press(band, Keys.Enter);
        Record("Lämna över opens the prompt window", Application.OpenForms.OfType<PromptReviewForm>().Count() == 1);
        CheckSameWords(review, Application.OpenForms.OfType<PromptReviewForm>().Single());
        Record("The review closes with its prompt window", Closes(review));
        using var pictures = OpenReview(NewProject(source), root);
        var editor = OpenFrame(pictures);
        var editorBand = Field<WayBand>(editor, "band");
        Press(editorBand, Keys.End); Press(editorBand, Keys.Enter);
        Record("Lämna över in a picture from the video opens the prompt window", Application.OpenForms.OfType<PromptReviewForm>().Count() == 1 && Says(editorBand, WayStop.HandOver) == "Sparas när du stänger");
        Record("The review closes with its picture and prompt window", Closes(pictures));
        // A recording lies in the session's own folder.
        var session = new WorkSession(Path.Combine(root, "band")); var film = Path.Combine(session.DirectoryPath, "recording.mp4"); File.Copy(source, film);
        using var recorded = new VideoReviewForm(NewProject(film), session) { DiagnosticMode = true };
        Record("A recording shows its length in the band", Says(Field<WayBand>(recorded, "band"), WayStop.Record) == "2 s inspelat");
    }

    /// <summary>Both windows show one project, so their bands say the same after every change, whichever window made it.</summary>
    private static void CheckSameWords(VideoReviewForm review, PromptReviewForm prompt)
    {
        var edited = Field<EditedProject>(review, "edited"); WayBand[] bands = [Field<WayBand>(review, "band"), Field<WayBand>(prompt, "band")];
        bool Say(string recorded, string chosen, string text) => bands.All(band => Says(band, WayStop.Record) == recorded && Says(band, WayStop.Review) == chosen && Says(band, WayStop.HandOver) == text);
        Record("The prompt window opens with the same words as the review", Say("Video öppnad", "Inga bilder valda", "Text klar"));
        edited.EditPrompt(workspace => workspace.Draft = "");
        Record("Both bands say that there is no transcript", Say("Video öppnad", "Inga bilder valda", "Inget transkript"));
        edited.EditPrompt(workspace => { workspace.Draft = "Text"; workspace.OriginalTranscript = new("Ord.", [new(0, 1, "Ord.")], "sv", "syntetisk", new('A', 64), new('B', 64), ["mixed"], MediaEngine.GetTranscriptionFingerprint(edited.Current), DateTimeOffset.UtcNow); });
        Record("Both bands say that the text is ready", Say("Video öppnad", "Inga bilder valda", "Text klar"));
        edited.Edit(project => project.Cuts.Add(new(0.5, 0.75)));
        Record("Both bands say that a cut made the transcript out of date", Say("Video öppnad", "Inga bilder valda", "Transkript inaktuellt"));
        edited.Undo();
        Record("Both bands follow when the cut is undone", Say("Video öppnad", "Inga bilder valda", "Text klar"));
    }

    // ---- The timeline ------------------------------------------------------------------------------------------

    private static void CheckReviewTimeline(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        var line = Line(review); var project = CurrentProject(review);
        Record("The timeline has the project's parts", line.Duration == 2 && line.Cuts.Count == 2 && line.Covers.Count == 1 && line.Marks.Count == 2 && line.Kept == new TimelineRange(0, 2));
        Click(line, At(line, 1.3));
        Record("A click on the timeline moves the time field", Near((double)Number(review, "current").Value, 1.3) && UndoSteps(review) == 0);
        Number(review, "current").Value = 0.4m;
        Record("The time field moves the timeline", line.Position == 0.4);

        Click(line, At(line, 0.6));
        Record("A removed part on the timeline is chosen in the list, with its times", Field<ListBox>(review, "cuts").SelectedIndex == 0 && Number(review, "rangeStart").Value == 0.5m && Number(review, "rangeEnd").Value == 0.75m && Field<UiStrip>(review, "tabs").SelectedIndex == 0);
        MouseDown(line, At(line, 0.75)); MouseMove(line, At(line, 0.9)); MouseMove(line, At(line, 1.1));
        Record("The times follow the edge before anything is changed", Near((double)Number(review, "rangeEnd").Value, 1.1) && project.Cuts[0].End == 0.75 && UndoSteps(review) == 0);
        Native.ReleaseCapture(); MouseUp(line, At(line, 1.1));
        Record("An interrupted drag puts the fields and the project back", Number(review, "rangeEnd").Value == 0.75m && project.Cuts[0].End == 0.75 && UndoSteps(review) == 0);
        Drag(line, 0.75, 1.1);
        Record("Releasing the edge changes the cut in one undo step", Near(project.Cuts[0].End, 1.1) && UndoSteps(review) == 1 && Field<ListBox>(review, "cuts").SelectedIndex == 0);
        Call(review, "Undo"); project = CurrentProject(review);
        Record("Undo puts the edge back on the timeline and in the project", project.Cuts[0].End == 0.75 && line.Cuts[0].End == 0.75);
        Call(review, "Redo"); project = CurrentProject(review);
        Record("Redo moves it again", Near(project.Cuts[0].End, 1.1) && Near(line.Cuts[0].End, 1.1));

        line.Selection = TimelineSelection.None;
        Click(line, Center(line.ItemBounds(line.Marks.Count + line.Cuts.Count)));
        Record("A cover on the timeline shows its rectangle and its panel", Field<UiStrip>(review, "tabs").SelectedIndex == 1 && Field<ListBox>(review, "covers").SelectedIndex == 0 && Number(review, "coverX").Value == 100 && Number(review, "coverHeight").Value == 80);
        Drag(line, 1, 1.4, 84);
        Record("Dragging a cover's edge keeps its rectangle", Near(project.Redactions[0].End, 1.4) && project.Redactions[0] is { X: 100, Y: 50, Width: 200, Height: 80 });

        line.Selection = new(TimelinePart.Kept);
        Drag(line, 0, 0.2);
        Record("Dragging the kept part trims the video", Near(project.TrimStart, 0.2) && Near((double)Number(review, "trimStart").Value, 0.2));
        Number(review, "trimEnd").Value = 1.9m;
        Record("The trim field moves the timeline", project.TrimEnd == 1.9 && line.Kept.End == 1.9);
        Closes(review);
    }

    private static void CheckReviewTimelineKeys(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        var line = Line(review);
        line.Selection = new(TimelinePart.Cut, 0);
        Press(line, Keys.Alt | Keys.Right);
        Record("Alt and an arrow move the end of a cut", Near(CurrentProject(review).Cuts[0].End, 0.85) && UndoSteps(review) == 1);
        Press(line, Keys.Delete);
        Record("Delete on the timeline restores the chosen cut", CurrentProject(review).Cuts is [{ Start: 1.5 }] && line.Selection == TimelineSelection.None);
        line.Selection = new(TimelinePart.Cover);
        Press(line, Keys.Delete);
        Record("Delete on the timeline removes the chosen cover", CurrentProject(review).Redactions.Count == 0 && UndoSteps(review) == 3);
        line.Selection = new(TimelinePart.Mark, 1); Press(line, Keys.Delete); line.Selection = TimelineSelection.None; Press(line, Keys.Delete);
        Record("Delete leaves marked times and an empty selection alone", CurrentProject(review).Bookmarks.Count == 2 && CurrentProject(review).Cuts.Count == 1 && UndoSteps(review) == 3);
        Number(review, "rangeStart").Value = 0.6m; Number(review, "rangeEnd").Value = 0.9m;
        Record("From and To are drawn as a marked range", line.Interval == new TimelineRange(0.6, 0.9) && line.Selection.Part == TimelinePart.Interval);
        Press(line, Keys.Control | Keys.Right);
        Record("The marked range changes from the timeline without changing the project", Number(review, "rangeStart").Value == 0.7m && UndoSteps(review) == 3);
        var typed = Number(review, "rangeStart"); Press(typed.Controls.OfType<TextBox>().Single(), Keys.Up);
        Record("The arrow keys step a time that has the button Nu in place of arrows", typed.Value == 0.8m && !((UiField)typed.Parent!).Arrows);
        Call(review, "AddCut");
        Record("A new cut is chosen on the timeline and in the list", CurrentProject(review).Cuts.Count == 2 && line.Selection == new TimelineSelection(TimelinePart.Cut, 1) && Field<ListBox>(review, "cuts").SelectedIndex == 1 && line.Interval is null);
        Closes(review);
    }

    /// <summary>New times beside a chosen part belong to the next part. A refresh in between must not bring the chosen part's times back.</summary>
    private static void CheckReviewNewTimes(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        var line = Line(review); NumericUpDown from = Number(review, "rangeStart"), to = Number(review, "rangeEnd");
        void Mark(TimelineSelection chosen, decimal start, decimal end)
        {
            line.Selection = chosen;
            to.Value = end; from.Value = start;
            Call(review, "SyncControls");
        }
        Mark(new(TimelinePart.Cover), 1.1m, 1.4m);
        Record("New times beside a chosen cover survive a refresh", from.Value == 1.1m && to.Value == 1.4m && line.Selection.Part == TimelinePart.Interval);
        Call(review, "AddCover");
        Record("A new cover gets the times that were typed", CurrentProject(review).Redactions is [{ Start: 0.25, End: 1 }, { Start: 1.1, End: 1.4 }]);
        Mark(new(TimelinePart.Cut, 0), 1.1m, 1.4m);
        Call(review, "AddCut");
        Record("A new cut gets the times that were typed", CurrentProject(review).Cuts.Any(cut => cut is { Start: 1.1, End: 1.4 }) && CurrentProject(review).Cuts.Count == 3);
        line.Selection = new(TimelinePart.Cover);
        Call(review, "SyncControls");
        Record("A chosen cover still shows its own times", from.Value == 0.25m && to.Value == 1 && line.Selection == new TimelineSelection(TimelinePart.Cover));
        Closes(review);
    }

    // ---- Lists, times and the picture --------------------------------------------------------------------------

    private static void CheckReviewLists(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        var line = Line(review); var cuts = Field<ListBox>(review, "cuts"); var restore = Field<UiButton>(review, "restoreCut");
        Record("A list action waits for a chosen row", !restore.Enabled && !Field<UiButton>(review, "removeCover").Enabled && !Field<UiButton>(review, "openBookmark").Enabled);
        cuts.SelectedIndex = 1;
        Record("A chosen row is chosen on the timeline", line.Selection == new TimelineSelection(TimelinePart.Cut, 1) && restore.Enabled);
        restore.PerformClick();
        Record("Restoring removes the chosen row only", CurrentProject(review).Cuts is [{ Start: 0.5 }] && cuts.Items.Count == 1 && !restore.Enabled);
        cuts.SelectedIndex = 0; Press(cuts, Keys.Delete);
        Record("Delete in the list restores the last cut and shows the empty text", cuts.Items.Count == 0 && Field<Label>(review, "cutsEmpty").Visible);
        var strip = Field<UiStrip>(review, "tabs");
        Record("The panels show how many edits they hold", strip.Items[0].Count is null && strip.Items[1].Count == 1);
        Closes(review);
    }

    private static void CheckReviewMarks(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        var line = Line(review); var marks = Field<ListBox>(review, "bookmarks");
        Record("A marked time without an image is drawn open", line.Marks.All(mark => !mark.HasImage));
        Click(line, Center(line.ItemBounds(1)));
        Record("A flag chooses the row and seeks", marks.SelectedIndex == 1 && Number(review, "current").Value == 1.2m);
        marks.SelectedIndex = 0;
        Record("A row chooses the flag and seeks", line.Selection == new TimelineSelection(TimelinePart.Mark, 0) && line.Position == 0.3);
        Finish((Task)Call(review, "WaitForPreviewAsync")!, 30);
        Record("Each marked time gets its picture", marks.Items.OfType<UiListRow>().Count(row => row.Thumbnail is { Width: <= 192, Height: <= 112 }) == 2 && marks.SelectedIndex == 0);
        Record("The pictures are read from temporary files that are removed", !Directory.EnumerateFiles(root, "preview-*.png", SearchOption.AllDirectories).Any());
        Field<UiButton>(review, "openBookmark").PerformClick();
        Finish(Field<Task>(review, "operationTask"), 20);
        Record("Opening a marked time fills its flag", line.Marks[0].HasImage && !line.Marks[1].HasImage && Application.OpenForms.OfType<EditorForm>().Count() == 1);
        Closes(review);
    }

    private static void CheckReviewPicture(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        var picture = Field<ReviewPreview>(review, "preview");
        Record("The empty stage says what to do", !picture.HasImage && picture.EmptyText == "Sök till en bildruta för att granska videon");
        Finish((Task)Call(review, "WaitForPreviewAsync")!, 30);
        Record("The picture and its time are shown", picture.HasImage && Kind(review) == StatusKind.Info && Status(review).Text.StartsWith("Bildruta vid 00:00,000.", StringComparison.Ordinal));
        Number(review, "current").Value = 0.6m; Call(review, "BeginPreview"); Finish(Field<Task>(review, "previewTask"), 30);
        Record("A removed time says so in place of the picture", !picture.HasImage && picture.EmptyText.StartsWith("Den här tidpunkten är bortklippt.", StringComparison.Ordinal));
        Call(review, "TakeRectangle", new Rectangle(10, 20, 300, 40));
        Record("A drawn rectangle opens the cover panel with its pixels", Field<UiStrip>(review, "tabs").SelectedIndex == 1 && Number(review, "coverWidth").Value == 300 && Number(review, "coverY").Value == 20);
        Closes(review);
    }

    // ---- Jobs and questions ------------------------------------------------------------------------------------

    private static void CheckReviewJobState(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        Set(review, "RecordRequested", (Action)(() => { }));
        var band = Field<WayBand>(review, "band"); var cancel = Field<UiButton>(review, "cancelOperation"); var line = Line(review);
        var job = (Task)Call(review, "StartOperationAsync", "Renderar video för urklipp…", (Func<CancellationToken, Task>)(token => Task.Delay(Timeout.Infinite, token)))!;
        Application.DoEvents();
        Record("A job closes the ways out and the editing", !band.IsStopEnabled(WayStop.Record) && !band.IsStopEnabled(WayStop.HandOver) && !line.Enabled && !Field<Control>(review, "editPanel").Enabled && !Field<Control>(review, "preview").Enabled);
        Record("A job shows its text and one button", Kind(review) == StatusKind.Busy && Status(review).Text == "Renderar video för urklipp…" && cancel.Visible && !Field<Control>(review, "copyVideo").Visible && !Field<Control>(review, "openPrompt").Visible);
        Press(cancel, Keys.Escape);
        Finish(job, 10);
        Record("Esc cancels the job and gives everything back", Kind(review) == StatusKind.Done && Status(review).Text == "Jobbet avbröts. Dina redigeringar finns kvar." && !cancel.Visible && line.Enabled && band.IsStopEnabled(WayStop.HandOver) && Field<Control>(review, "copyVideo").Visible);
        Finish((Task)Call(review, "SaveVideoToAsync", Path.Combine(root, "sparad.mp4"))!, 60);
        Record("A finished export names its encoder in the receipt", Kind(review) == StatusKind.Done && Status(review).Text.StartsWith("Den redigerade videon är sparad. · ", StringComparison.Ordinal) && File.Exists(Path.Combine(root, "sparad.mp4")));
        Call(review, "BeginPreview"); Finish(Field<Task>(review, "previewTask"), 30);
        Record("The picture after a job leaves the receipt in place", Status(review).Text.StartsWith("Den redigerade videon är sparad.", StringComparison.Ordinal));
        Closes(review);
    }

    private static void CheckReviewQuestions(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        Control? focused = null; string heading = "", answers = "";
        var answer = Modal(() => (DialogResult)Call(review, "AskToSave")!, form =>
        {
            form.Opacity = 0; focused = form.ActiveControl; heading = form.AccessibleName ?? ""; answers = string.Join('|', form.Buttons.Select(button => button.Text));
            Press(form.ActiveControl!, Keys.Escape);
        });
        Record("The close question keeps the review open on Esc", answer == DialogResult.Cancel && focused is UiButton { Text: "Fortsätt redigera" } && heading == "Vill du spara ett redigerbart projekt innan du stänger?" && answers.Contains("Spara projektet", StringComparison.Ordinal) && answers.Contains("Stäng utan att spara", StringComparison.Ordinal));
        Record("Each answer of the close question has its own meaning", Modal(() => (DialogResult)Call(review, "AskToSave")!, form => { form.Opacity = 0; form.Buttons.Single(b => b.Text == "Spara projektet").PerformClick(); }) == DialogResult.Yes
            && Modal(() => (DialogResult)Call(review, "AskToSave")!, form => { form.Opacity = 0; form.Buttons.Single(b => b.Text == "Stäng utan att spara").PerformClick(); }) == DialogResult.No);

        // The real close with the real question: Esc keeps the window, and it works again afterwards.
        Set(review, "DiagnosticMode", false);
        var text = "";
        Modal(() => { var close = RequestClose(review); PumpUntil(close, TimeSpan.FromSeconds(10)); return close.Result ? DialogResult.Yes : DialogResult.No; }, form => { form.Opacity = 0; Press(form.ActiveControl!, Keys.Escape); });
        Record("Esc on the close question leaves a working window", !review.IsDisposed && Field<Control>(review, "editPanel").Enabled && !Field<bool>(review, "closing"));
        Number(review, "rangeEnd").Value = 0; Number(review, "rangeStart").Value = 1;
        Modal(() => { Call(review, "AddCut"); return DialogResult.OK; }, form => { form.Opacity = 0; text = form.PlainText; form.Close(); });
        Record("A wrong range is explained in the program's own window", text.Contains("Välj ett tidsintervall där Till är större än Från", StringComparison.Ordinal) && CurrentProject(review).Cuts.Count == 2);
        Modal(() => { Finish((Task)Call(review, "SaveVideoToAsync", CurrentProject(review).SourcePath)!, 10); return DialogResult.OK; }, form => { form.Opacity = 0; text = form.PlainText; form.Close(); });
        Record("The original cannot be chosen as the target, and the window says why", text.Contains("Filen ingår i projektet och kan inte ersättas.", StringComparison.Ordinal));
        Set(review, "DiagnosticMode", true);
        Record("The review closes afterwards", Closes(review));
    }

    // ---- Layout and themes -------------------------------------------------------------------------------------

    private static void CheckReviewLayout(string source, string root)
    {
        foreach (var scale in new[] { 100, 125, 150, 200 })
        {
            Ui.DpiOverride = scale == 100 ? null : 96 * scale / 100;
            try
            {
                using var review = OpenReview(EditedProject(source), root);
                review.MaximumSize = new(6000, 6000);
                foreach (var (width, height) in new[] { (1280, 983), (1280, 982), (1190, 900), (1189, 800), (908, 700), (640, 480) })
                {
                    review.ClientSize = new(width * scale / 100, height * scale / 100);
                    for (var tab = 0; tab < 4; tab++)
                    {
                        Field<UiStrip>(review, "tabs").SelectedIndex = tab; Call(review, "Arrange");
                        var problem = LayoutProblem(review);
                        if (problem is not null) throw new InvalidOperationException($"{scale} %, {width}×{height}, panel {tab + 1}: {problem}");
                    }
                }
                Closes(review);
            }
            finally { Ui.DpiOverride = null; }
        }
        Record("Nothing overlaps or is cut off from 640 to 1280 pixels at 100, 125, 150 and 200 percent", true);
        using var wide = OpenReview(EditedProject(source), root);
        wide.MaximumSize = new(6000, 6000); wide.ClientSize = new(1280, 983);
        var heights = new List<int>();
        for (var tab = 0; tab < 4; tab++) { Field<UiStrip>(wide, "tabs").SelectedIndex = tab; Call(wide, "Arrange"); heights.Add(Field<Control>(wide, "preview").Height); }
        Record("The picture keeps its size when the panel changes", heights.Distinct().Count() == 1 && !Field<Panel>(wide, "scroll").VerticalScroll.Visible);
        var unnamed = Everything(wide).Where(control => control.Visible && control.CanSelect && control.TabStop && control is not (Panel or WayBand) && string.IsNullOrWhiteSpace(control.AccessibilityObject.Name)).Select(control => control.GetType().Name).ToArray();
        Record("Everything the keyboard reaches has a name: " + string.Join(", ", unnamed), unnamed.Length == 0);
        Closes(wide);
    }
    private static IEnumerable<Control> Everything(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => Everything(child).Prepend(child));
    private static string? LayoutProblem(VideoReviewForm review)
    {
        foreach (var parent in Everything(review).Where(control => control.Visible && control is Panel and not UiField).Prepend(review))
        {
            var children = parent.Controls.Cast<Control>().Where(child => child.Visible && child is not UiCheckBox).ToArray();
            foreach (var child in children)
            {
                if (child.Left < 0 || child.Right > parent.ClientSize.Width) return $"{child.GetType().Name} \"{child.Text}\" går utanför {parent.GetType().Name}";
                if (child is UiButton button && button.Width < button.GetPreferredSize(Size.Empty).Width) return $"knappen \"{child.Text}\" är för smal";
                foreach (var other in children)
                    if (other != child && Rectangle.Intersect(child.Bounds, other.Bounds) is { Width: > 1, Height: > 1 }) return $"{child.GetType().Name} \"{child.Text}\" ligger över {other.GetType().Name} \"{other.Text}\"";
            }
        }
        return null;
    }

    private static void CheckReviewFooter(string source, string root)
    {
        foreach (var scale in new[] { 100, 150, 200 })
        {
            Ui.DpiOverride = 96 * scale / 100;
            try
            {
                using var review = OpenReview(EditedProject(source), root);
                review.ClientSize = new(Ui.Scale(review, 1280), Ui.Scale(review, 900)); Application.DoEvents();
                var footer = Field<Control>(review, "footer"); var stage = Field<Control>(review, "preview");
                var places = new HashSet<(Rectangle, Rectangle)>();
                foreach (var (text, kind) in new[] { ("Granska videon. Ctrl+C kopierar den redigerade filen. Ctrl+S sparar projektet.", StatusKind.Plain),
                    ("Projektet är sparat med originalmaterial och redigeringar. Exportera video när du vill dela enbart slutresultatet.", StatusKind.Done),
                    ("Bildrutan kunde inte visas. Kontrollera videofilen och att medieverktyget finns tillgängligt.", StatusKind.Error) })
                { Call(review, "SetMessage", text, kind); Application.DoEvents(); places.Add((footer.Bounds, stage.Bounds)); }
                Record($"The video review has a quiet band, a low footer and a picture that no message moves, {scale} %",
                    places.Count == 1 && footer.Height == Ui.Scale(review, 60) && Field<WayBand>(review, "band") is { Quiet: true } band && band.Height == Ui.Scale(review, 44));
                review.ClientSize = new(Ui.Scale(review, 640), Ui.Scale(review, 480)); Application.DoEvents();
                Call(review, "SetMessage", "Bildrutan kunde inte visas. Kontrollera videofilen och att medieverktyget finns tillgängligt.", StatusKind.Error); Application.DoEvents();
                var parts = footer.Controls.Cast<Control>().Where(part => part.Visible).ToArray();
                Record($"A long error fits beside the buttons of a narrow video review, {scale} %", parts.Length >= 3
                    && parts.All(part => footer.ClientRectangle.Contains(part.Bounds)) && parts.All(part => parts.All(other => other == part || !other.Bounds.IntersectsWith(part.Bounds))));
            }
            finally { Ui.DpiOverride = null; }
        }
    }

    // Utseende stands in the band of a wide window and below the tabs of a narrow one, and the marked times change surface with the columns.
    private static void CheckReviewThemeAfterWidth(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        var before = AppSettings.Load();
        void Wide(int width) { review.ClientSize = new(Ui.Scale(review, width), Ui.Scale(review, 900)); Application.DoEvents(); }
        try
        {
            Wide(1100);
            Themes(review).SelectedIndex = 1;
            review.ActiveControl = Themes(review);
            Wide(860);
            var look = Field<PromptAppearance>(review, "appearance"); var light = Palette.For(ThemeChoice.Light);
            Record("A narrow window has Utseende with its label last among the contents, in the window's colors", look.Parent == Field<Panel>(review, "body") && look.ShowLabel && !look.List.Bare
                && ((IThemed)look.List).Colors == light && look.TabIndex == look.Parent.Controls.Cast<Control>().Max(part => part.TabIndex));
            Record("Utseende keeps the keyboard when the width moves it", review.ActiveControl == look.List);
            Themes(review).SelectedIndex = 2;
            Wide(1100);
            var dark = Palette.For(ThemeChoice.Dark);
            Record("Utseende has the colors of the window when it comes back to the band", look.Parent == Field<WayBand>(review, "band") && !look.ShowLabel && review.ActiveControl == look.List
                && ((IThemed)Themes(review)).Colors == dark.Quiet && ((IThemed)Field<WayBand>(review, "band")).Colors == dark.Quiet);
            var panel = Field<ReviewPanel>(review, "bookmarkPanel"); var wrong = new List<string>();
            foreach (var width in new[] { 1100, 1300, 1100, 1300 })
            {
                Wide(width);
                var surface = panel.Edges == ReviewPanel.Shape.Plain ? dark.Background : dark.Surface;
                if (panel.BackColor != surface) wrong.Add($"{panel.Edges} vid {width}");
            }
            Record("The marked times have the color of the surface they lie on at every width" + (wrong.Count > 0 ? ": " + string.Join(", ", wrong) : ""), wrong.Count == 0);
        }
        finally { before.Save(); }
    }

    private static void CheckReviewThemes(string source, string root)
    {
        using var review = OpenReview(EditedProject(source), root);
        var list = Themes(review);
        try
        {
            list.SelectedIndex = 2;
            Record("The theme is chosen in the window and kept", AppSettings.Load().Theme == ThemeChoice.Dark && review.BackColor == Palette.For(ThemeChoice.Dark).Background);
            var before = Native.GetGuiResources(Native.GetCurrentProcess(), 0);
            for (var i = 0; i < 20; i++) { list.SelectedIndex = 1 + i % 2; Call(review, "SyncControls"); review.Refresh(); }
            Application.DoEvents();
            Record("Redrawing leaves no drawing handles behind", Native.GetGuiResources(Native.GetCurrentProcess(), 0) - before < 20);
        }
        finally { list.SelectedIndex = 0; }
        // The quietest of three moments counts, because the runtime may clean up after the earlier checks.
        var idle = Process.GetCurrentProcess(); var least = double.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var clock = Stopwatch.StartNew(); idle.Refresh(); var used = idle.TotalProcessorTime;
            while (clock.ElapsedMilliseconds < 500) { Application.DoEvents(); Thread.Sleep(20); }
            idle.Refresh(); least = Math.Min(least, (idle.TotalProcessorTime - used).TotalMilliseconds);
        }
        Record($"An idle review runs no timer and rests ({least:0} ms of 500)", !Field<System.Windows.Forms.Timer>(review, "seekDelay").Enabled && least < 50);
        Closes(review);
    }
}
