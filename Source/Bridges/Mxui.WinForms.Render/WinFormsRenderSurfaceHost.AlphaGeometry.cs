using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms.Rendering;

public sealed partial class WinFormsRenderSurfaceHost
{
    private readonly List<Control> _alphaAncestors = new();
    private void WatchAlphaGeometry()
    {
        var next = new List<Control>();
        if (_alphaHost?.UsesPerPixelAlpha == true)
            for (Control? node = _control; node is not null; node = node.Parent) next.Add(node);
        if (_alphaAncestors.SequenceEqual(next)) return;
        ClearAlphaGeometry();
        foreach (var node in next)
        {
            _alphaAncestors.Add(node);
            node.LocationChanged += UpdateAlphaGeometry; node.VisibleChanged += UpdateAlphaGeometry;
            node.Layout += UpdateAlphaGeometry; node.ParentChanged += AlphaAncestorChanged;
        }
        UpdateAlphaGeometry(null, EventArgs.Empty);
    }
    private void ClearAlphaGeometry()
    {
        foreach (var node in _alphaAncestors)
        {
            node.LocationChanged -= UpdateAlphaGeometry; node.VisibleChanged -= UpdateAlphaGeometry;
            node.Layout -= UpdateAlphaGeometry; node.ParentChanged -= AlphaAncestorChanged;
        }
        _alphaAncestors.Clear();
    }
    private void AlphaAncestorChanged(object? sender, EventArgs args) => OnParentChanged(sender, args);
    private void UpdateAlphaGeometry(object? sender, EventArgs args)
    {
        if (_disposed || _disposing || _alphaHost?.UsesPerPixelAlpha != true) return;
        (_gpuDrawing as IWinFormsGpuWindowAlphaFeature)?.UpdateCompositionLayout(_control);
        _alphaHost.RefreshSurface(_control);
    }
}
