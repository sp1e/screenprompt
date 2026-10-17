using System.Globalization;
using System.Text.Json;
using ScreenPrompt.Capture;

namespace ScreenPrompt.CaptureWorker;

internal static class Program
{
    private static readonly object OutputGate = new();

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            if (args.Length == 2 && args[0] == "--catalog")
            {
                string path = Path.GetFullPath(args[1]);
                CaptureValidation.ValidateOutputDirectory(Path.GetDirectoryName(path)!);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(CaptureCatalog.Read(), CaptureJson.Options));
                return 0;
            }
            if (args.Length == 2 && args[0] == "--record")
                return Record(args[1]).GetAwaiter().GetResult();
            if (args.Length is 2 or 3 or 4 && args[0] == "--synthetic-proof")
            {
                int seconds = args.Length >= 3 && int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ? parsed : 3;
                if (seconds is < 1 or > 300) throw new ArgumentException("Provets längd måste vara 1–300 sekunder.");
                string mode = args.Length == 4 ? args[3] : "software";
                if (mode is not ("hardware" or "software" or "aligned" or "software-lowlatency")) throw new ArgumentException("Det valbara provläget måste vara hardware, software, aligned eller software-lowlatency.");
                return SyntheticProof.Run(args[1], seconds, Emit, mode is "hardware" or "aligned", mode == "aligned", mode == "software-lowlatency");
            }
            Emit(new WorkerEvent { Kind = "failed", Message = "Inspelningsjobbet saknar giltiga argument." });
            return 2;
        }
        catch (ArgumentException error)
        {
            Emit(new WorkerEvent { Kind = "failed", Message = error.Message });
            return 2;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("capture: " + error.GetType().Name);
            Emit(new WorkerEvent { Kind = "failed", Message = "Inspelningsmotorn kunde inte starta. Kontrollera Visual C++ x64 Runtime, Media Foundation och ledigt diskutrymme." });
            return 3;
        }
    }

    private static async Task<int> Record(string requestPath)
    {
        FileInfo file = new(requestPath);
        if (!file.Exists || file.Length > 64 * 1024) throw new ArgumentException("Inspelningsjobbet är ogiltigt eller för stort.");
        CaptureRequest request;
        try
        {
            request = JsonSerializer.Deserialize<CaptureRequest>(await File.ReadAllTextAsync(file.FullName).ConfigureAwait(false), CaptureJson.Options)
                ?? throw new ArgumentException("Inspelningsjobbet är tomt.");
        }
        catch (JsonException) { throw new ArgumentException("Inspelningsjobbet innehåller ogiltig JSON."); }
        using CaptureSession session = new(request, Emit);
        Task<int> recording = session.RunAsync();
        _ = Task.Run(() => ReadCommands(session));
        return await recording.ConfigureAwait(false);
    }

    private static async Task ReadCommands(CaptureSession session)
    {
        char[] buffer = new char[512];
        System.Text.StringBuilder command = new(256);
        try
        {
            while (true)
            {
                int count = await Console.In.ReadAsync(buffer.AsMemory()).ConfigureAwait(false);
                if (count == 0) { session.RequestStop(); return; }
                for (int index = 0; index < count; index++)
                {
                    char character = buffer[index];
                    if (character == '\n')
                    {
                        session.Command(command.ToString().TrimEnd('\r'));
                        command.Clear();
                    }
                    else
                    {
                        if (command.Length >= 2048)
                        {
                            Emit(new WorkerEvent { Kind = "warning", Message = "Ett för stort inspelningskommando avvisades." });
                            session.RequestStop(true);
                            return;
                        }
                        command.Append(character);
                    }
                }
            }
        }
        catch (ObjectDisposedException) { }
        catch (IOException) { session.RequestStop(); }
        catch (Exception error)
        {
            Console.Error.WriteLine("capture command: " + error.GetType().Name);
            session.RequestStop();
        }
    }

    internal static void Emit(WorkerEvent item)
    {
        lock (OutputGate)
        {
            try
            {
                Console.WriteLine(JsonSerializer.Serialize(item, CaptureJson.Options));
                Console.Out.Flush();
            }
            catch (IOException) { /* Broken parent pipe is handled by stdin EOF and the stop deadline. */ }
        }
    }
}
