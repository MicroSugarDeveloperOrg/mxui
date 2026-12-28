using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.iOS.Rendering;

internal sealed partial class IOSDrawingSession : IBackdropSnapshotContext
{
    private static readonly AppleDrawingSnapshotBackend GlassSnapshot = new();
    IDrawingSnapshotFeature IBackdropSnapshotContext.BackdropSnapshot => GlassSnapshot;
}
