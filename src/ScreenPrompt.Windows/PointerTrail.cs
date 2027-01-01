using System.Runtime.InteropServices;

namespace ScreenPrompt;

/// <summary>The positions that the mouse passed between two messages. Windows merges the messages while the app is busy, but keeps
/// the last 64 positions, so a quick movement still gives a round line.</summary>
internal sealed class PointerTrail
{
    [StructLayout(LayoutKind.Sequential)] internal struct Position { public int X, Y; public uint Time; public IntPtr Extra; }
    [DllImport("user32.dll", SetLastError = true)] private static extern int GetMouseMovePointsEx(uint size, ref Position newest, [Out] Position[] history, int count, uint resolution);
    [DllImport("user32.dll")] private static extern int GetMessageTime();

    private readonly Position[] history = new Position[64];
    private uint handled;

    /// <summary>Starts a line. Positions from before this message do not belong to it.</summary>
    public void Start() => handled = (uint)GetMessageTime();

    /// <summary>Every position since the last call, oldest first, ending with the one in the message.</summary>
    public Point[] Follow(Control surface, Point at)
    {
        var screen = surface.PointToScreen(at);
        var time = (uint)GetMessageTime();
        var newest = new Position { X = screen.X & 0xFFFF, Y = screen.Y & 0xFFFF, Time = time };
        var count = GetMouseMovePointsEx((uint)Marshal.SizeOf<Position>(), ref newest, history, history.Length, 1); // GMMP_USE_DISPLAY_POINTS
        var passed = Between(history.AsSpan(0, Math.Max(0, count)), handled, screen);
        handled = time;
        return [.. passed.Select(surface.PointToClient), at];
    }

    /// <summary>The positions newer than the last message, oldest first, without the newest. Empty when the history does not lead to it.</summary>
    internal static List<Point> Between(ReadOnlySpan<Position> newestFirst, uint handled, Point newest)
    {
        var passed = new List<Point>();
        if (newestFirst.Length == 0 || Signed(newestFirst[0]) != newest) return passed;
        foreach (var position in newestFirst[1..])
        {
            if ((int)(position.Time - handled) <= 0) break;
            passed.Add(Signed(position));
        }
        passed.Reverse();
        return passed;
    }
    // Screens to the left of or above the main one have negative coordinates, which arrive as 16 bits without a sign.
    private static Point Signed(Position position) => new((short)position.X, (short)position.Y);
}
