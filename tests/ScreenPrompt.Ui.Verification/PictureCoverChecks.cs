using ScreenPrompt;
using ScreenPrompt.Media;

// A picture keeps what it shows. A cover that is added to the video afterwards must give a warning in both windows.
internal static partial class Program
{
    private static readonly TimedRedaction LateCover = new(0, 2, 560, 310, 100, 60);

    private static void CheckPictureWithoutLaterCover(string source, string root)
    {
        using var review = OpenReview(NewProject(source), root);
        var edited = Field<ScreenPrompt.Media.EditedProject>(review, "edited");
        OpenFrame(review).Close();
        review.OpenPrompt();
        var prompt = Application.OpenForms.OfType<PromptReviewForm>().Single();
        var list = (CheckedListBox)prompt.Controls.Find("promptImages", true).Single();
        var warning = prompt.Controls.Find("missingCovers", true).Single();
        list.SetItemChecked(0, true);
        Record("A picture without covers to miss has no warning", !warning.Visible && Row(list) == "Bild 1, bildruta ur videon");

        Previewed(review, () => edited.Edit(video => video.Redactions.Add(LateCover)));
        var message = Field<Control>(review, "message");
        Record("A cover added after the picture warns in the review, and the preview leaves the warning: " + message.Text,
            message.Text == "Bilden från 00:00,000 saknar en övertäckning. Ta om bilden.");
        Record("The prompt names the picture that misses the cover", warning.Visible && warning.Text == "Bild 1 saknar en övertäckning. Ta om bilden."
            && Row(list) == "Bild 1, saknar en övertäckning" && list.GetItemChecked(0));
        list.SetItemChecked(0, false);
        Record("A picture that is not chosen keeps its row text but gives no warning", !warning.Visible && Row(list) == "Bild 1, saknar en övertäckning");
        list.SetItemChecked(0, true);
        Set(prompt, "CopyBundle", (Action<string?, IReadOnlyList<string>>)((_, _) => { }));
        ((Button)prompt.Controls.Find("copyCombined", true).Single()).PerformClick();
        Record("Copying says that the picture misses a cover",
            prompt.Controls.Find("jobStatus", true).Single().Text.EndsWith("Bild 1 saknar en övertäckning. Ta om bilden.", StringComparison.Ordinal));
        Call(review, "Undo");
        Record("Undo removes the warning about the picture", !warning.Visible && Row(list) == "Bild 1, bildruta ur videon");
        Call(review, "Redo");
        OpenFrame(review).Close();
        Record("A picture that is taken again has the cover", edited.CoverOf(edited.Current.SelectedImagePaths[^1]) == PictureCover.Complete);
        Record("The review closes after the picture checks", Closes(review));
    }

    private static void CheckPictureCoveredByHand(string source, string root)
    {
        using var review = OpenReview(NewProject(source), root);
        var edited = Field<ScreenPrompt.Media.EditedProject>(review, "edited");
        var editor = OpenFrame(review);
        DrawCover(editor);
        review.OpenPrompt();
        var prompt = Application.OpenForms.OfType<PromptReviewForm>().Single();
        var warning = prompt.Controls.Find("missingCovers", true).Single();
        ((CheckedListBox)prompt.Controls.Find("promptImages", true).Single()).SetItemChecked(0, true);
        Call(prompt, "OnActivated", EventArgs.Empty);
        edited.Edit(video => video.Redactions.Add(LateCover));
        Record("A cover drawn in the picture counts when the video gets one inside it", !warning.Visible);
        edited.Edit(video => video.Redactions.Add(LateCover with { Width = 400 }));
        Record("A cover that reaches outside the drawn one gives the warning", warning.Visible);
        Record("The review closes after the drawn cover", Closes(review));
    }

    /// <summary>The warning follows the pictures themselves: which ones miss a cover, in a project that is opened again, and until none does.</summary>
    private static void CheckWarningFollowsPictures(string source, string root)
    {
        const string first = "Bilden från 00:00,500 saknar en övertäckning. Ta om bilden.", second = "Bilden från 00:01,500 saknar en övertäckning. Ta om bilden.";
        var pictures = new[] { .5, 1.5 }.Select((seconds, index) => new TakenPicture(Path.Combine(root, $"bild-{index}.png"), PictureOrigin.Frame, seconds, [])).ToArray();
        VideoProject Taken(params TimedRedaction[] covers)
        {
            var project = NewProject(source);
            project.TakenPictures.AddRange(pictures); project.SelectedImagePaths.AddRange(pictures.Select(picture => picture.Path)); project.Redactions.AddRange(covers);
            return project;
        }
        using (var review = OpenReview(Taken(), root))
        {
            var edited = Field<ScreenPrompt.Media.EditedProject>(review, "edited"); var message = Field<UiStatus>(review, "message"); var start = message.Text;
            edited.Edit(video => video.Redactions.Add(LateCover with { End = 1 }));
            var before = message.Text;
            Call(review, "SetMessage", "Annat besked", StatusKind.Plain);
            edited.Edit(video => video.Redactions[0] = LateCover with { Start = 1 });
            Record("A cover that moves from one picture to another warns about the other one", before == first && message.Text == second);
            edited.Edit(video => video.Redactions[0] = LateCover);
            Record("Two pictures that miss a cover are counted", message.Text == "2 bilder saknar en övertäckning. Ta om bilderna.");
            edited.Edit(video => video.Redactions.Clear());
            Record("The warning goes away when no picture misses a cover", message.Text == start && message.Kind == StatusKind.Plain);
            edited.Edit(video => video.Redactions.Add(LateCover));
            Call(review, "SetMessage", "Annat besked", StatusKind.Plain);
            edited.Edit(video => video.Redactions.Clear());
            Record("Another message stays when the pictures are complete again", message.Text == "Annat besked");
            Record("The review closes after the moved cover", Closes(review));
        }
        using var reopened = OpenReview(Taken(LateCover with { End = 1 }), root);
        // The same step as when the user opens the window: the first picture of the video is read.
        Previewed(reopened, () => Call(reopened, "OnShown", EventArgs.Empty));
        Record("A project that is opened again warns about its picture, and the first preview leaves the warning", Field<UiStatus>(reopened, "message").Text == first);
        Record("The review closes after it was opened again", Closes(reopened));
    }

    /// <summary>Runs the action in a window that reads its previews, and waits until the picture is shown.</summary>
    private static void Previewed(VideoReviewForm review, Action action)
    {
        var before = Field<Task>(review, "previewTask");
        review.DiagnosticMode = false;
        try
        {
            action();
            PumpUntil(() => !ReferenceEquals(Field<Task>(review, "previewTask"), before), TimeSpan.FromSeconds(5));
            Finish(Field<Task>(review, "previewTask"), 30);
        }
        finally { review.DiagnosticMode = true; }
        Record("The preview was read", typeof(ReviewPreview).GetField("bitmap", Hidden)!.GetValue(Field<ReviewPreview>(review, "preview")) is not null);
    }

    private static string Row(CheckedListBox list) => list.Items[0].ToString()!;
}
