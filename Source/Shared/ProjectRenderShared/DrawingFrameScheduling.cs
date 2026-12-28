namespace MicroSugar.Mxui.Rendering;

// Registration may fail after native work has already been scheduled.
internal static class DrawingFrameScheduling
{
    public static void Register(Action register, Action cancel)
    {
        try { register(); }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, cancel);
            throw;
        }
    }
}
