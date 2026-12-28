using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Media3D;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

// 3D projection (Rotate3DTransform): the subtree's scope is a Canvas whose Matrix3DProjection carries the homography
// (embedded in a 4×4 matrix, z passed through); the XAML compositor renders it natively.
internal sealed partial class WinUIDrawingSession : IProjectiveDrawingContext
{
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        var matrix = new Matrix3D(transform.M11, transform.M12, 0, transform.M13, transform.M21, transform.M22, 0, transform.M23,
            0, 0, 1, 0, transform.M31, transform.M32, 0, transform.M33);
        return _states.Save(() =>
        {
            var parent = _current;
            AddScope(new Canvas { Projection = new Matrix3DProjection { ProjectionMatrix = matrix } });
            return () => _current = parent;
        });
    }
}
