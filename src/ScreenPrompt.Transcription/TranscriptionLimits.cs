using ScreenPrompt.Media;

namespace ScreenPrompt.Transcription;

public static class TranscriptionLimits
{
    // A five minute recording can end with a frame that reaches past the limit.
    internal const double AcceptedSeconds = 300.5;
    public const string TooLong = "Transkriberingen klarar högst fem minuter. Klipp ned videon till fem minuter och försök igen.";

    /// <summary>Call before the audio is prepared, so a long video fails at once and says why.</summary>
    public static void RequireLength(VideoProject project)
    {
        if (Timeline.OutputDuration(project) > AcceptedSeconds) throw new InvalidDataException(TooLong);
    }
}
