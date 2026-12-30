namespace MicroSugar.Mxui.DrawControls;

/// <summary>A sparse row or column axis. Hidden items have zero extent but retain their configured size.</summary>
public sealed class DrawingAxisLayout
{
    // AVL tree of exceptions. Absolute positions come from the default run plus
    // the size corrections in preceding subtrees. Visibility is a second rank.
    private sealed class Node(int index, double size, bool hidden)
    {
        internal int Index = index, Height = 1, HiddenCount;
        internal double Size = size, Delta;
        internal bool Hidden = hidden;
        internal Node? Left, Right;
        internal double Extent => Hidden ? 0 : Size;
    }

    private readonly double _default;
    private Node? _root;

    /// <summary>Creates an axis with a positive, finite default size.</summary>
    public DrawingAxisLayout(int count, double defaultSize)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (!(defaultSize > 0) || double.IsInfinity(defaultSize)) throw new ArgumentOutOfRangeException(nameof(defaultSize));
        Count = count;
        _default = defaultSize;
    }

    /// <summary>Number of items including hidden ones.</summary>
    public int Count { get; private set; }
    /// <summary>Sum of visible extents.</summary>
    public double TotalSize => Count * _default + Delta(_root);
    /// <summary>Raised once after each effective change.</summary>
    public event EventHandler? Changed;

    private static double Delta(Node? n) => n?.Delta ?? 0;
    private static int Hidden(Node? n) => n?.HiddenCount ?? 0;
    private static int Height(Node? n) => n?.Height ?? 0;

    private Node Update(Node n)
    {
        n.Height = 1 + Math.Max(Height(n.Left), Height(n.Right));
        n.Delta = Delta(n.Left) + (n.Extent - _default) + Delta(n.Right);
        n.HiddenCount = Hidden(n.Left) + (n.Hidden ? 1 : 0) + Hidden(n.Right);
        return n;
    }

    private Node RotateLeft(Node n)
    {
        var next = n.Right!;
        n.Right = next.Left;
        next.Left = Update(n);
        return Update(next);
    }

    private Node RotateRight(Node n)
    {
        var next = n.Left!;
        n.Left = next.Right;
        next.Right = Update(n);
        return Update(next);
    }

    private Node Balance(Node n)
    {
        if (Height(n.Left) > Height(n.Right) + 1)
        {
            if (Height(n.Left!.Right) > Height(n.Left.Left)) n.Left = RotateLeft(n.Left);
            return RotateRight(n);
        }
        if (Height(n.Right) > Height(n.Left) + 1)
        {
            if (Height(n.Right!.Left) > Height(n.Right.Right)) n.Right = RotateRight(n.Right);
            return RotateLeft(n);
        }
        return Update(n);
    }

    private Node? Put(Node? n, int index, double size, bool hidden)
    {
        bool remove = !hidden && size == _default;
        if (n is null) return remove ? null : Update(new Node(index, size, hidden));
        if (index < n.Index) n.Left = Put(n.Left, index, size, hidden);
        else if (index > n.Index) n.Right = Put(n.Right, index, size, hidden);
        else if (remove)
        {
            if (n.Left is null) return n.Right;
            if (n.Right is null) return n.Left;
            var next = n.Right;
            while (next.Left is not null) next = next.Left;
            n.Index = next.Index;
            n.Size = next.Size;
            n.Hidden = next.Hidden;
            n.Right = Put(n.Right, next.Index, _default, false);
        }
        else { n.Size = size; n.Hidden = hidden; }
        return Balance(n);
    }

    private Node? Find(int index)
    {
        if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        var n = _root;
        while (n is not null && n.Index != index) n = index < n.Index ? n.Left : n.Right;
        return n;
    }

    /// <summary>Returns zero for a hidden item.</summary>
    public double GetSize(int index) => Find(index)?.Extent ?? _default;
    /// <summary>Whether this item is excluded from layout.</summary>
    public bool IsHidden(int index) => Find(index)?.Hidden ?? false;

    /// <summary>Sets a finite size. Zero hides the item without discarding its configured size.
    /// Positive sizes update the stored size without changing visibility.</summary>
    public void SetSize(int index, double size)
    {
        if (!(size >= 0) || double.IsInfinity(size)) throw new ArgumentOutOfRangeException(nameof(size));
        if (size == 0) { SetHidden(index, true); return; }
        var n = Find(index);
        if (size == (n?.Size ?? _default)) return;
        _root = Put(_root, index, size, n?.Hidden ?? false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Restores the default size without changing visibility.</summary>
    public void ResetSize(int index) => SetSize(index, _default);

    /// <summary>Hides or reveals an item without losing the stored size.</summary>
    public void SetHidden(int index, bool hidden)
    {
        var n = Find(index);
        if ((n?.Hidden ?? false) == hidden) return;
        _root = Put(_root, index, n?.Size ?? _default, hidden);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Returns the start offset. Count denotes the end.</summary>
    public double GetOffset(int index)
    {
        if ((uint)index > (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        return Prefix(index, false);
    }

    private double Prefix(int index, bool rank)
    {
        double correction = 0;
        for (var n = _root; n is not null;)
        {
            if (index <= n.Index) n = n.Left;
            else
            {
                correction += rank ? -Hidden(n.Left) - (n.Hidden ? 1 : 0) : Delta(n.Left) + (n.Extent - _default);
                n = n.Right;
            }
        }
        return index * (rank ? 1 : _default) + correction;
    }

    /// <summary>Sum of the requested item sizes, ignoring hidden items.</summary>
    public double GetSpan(int index, int count)
    {
        ValidateRange(index, count);
        return GetOffset(index + count) - GetOffset(index);
    }

    /// <summary>Uses half-open intervals. Returns -1 outside the axis or for a non-finite offset.</summary>
    public int IndexAt(double offset) => offset >= 0 && offset < TotalSize ? Locate(offset, false, false) : -1;

    // An exclusive end belongs to the preceding interval, even across hidden runs.
    internal int Before(double end) => end > 0 && TotalSize > 0 ? Locate(Math.Min(end, TotalSize), false, true) : -1;

    private int Locate(double offset, bool rank, bool before)
    {
        double unit = rank ? 1 : _default;
        double correction = 0;
        int lo = 0, hi = Count;
        for (var n = _root; n is not null;)
        {
            double prior = correction + (rank ? -Hidden(n.Left) : Delta(n.Left));
            var start = n.Index * unit + prior;
            var size = rank ? (n.Hidden ? 0 : 1) : n.Extent;
            if (before ? offset <= start : offset < start)
            {
                hi = n.Index;
                n = n.Left;
            }
            else if (before ? offset > start + size : offset >= start + size)
            {
                lo = n.Index + 1;
                correction = prior + (size - unit);
                n = n.Right;
            }
            else return n.Index;
        }
        if (lo >= hi) return -1;
        var position = (offset - correction) / unit;
        var index = (int)(before ? Math.Ceiling(position) - 1 : Math.Floor(position));
        return Math.Min(hi - 1, Math.Max(lo, index));
    }

    /// <summary>Moves by a signed nonzero number of visible items. Returns -1 past either end.</summary>
    public int NextVisible(int index, int step)
    {
        if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (step == 0) throw new ArgumentOutOfRangeException(nameof(step));
        double rank = step > 0 ? Prefix(index + 1, true) + step - 1 : Prefix(index, true) + step;
        return rank >= 0 && rank < Count - Hidden(_root) ? Locate(rank, true, false) : -1;
    }

    /// <summary>Inserts default items before index. Count appends.</summary>
    public void Insert(int index, int count)
    {
        ValidateRange(index, 0);
        if (count < 0 || count > int.MaxValue - Count) throw new ArgumentOutOfRangeException(nameof(count));
        if (count != 0) Shift(index, 0, count);
    }

    /// <summary>Removes items and their size and visibility overrides.</summary>
    public void Remove(int index, int count)
    {
        ValidateRange(index, count);
        if (count != 0) Shift(index, count, -count);
    }

    private void ValidateRange(int index, int count)
    {
        if ((uint)index > (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        if ((uint)count > (uint)(Count - index)) throw new ArgumentOutOfRangeException(nameof(count));
    }

    private void Shift(int index, int removed, int change)
    {
        // Structural operations visit exceptions, never the intervening default items.
        Node? root = null;
        void Copy(Node? node)
        {
            if (node is null) return;
            Copy(node.Left);
            if (node.Index < index || node.Index >= index + removed)
                root = Put(root, node.Index < index ? node.Index : node.Index + change, node.Size, node.Hidden);
            Copy(node.Right);
        }
        Copy(_root);
        _root = root;
        Count += change;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
