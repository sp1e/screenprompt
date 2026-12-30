using ScreenPrompt;

internal static partial class Program
{
    private static readonly MessageChoice Keep = new("Fortsätt redigera", DialogResult.No), Leave = new("Stäng utan att spara", DialogResult.Yes, ButtonRole.Danger);

    /// <summary>Shows the window modally off-screen, lets the action work in it and returns the answer.</summary>
    private static DialogResult Answer(MessageForm form, Action<MessageForm> act)
    {
        using (form)
        {
            form.DiagnosticMode = true; form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new(-30000, -30000); form.Opacity = 0;
            return Modal(() => form.ShowDialog(), act);
        }
    }
    private static DialogResult Modal(Func<DialogResult> show, Action<MessageForm> act)
    {
        Exception? failure = null;
        using var timer = new System.Windows.Forms.Timer { Interval = 30 }; var tries = 0;
        timer.Tick += (_, _) =>
        {
            var form = Application.OpenForms.OfType<MessageForm>().FirstOrDefault(f => f.Visible);
            if (form is null) return;
            if (++tries > 40) { timer.Stop(); failure ??= new TimeoutException("Meddelandet stängdes inte."); form.Close(); return; }
            if (tries > 1) return;
            try { act(form); } catch (Exception e) when (e is InvalidOperationException or NullReferenceException) { failure = e; form.Close(); }
        };
        timer.Start();
        var result = show();
        timer.Stop();
        return failure is null ? result : throw failure;
    }

    private static void CheckMessages()
    {
        MessageForm Question(bool exclude = false) => new(new("Stänga utan att spara bilden?", "Bilden är inte kopierad eller sparad.") { Title = "Osparade markeringar", ExcludeFromCapture = exclude }, Keep, Leave);
        Control? focused = null; var heading = ""; var affinity = 9u;
        var escaped = Answer(Question(), form => { focused = form.ActiveControl; heading = form.AccessibleName ?? ""; Native.GetWindowDisplayAffinity(form.Handle, out affinity); Press(form.ActiveControl!, Keys.Escape); });
        Record("The safe answer has the focus", focused is UiButton { Text: "Fortsätt redigera" });
        Record("Esc gives the safe answer", escaped == DialogResult.No);
        Record("The question is the window's name for screen readers", heading == "Stänga utan att spara bilden?");
        Record("A message is visible in recordings unless told otherwise", affinity == 0);
        Record("Enter gives the focused safe answer", Answer(Question(), form => Press(form.ActiveControl!, Keys.Enter)) == DialogResult.No);
        Record("The close button gives the safe answer", Answer(Question(), form => Native.SendMessage(form.Handle, 0x0010, 0, 0)) == DialogResult.No);
        Record("The other answer must be chosen", Answer(Question(), form => form.Buttons.Single(b => b.Text == Leave.Text).PerformClick()) == DialogResult.Yes);
        Record("Tab reaches the other answer", Answer(Question(), form => { form.SelectNextControl(form.ActiveControl, true, true, true, true); Press(form.ActiveControl!, Keys.Enter); }) == DialogResult.Yes);
        Answer(Question(exclude: true), form => { Native.GetWindowDisplayAffinity(form.Handle, out affinity); form.Close(); });
        Record("A message can be kept out of recordings", affinity == 0x11);

        MessageForm Told() => new(new("Skärmbilden kunde inte tas", "Kontrollera skärmen och försök igen."), new("OK", DialogResult.OK, ButtonRole.Primary));
        Record("A message with one answer closes with Esc and the close button", Answer(Told(), form => Press(form.ActiveControl!, Keys.Escape)) == DialogResult.OK && Answer(Told(), form => form.Close()) == DialogResult.OK);
        using var gone = new Form(); gone.Dispose();
        Record("A question without an owner still gets its answer", Modal(() => MessageForm.Ask(null, "Kasta den här inspelningen?", "Filerna tas bort.", Keep, Leave), form => { form.Opacity = 0; form.Buttons[1].PerformClick(); }) == DialogResult.Yes);
        Record("A question with a closed owner still gets its answer", Modal(() => MessageForm.Ask(gone, "Kasta den här inspelningen?", null, Keep, Leave), form => { form.Opacity = 0; form.Close(); }) == DialogResult.No);
        using var plain = Question();
        Record("Ctrl+C has the whole message as text", plain.PlainText == "Osparade markeringar\r\n\r\nStänga utan att spara bilden?\r\n\r\nBilden är inte kopierad eller sparad.\r\n\r\nFortsätt redigera   Stäng utan att spara");
    }

    private static void CheckMessageLayout()
    {
        var wrong = new List<string>();
        MessageForm[] Forms() =>
        [
            new(new("Kasta den här inspelningen?", "Filerna tas bort. Det går inte att ångra."), Keep, Leave with { Icon = UiIcon.Trash }),
            new(new("Vill du spara ett redigerbart projekt innan du stänger?", "Projektet innehåller originalvideo och källjud.") { Stacked = true }, Keep, new MessageChoice("Spara projektet", DialogResult.OK, ButtonRole.Primary), Leave),
            new(new("Vill du spara en kopia av inspelningen?", "Videon finns här:") { Path = @"C:\Users\demo\.screenprompt\work\session-3f9a1c7e5b2d4860a4c1d9e7f0b38a62\recording.mp4", PathNote = "Mappen rensas automatiskt." }, Keep, Leave),
            new(new("Tre långa svar"), Keep, new MessageChoice("Spara projektet med originalvideo och källjud", DialogResult.OK), new MessageChoice("Stäng utan att spara något av detta", DialogResult.Yes)),
        ];
        foreach (var scale in new[] { 100, 125, 150, 200 })
        {
            Ui.DpiOverride = 96 * scale / 100;
            try
            {
                foreach (var form in Forms())
                    using (form)
                    {
                        var controls = form.Controls.Cast<Control>().ToArray();
                        foreach (var control in controls) if (!form.ClientRectangle.Contains(control.Bounds)) wrong.Add($"{control.Text} utanför vid {scale} %");
                        for (var i = 0; i < controls.Length; i++) for (var k = i + 1; k < controls.Length; k++) if (controls[i].Bounds.IntersectsWith(controls[k].Bounds)) wrong.Add($"{controls[i].Text} över {controls[k].Text} vid {scale} %");
                    }
            }
            finally { Ui.DpiOverride = null; }
        }
        Record("Texts and answers stay apart and inside the window at 100 to 200 %" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong.Take(4)) : ""), wrong.Count == 0);
        var forms = Forms();
        Record("The safe answer stands first in a row and last when stacked", forms[0].Buttons[0].Text == Keep.Text && forms[0].Buttons[0].Left < forms[0].Buttons[1].Left && forms[1].Buttons[^1].Text == Keep.Text && forms[1].Buttons[^1].Top > forms[1].Buttons[0].Top);
        Record("Answers that do not fit in a row are stacked", forms[3].Buttons.Select(b => b.Left).Distinct().Count() == 1 && forms[3].Buttons.Select(b => b.Top).Distinct().Count() == 3);
        foreach (var form in forms) form.Dispose();
    }
}
