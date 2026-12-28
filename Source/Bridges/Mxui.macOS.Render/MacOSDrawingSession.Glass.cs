using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

internal sealed partial class MacOSDrawingSession : IBackdropSnapshotContext
{
    private static readonly AppleDrawingSnapshotBackend GlassSnapshot = new();
    IDrawingSnapshotFeature IBackdropSnapshotContext.BackdropSnapshot => GlassSnapshot;
}
