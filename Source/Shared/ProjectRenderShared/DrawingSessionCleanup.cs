using System.Runtime.ExceptionServices;

namespace MicroSugar.Mxui.Rendering;

// Source-linked into platform bridges so every session follows the same failure-isolation rule.
internal static class DrawingSessionCleanup
{
    public static void Run(params Action[] steps)
        => RunCore(null, steps);

    // Construction already failed. Rollback must not replace that diagnostic with a cleanup error.
    public static void Rollback(Exception cause, params Action[] steps)
        => RunCore(ExceptionDispatchInfo.Capture(cause), steps);

    private static void RunCore(ExceptionDispatchInfo? failure, Action[] steps)
    {
        foreach (var step in steps)
        {
            try { step(); }
            catch (Exception error) { failure ??= ExceptionDispatchInfo.Capture(error); }
        }
        failure?.Throw();
    }

    public static void DisposeAll<T>(IEnumerable<T> resources) where T : IDisposable
    {
        ExceptionDispatchInfo? failure = null;
        foreach (var resource in resources)
        {
            try { resource.Dispose(); }
            catch (Exception error) { failure ??= ExceptionDispatchInfo.Capture(error); }
        }
        failure?.Throw();
    }
}
