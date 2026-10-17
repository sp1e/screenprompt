using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ScreenPrompt;

public static class Diagnostics
{
    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, uint flags);

    public static object GuiResources()
    {
        using var process = Process.GetCurrentProcess();
        return new { gdiHandles = GetGuiResources(process.Handle, 0), userHandles = GetGuiResources(process.Handle, 1), handles = process.HandleCount, workingSetBytes = process.WorkingSet64, privateBytes = process.PrivateMemorySize64 };
    }

    public static void WriteJson(string path, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static AnnotationDocument CreateSampleDocument()
    {
        var image = new Bitmap(1100, 580);
        using (var g = Graphics.FromImage(image))
        {
            g.Clear(Color.FromArgb(245, 246, 249));
            using var title = new Font("Segoe UI", 23, FontStyle.Bold);
            using var text = new Font("Segoe UI", 15);
            g.DrawString("Exempelbild för verifiering", title, Brushes.Black, 40, 40);
            g.DrawString("Syntetiskt innehåll. Ingen användarskärm har fångats.", text, Brushes.DimGray, 40, 95);
            g.FillRectangle(Brushes.White, 40, 160, 1020, 340);
            g.DrawString("Markera knappen och förklara vad du vill ändra.", text, Brushes.Black, 70, 200);
            g.FillRectangle(Brushes.Teal, 740, 360, 220, 64);
            g.DrawString("Fortsätt", text, Brushes.White, 785, 377);
            g.DrawString("Exempel på innehåll att dölja", text, Brushes.Black, 70, 370);
        }
        var document = new AnnotationDocument(image);
        document.Add(new(AnnotationTool.Ellipse, [new(715, 337), new(985, 450)], Color.Crimson, 5));
        document.Add(new(AnnotationTool.Arrow, [new(525, 300), new(730, 370)], Color.Crimson, 5));
        document.Add(new(AnnotationTool.Cover, [new(65, 365), new(430, 405)], Color.Black));
        return document;
    }

    public static void WriteUiProof(string directory)
    {
        Directory.CreateDirectory(directory);
        var original = AppSettings.Load();
        try
        {
            foreach (var choice in new[] { ThemeChoice.Light, ThemeChoice.Dark })
            {
                new AppSettings { Theme = choice }.Save();
                using var home = new HomeForm(() => { }, "Kortkommando: Ctrl+Alt+Shift+S") { DiagnosticMode = true };
                using var editor = new EditorForm(CreateSampleDocument()) { DiagnosticMode = true };
                RenderForm(home, Path.Combine(directory, $"home-{choice.ToString().ToLowerInvariant()}.png"));
                RenderForm(editor, Path.Combine(directory, $"editor-{choice.ToString().ToLowerInvariant()}.png"));
            }
        }
        finally { original.Save(); }
    }

    private static void RenderForm(Form form, string path)
    {
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.Opacity = 0;
        form.Show();
        Application.DoEvents();
        form.PerformLayout();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(path, ImageFormat.Png);
        form.Hide();
    }
}
