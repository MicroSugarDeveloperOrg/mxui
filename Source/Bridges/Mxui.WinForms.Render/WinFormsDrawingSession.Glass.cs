using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Rendering;

internal sealed partial class WinFormsDrawingSession : IBackdropSnapshotContext
{
    private static readonly WinFormsDrawingSnapshotBackend GlassSnapshot = new();
    IDrawingSnapshotFeature IBackdropSnapshotContext.BackdropSnapshot => GlassSnapshot;
}
