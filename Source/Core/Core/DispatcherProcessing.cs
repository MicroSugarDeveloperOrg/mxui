namespace MicroSugar.Mxui;

/// <summary>Marks the parts of the UI thread's work, such as drawing a frame, during which messages must not be processed.</summary>
internal static class DispatcherProcessing
{
    [ThreadStatic] private static int _disabled;

    internal static bool IsDisabled => _disabled != 0;

    internal static Scope Disable() { _disabled++; return default; }

    internal readonly struct Scope : IDisposable { public void Dispose() => _disabled--; }
}
