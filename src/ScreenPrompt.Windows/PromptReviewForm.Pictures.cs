using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed partial class PromptReviewForm
{
    private readonly PromptThumbnails thumbnails;
    private IEnumerable<UiListRow> Rows => images.Items.Cast<UiListRow>();
    private static string PathOf(UiListRow row) => (string)row.Tag!;
    /// <summary>Verification waits for the pictures before it draws the window.</summary>
    internal Task ThumbnailsRead => thumbnails.Work;

    public void RefreshImages()
    {
        if (disposed || closing) return;
        var project = Project;
        var focused = images.SelectedItem is UiListRow chosen ? PathOf(chosen) : null;
        var focusedRow = images.SelectedIndex;
        var selected = project.Prompt.SelectedImagePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Checked files come first in the user's persisted copy order. Refresh never adds a selection.
        var ordered = project.Prompt.SelectedImagePaths.Concat(project.SelectedImagePaths)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        syncing = true;
        images.BeginUpdate();
        try
        {
            SetText(original, project.Prompt.OriginalTranscript?.Text ?? "");
            SetText(draft, project.Prompt.Draft);
            images.Items.Clear();
            for (var i = 0; i < ordered.Length; i++)
                images.Items.Add(new UiListRow(RowTitle(i), Detail(ordered[i]), thumbnails.Get(ordered[i]), ordered[i]), selected.Contains(ordered[i]));
            thumbnails.Keep(ordered);
            images.ItemsChanged();
            var focusIndex = Array.FindIndex(ordered, path => string.Equals(path, focused, StringComparison.OrdinalIgnoreCase));
            // Saved markings give the image a new file name on the same row.
            if (ordered.Length > 0) images.SelectedIndex = focusIndex >= 0 ? focusIndex : Math.Clamp(focusedRow, 0, ordered.Length - 1);
        }
        finally { images.EndUpdate(); syncing = false; }
        ShowSelectedImage();
        UpdateMoves();
        UpdateCovers();
        RefreshSources();
    }

    // An unchanged text keeps the insertion point where the user is writing.
    private static void SetText(TextBox field, string text) { if (field.Text != text) field.Text = text; }
    private static string RowTitle(int row) => $"Bild {row + 1}";
    /// <summary>The row says where the picture came from, or that it shows something that the video hides.</summary>
    private string Detail(string path) => edited.CoverOf(path) == PictureCover.Missing ? "saknar en övertäckning" : edited.Taken(path) switch
    {
        null => "okänt ursprung",
        { Marked: true } => "bildruta med ritning",
        { Origin: PictureOrigin.Recording } => "tagen under inspelningen",
        _ => "bildruta ur videon",
    };

    // Visible also depends on the window, which is hidden during a recording.
    private bool HasCoverWarning => coverWarning.Text.Length > 0;

    /// <summary>A cover that was added after the picture was taken is not in the picture. The chosen pictures get a warning with their numbers.</summary>
    private void UpdateCovers()
    {
        var chosen = Project.Prompt.SelectedImagePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<int> missing = [], unknown = [];
        for (var i = 0; i < images.Items.Count; i++)
        {
            var row = (UiListRow)images.Items[i];
            var path = PathOf(row);
            if (Detail(path) is var detail && detail != row.Detail) ReplaceRow(i, row with { Detail = detail });
            if (!chosen.Contains(path)) continue;
            if (edited.CoverOf(path) is PictureCover.Missing) missing.Add(i + 1); else if (edited.CoverOf(path) is PictureCover.Unknown) unknown.Add(i + 1);
        }
        var text = PromptWords.MissingCovers(missing, unknown);
        if (text == coverWarning.Text) return;
        coverWarning.Show(text, missing.Count > 0 ? StatusKind.Error : StatusKind.Info);
        coverWarning.Visible = HasCoverWarning;
        Arrange();
    }

    // The list forgets the check mark and the focus of a row that is replaced.
    private void ReplaceRow(int index, UiListRow row)
    {
        var (before, on, focused) = (syncing, images.GetItemChecked(index), images.SelectedIndex);
        syncing = true;
        try { images.Items[index] = row; images.SetItemChecked(index, on); images.SelectedIndex = focused; }
        finally { syncing = before; }
    }

    private void ShowSelectedImage()
    {
        var previous = preview.Image;
        preview.Image = null;
        previous?.Dispose();
        if (images.SelectedItem is not UiListRow row) return;
        try { preview.Image = PromptPicture.Load(PathOf(row)); }
        catch (Exception e) when (ExpectedFailure.IsImage(e))
        { SetStatus("Bilden kan inte förhandsvisas. Kontrollera den markerade filen före kopiering.", StatusKind.Error); }
    }

    private void MoveImage(int direction)
    {
        var index = images.SelectedIndex;
        var destination = index + direction;
        if (busy || index < 0 || destination < 0 || destination >= images.Items.Count) return;
        var item = images.Items[index];
        var check = images.GetItemChecked(index);
        syncing = true;
        try
        {
            images.Items.RemoveAt(index); images.Items.Insert(destination, item); images.SetItemChecked(destination, check);
            // Keep "Bild n" equal to the row position after the swap.
            foreach (var row in new[] { index, destination })
                ReplaceRow(row, (UiListRow)images.Items[row] with { Title = RowTitle(row) });
            images.SelectedIndex = destination;
        }
        finally { syncing = false; }
        var chosen = images.CheckedItems.Cast<UiListRow>().Select(PathOf).ToList();
        edited.EditPrompt(prompt => prompt.SelectedImagePaths = chosen);
        UpdateCovers();
        ShowSelectedImage();
        UpdateMoves();
    }

    /// <summary>The first picture cannot move further up and the last not further down. The other button takes the focus from one that is dimmed.</summary>
    private void UpdateMoves()
    {
        bool before = !busy && images.SelectedIndex > 0, after = !busy && images.SelectedIndex >= 0 && images.SelectedIndex < images.Items.Count - 1;
        bool leavesUp = up.Focused && !before, leavesDown = down.Focused && !after;
        // The button that takes over has to be enabled before the other one is dimmed.
        if (before) up.Enabled = true;
        if (after) down.Enabled = true;
        if (leavesUp && after) down.Focus(); else if (leavesDown && before) up.Focus();
        up.Enabled = before;
        down.Enabled = after;
    }
}
