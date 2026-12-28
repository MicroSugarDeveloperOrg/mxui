namespace MicroSugar.Mxui.Rendering;

using MicroSugar.Mxui.DrawControls;

/// <summary>
/// 元素纪元键 —— 栅格效果缓存的复用凭据。
///
/// <para>
/// <b>为什么需要它</b>：既有的 <c>DrawingRasterEffectCache</c>按"快照像素内容
/// 哈希"键控，命中也要先做全像素回读 + O(字节) 哈希 + 逐字节比较，而按下态一变像素
/// 必变导致必失效 —— 缓存从未真正省过事。纪元键把"内容是否变了"这一知识交给
/// Core（失效提升路径天然知道哪个效果子树变了），session 侧据此在<b>回读之前</b>
/// 决定跳过快照 + 滤波 + 上传。
/// </para>
///
/// <para>
/// <see cref="Element"/> 为 null 表示本次 push 未携带键（元素非 DrawingElement 或
/// 后端不支持），session 走无键回退路径。同一元素链条里的效果还以
/// <see cref="Slot"/> 区分：参数相同的嵌套效果可能处理不同的中间图像。
/// </para>
/// </summary>
public readonly struct EffectLayerKey
{
    public IDrawingElement? Element { get; }
    public uint Epoch { get; }
    public int Slot { get; }
    // Independent of a caller-supplied cache epoch: used to reject a recording retired during its paint walk.
    internal uint OwnerEpoch { get; }

    public EffectLayerKey(IDrawingElement element, uint epoch) : this(element, epoch, 0) { }
    public EffectLayerKey(IDrawingElement element, uint epoch, int slot)
    {
        Element = element;
        Epoch = epoch;
        Slot = slot;
        OwnerEpoch = (element as IDrawingRenderRevision)?.EffectEpoch ?? 0;
    }

    public bool HasElement => Element is not null;
}
