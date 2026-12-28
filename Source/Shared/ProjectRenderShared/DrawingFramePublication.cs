namespace MicroSugar.Mxui.Rendering;

// Source-linked so the managed publication order can be tested without a native XAML runtime.
internal static class DrawingFramePublication
{
    public static void Replace<T>(T? previous, T next, Action<T> attach, Action<T> detach)
        where T : class
    {
        try
        {
            attach(next);
            if (previous != null) detach(previous);
        }
        catch (Exception error)
        {
            // Also attempt removal when attach mutated the collection before throwing.
            // A failing native detach cannot promise restoration of the previous visual.
            DrawingSessionCleanup.Rollback(error, () => detach(next));
            throw;
        }
    }
}
