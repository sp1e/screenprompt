using ScreenPrompt.Media;

namespace ScreenPrompt.Transcription;

public static class PromptBuilder
{
    public static string Build(TranscriptDocument? transcript, int selectedImageCount)
    {
        if (selectedImageCount < 0 || selectedImageCount > 1000) throw new ArgumentOutOfRangeException(nameof(selectedImageCount));
        if (string.IsNullOrWhiteSpace(transcript?.Text) && selectedImageCount == 0) return "";
        var images = selectedImageCount == 0 ? "" : $"Valda markerade bilder: {selectedImageCount}.\n\n";
        // Formatting preserves the complete original string; the UI edits only its separate Draft.
        var result = images + (string.IsNullOrWhiteSpace(transcript?.Text) ? "" : "Min inspelade förklaring:\n\n" + transcript.Text);
        if (result.Length <= PromptWorkspace.MaximumTextCharacters) return result;
        // A full-size valid original still fits as a draft without optional formatting.
        if (transcript?.Text is { } text && text.Length <= PromptWorkspace.MaximumTextCharacters) return text;
        throw new InvalidDataException("Transkriptet är för långt för promptens arbetsyta.");
    }
}
