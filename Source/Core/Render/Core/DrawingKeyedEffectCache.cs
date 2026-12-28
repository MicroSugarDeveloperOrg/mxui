using System.Runtime.CompilerServices;
using System.Diagnostics;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// 元素纪元键控的栅格效果结果缓存 —— 与 <c>DrawingRasterEffectCache</c>
/// （按像素内容哈希键控）并存的无键冲突路线：键是 <see cref="EffectLayerKey"/>
/// （元素引用 + 纪元）+ 效果参数 + 层尺寸，由 DamageTracker 的失效提升路径保证
/// "纪元未变 ⇒ 子树像素未变"。命中时调用方可以<b>整段跳过</b>层回读、像素哈希与
/// CPU 滤波，直接用上次滤波结果的位图合成 —— 这是内容哈希路线在状态驱动的重绘里
/// 结构性做不到的事。
///
/// <para>
/// 元素条目挂在  <c>ConditionalWeakTable</c> 上，随元素一起被回收；替换
/// 旧纪元条目与整体清空时通过 <see cref="DrawingKeyedEffectCache.DisposeNative"/>
/// 回收调用方注册的原生位图。参数全同的条目按纪元覆盖（旧纪元永远作废），
/// 每元素最多 4 条（容纳一条效果链里种类/参数不同的多个栅格效果）。
/// </para>
/// </summary>
public sealed class DrawingKeyedEffectCache
{
    /// <summary>One cached filtered result: managed image + native representation + full key.</summary>
    public sealed class Entry
    {
        public required uint Generation;
        public required uint Epoch;
        public int Slot;
        public object? Context;
        public required int Kind;
        public required long SigmaBits;
        public required int OffsetX;
        public required int OffsetY;
        public required Color Color;
        public required int LayerWidth;
        public required int LayerHeight;
        public required DrawingRasterEffectResult Result;
        public object? Native;
        public long Bytes;

        /// <summary>
        /// 释放原生表示并清空引用 —— 幂等。清空引用是关键：<see cref="DrawingKeyedEffectCache"/>
        /// 用世代号作废条目，而世代号检查只发生在 <c>TryGet</c>；驱逐路径不看世代号，
        /// 若这里只释放不清空，同一个 native 会被 <c>_disposeNative</c> 调用两次（double free）。
        /// </summary>
        internal void Release(Action<object> disposeNative)
        {
            var native = Native;
            if (native is null) return;
            Native = null;
            disposeNative(native);
        }
    }

    private readonly ConditionalWeakTable<object, List<Entry>> _entries = new();
    private readonly HashSet<List<Entry>> _lists;
    private readonly Action<object> _disposeNative;
    private long _bytes;
    private readonly long _capacityBytes;
    // CWT 无法枚举/清空 —— Clear 用世代号整体作废：旧条目留在表里等元素回收，
    // 但永远匹配不到新世代，实际内存随元素死亡释放。
    private uint _generation;

    public DrawingKeyedEffectCache(Action<object> disposeNative, long capacityBytes = 16L * 1024 * 1024)
    {
        _disposeNative = disposeNative ?? throw new ArgumentNullException(nameof(disposeNative));
        if (capacityBytes <= 0) throw new ArgumentOutOfRangeException(nameof(capacityBytes));
        _capacityBytes = capacityBytes;
        // 成员判定必须按引用：List<Entry> 不重写 Equals/GetHashCode，但契约依赖
        // "同一元素 ⇒ 同一 List 实例"，用默认比较会把内容相等的不同 List 混为一个。
        _lists = new HashSet<List<Entry>>(ListIdentityComparer.Instance);
    }

    /// <summary>Reference identity for the per-element entry lists.</summary>
    private sealed class ListIdentityComparer : IEqualityComparer<List<Entry>>
    {
        public static readonly ListIdentityComparer Instance = new();
        public bool Equals(List<Entry>? x, List<Entry>? y) => ReferenceEquals(x, y);
        public int GetHashCode(List<Entry> obj) => RuntimeHelpers.GetHashCode(obj);
    }

    public long KeyedHits { get; private set; }
    public long KeyedMisses { get; private set; }
    public long Bytes => _bytes;

    /// <summary>
    /// 纪元与全部效果参数、层尺寸都匹配时返回缓存的滤波结果。调用方随后必须跳过
    /// 快照与滤波，直接用 <see cref="Entry.Result"/>（含裁剪偏移）合成。
    /// </summary>
    public bool TryGet(EffectLayerKey key, int kind, double sigma, int offsetX, int offsetY,
        Color color, int layerWidth, int layerHeight, out Entry entry)
        =>TryGet(key,kind,sigma,offsetX,offsetY,color,layerWidth,layerHeight,null,out entry);
    public bool TryGet(EffectLayerKey key, int kind, double sigma, int offsetX, int offsetY,
        Color color, int layerWidth, int layerHeight,object? context, out Entry entry)
    {
        entry = null!;
        if (!key.HasElement) return false;
        if (!_entries.TryGetValue(key.Element!, out var list)) return false;
        var sigmaBits = BitConverter.DoubleToInt64Bits(sigma);
        for (var i = 0; i < list.Count; i++)
        {
            var candidate = list[i];
            if (candidate.Generation != _generation ||
                candidate.Epoch != key.Epoch || candidate.Slot!=key.Slot || !Equals(candidate.Context,context) || candidate.Kind != kind ||
                candidate.SigmaBits != sigmaBits || candidate.OffsetX != offsetX ||
                candidate.OffsetY != offsetY || candidate.Color != color ||
                candidate.LayerWidth != layerWidth || candidate.LayerHeight != layerHeight) continue;
            KeyedHits++;
            entry = candidate;
            return true;
        }
        KeyedMisses++;
        return false;
    }

