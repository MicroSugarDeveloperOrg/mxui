using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

// Each queue slot must repair every change since that particular buffer was last submitted.
// A missed/aborted frame, replacement or unknown slot starts with a full repaint.
internal sealed class OhosBufferDamage
{
    private struct Slot
    {
        internal uint Sequence;
        internal Rect Pending;
    }

    private readonly Slot[] _slots = new Slot[8];
    private int _count;

    internal Rect? PixelRepair { get; private set; }

    internal void Clear()
    {
        PixelRepair = null;
        _count = 0;
    }

    internal Rect? Acquire(uint sequence, Rect? damage, RenderSurfaceInfo info)
    {
        PixelRepair = null;
        if (damage is not { } area || area.IsEmpty || !double.IsFinite(area.Left + area.Right + area.Top + area.Bottom))
        {
            Clear();
        }
        else
        {
            // Clip before merging, so off-screen changes cannot expand a later repair
            // across the whole surface. Align each change exactly once.
            area = RenderDamageRegion.AlignToDevicePixels(area, info);
            int current = -1;
            for (int i = 0; i < _count; i++)
            {
                ref var slot = ref _slots[i];
                if (!area.IsEmpty)
                    slot.Pending = slot.Pending.IsEmpty ? area : RenderDamageRegion.Union(slot.Pending, area);
                if (slot.Sequence == sequence) current = i;
            }
            if (current >= 0)
            {
                var combined = _slots[current].Pending;
                _slots[current].Pending = default;
                if (combined.IsEmpty) return null;
                double width = Math.Round(combined.Width * info.ScaleX);
                double height = Math.Round(combined.Height * info.ScaleY);
                if (width >= info.PixelWidth && height >= info.PixelHeight) return null;
                PixelRepair = new Rect(Math.Round(combined.Left * info.ScaleX),
                    Math.Round(combined.Top * info.ScaleY), width, height);
                return combined;
            }
        }
        if (_count == _slots.Length) Clear();
        _slots[_count++] = new Slot { Sequence = sequence };
        return null;
    }
}
