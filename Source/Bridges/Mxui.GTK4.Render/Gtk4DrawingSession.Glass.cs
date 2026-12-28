using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

internal sealed partial class Gtk4DrawingSession : IBackdropSnapshotContext
{
    private static readonly Gtk4DrawingSnapshotBackend GlassSnapshot = new();
    IDrawingSnapshotFeature IBackdropSnapshotContext.BackdropSnapshot => GlassSnapshot;
}
