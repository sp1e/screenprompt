using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ScreenPrompt;

/// <summary>What the capture shortcut does with the windows that are already open.</summary>
internal static partial class Program
{
    private static void VerifyCaptureFlow(string root)
    {
        RunUi("capture.shortcut-keeps-an-open-text-dialog", async () =>
        {
            using var tray = new TrayContext(true, false, null);
            var home = await Shown<HomeForm>();
            var answer = ShowModal(() => TextDialog.Ask(home, "Syntetisk text", "Prov", "Kopiera"));
            var dialog = await Shown<TextDialog>();
            Named<TextBox>(dialog, "Text").Text = "En lång syntetisk text";
            var captured = false;
            var during = false;
            tray.PickRegion = () =>
            {
                during = IsConcealed(dialog); captured = true;
                Require(IsConcealed(home), "The main window covered the capture");
                tray.ToggleRecording(); // The recording shortcut must not open a dialog under the selection surface.
                return Solid(Color.Red);
            };
            tray.CaptureRegion();
            await Until(() => captured, "capture");
            var editor = await Shown<EditorForm>();
            await Task.Delay(200);
            Require(!answer.IsCompleted && dialog.Visible, "Capturing ended the open text dialog");
            Require(!Application.OpenForms.OfType<RecordingPreparationForm>().Any() && !Application.OpenForms.OfType<RecordingSetupForm>().Any(), "Recording started during a capture");
            Require(during, "The text dialog was visible to the capture");
            Require(!IsConcealed(dialog) && home.Visible && !IsConcealed(home), "Windows were not restored");
            Labelled<Button>(dialog, "Kopiera").PerformClick();
            Equal("En lång syntetisk text", await answer, "Typed text");
            editor.Close();
        });
        RunUi("capture.only-the-image-editor-comes-up", async () =>
        {
            using var tray = new TrayContext(true, false, null);
            var home = await Shown<HomeForm>();
            using var other = OtherWindow("Annat fönster");
            var moved = 0; other.VisibleChanged += (_, _) => moved++; other.Activated += (_, _) => moved++;
            await Task.Delay(100); moved = 0;
            tray.Forward = _ => { };
            tray.PickRegion = () => { Require(IsConcealed(home) && IsConcealed(other), "A window of the app covered the capture"); return Solid(Color.Red); };
            tray.CaptureRegion();
            var editor = await Shown<EditorForm>();
            await Task.Delay(100);
            Require(!home.Visible && !home.IsDisposed, "The main window came up beside the image editor");
            Require(other.Visible && !IsConcealed(other) && moved == 0, "Another window was closed, hidden or brought to the front");
            tray.ShowHome();
            Require(home.Visible && !IsConcealed(home), "The main window cannot be opened again");
            editor.Close();
        });
        RunUi("capture.main-window-stays-while-windows-asks-for-a-file", async () =>
        {
            using var tray = new TrayContext(true, false, null);
            var home = await Shown<HomeForm>();
            tray.Forward = _ => { };
            tray.PickRegion = () => Solid(Color.Red);
            // A dialog from Windows is not among the open forms. It only takes the input away from the window that owns it.
            EnableWindow(home.Handle, false);
            tray.CaptureRegion();
            var editor = await Shown<EditorForm>();
            await Task.Delay(100);
            var kept = home.Visible && !IsConcealed(home);
            EnableWindow(home.Handle, true);
            Require(kept, "The main window was hidden while its file dialog was open");
            editor.Close();
        });
        RunUi("capture.main-window-stays-when-the-editor-cannot-open", async () =>
        {
            using var tray = new TrayContext(true, false, null);
            var home = await Shown<HomeForm>();
            var failed = new Bitmap(4, 4); failed.Dispose();
            tray.PickRegion = () => failed;
            tray.CaptureRegion();
            nint message = 0;
            await Until(() => (message = FindDialog()) != 0, "message about the capture");
            await Answer(message, DialogResult.OK);
            Require(home.Visible && !IsConcealed(home), "The main window disappeared although no image editor opened");
            Require(!Application.OpenForms.OfType<EditorForm>().Any(), "An image editor without a picture was left open");
        });
        RunUi("capture.open-lists-are-closed-before-the-screen-is-read", async () =>
        {
            using var tray = new TrayContext(true, false, null);
            var home = await Shown<HomeForm>();
            var list = Descendants(home).OfType<ComboBox>().First();
            list.DroppedDown = true;
            await Task.Delay(50);
            Require(IsWindowVisible(RecordingWindows.ListOf(list)), "The list did not open");
            var chosen = list.SelectedIndex; bool? open = null;
            tray.PickRegion = () => { open = IsWindowVisible(RecordingWindows.ListOf(list)); return null; };
            tray.CaptureRegion();
            await Until(() => open is not null, "capture");
            Require(open == false, "An open list was part of the capture");
            Equal(chosen, list.SelectedIndex, "Choice in the list");
        });
        RunUi("capture.cancel-leaves-every-window-in-its-place", async () =>
        {
            using var tray = new TrayContext(true, false, null);
            var home = await Shown<HomeForm>();
            using var lower = OtherWindow("Undre fönster"); using var upper = OtherWindow("Övre fönster");
            await Task.Delay(100);
            var hidden = 0; var asked = false;
            foreach (var form in new Form[] { home, lower, upper }) form.VisibleChanged += (_, _) => hidden++;
            var order = StackOf(home, lower, upper);
            tray.PickRegion = () => { asked = true; return null; };
            tray.CaptureRegion();
            await Until(() => asked && !IsConcealed(home), "cancelled capture");
            Require(hidden == 0 && home.Visible && !IsConcealed(lower) && !IsConcealed(upper), "A cancelled capture did not bring the windows back");
            Require(order.SequenceEqual(StackOf(home, lower, upper)), "A cancelled capture changed the order of the windows");
            Require(!Application.OpenForms.OfType<EditorForm>().Any(), "A cancelled capture opened the image editor");
        });
        RunUi("capture.area-picker-is-seen-while-the-windows-are-concealed", async () =>
        {
            using var active = OtherWindow("Aktivt fönster"); active.Activate();
            using var concealed = new ConcealedForms([active]);
            using var overlay = new CaptureOverlay(new Bitmap(SyntheticScreen.Width, SyntheticScreen.Height, PixelFormat.Format32bppPArgb), SyntheticScreen, true);
            bool? seen = null;
            overlay.Shown += (_, _) => overlay.BeginInvoke(() => { seen = IsConcealed(active) && !IsConcealed(overlay); overlay.DialogResult = DialogResult.Cancel; });
            Equal(DialogResult.Cancel, overlay.Ask(), "Area picker result");
            Require(seen == true, "The area picker is concealed together with the window that was active");
            await Task.CompletedTask;
        });
        RunUi("capture.editor-asks-for-the-foreground", async () =>
        {
            using var data = DataRoot(Path.Combine(root, "editor-foreground"));
            using var tray = new TrayContext(false, false, null);
            var forwarded = new List<Form>();
            tray.Forward = forwarded.Add;
            tray.PickRegion = () => Solid(Color.Red);
            tray.CaptureRegion();
            var editor = await Shown<EditorForm>();
            // The region picker hands the foreground to another program when it closes.
            Require(forwarded.Count == 1 && ReferenceEquals(forwarded[0], editor), "The image editor opens without asking for the foreground");
            editor.Close();
        });
    }

    private static Form OtherWindow(string title)
    {
        var form = new Form { Text = title, StartPosition = FormStartPosition.Manual, Bounds = SyntheticScreen, ShowInTaskbar = false };
        form.Show();
        return form;
    }
    /// <summary>The windows in the order that Windows has them, the one in front first.</summary>
    private static List<string> StackOf(params Form[] forms)
    {
        var order = new List<string>();
        for (var window = GetTopWindow(0); window != 0; window = GetWindow(window, 2)) // GW_HWNDNEXT
            if (forms.FirstOrDefault(f => f.Handle == window) is { } form) order.Add(form.Text);
        Equal(forms.Length, order.Count, "Windows in the stack");
        return order;
    }
    private static bool IsConcealed(Form form) => DwmGetWindowAttribute(form.Handle, 14, out var reason, sizeof(int)) == 0 && reason != 0; // DWMWA_CLOAKED
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern bool EnableWindow(nint window, bool enable);
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint parent);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint relation);
}
