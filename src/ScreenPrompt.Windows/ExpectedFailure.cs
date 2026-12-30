using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ScreenPrompt;

/// <summary>Failures the user can act on: file, media tool, worker, clipboard and project-format errors.</summary>
internal static class ExpectedFailure
{
    // InvalidDataException does not derive from IOException, so it must be named here.
    public static bool Is(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException
        or TimeoutException or InvalidOperationException or ArgumentException or OperationCanceledException
        or JsonException or ExternalException or Win32Exception;

    // GDI+ reports a damaged or very large picture as OutOfMemoryException.
    public static bool IsImage(Exception error) => Is(error) || error is OutOfMemoryException;
}
