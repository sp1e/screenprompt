using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using ScreenPrompt.Capture;

namespace ScreenPrompt.CaptureWorker;

/// <summary>Captures only this process's synthetic HWND. It never uses a display source or audio.</summary>
internal static class SyntheticProof
{
    public static int Run(string outputDirectory, int seconds, Action<WorkerEvent> emit, bool useHardwareEncoder = false, bool alignEncoderDimensions = false, bool lowLatencyEncoder = false)
    {
        string root = CaptureValidation.ValidateOutputDirectory(Path.GetFullPath(outputDirectory));
        Directory.CreateDirectory(root);
        ProofPlacement placement = ProofPlacement.FromForeground();
        using ProofForm form = new(placement);
        // No MainForm: Application.Run must not show/raise a form automatically.
        // The single native ShowWindow operation below places our window at HWND_BOTTOM.
        using ApplicationContext context = new();
        CaptureSession? session = null;
        Exception? failure = null;
        int exitCode = 3;
        using CancellationTokenSource snapshotLifetime = new();
        int snapshotScheduled = 0;
        string snapshotPath = Path.Combine(root, "synthetic-snapshot.png");
        void EmitProofEvent(WorkerEvent item)
        {
            emit(item);
            if (item.Kind == "ready" && Interlocked.Exchange(ref snapshotScheduled, 1) == 0)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(Math.Min(2, seconds / 2.0)), snapshotLifetime.Token);
                        if (!snapshotLifetime.IsCancellationRequested) session?.Command("snapshot " + snapshotPath);
                    }
                    catch (OperationCanceledException) { }
                });
            }
        }
        form.CoverageLost += () =>
        {
            failure ??= new InvalidOperationException("Det egna provfönstret täcks inte längre av förgrundsfönstret.");
            session?.RequestStop(true);
        };
        form.ShowOccluded();
        form.BeginInvoke(new Action(async () =>
        {
            try
            {
                // Draw only into our own fully occluded HWND. No other window's pixels
                // are inspected, copied, moved or activated during the proof.
                form.DrawDirect();
                await Task.Delay(350);
                if (failure is not null || !form.HasCoverage()) throw new InvalidOperationException("Det egna provfönstret kan inte hållas täckt.");
                CaptureRequest request = new()
                {
                    Target = new CaptureTarget("window", "ScreenPrompt synthetic proof", form.Handle.ToInt64()),
                    OutputDirectory = root,
                    Fps = 30,
                    MaxWidth = 1280,
                    MaxHeight = 720,
                    Microphone = false,
                    SystemAudio = false,
                    TranscribeMicrophone = false,
                    TranscribeSystemAudio = false,
                    MaximumSeconds = seconds,
                    UseHardwareEncoder = useHardwareEncoder,
                    LowLatencyEncoder = lowLatencyEncoder,
                    AlignEncoderDimensions = alignEncoderDimensions,
                };
                session = new CaptureSession(request, EmitProofEvent);
                exitCode = await session.RunAsync();
                if (failure is not null) throw new InvalidOperationException("Förgrundsfönstret ändrades under provet.");
                File.WriteAllText(Path.Combine(root, "synthetic-proof.json"), JsonSerializer.Serialize(new
                {
                    Target = "own synthetic HWND fully occluded behind existing foreground window",
                    Audio = false,
                    FrameChangesPainted = form.FramesPainted,
                    RequestedSeconds = seconds,
                    HardwareEncodingRequested = useHardwareEncoder,
                    LowLatencyEncoderRequested = lowLatencyEncoder,
                    AlignedEncoderDimensions = alignEncoderDimensions,
                    HardwareEncodingVerified = false,
                    SnapshotPath = File.Exists(snapshotPath) ? snapshotPath : null,
                    OcclusionMaintained = true,
                    OcclusionPolicy = "Original visible client rectangle contains the owned target; original HWND remains above target in z-order. Foreground identity may change.",
                    DecodeAndPixelVerificationRequired = true,
                    ExitCode = exitCode,
                }, CaptureJson.Options));
            }
            catch (Exception error) { failure = error; }
            finally { snapshotLifetime.Cancel(); form.HideNative(); form.Close(); context.ExitThread(); }
        }));
        Application.Run(context);
        session?.Dispose();
        if (failure is not null) throw new InvalidOperationException("Det syntetiska fönsterprovet kunde inte genomföras.", failure);
        return exitCode;
    }

    private sealed class ProofForm : Form
    {
        private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly ProofPlacement placement;
        private bool coverageFailed;
        private bool targetShown;
        public event Action? CoverageLost;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int FramesPainted { get; private set; }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { CreateParams options = base.CreateParams; options.ExStyle |= 0x08000080; return options; }
        }

        public ProofForm(ProofPlacement placement)
        {
            this.placement = placement;
            Text = "ScreenPrompt synthetic verification";
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = placement.Target.Size;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = placement.Target.Location;
            DoubleBuffered = true;
            timer.Tick += (_, _) => DrawDirect();
            timer.Start();
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            if (EnsureCoverage()) DrawFrame(args.Graphics);
            base.OnPaint(args);
        }

        public void ShowOccluded()
        {
            if (!HasCoverage()) throw new InvalidOperationException("Förgrundsfönstret kan inte täcka provytan.");
            IntPtr handle = Handle;
            if (!SetWindowPos(handle, new IntPtr(1), placement.Target.X, placement.Target.Y,
                placement.Target.Width, placement.Target.Height, 0x0010 | 0x0040 | 0x0200))
                throw new InvalidOperationException("Provfönstret kunde inte placeras bakom förgrundsfönstret.");
            targetShown = true;
            if (!EnsureCoverage()) throw new InvalidOperationException("Provfönstret täcks inte av det ursprungliga fönstret.");
        }

        public bool HasCoverage() => !coverageFailed && placement.StillCovered(targetShown && IsHandleCreated ? Handle : IntPtr.Zero);

        public void HideNative()
        {
            timer.Stop();
            if (IsHandleCreated) ShowWindow(Handle, 0);
        }

        private bool EnsureCoverage()
        {
            if (HasCoverage()) return true;
            if (!coverageFailed)
            {
                coverageFailed = true;
                HideNative();
                CoverageLost?.Invoke();
            }
            return false;
        }

        public void DrawDirect()
        {
            if (IsDisposed || !IsHandleCreated || !EnsureCoverage()) return;
            using Graphics graphics = Graphics.FromHwnd(Handle);
            DrawFrame(graphics);
            graphics.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
        }

        private void DrawFrame(Graphics graphics)
        {
            FramesPainted++;
            bool phase = (int)(clock.Elapsed.TotalSeconds * 2) % 2 == 0;
            graphics.Clear(phase ? Color.FromArgb(20, 70, 160) : Color.FromArgb(160, 45, 20));
            using SolidBrush white = new(Color.White);
            using SolidBrush green = new(Color.Lime);
            graphics.FillRectangle(green, (int)(clock.Elapsed.TotalSeconds * 120) % 850, 240, 100, 100);
            graphics.DrawString("ScreenPrompt / SYNTHETIC WINDOW", Font, white, 40, 40);
            graphics.DrawString(clock.Elapsed.TotalSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture), Font, white, 40, 80);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed record ProofPlacement(IntPtr Foreground, Rectangle Target)
    {
        public static ProofPlacement FromForeground()
        {
            IntPtr handle = GetForegroundWindow();
            Rectangle client = ForegroundClient(handle);
            if (client.Width < 400 || client.Height < 300)
                throw new InvalidOperationException("Förgrundsfönstrets innehållsyta är för liten för ett helt täckt provfönster.");
            Rectangle target = new(client.X + 32, client.Y + 32,
                Math.Min(960, client.Width - 64), Math.Min(540, client.Height - 64));
            return new ProofPlacement(handle, target);
        }

        public bool StillCovered(IntPtr targetHandle)
        {
            try
            {
                if (!ForegroundClient(Foreground).Contains(Target)) return false;
                // Before our first atomic bottom/show operation the target is hidden.
                if (targetHandle == IntPtr.Zero) return true;
                // Focus may change while the original covering window stays in place.
                // Require actual z-order above our target, rather than foreground identity.
                IntPtr above = GetWindow(targetHandle, 3); // GW_HWNDPREV
                for (int index = 0; index < 2048 && above != IntPtr.Zero; index++)
                {
                    if (above == Foreground) return true;
                    IntPtr next = GetWindow(above, 3);
                    if (next == above) return false;
                    above = next;
                }
                return false;
            }
            catch (InvalidOperationException) { return false; }
        }

        private static Rectangle ForegroundClient(IntPtr handle)
        {
            long extendedStyle = GetWindowLongPtr(handle, -20).ToInt64();
            if (handle == IntPtr.Zero || !IsWindowVisible(handle) || IsIconic(handle)
                || (extendedStyle & (0x00080000 | 0x00000020)) != 0
                || !GetClientRect(handle, out NativeRect rectangle))
                throw new InvalidOperationException("Det aktiva fönstret kan inte garantera en täckt provyta.");
            NativePoint origin = new() { X = rectangle.Left, Y = rectangle.Top };
            if (!ClientToScreen(handle, ref origin)) throw new InvalidOperationException("Förgrundsfönstrets läge kunde inte fastställas.");
            return new Rectangle(origin.X, origin.Y, rectangle.Right - rectangle.Left, rectangle.Bottom - rectangle.Top);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr handle, out NativeRect rectangle);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr handle, ref NativePoint point);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr handle, int index);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr handle, int command);
}
