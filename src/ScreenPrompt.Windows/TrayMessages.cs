namespace ScreenPrompt;

/// <summary>The questions and notices that the app shows outside a window of its own.</summary>
internal static class TrayMessages
{
    private const string Stopped = "Inspelningen har stoppats";
    private const string BlockedExplanation = "Spärren gäller osignerade kopior i OneDrive. Microsoft Defender tog bort ScreenPrompt när autostart slogs på för en sådan kopia. Autostart kräver en signerad installation eller ett undantag från IT.";
    private const string Unexpected = "Ett oväntat fel inträffade. En teknisk felrapport har sparats i appens datamapp.";

    /// <summary>The first sentence becomes the heading and the rest the explanation.</summary>
    public static MessageText Split(string text)
    {
        text = text.Trim();
        // A period inside a file name or a number has no space after it.
        var end = text.IndexOf(". ", StringComparison.Ordinal);
        var line = text.IndexOf('\n');
        if (line >= 0 && (end < 0 || line < end)) end = line;
        return end < 0 ? new(text.TrimEnd('.')) : new(text[..end].TrimEnd('.', '\r'), text[(end + 1)..].Trim());
    }

    /// <summary>What went wrong, without technical details for a failure that nobody expected.</summary>
    public static string Explain(Exception error) => error is OperationCanceledException ? "Åtgärden avbröts." : ExpectedFailure.Is(error) ? error.Message : Unexpected;
    public static void Failure(Exception error, bool hidden) => MessageForm.Tell(null, Split(Explain(error)) with { ExcludeFromCapture = hidden });

    public static void CaptureFailed() => MessageForm.Tell(null, "Skärmbilden kunde inte tas", "Kontrollera skärmen och försök igen.");
    public static void StartupDisabled(bool hidden = false) => MessageForm.Tell(null, Split(StartupRegistration.DisabledInWindowsMessage) with { ExcludeFromCapture = hidden });
    public static void StartupBlocked(string reason, bool hidden = false) =>
        MessageForm.Tell(null, (reason == StartupRegistration.BlockedMessage ? new("Autostart är spärrad", BlockedExplanation) : Split(reason)) with { ExcludeFromCapture = hidden });
    public static void StartupFailed(bool hidden = false) =>
        MessageForm.Tell(null, new MessageText("Autostart kunde inte ändras", "Försök igen eller kontrollera Windows-inställningarna.") { ExcludeFromCapture = hidden });

    /// <summary>The window must stay out of the recording it asks about.</summary>
    public static bool Discard(IWin32Window? owner) => MessageForm.Ask(owner, new MessageText("Kasta den här inspelningen?", "Filerna tas bort. Det går inte att ångra.") { ExcludeFromCapture = true },
        new("Behåll inspelningen", DialogResult.No), new MessageChoice("Kasta inspelningen", DialogResult.Yes, ButtonRole.Danger, UiIcon.Trash)) == DialogResult.Yes;

    /// <summary>Notices from a finished recording. The first one names why it stopped, when it did not stop by itself.</summary>
    public static MessageText Finished(string? stopReason, IReadOnlyList<string> notices)
    {
        if (stopReason is null) return Split(string.Join("\n\n", notices));
        var reason = stopReason.Replace(" " + Stopped + ".", "", StringComparison.Ordinal);
        return new(Stopped, string.Join("\n\n", notices.Select(text => text == stopReason ? reason : text)));
    }
    public static void Tell(MessageText message, bool toReview) => MessageForm.Ask(null, message, toReview
        ? new("Granska videon", DialogResult.OK, ButtonRole.Primary, UiIcon.ArrowRight, IconAfterText: true) : new("OK", DialogResult.OK, ButtonRole.Primary));

    /// <summary>Asks about a finished recording that cannot be reviewed. Saving has the focus, since the folder is cleaned; Esc leaves the file where it is.</summary>
    public static bool OfferCopy(string video, Exception error) => MessageForm.Ask(null,
        new MessageText("Vill du spara en kopia av inspelningen?", $"Inspelningen är klar, men den kunde inte öppnas för granskning. {Explain(error)}\n\nVideon finns här:")
        { Path = video, PathNote = "Mappen rensas automatiskt.", Preferred = DialogResult.Yes },
        new("Spara inte", DialogResult.No), new MessageChoice("Spara en kopia…", DialogResult.Yes, ButtonRole.Primary, UiIcon.Save)) == DialogResult.Yes;

    public static void FilesRemain(string? notice, string? folder) => MessageForm.Tell(null,
        new MessageText("Filer från den kastade inspelningen finns kvar", (notice ?? "Alla filer från den kastade inspelningen kunde inte tas bort.") + " Filerna finns här:")
        { Path = folder, PathNote = "Mappen rensas automatiskt senare." });

    public static void StartFailed(bool reportSaved)
    {
        const string heading = "ScreenPrompt kunde inte starta";
        var explanation = reportSaved ? "En teknisk felrapport har sparats i appens datamapp." : "Appens datamapp går inte att skriva till. Kontrollera att disken är ansluten.";
        try { MessageForm.Tell(null, heading, explanation); }
        // What stopped the app can also stop its own window, for example the theme or the fonts. Windows' box needs neither.
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine("Appens eget meddelande kunde inte visas: " + e.GetType().Name);
            MessageBox.Show(heading + ". " + explanation, "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
