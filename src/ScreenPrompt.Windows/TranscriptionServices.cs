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
        TranscriptionLimits.RequireLength(project);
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

    internal sealed class ExternalSettingsForm : Form
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool DiagnosticMode { get; set; }
        protected override bool ShowWithoutActivation => DiagnosticMode;

        public ExternalSettingsForm()
        {
            var previous = ExternalSettings.Load();
            Text = "Extern transkribering · frivilligt tillval"; ClientSize = new(640, 580);
            MinimumSize = new(560, 540); StartPosition = FormStartPosition.CenterParent;
            // The panel scrolls only when large text scaling makes the fields taller than the window.
            var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var body = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(20, 16, 20, 8), ColumnCount = 1 };
            scroller.Controls.Add(body);
            body.ColumnStyles.Add(new(SizeType.Percent, 100));
            var address = new TextBox { Text = previous.Endpoint, MaxLength = 2048, AccessibleName = "HTTPS-adress till extern transcriptions-endpoint" };
            var model = new TextBox { Text = previous.Model, MaxLength = 200, AccessibleName = "Modellnamn hos tjänsten" };
            var key = new TextBox { UseSystemPasswordChar = true, MaxLength = 4096, AccessibleName = "API-nyckel. Lämna tomt för att behålla sparad nyckel." };
            var clear = new CheckBox { Text = "Radera sparad nyckel", AutoSize = true, Margin = new(0, 0, 0, 6) };
            var feedback = Ui.Role(new Label { AutoSize = true, MaximumSize = new(580, 0), UseMnemonic = false, Visible = false }, UiRole.Danger);
            void Add(Control control) => body.Controls.Add(control);
            void Field(string label, string? help, TextBox input)
            {
                Add(Ui.Text(label, UiRole.Default, 580, new(0, 10, 0, 2)));
                if (help is not null) Add(Ui.Text(help, UiRole.Muted, 580, new(0, 0, 0, 4)));
                var frame = Ui.Framed(input, 6);
                frame.Dock = DockStyle.Top;
                frame.Height = input.PreferredHeight + 14;
                Add(frame);
            }
            Add(Ui.Text("Extern transkribering", UiRole.Heading, margin: new(0, 0, 0, 6)));
            Add(Ui.Text("Du väljer tjänst och står för dess kostnad och villkor. Appen skickar ljud först när du väljer Extern tjänst och godkänner ett enskilt jobb. Lokala jobb använder inte de här inställningarna.", UiRole.Muted, 580));
            Field("HTTPS-adress till transcriptions-endpoint", null, address);
            Field("Modellnamn", "Namnet som din tjänst anger, till exempel en Whisper-modell.", model);
            Field("API-nyckel", "Krypteras för ditt Windows-konto. Lämna tomt för att behålla sparad nyckel.", key);
            Add(clear);
            Add(feedback);
            var footer = Ui.Role(new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new(16, 10, 14, 10) }, UiRole.Surface);
            var save = Ui.Button("Spara inställningar", () => { }, ButtonRole.Primary);
            save.Margin = Padding.Empty;
            var cancel = Ui.Button("Avbryt", () => { });
            cancel.DialogResult = DialogResult.Cancel;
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
                {
                    feedback.Text = "Inställningarna kunde inte sparas. Kontrollera HTTPS-adress, modellnamn och nyckel.";
                    feedback.Visible = true;
                }
            };
            footer.Controls.AddRange([save, cancel]);
            Controls.Add(scroller); Controls.Add(footer);
            AcceptButton = save; CancelButton = cancel; Palette.Apply(this, AppSettings.Load().Theme);
        }
    }
}
