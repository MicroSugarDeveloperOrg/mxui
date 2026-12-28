namespace MicroSugar.Mxui.Rendering.IndependentGpu;

public sealed unsafe partial class OpenGlesCompositionPresenter
{
    // Layer IDs are positive. This texture is outside both the tree and its layer limit.
    internal bool IsX11 => _window is X11CompositionWindow;
    private const int BackdropId = 0;
    private byte[]? _backdrop;
    private int _stride;

    internal void SetBackdrop(byte[] pixels, RenderSurfaceInfo info)
    {
        var stride = checked(info.PixelWidth * 4);
        if (_backdrop == null || stride != _stride || pixels.Length != _backdrop.Length)
            Upload(BackdropId, info.PixelWidth, info.PixelHeight, pixels);
        else if (!ReferenceEquals(pixels, _backdrop))
        {
            // Compare against the last upload, not the preceding UI publication. Intermediate
            // publications may have been elided while the GPU was blocked on the display.
            var gl = _gl!;
            gl.BindTexture(0x0de1, _textures[BackdropId]);
            fixed (byte* src = pixels, prev = _backdrop)
            {
                for (var y = 0; y < info.PixelHeight; ++y)
                {
                    var row = (uint*)(src + y * stride);
                    var old = (uint*)(prev + y * stride);
                    var left = 0;
                    while (left < info.PixelWidth && row[left] == old[left]) ++left;
                    if (left == info.PixelWidth) continue;
                    var right = info.PixelWidth;
                    while (row[right - 1] == old[right - 1]) --right;
                    gl.SubImage(0x0de1, 0, left, y, right - left, 1, 0x1908, 0x1401, row + left);
                }
            }
            gl.CheckGl();
        }
        _stride = stride;
        _backdrop = pixels;
    }

    private void DrawBackdrop(RenderSurfaceInfo info)
    {
        if (_backdrop != null)
            TreeQuad(_textures[BackdropId], new Rect(info.LogicalSize), DrawingTransform.Identity, 1, info);
    }

    private void Swap()
    {
        var gl = _gl!;
        gl.CheckGl();
        // X11 discards a swap on an unmapped window. Finish drawing before mapping.
        if (_window is X11CompositionWindow { IsMapped: false } x11)
        {
            gl.Finish();
            gl.CheckGl();
            x11.MapForSwap();
        }
        gl.CheckEgl(gl.SwapBuffers(_display, _surface));
    }

    internal void Withdraw()
    {
        // The server clips the parent's drawing at child boundaries. Leave the last
        // full picture in place until GTK repaints the newly exposed region.
        _gl!.Finish();
        ((X11CompositionWindow)_window).Withdraw();
        Remove(BackdropId);
        _backdrop = null;
    }
}
