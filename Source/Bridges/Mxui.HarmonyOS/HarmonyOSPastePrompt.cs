using System.Globalization;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>Where the system paste button appears. Without the restricted permission an application can read the
/// clipboard only after the user taps that button, so it is offered where the user has just asked for a paste.</summary>
internal static class HarmonyOSPastePrompt
{
    // Reads that no recent input explains stay refused instead of showing a button out of nowhere.
    internal static readonly TimeSpan InputAge = TimeSpan.FromSeconds(2);
    internal static Func<long> Clock { get; set; } = static () => Environment.TickCount64;
    private static (long Window, Point Point, long Time)? _input;

    private static int _pending;

    /// <summary>A request started (1) or ended (-1). While one runs the button may be showing.</summary>
    internal static void Track(int change) => Interlocked.Add(ref _pending, change);

    /// <summary>The user touched, clicked or typed at this point of a node.</summary>
    internal static void Touched(OhosArkUINode? node, Point point)
    {
        if (node is null || node.IsDisposed || !double.IsFinite(point.X) || !double.IsFinite(point.Y)) return;
        var (top, offset) = MxuiPlatformCommands.Locate(node);
        if (!top.IsRootContent) return;
        var window = MxuiPlatformCommands.ResolveWindow(top);
        if (window is { AutoSafeAreaPadding: true }) offset = new(offset.X + window.ContentInsetLeft, offset.Y + window.ContentInsetTop);
        _input = (window is { IsSecondary: true } ? window.WindowId : 0, new(offset.X + point.X, offset.Y + point.Y), Clock());
    }

    /// <summary>"window,x,y" in the page of that window, where zero is the main window. Null without recent input.</summary>
    internal static string? Position => HarmonyOSClipboard.AllowPastePrompt && _input is { } input &&
        Clock() - input.Time <= InputAge.TotalMilliseconds
            ? string.Create(CultureInfo.InvariantCulture, $"{input.Window},{input.Point.X:0.#},{input.Point.Y:0.#}") : null;

    /// <summary>Back closes the button before anything else.</summary>
    internal static bool Dismiss() => Volatile.Read(ref _pending) > 0 && HarmonyOSHostCommands.Post("pasteDismiss", string.Empty);

    internal static void Reset() { _input = null; _pending = 0; Clock = static () => Environment.TickCount64; }
}
