using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

// Per surface. Only inactive, exact-sized bitmaps are retained. A fresh canvas and clear
// on every borrow prevent clips, transforms or pixels leaking across nested layers.
internal sealed class OhosShadowPool
{
    private const long MaxPixels = 1024 * 1024;
    private readonly Action<nint> _release;
    private readonly (nint Bitmap, int Width, int Height)[] _slots = new (nint, int, int)[4];
    private long _pixels;
    private int _count;

    internal OhosShadowPool(Action<nint>? release = null) => _release = release ?? Abi.OH_Drawing_BitmapDestroy;

    internal nint Take(int width, int height)
    {
        for (int i = _count - 1; i >= 0; --i)
        {
            var slot = _slots[i];
            if (slot.Width != width || slot.Height != height) continue;
            Remove(i);
            return slot.Bitmap;
        }
        return 0;
    }

    internal void Return(nint bitmap, int width, int height)
    {
        long pixels = (long)width * height;
        if (pixels > MaxPixels) { _release(bitmap); return; }
        while (_count == _slots.Length || _pixels + pixels > MaxPixels) Evict();
        _slots[_count++] = (bitmap, width, height);
        _pixels += pixels;
    }

    private void Remove(int index)
    {
        _pixels -= (long)_slots[index].Width * _slots[index].Height;
        --_count;
        for (int i = index; i < _count; ++i) _slots[i] = _slots[i + 1];
        _slots[_count] = default;
    }

    private void Evict()
    {
        var bitmap = _slots[0].Bitmap;
        Remove(0);
        _release(bitmap);
    }

    internal void Clear()
    {
        while (_count > 0) Evict();
    }
}
