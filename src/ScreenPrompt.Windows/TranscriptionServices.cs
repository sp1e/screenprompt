using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

namespace ScreenPrompt;

public static class TranscriptionServices
{
    public static WhisperRuntime Runtime { get; } = new(
        Path.Combine(AppContext.BaseDirectory, "transcription"), Path.Combine(AppPaths.Root, "models"));

    public static async Task<TranscriptDocument> TranscribeAsync(VideoProject project, string workDirectory,
        string language, string provider, bool externalConsent, IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (provider is not ("local" or "external")) throw new ArgumentException("Välj lokal motor eller extern tjänst.");
        if (provider == "external" && !externalConsent)
            throw new InvalidOperationException("Godkänn att de valda ljudkällorna skickas för det här jobbet först.");
        if (provider == "local" && !Runtime.IsInstalled)
            throw new InvalidOperationException("Installera den lokala modellen först. Inget ljud har skickats till någon tjänst.");
        Directory.CreateDirectory(workDirectory);
        var wave = Path.Combine(workDirectory, $"transcription-{Guid.NewGuid():N}.wav");
        try
        {
            progress?.Report("Förbereder dina valda ljudkällor och klipp…");
            var audio = await new MediaEngine().PrepareTranscriptionAudioAsync(project.Snapshot(), wave, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (provider == "local")
                return await new WhisperTranscriber(Runtime.ExecutablePath, Runtime.ModelPath)
                    .TranscribeAsync(audio, language, progress, cancellationToken);
            var settings = ExternalSettings.Load();
            settings.Validate();
            using var external = new ExternalTranscriber(new Uri(settings.Endpoint), settings.ReadKey(), settings.Model);
            return await external.TranscribeAsync(audio, language, externalConsent, progress, cancellationToken);
        }
        finally
        {
            try { File.Delete(wave); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Session cleanup owns this temporary audio. */ }
        }
    }

    public static bool ConfigureExternal(IWin32Window owner)
    {
        using var form = new ExternalSettingsForm();
        return form.ShowDialog(owner) == DialogResult.OK;
    }

    private sealed record ExternalSettings
    {
        public string Endpoint { get; init; } = "";
        public string Model { get; init; } = "";
        public string ProtectedKey { get; init; } = "";
        private static string SettingsPath => Path.Combine(AppPaths.Root, "external-transcription.json");
        public static ExternalSettings Load()
        {
            try
            {
                if (new FileInfo(SettingsPath).Length > 32768) return new();
                return JsonSerializer.Deserialize<ExternalSettings>(File.ReadAllText(SettingsPath)) ?? new();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
        }
        public void Validate()
        {
            if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https"
                || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || Endpoint.Length > 2048)
                throw new ArgumentException("Ange en HTTPS-adress till tjänstens transcriptions-endpoint, utan inbäddad nyckel.");
            if (string.IsNullOrWhiteSpace(Model) || Model.Length > 200 || Model.Any(char.IsControl))
                throw new ArgumentException("Ange modellnamnet som din tjänst kräver.");
        }
        public string ReadKey()
        {
            if (ProtectedKey.Length == 0) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedKey), null, DataProtectionScope.CurrentUser)); }
            catch (Exception e) when (e is CryptographicException or FormatException)
            { throw new InvalidOperationException("Den sparade nyckeln kan inte öppnas på det här Windows-kontot. Ange den igen."); }
        }
        public ExternalSettings WithKey(string key)
        {
            if (key.Length > 4096 || key.Any(char.IsControl)) throw new ArgumentException("API-nyckeln har ogiltigt format.");
            return this with { ProtectedKey = key.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser)) };
        }
        public void Save()
        {
            Validate(); Directory.CreateDirectory(AppPaths.Root);
            var temporary = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(temporary, JsonSerializer.Serialize(this)); File.Move(temporary, SettingsPath, true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }

    private sealed class ExternalSettingsForm : Form
    {
        public ExternalSettingsForm()
        {
            var previous = ExternalSettings.Load();
            Text = "Extern transkribering · frivilligt tillval"; ClientSize = new(650, 440);
            MinimumSize = new(580, 440); StartPosition = FormStartPosition.CenterParent;
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(20), ColumnCount = 1, AutoScroll = true };
            var address = new TextBox { Dock = DockStyle.Top, Text = previous.Endpoint, MaxLength = 2048, AccessibleName = "HTTPS-adress till extern transcriptions-endpoint" };
            var model = new TextBox { Dock = DockStyle.Top, Text = previous.Model, MaxLength = 200, AccessibleName = "Modellnamn hos tjänsten" };
            var key = new TextBox { Dock = DockStyle.Top, UseSystemPasswordChar = true, MaxLength = 4096, AccessibleName = "API-nyckel. Lämna tomt för att behålla sparad nyckel." };
            var clear = new CheckBox { Text = "Radera sparad nyckel", AutoSize = true };
            var feedback = new Label { AutoSize = true, MaximumSize = new(590, 0) };
            void AddLabel(string text) => body.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new(0, 8, 0, 4), MaximumSize = new(590, 0) });
            AddLabel("Du väljer tjänst och ansvarar för dess kostnad och villkor. Ljud skickas först när du väljer Extern tjänst och godkänner ett enskilt jobb. Lokala jobb använder inte dessa inställningar.");
            AddLabel("HTTPS-adress till transcriptions-endpoint"); body.Controls.Add(address);
            AddLabel("Modellnamn enligt din tjänst"); body.Controls.Add(model);
            AddLabel("API-nyckel, krypteras för ditt Windows-konto. Tom ruta behåller sparad nyckel.");
            body.Controls.Add(key); body.Controls.Add(clear); body.Controls.Add(feedback);
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
            var save = new Button { Text = "Spara inställningar", AutoSize = true };
            var cancel = new Button { Text = "Avbryt", AutoSize = true, DialogResult = DialogResult.Cancel };
            save.Click += (_, _) =>
            {
                try
                {
                    var settings = previous with { Endpoint = address.Text.Trim(), Model = model.Text.Trim() };
                    if (clear.Checked) settings = settings.WithKey("");
                    else if (key.Text.Length > 0) settings = settings.WithKey(key.Text);
                    settings.Save(); DialogResult = DialogResult.OK; Close();
                }
                catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or CryptographicException)
                { feedback.Text = "Inställningarna kunde inte sparas. Kontrollera HTTPS-adress, modellnamn och nyckel."; }
            };
            buttons.Controls.AddRange([save, cancel]); body.Controls.Add(buttons); Controls.Add(body);
            AcceptButton = save; CancelButton = cancel; Palette.Apply(this, AppSettings.Load().Theme);
        }
    }
}
