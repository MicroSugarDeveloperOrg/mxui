using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

internal sealed partial class AndroidDrawingSession : IBackdropSnapshotContext
{
    private static readonly AndroidDrawingSnapshotBackend GlassSnapshot = new();
    IDrawingSnapshotFeature IBackdropSnapshotContext.BackdropSnapshot => GlassSnapshot;
}
