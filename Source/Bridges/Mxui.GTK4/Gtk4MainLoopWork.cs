namespace MicroSugar.Mxui.GTK4;

internal static class Gtk4MainLoopWork
{
    // GDK_PRIORITY_REDRAW. An already-ready clock and an already-ready
    // work source participate in the same GLib dispatch turn.
    internal const int RedrawPriority = 120;

    internal static void Post(Action action, bool retryWhileDrawing = false)
    {
        bool Dispatch()
        {
            action();
            return false;
        }

        // A nested native loop can run before the drawing stack unwinds.
        // Back off there instead of repeatedly posting an already-ready idle.
        var source = retryWhileDrawing
            ? GLib.Functions.TimeoutAdd(RedrawPriority, 1, Dispatch)
            : GLib.Functions.IdleAdd(RedrawPriority, Dispatch);
        if (source == 0)
            throw new InvalidOperationException("GLib failed to queue GTK4 work on the default main context.");
    }
}
