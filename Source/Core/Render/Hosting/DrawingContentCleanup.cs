using System.Runtime.ExceptionServices;

namespace MicroSugar.Mxui.Rendering.Hosting;

internal static class DrawingContentCleanup
{
    // Run every cleanup step, retaining the original stack for a single failure.
    internal static void Run(params Action[] steps)
    {
        List<Exception>? errors = null;
        foreach (var step in steps)
        {
            try { step(); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        if (errors == null) return;
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        throw new AggregateException(errors);
    }

    internal static void Rollback(Exception original, Action cleanup)
    {
        try { cleanup(); }
        catch (Exception error) { throw new AggregateException(original, error); }
    }
}
