using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

internal static class DrawingTextSelectionHandlePainting
{
    internal static void Draw(IDrawingContext context, IDrawingTextSelectionHandlePresenter? presenter,
        Rect bounds, Point anchor, Brush brush, bool start, Func<bool> valid)
    {
        using var frame = new Frame(bounds, anchor, brush, start, valid);
        using var state = context.Save();
        context.ClipRectangle(bounds);
        if (frame.IsActive) (presenter ?? DrawingTextSelectionHandlePresenter.Default).Draw(context, frame);
    }
    private sealed class Frame(Rect bounds, Point anchor, Brush brush, bool start, Func<bool> valid) : IDrawingTextSelectionHandleFrame, IDisposable
    {
        private Func<bool>? _valid = valid;
        public bool IsActive => _valid?.Invoke() == true;
        private void Check() { if (!IsActive) throw new ObjectDisposedException(nameof(IDrawingTextSelectionHandleFrame)); }
        public Rect Bounds { get { Check(); return bounds; } }
        public Point CaretAnchor { get { Check(); return anchor; } }
        public Brush Brush { get { Check(); return brush; } }
        public bool IsStartHandle { get { Check(); return start; } }
        public void Dispose() => _valid = null;
    }
}
