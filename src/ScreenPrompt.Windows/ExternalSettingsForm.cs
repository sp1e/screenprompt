using System.ComponentModel;
using System.Security.Cryptography;

namespace ScreenPrompt;

public static partial class TranscriptionServices
{
    /// <summary>Address, model and key for the optional external service. Nothing is sent from here.</summary>
    internal sealed class ExternalSettingsForm : PromptScaledForm
    {
        private const string Failed = "Inställningarna kunde inte sparas. Kontrollera HTTPS-adress, modellnamn och nyckel.";
        private readonly ExternalSettings previous = ExternalSettings.Load();
        // The panel scrolls when the fields are taller than the window.
        private readonly Panel body = new() { Dock = DockStyle.Fill, AutoScroll = true, TabIndex = 0 };
        private readonly TextBox address;
        private readonly TextBox model;
        private readonly TextBox key;
        private readonly UiField addressField;
        private readonly UiField modelField;
        private readonly UiField keyField;
        private readonly PromptLabel heading = new("Extern transkribering", TextStep.Title28);
        private readonly PromptLabel intro = new("Du väljer tjänst och står för dess kostnad och villkor. Appen skickar ljud först när du väljer Extern tjänst och godkänner ett enskilt jobb. Lokala jobb använder inte de här inställningarna.", TextStep.Body16, UiRole.Muted);
        private readonly PromptLabel addressLabel = new("HTTPS-adress till transcriptions-endpoint", TextStep.Strong14);
        private readonly PromptLabel modelLabel = new("Modellnamn", TextStep.Strong14);
        private readonly PromptLabel modelHelp = new("Namnet som din tjänst anger, till exempel en Whisper-modell.", TextStep.Small14, UiRole.Muted);
        private readonly PromptLabel keyLabel = new("API-nyckel", TextStep.Strong14);
        private readonly PromptLabel keyHelp = new("Krypteras för ditt Windows-konto. Lämna tomt för att behålla sparad nyckel.", TextStep.Small14, UiRole.Muted);
        private readonly UiCheckBox clear = new() { Text = "Radera sparad nyckel", AccessibleName = "Radera sparad nyckel", AutoSize = false, TabIndex = 3 };
        private readonly PromptLabel feedback = new("", TextStep.Strong14, UiRole.Danger) { Icon = UiIcon.Warning, Visible = false };
        private readonly PromptFooter footer;
        private bool arranging;


        public ExternalSettingsForm()
        {
            Text = "Extern transkribering · frivilligt tillval";
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = false;
            address = new() { Text = previous.Endpoint, MaxLength = 2048, AccessibleName = "HTTPS-adress till extern transcriptions-endpoint" };
            model = new() { Text = previous.Model, MaxLength = 200, AccessibleName = "Modellnamn hos tjänsten" };
            key = new() { UseSystemPasswordChar = true, MaxLength = 4096, AccessibleName = "API-nyckel. Lämna tomt för att behålla sparad nyckel." };
            addressField = new UiField(address) { TabIndex = 0 };
            modelField = new UiField(model) { TabIndex = 1 };
            keyField = new UiField(key) { TabIndex = 2 };
            var cancel = new UiButton { Text = "Avbryt", AccessibleName = "Avbryt", Hint = "Esc", DialogResult = DialogResult.Cancel };
            var save = new UiButton { Text = "Spara inställningar", AccessibleName = "Spara inställningar", Role = ButtonRole.Primary, Icon = UiIcon.Check };
            save.Click += (_, _) => SaveSettings();
            footer = new(cancel, save) { TabIndex = 1 };
            body.Controls.AddRange([heading, intro, addressLabel, addressField, modelLabel, modelHelp, modelField, keyLabel, keyHelp, keyField, clear, feedback]);
            Controls.Add(body); Controls.Add(footer);
            AcceptButton = save; CancelButton = cancel;
            SetSizes(new(640, 640), new(480, 400));
            Palette.Apply(this, AppSettings.Load().Theme);
            FitHeight();
            body.SizeChanged += (_, _) => Arrange();
        }

        /// <summary>Makes the window as tall as its content, unless the screen is lower or the user has made it taller.</summary>
        private void FitHeight(bool onlyGrow = false)
        {
            var most = Screen.FromControl(this).WorkingArea.Height - SizeFromClientSize(Size.Empty).Height;
            var wanted = Math.Min(Place(ClientSize.Width, 0) + footer.Height, most);
            if (!onlyGrow || wanted > ClientSize.Height) ClientSize = new(ClientSize.Width, wanted);
            Arrange();
        }

        private void SaveSettings()
        {
            try
            {
                var settings = previous with { Endpoint = address.Text.Trim(), Model = model.Text.Trim() };
                if (clear.Checked) settings = settings.WithKey("");
                else if (key.Text.Length > 0) settings = settings.WithKey(key.Text);
                settings.Save(); DialogResult = DialogResult.OK; Close();
            }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or CryptographicException) { ShowFailure(); }
        }

        private void ShowFailure()
        {
            // The outline marks the field that stopped the settings; other failures only have the text.
            var valid = new ExternalSettings { Endpoint = address.Text.Trim(), Model = "x" };
            addressField.Error = Rejected(valid);
            modelField.Error = !addressField.Error && Rejected(valid with { Model = model.Text.Trim() });
            feedback.Text = Failed;
            feedback.Visible = true;
            FitHeight(true);
            body.ScrollControlIntoView(feedback);
        }
        private static bool Rejected(ExternalSettings settings)
        {
            try { settings.Validate(); return false; }
            catch (ArgumentException) { return true; }
        }

        private protected override void Arrange()
        {
            if (arranging || footer is null || body.Width <= 0) return;
            arranging = true;
            body.SuspendLayout();
            try
            {
                var height = Place(body.Width, 0);
                if (height > body.Height) height = Place(body.Width - SystemInformation.VerticalScrollBarWidth, 0);
                var offset = body.AutoScrollPosition.Y;
                body.AutoScrollMinSize = new(0, height);
                if (offset != 0) foreach (Control control in body.Controls) control.Top += body.AutoScrollPosition.Y;
            }
            finally { body.ResumeLayout(); arranging = false; }
        }

        private int Place(int client, int top)
        {
            int side = S(28), width = client - side * 2, y = top + S(24);
            int Line(PromptLabel label, int gap) { var size = label.SizeFor(width); label.Bounds = new(side, y, width, size.Height); return y + size.Height + S(gap); }
            int Field(UiField field, int gap) { field.Inner.Font = UiFonts.Pixels(TextWeight.Regular, S(16)); field.Bounds = new(side, y, width, S(44)); return y + S(44) + S(gap); }
            heading.Bounds = new(side, y - (heading.SizeFor().Height - heading.Row) / 2, width, heading.SizeFor().Height); y += heading.Row + S(8);
            y = Line(intro, 20);
            y = Line(addressLabel, 4); y = Field(addressField, 20);
            y = Line(modelLabel, 0); y = Line(modelHelp, 6); y = Field(modelField, 20);
            y = Line(keyLabel, 0); y = Line(keyHelp, 6); y = Field(keyField, 6);
            var box = clear.GetPreferredSize(new(width, 0));
            clear.Bounds = new(side - S(5), y, Math.Min(width, box.Width), Math.Max(S(32), box.Height));
            y = clear.Bottom;
            if (feedback.Text.Length > 0) { y += S(12); y = Line(feedback, 0); }
            return y + S(24);
        }
    }
}
