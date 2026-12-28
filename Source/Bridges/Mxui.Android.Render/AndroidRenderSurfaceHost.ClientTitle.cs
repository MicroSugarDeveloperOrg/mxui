using global::Android.Views;
using global::Android.Graphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

public sealed partial class AndroidRenderSurfaceHost
{
    private void ConfigureClientTitleSurface()
    {
        AndroidClientTitleLayout? title = null;
        for (var parent = _container.Parent; parent is not null; parent = parent.Parent)
            if (parent is AndroidClientTitleLayout found) { title = found; break; }
        _clientTitleLayout = title;
        var enabled = title is not null;
        if (_clientTitleSurface == enabled) return;
        // This runs before SurfaceView.OnAttachedToWindow, including after a move
        // between body and title. A live surface is never reconfigured in place.
        if (IsAvailable) throw new InvalidOperationException("Change the title surface role only while detached.");
        if (enabled && _opaqueFormat == (Format)0x16)
            throw new NotSupportedException("Android HDR surfaces cannot provide alpha title content. No software fallback is performed.");
        _clientTitleSurface = enabled;
        if (!_transparentOverlay)
        {
            // Above the body SurfaceView, below native widgets. Popup alpha uses
            // OnTop instead and must retain its separate window/input semantics.
            _view.SetZOrderMediaOverlay(enabled);
            _holder.SetFormat(enabled ? Format.Translucent : _opaqueFormat);
        }
        _softwareFrames.Invalidate();
    }

    internal void DrawClientTitleBackground(IDrawingContext context, RenderSurfaceInfo info)
    {
        if (_clientTitleLayout?.SeparateBackground is { } color)
            context.FillRectangle(new Rect(info.LogicalSize), new MicroSugar.Mxui.Media.Color(color.A, color.R, color.G, color.B));
    }
}
