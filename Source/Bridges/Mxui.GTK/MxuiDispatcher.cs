namespace MicroSugar.Mxui.GTK;

/// <summary>Construct on the GTK thread. Posted work always waits for the main context.</summary>
public sealed class MxuiDispatcher : MxuiDispatcherBase
{
    private readonly int _uiThreadId = Environment.CurrentManagedThreadId;
    public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _uiThreadId;

    // Gtk.Application.Invoke used a zero-duration GLib timeout at default priority.
    protected override void Post(Action action) => Native.MainLoop.Timeout(0, () =>
    {
        action();
        return false;
    });

    protected internal override bool CanPushFrame => true;

    // Iterate the existing context. Starting another gtk_main would consume
    // gtk_main_quit intended for the application. Core ends all frames on exit.
    protected override void RunFrame(DispatcherFrame frame)
    {
        while (frame.Continue) Native.Abi.gtk_main_iteration_do(1);
    }

    // G_PRIORITY_DEFAULT_IDLE, below normal input and GDK redraw.
    internal override void PostBackground(Action action)
    {
        if (Native.MainLoop.Idle(() => { action(); return false; }) == 0)
            throw new InvalidOperationException("GLib could not queue idle work.");
    }
}
