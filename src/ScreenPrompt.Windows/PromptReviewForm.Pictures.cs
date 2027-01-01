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
                images.Items.Add(new UiListRow(RowTitle(i), Origin(ordered[i]), thumbnails.Get(ordered[i]), ordered[i]), selected.Contains(ordered[i]));
            thumbnails.Keep(ordered);
            images.ItemsChanged();
            var focusIndex = Array.FindIndex(ordered, path => string.Equals(path, focused, StringComparison.OrdinalIgnoreCase));
            // Saved markings give the image a new file name on the same row.
            if (ordered.Length > 0) images.SelectedIndex = focusIndex >= 0 ? focusIndex : Math.Clamp(focusedRow, 0, ordered.Length - 1);
        }
        finally { images.EndUpdate(); syncing = false; }
        ShowSelectedImage();
        UpdateMoves();
        RefreshSources();
    }

    // An unchanged text keeps the insertion point where the user is writing.
    private static void SetText(TextBox field, string text) { if (field.Text != text) field.Text = text; }
    private static string RowTitle(int row) => $"Bild {row + 1}";
    // File names carry a GUID; the list shows the row number and where the image came from.
    private static string Origin(string path) => Path.GetFileName(path) switch
    {
        var name when name.StartsWith("frame-", StringComparison.OrdinalIgnoreCase) => "bildruta ur videon",
        var name when name.StartsWith("annotated-", StringComparison.OrdinalIgnoreCase) => "bildruta med ritning",
        var name when name.StartsWith("selected-", StringComparison.OrdinalIgnoreCase) => "tagen under inspelningen",
        var name => Path.GetFileNameWithoutExtension(name),
    };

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
            {
                var on = images.GetItemChecked(row);
                images.Items[row] = (UiListRow)images.Items[row] with { Title = RowTitle(row) };
                images.SetItemChecked(row, on);
            }
            images.SelectedIndex = destination;
        }
        finally { syncing = false; }
        var chosen = images.CheckedItems.Cast<UiListRow>().Select(PathOf).ToList();
        edited.EditPrompt(prompt => prompt.SelectedImagePaths = chosen);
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
