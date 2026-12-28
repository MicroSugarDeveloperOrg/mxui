using System.Collections.Concurrent;

using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="FontDescriptor"/> → GDI <see cref="System.Drawing.Font"/> 的换算与缓存，
/// 供 <see cref="TextBlockHandler"/>（画）与 <see cref="TextMeasurer"/>（量）共用 ——
/// 两边消费同一份字体，"画出来的"和"量出来的"才不会分家。
///
/// <para>
/// <b>字号换算</b>：Core 的字号是<b>逻辑像素</b>，GDI 的 Font 收<b>磅（point）</b>。
/// 像素高 ≈ 磅数 × DPI / 72，要让它等于逻辑值 × DPI / 96，磅数就是
/// 逻辑值 × 72 / 96 —— 这个换算与显示器 DPI <b>无关</b>（磅是相对单位，
/// GDI 在哪个 DPI 的 DC 上画都会按比例放大），所以一份 Font 到处可用。
/// </para>
///
/// <para>
/// <b>缓存不过期</b>：键是值语义的 <see cref="FontDescriptor"/>（应用的字体集合通常
/// 就几种），进程生命周期内复用。GDI 句柄有限额，但"换一种字体"在真实应用里是
/// 低频事件，不值得为它做逐出 —— 若将来出现海量描述符的场景（如富文本），
/// 这里要换成带容量上限的缓存，同时给 Font 补 Dispose。
/// </para>
///
/// <para>
/// <b>默认实例 ≠ 缓存的字体</b>：<see cref="FromDescriptor"/> 对
/// 未配置应用默认字族的<b>默认实例</b>（14 号、常规、正体）或显式 System 返回 <c>null</c>，含义是
/// <b>"不干预"</b> —— 调用方（handler）不写 <c>Font</c>，保留
/// <see cref="System.Windows.Forms.Control.DefaultFont"/> 的主题观感。
/// 这与 Foreground 的 <c>null</c> 同一个立场：不写平台属性就是原生外观。
/// 注意默认实例的"平台默认"是 <b>8.25pt 的系统字体</b>，不等于 14 逻辑像素 ——
/// 使用者要明确的 14px 就显式设 <see cref="ITextBlock.TextStyle"/>。
/// </para>
/// </summary>
internal static class GdiFonts
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FontRegistry, ConcurrentDictionary<FontDescriptor, System.Drawing.Font?>> Caches = new();

    /// <summary>
    /// 按描述符取 GDI 字体。返回 <c>null</c> 表示"默认实例 = 不干预"（见类型注释）；
    /// 其余描述符返回缓存的共享 <see cref="System.Drawing.Font"/>（<b>不要 Dispose 它</b>）。
    /// </summary>
    public static System.Drawing.Font? FromDescriptor(FontDescriptor descriptor)
    {
        if (FontFamilyResolver.UsesNativeDefault(descriptor)) return null;

        return Caches.GetValue(FontRegistry.Current, static _ => new()).GetOrAdd(descriptor, static d =>
        {
            return WinFormsFonts.Create(d, System.Drawing.GraphicsUnit.Point);
        });
    }
}
