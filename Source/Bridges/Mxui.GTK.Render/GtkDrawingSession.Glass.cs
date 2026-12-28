using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

internal sealed partial class GtkDrawingSession : IBackdropSnapshotContext
{
    private static readonly GtkDrawingSnapshotBackend GlassSnapshot = new();
    IDrawingSnapshotFeature IBackdropSnapshotContext.BackdropSnapshot => GlassSnapshot;
}
