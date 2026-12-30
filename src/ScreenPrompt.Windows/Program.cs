using System.IO.Pipes;
using ScreenPrompt.Transcription;

namespace ScreenPrompt;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            if (args.Length == 2 && args[0] == "--dependency-pins")
            {
                Diagnostics.WriteJson(args[1], new { version = WhisperPins.Version, runtimeFiles = WhisperPins.RuntimeFiles,
                    modelName = WhisperPins.ModelName, modelBytes = WhisperPins.ModelBytes, modelSha256 = WhisperPins.ModelSha256,
                    archiveSha256 = WhisperPins.ArchiveSha256, engineLicense = WhisperPins.EngineLicense, modelLicense = WhisperPins.ModelLicense,
                    modelDirectory = Path.Combine(AppPaths.Root, "models") });
                return 0;
            }
            if (args.Length == 2 && args[0] == "--install-local")
            {
                TranscriptionServices.Runtime.InstallAsync().GetAwaiter().GetResult();
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "transcription", "LICENSE-whisper.cpp.txt"), WhisperPins.EngineLicense);
                Diagnostics.WriteJson(args[1], new { version = WhisperPins.Version, model = WhisperPins.ModelName,
                    modelSha256 = WhisperPins.ModelSha256, installed = TranscriptionServices.Runtime.IsInstalled });
                return 0;
            }
            if (args.Length == 2 && args[0] == "--app-icon") { AppIcon.Write(args[1]); return 0; }
            if (args.Length == 2 && args[0] == "--ui-proof") { Diagnostics.WriteUiProof(args[1]); return 0; }
            if (args.Length == 3 && args[0] == "--transcription-proof") { Diagnostics.RunTranscriptionProof(args[1], args[2]); return 0; }
            if (args.Length == 3 && args[0] == "--video-ui-proof") { Diagnostics.WriteVideoUiProof(args[1], args[2]); return 0; }
            if (args.Length == 1 && args[0] is "--enable-autostart" or "--disable-autostart")
            {
                // Exit code 3: blocked by policy, nothing was written.
                if (args[0] == "--enable-autostart" && StartupRegistration.BlockReason(Environment.ProcessPath!) is not null) return 3;
                StartupRegistration.SetEnabled(Environment.ProcessPath!, args[0] == "--enable-autostart"); return 0;
            }
            if (args.Length == 2 && args[0] == "--status")
            {
                Diagnostics.WriteJson(args[1], new { version = Application.ProductVersion.Split('+')[0], executable = Environment.ProcessPath, autoStartEnabled = StartupRegistration.IsEnabled(Environment.ProcessPath!),
                    autoStartBlockedReason = StartupRegistration.BlockReason(Environment.ProcessPath!), theme = AppSettings.Load().Theme.ToString(), cache = AppPaths.ClipboardCache });
                return 0;
            }
            if (args.Contains("--shutdown")) { SendCommand("exit"); return 0; }
            using var mutex = new Mutex(true, @"Local\ScreenPrompt.sp1e", out var first);
            if (!first) { if (!args.Contains("--tray")) SendCommand("show"); return 0; }
            try
            {
                string? report = null;
                var reportIndex = Array.IndexOf(args, "--exercise-report");
                if (reportIndex >= 0 && reportIndex + 1 < args.Length) report = args[reportIndex + 1];
                var speechIndex = Array.IndexOf(args, "--speech-source");
                var speech = speechIndex >= 0 && speechIndex + 1 < args.Length ? args[speechIndex + 1] : null;
                using var context = new TrayContext(!args.Contains("--tray"), args.Contains("--exercise-editor"), report, args.Contains("--exercise-once"), args.Contains("--exercise-workflow"), args.Contains("--exercise-transcription"), speech);
                Application.Run(context);
            }
            finally { mutex.ReleaseMutex(); }
            return 0;
        }
        catch (Exception error)
        {
            ReportStartupFailure(error, args);
            return 1;
        }
    }

    internal static void ReportStartupFailure(Exception error, string[] args)
    {
        var saved = WriteErrorReport(error);
        // Autostart uses --tray. Without a message the app would only be missing from the tray. The verification switches must not wait for an answer.
        if (args.Any(a => a != "--tray")) return;
        MessageBox.Show("ScreenPrompt kunde inte starta. " + (saved ? "En teknisk felrapport har sparats i appens datamapp." : "Appens datamapp går inte att skriva till. Kontrollera att disken är ansluten."),
            "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    internal static bool WriteErrorReport(Exception error)
    {
        // No user text, images, filenames or tokens in diagnostic output.
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            File.WriteAllText(Path.Combine(AppPaths.Root, "last-error.txt"), $"{DateTime.UtcNow:O}\n{error.GetType().FullName}\n{error.StackTrace}");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; /* The message still reaches the user. */ }
    }

    private static void SendCommand(string command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", TrayContext.PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(1500);
            using var writer = new StreamWriter(pipe) { AutoFlush = true };
            writer.WriteLine(command);
        }
        catch (Exception e) when (e is IOException or TimeoutException) { /* Existing process is starting or shutting down; don't create a duplicate. */ }
    }
}
