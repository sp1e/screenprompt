using System.IO.Pipes;

namespace ScreenPrompt;

public sealed class TrayContext : ApplicationContext
{
    public const string PipeName = "ScreenPrompt.sp1e.commands";
    private readonly NotifyIcon tray;
    private readonly GlobalHotkey hotkey;
    private readonly Control dispatcher = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly ToolStripMenuItem startupItem;
    private readonly ContextMenuStrip menu;
    private HomeForm? home;
    private bool capturing;
    private bool disposed;
    private readonly Icon appIcon;

    public TrayContext(bool showHome, bool exerciseEditor, string? exerciseReport, bool exerciseOnce = false)
    {
        _ = dispatcher.Handle;
        hotkey = new();
        hotkey.Pressed += CaptureRegion;
        appIcon = CreateIcon();
        menu = new ContextMenuStrip();
        menu.Items.Add("Öppna ScreenPrompt", null, (_, _) => ShowHome());
        menu.Items.Add("Ny skärmbild  Ctrl+Alt+Shift+S", null, (_, _) => CaptureRegion());
        startupItem = new("Starta med Windows") { CheckOnClick = false };
        startupItem.Click += (_, _) =>
        {
            try { StartupRegistration.SetEnabled(Environment.ProcessPath!, !StartupRegistration.IsEnabled(Environment.ProcessPath!)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { MessageBox.Show("Autostart kunde inte ändras.", "ScreenPrompt"); }
        };
        menu.Items.Add(startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Avsluta", null, (_, _) => ExitThread());
        menu.Opening += (_, _) => { startupItem.Checked = StartupRegistration.IsEnabled(Environment.ProcessPath!); Palette.Apply(menu, AppSettings.Load().Theme); };
        tray = new NotifyIcon { Text = "ScreenPrompt · Ctrl+Alt+Shift+S", Icon = appIcon, ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowHome();
        _ = ListenAsync();
        try { ClipboardService.CleanStaleFiles(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Clipboard cache is best effort; capture remains available. */ }
        if (showHome) ShowHome();
        if (exerciseEditor)
        {
            dispatcher.BeginInvoke(new Action(() =>
            {
                var start = Diagnostics.GuiResources();
                var cycles = new List<object>();
                for (int i = 0; i < 12; i++)
                {
                    using (var editor = new EditorForm(Diagnostics.CreateSampleDocument()) { DiagnosticMode = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), Opacity = 0 })
                    {
                        editor.Show();
                        Application.DoEvents();
                        editor.Refresh();
                        editor.Close();
                    }
                    cycles.Add(Diagnostics.GuiResources());
                }
                var natural = Diagnostics.GuiResources();
                if (exerciseReport is not null) Diagnostics.WriteJson(exerciseReport, new { method = "12 non-activating hidden editor show-refresh-close-dispose cycles using synthetic images; no forced garbage collection", before = start, after = natural, cycles });
                if (exerciseOnce) dispatcher.BeginInvoke(new Action(ExitThread));
            }));
        }
    }

    private async Task ListenAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(lifetime.Token).ConfigureAwait(false);
                using var reader = new StreamReader(pipe);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                string? command;
                try { command = await reader.ReadLineAsync(deadline.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!lifetime.IsCancellationRequested) { continue; }
                if (dispatcher.IsDisposed) return;
                if (command == "show") dispatcher.BeginInvoke(new Action(ShowHome));
                else if (command == "exit") dispatcher.BeginInvoke(new Action(ExitThread));
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (IOException) { /* OS pipe teardown during exit; no busy retry loop. */ }
    }

    private void ShowHome()
    {
        if (home is null || home.IsDisposed)
        {
            home = new HomeForm(CaptureRegion, hotkey.Registered
                ? "Kortkommando: Ctrl+Alt+Shift+S. Lightshots PrintScreen lämnas till Lightshot."
                : $"Kortkommandot Ctrl+Alt+Shift+S är upptaget eller otillgängligt (Windows {hotkey.ErrorCode}). Använd knappen Ny skärmbild.");
            home.FormClosed += (_, _) => home = null;
        }
        home.Show();
        if (home.WindowState == FormWindowState.Minimized) home.WindowState = FormWindowState.Normal;
        home.Activate();
    }

    private async void CaptureRegion()
    {
        if (capturing) return;
        capturing = true;
        var visible = Application.OpenForms.Cast<Form>().Where(f => f.Visible).ToArray();
        try
        {
            foreach (var form in visible) form.Hide();
            await Task.Delay(180, lifetime.Token);
            using var overlay = new CaptureOverlay();
            var result = overlay.ShowDialog();
            foreach (var form in visible.Where(f => !f.IsDisposed)) form.Show();
            if (result == DialogResult.OK && overlay.Selection is { } image)
                new EditorForm(new AnnotationDocument(image)).Show();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException)
        { MessageBox.Show("Skärmbilden kunde inte tas. Kontrollera skärmen och försök igen.", "ScreenPrompt", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally
        {
            foreach (var form in visible.Where(f => !f.IsDisposed)) form.Show();
            capturing = false;
        }
    }

    private static Icon CreateIcon()
    {
        // Managed ICO bytes avoid leaking the native HICON returned by Bitmap.GetHicon().
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.FromArgb(29, 73, 66));
            using var pen = new Pen(Color.FromArgb(193, 241, 224), 3);
            graphics.DrawRectangle(pen, 6, 7, 20, 15);
            graphics.DrawLine(pen, 12, 26, 20, 26);
        }
        using var png = new MemoryStream();
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
        {
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)1);
            writer.Write((byte)32); writer.Write((byte)32); writer.Write((byte)0); writer.Write((byte)0);
            writer.Write((short)1); writer.Write((short)32); writer.Write((int)png.Length); writer.Write(22);
            writer.Write(png.ToArray());
        }
        bytes.Position = 0;
        using var icon = new Icon(bytes);
        return (Icon)icon.Clone();
    }

    protected override void ExitThreadCore()
    {
        if (disposed) return;
        lifetime.Cancel();
        foreach (var form in Application.OpenForms.Cast<Form>().ToArray()) { form.Close(); form.Dispose(); }
        tray.Visible = false;
        base.ExitThreadCore();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            lifetime.Cancel(); tray.Dispose(); hotkey.Dispose(); menu.Dispose(); appIcon.Dispose(); dispatcher.Dispose(); lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
