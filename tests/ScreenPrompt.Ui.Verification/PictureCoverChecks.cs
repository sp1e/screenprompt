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

        edited.Edit(video => video.Redactions.Add(LateCover));
        Finish(Field<Task>(review, "previewTask"), 30);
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

    private static string Row(CheckedListBox list) => list.Items[0].ToString()!;
}
