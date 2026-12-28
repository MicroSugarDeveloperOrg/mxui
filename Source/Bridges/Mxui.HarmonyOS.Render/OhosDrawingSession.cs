using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>
/// Injectable OH_Drawing canvas operations enabling offline verification of save/restore
/// balance, clip operations, transforms, and fill/stroke state hygiene.
/// </summary>
internal interface IOhosDrawingCanvasOps
{
    void Clear(uint argb);
    void Save();
    void Restore();
    void Translate(float dx, float dy);
    void Scale(float sx, float sy);
    void ClipRect(Rect rect, bool antiAlias);
    void FillRect(Rect rect, uint argb);
    void StrokeRect(Rect rect, uint argb, float width);
}

internal sealed class NativeOhosDrawingCanvasOps(nint canvas) : IOhosDrawingCanvasOps
{
    private const int ClipOpIntersect = 1;

    public void Clear(uint argb) => Abi.OH_Drawing_CanvasClear(canvas, argb);
    public void Save() => Abi.OH_Drawing_CanvasSave(canvas);
    public void Restore() => Abi.OH_Drawing_CanvasRestore(canvas);
    public void Translate(float dx, float dy) => Abi.OH_Drawing_CanvasTranslate(canvas, dx, dy);
    public void Scale(float sx, float sy) => Abi.OH_Drawing_CanvasScale(canvas, sx, sy);

    public void ClipRect(Rect rect, bool antiAlias)
    {
        nint r = Abi.OH_Drawing_RectCreate((float)rect.X, (float)rect.Y, (float)(rect.X + rect.Width), (float)(rect.Y + rect.Height));
        if (r == 0) return;
        try { Abi.OH_Drawing_CanvasClipRect(canvas, r, ClipOpIntersect, antiAlias ? (byte)1 : (byte)0); }
        finally { Abi.OH_Drawing_RectDestroy(r); }
    }

    public void FillRect(Rect rect, uint argb)
    {
        nint r = Abi.OH_Drawing_RectCreate((float)rect.X, (float)rect.Y, (float)(rect.X + rect.Width), (float)(rect.Y + rect.Height));
        nint brush = Abi.OH_Drawing_BrushCreate();
        if (r == 0 || brush == 0)
        {
            if (brush != 0) Abi.OH_Drawing_BrushDestroy(brush);
            if (r != 0) Abi.OH_Drawing_RectDestroy(r);
            return;
        }
        try
        {
            Abi.OH_Drawing_BrushSetColor(brush, argb);
            Abi.OH_Drawing_CanvasAttachBrush(canvas, brush);
            try { Abi.OH_Drawing_CanvasDrawRect(canvas, r); }
            finally { Abi.OH_Drawing_CanvasDetachBrush(canvas); }
        }
        finally
        {
            Abi.OH_Drawing_BrushDestroy(brush);
            Abi.OH_Drawing_RectDestroy(r);
        }
    }

    public void StrokeRect(Rect rect, uint argb, float width)
    {
        nint r = Abi.OH_Drawing_RectCreate((float)rect.X, (float)rect.Y, (float)(rect.X + rect.Width), (float)(rect.Y + rect.Height));
        nint pen = Abi.OH_Drawing_PenCreate();
        if (r == 0 || pen == 0)
        {
            if (pen != 0) Abi.OH_Drawing_PenDestroy(pen);
            if (r != 0) Abi.OH_Drawing_RectDestroy(r);
            return;
        }
        try
        {
            Abi.OH_Drawing_PenSetColor(pen, argb);
            Abi.OH_Drawing_PenSetWidth(pen, width);
            Abi.OH_Drawing_CanvasAttachPen(canvas, pen);
            try { Abi.OH_Drawing_CanvasDrawRect(canvas, r); }
            finally { Abi.OH_Drawing_CanvasDetachPen(canvas); }
        }
        finally
        {
            Abi.OH_Drawing_PenDestroy(pen);
            Abi.OH_Drawing_RectDestroy(r);
        }
    }
}

/// <summary>
/// HarmonyOS OH_Drawing 2D Software drawing session helper.
/// Guarantees balanced Save/Restore on Dispose so leaked states never corrupt later frames.
/// </summary>
internal sealed class OhosDrawingSession : IDisposable
{
    private readonly IOhosDrawingCanvasOps _ops;
    private int _saveDepth;
    private bool _disposed;

    public OhosDrawingSession(nint nativeCanvas)
        : this(new NativeOhosDrawingCanvasOps(nativeCanvas))
    {
        if (nativeCanvas == 0)
            throw new ArgumentException("OH_Drawing_Canvas handle cannot be zero.", nameof(nativeCanvas));
    }

    internal OhosDrawingSession(IOhosDrawingCanvasOps ops)
    {
        _ops = ops ?? throw new ArgumentNullException(nameof(ops));
    }

    public int SaveDepth => _saveDepth;

    public void Clear(Color color)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _ops.Clear(ToArgb(color));
    }

    public IDisposable PushState()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _ops.Save();
        _saveDepth++;
        return new StateScope(this);
    }

    public void Translate(double dx, double dy)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _ops.Translate((float)dx, (float)dy);
    }

    public void Scale(double sx, double sy)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _ops.Scale((float)sx, (float)sy);
    }

    public void ClipRect(Rect rect, bool antiAlias = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _ops.ClipRect(rect, antiAlias);
    }

    public void FillRect(Rect rect, Color color)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _ops.FillRect(rect, ToArgb(color));
    }

    public void StrokeRect(Rect rect, Color color, double strokeWidth)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (strokeWidth <= 0) return;
        _ops.StrokeRect(rect, ToArgb(color), (float)strokeWidth);
    }

    private void PopState()
    {
        if (_saveDepth <= 0) return;
        _saveDepth--;
        _ops.Restore();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        while (_saveDepth > 0)
            PopState();
    }

    private static uint ToArgb(Color c)
        => ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

    private sealed class StateScope(OhosDrawingSession owner) : IDisposable
    {
        private OhosDrawingSession? _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.PopState();
    }
}
