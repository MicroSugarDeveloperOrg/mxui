using System;

namespace MicroSugar.Mxui.Data;

/// <summary>
/// SetValue 时的行为标志位。
/// </summary>
[Flags]
public enum SetValueFlags
{
    None = 0,
    /// <summary>执行 CoerceValue 回调。</summary>
    Coerce = 1 << 0,
    /// <summary>触发 PropertyChanging 通知。</summary>
    RaiseChanging = 1 << 1,
    /// <summary>触发 PropertyChanged 通知。</summary>
    RaiseChanged = 1 << 2,
    /// <summary>触发 Handler?.UpdateValue（仅 MxObject）。</summary>
    UpdateHandler = 1 << 3,
    /// <summary>默认行为：Coerce + RaiseChanging + RaiseChanged + UpdateHandler。</summary>
    Default = Coerce | RaiseChanging | RaiseChanged | UpdateHandler,
    /// <summary>静默：不触发任何回调或 Handler 更新。</summary>
    Silent = None,
    /// <summary>来自绑定。仍需更新 Handler，以便把 ViewModel 的变更同步到原生控件。</summary>
    FromBinding = 1 << 4,

    /// <summary>
    /// 本次写入<b>持有该属性自己的 <see cref="BindablePropertyKey"/></b>，因此允许写只读依赖属性。
    ///
    /// <para>
    /// <b>为什么必须单独有一个标志，而不是看调用的是哪个重载</b>：
    /// <see cref="BindableObject.GetSetValue"/> 是所有写入路径的唯一收口，它只看得到 <c>flags</c>，
    /// 看不到"我是从 <c>SetValue(BindablePropertyKey, …)</c> 还是
    /// <c>SetValue(BindableProperty, …)</c> 进来的"。
    /// 而两条路传的都是 <see cref="Default"/>，所以这里必须有一个能区分它们的位。
    /// </para>
    ///
    /// <para>
    /// <b>这个位曾经缺席，代价是"只读依赖属性"整个能力不可用</b>（2026-09 修复）：
    /// 当时的判断写成 <c>(flags &amp; UpdateHandler) != 0</c>，而 <see cref="Default"/>
    /// 本身就含 <c>UpdateHandler</c> —— 于是 Key 路径与非 Key 路径一起被判成"没有 Key"，
    /// <c>SetValue(key, value)</c> 必抛。之所以一直没被发现，是因为在此之前
    /// 全库没有一处用过 <c>BindableProperty.CreateReadOnly</c>（WebView 是第一个使用者）。
    /// </para>
    ///
    /// <para>
    /// <b>它不参与 <see cref="Default"/></b>：默认值必须保持"非 Key 路径"的语义，
    /// 否则这个保护就白设了。
    /// </para>
    /// </summary>
    FromKey = 1 << 5,
}
