namespace MicroSugar.Mxui.DrawControls;

/// <summary>A contiguous, half-open source-index range; not a container ownership transfer.</summary>
public readonly struct DrawingItemRange
{
    public int Start { get; }
    public int Count { get; }
    public DrawingItemRange(int start, int count)
    {
        if (start < 0) throw new ArgumentOutOfRangeException(nameof(start));
        if (count < 0 || (long)start + count > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(count));
        Start = start; Count = count;
    }
}