    /// <summary>
    /// 存入一次新的滤波结果。同参数旧纪元条目被替换（原生位图随即回收）；
    /// 超预算时整体清空 —— 键控缓存是纯优化，清空的代价只是回到回读 + 滤波。
    /// </summary>
    public void Store(EffectLayerKey key, int kind, double sigma, int offsetX, int offsetY,
        Color color, int layerWidth, int layerHeight, DrawingRasterEffectResult result, object native)
        =>Store(key,kind,sigma,offsetX,offsetY,color,layerWidth,layerHeight,result,native,null);
    public void Store(EffectLayerKey key, int kind, double sigma, int offsetX, int offsetY,
        Color color, int layerWidth, int layerHeight, DrawingRasterEffectResult result, object native,object? context)
    {
        if (!key.HasElement) throw new ArgumentException("Keyed storage requires an element key.", nameof(key));
        var list = ListFor(key.Element!);
        var bytes = checked((long)result.Image.PixelWidth * result.Image.PixelHeight * 4);
        var sigmaBits = BitConverter.DoubleToInt64Bits(sigma);

        for (var i = list.Count - 1; i >= 0; i--)
        {
            var candidate = list[i];
            // 上一世代的条目（Clear 之前的残留）已被 Clear 释放过 —— 跳过，
            // 否则会对同一个 native 二次释放。Release 本身幂等，这里是第二道防线。
            if (candidate.Generation != _generation) { list.RemoveAt(i); continue; }
            var sameParams = candidate.Slot==key.Slot&&Equals(candidate.Context,context)&&candidate.Kind == kind && candidate.SigmaBits == sigmaBits &&
                candidate.OffsetX == offsetX && candidate.OffsetY == offsetY &&
                candidate.Color == color && candidate.LayerWidth == layerWidth &&
                candidate.LayerHeight == layerHeight;
            if (sameParams || candidate.Epoch != key.Epoch && list.Count >= 4)
            {
                candidate.Release(_disposeNative);
                _bytes -= candidate.Bytes;
                list.RemoveAt(i);
            }
        }

        // 预算检查必须在追加之前：超预算时整体清空只清"上一代"条目，
        // 否则本次刚追加的条目也会被释放，而调用方紧接着就要用它合成（use-after-free）。
        if (_bytes + bytes > _capacityBytes) Clear();

        list.Add(new Entry
        {
            Generation = _generation,
            Epoch = key.Epoch, Slot=key.Slot,Context=context,Kind = kind, SigmaBits = sigmaBits,
            OffsetX = offsetX, OffsetY = offsetY, Color = color,
            LayerWidth = layerWidth, LayerHeight = layerHeight,
            Result = result, Native = native, Bytes = bytes,
        });
        _bytes += bytes;
    }

    /// <summary>
    /// 取该元素的条目 List，并保证它仍在 <c>_lists</c> 里。
    ///
    /// <para>
    /// <c>_entries</c> 是 CWT，<see cref="Clear"/> 无法移除它的映射；而 List 只在创建时
    /// 登记进 <c>_lists</c>。所以一次 <c>Clear</c> 之后，该元素的 List 会留在 CWT 里
    /// 却已被移出 <c>_lists</c>，此后追加的条目就成了孤儿（<c>Clear</c> 遍历不到、
    /// 预算也统计不到）。这里补一次登记，让状态自愈。
    /// </para>
    /// </summary>
    private List<Entry> ListFor(object element)
    {
        if (!_entries.TryGetValue(element, out var list))
        {
            list = new List<Entry>(2);
            _entries.Add(element, list);
        }
        if (!_lists.Contains(list)) _lists.Add(list);
        return list;
    }

    /// <summary>Dispose one native representation previously stored by the platform session.</summary>
    public void DisposeNative(object native) => _disposeNative(native);

    /// <summary>
    /// 整体作废所有条目并回收其原生位图。
    ///
    /// <para>
    /// 必须<b>就地清空每个 List</b>，不能只清 <c>_lists</c>：<c>_entries</c> 是
    /// <c>ConditionalWeakTable</c>，无法枚举/移除，element → List 的映射会留下来。
    /// 若 List 被移出 <c>_lists</c> 而映射还在，它就成了孤儿：<c>Clear</c> 再也遍历不到，
    /// 后续追加进去的条目既不会被回收，预算也统计不到。
    /// （<see cref="ListFor"/> 会在下一次 Store 时把这种 List 重新登记回来。）
    /// </para>
    /// </summary>
    public void Clear()
    {
        _generation++;
        foreach (var list in _lists)
        {
            foreach (var entry in list) entry.Release(_disposeNative);
            list.Clear();
        }
        _lists.Clear();
        _bytes = 0;
    }
}
