using System.Collections.Generic;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Css;

/// <summary>
/// 把 <see cref="Brush"/> 翻译成 CSS 的<b>属性值</b>（不含选择器、不含花括号）。
///
/// <para>
/// <b>这不是一个普通文件，它是一份"共享源码"</b>：本文件<b>不属于任何工程</b>，
/// 而是通过 <c>&lt;Compile Include="..\..\Shared\CssGradientText.cs" /&gt;</c>
/// 链接进 <c>Mxui.GTK</c> / <c>Mxui.GTK4</c> / <c>Mxui.Wasm</c> 三个桥，
/// 在各自的程序集里各编译出一份 <c>internal</c> 副本。
/// </para>
///
/// <para>
/// <b>为什么要共享</b>：三个桥的这段逻辑原本是逐字节相同的三份拷贝。
/// 窗口级渐变落地后，每个桥的 <c>WindowHandler</c> 也要用同一段逻辑 ——
/// 不收口就会变成六份。而"八个平台画出同一个结果"是这套设计的第一优先，
/// 六份拷贝里只要有一份改动不同步，这条优先就破了。
/// </para>
///
/// <para>
/// <b>为什么不放进 Core</b>：Core 不该知道 CSS 的字符串长相。
/// CSS 是这三个桥共同选择的渲染后端，不是框架的概念。
/// 走链接共享可以让"实现只有一处"和"公开 API 面不扩大"同时成立。
/// </para>
///
/// <para>
/// <b>⚠️ 本文件要同时喂给 netstandard2.0（GTK3）和 net10.0（GTK4 / Wasm）</b>，
/// 所以只能用两边都有的 BCL：不要写 <c>^1</c> 索引、<c>Range</c>、
/// 集合表达式 <c>[...]</c>、<c>System.Index</c> —— 那些在 netstandard2.0 上没有。
/// </para>
/// </summary>
internal static class CssGradientText
{
    /// <summary>
    /// 颜色转 CSS 值。统一用 <c>rgba()</c>，小数点靠 Invariant 拼
    /// —— CSS 里必须是 <c>'.'</c>，不能跟随当前区域设置。
    ///
    /// <para>
    /// <b>为什么统一成这一种形式</b>：Wasm 那边的早期实现会按"全不透明"与否
    /// 在 <c>#RRGGBB</c> 与 <c>rgba()</c> 之间切换，省下几个字节。
    /// 但两套格式化意味着两份可能不同步的逻辑，而省下的这点长度毫无价值 ——
    /// 三个平台写同一个字符串，比写"渲染相同但长相不同"的三个字符串更值得。
    /// 精度 <c>0.###</c> 会去掉多余的零（<c>0.5</c> 而不是 <c>0.500</c>）。
    /// </para>
    /// </summary>
    public static string ToCssColor(Color color)
        => FormattableString.Invariant(
            $"rgba({color.R}, {color.G}, {color.B}, {color.A / 255.0:0.###})");

    /// <summary>
    /// 生成 <c>linear-gradient(...)</c> 的值部分。
    ///
    /// 几何（角度 + 重采样后的色标）全部来自 <see cref="LinearGradientProjection"/>，
    /// 这里只做格式化 —— 与 WinForms 的 GDI+ 画笔、Android 的 shader 共用一个几何真相源。
    ///
    /// <para>
    /// 角度依赖盒子的宽高比，所以 <paramref name="box"/> 必须是<b>此刻真实的</b>尺寸；
    /// 尺寸一变，同样的 Brush 会得到不同的角度，调用方需负责在尺寸变化时重新生成
    /// （CSS 把角度写死在字符串里，这一点与 XAML / CA 的相对坐标不同）。
    /// </para>
    /// </summary>
    public static string ToCssGradient(LinearGradientBrush gradient, Size box)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, box); // standard SpreadMethod: equivalent pad gradient for this box
        var projection = LinearGradientProjection.Project(gradient, box);

        var stops = new List<string>(projection.GradientStops.Count);
        foreach (var stop in projection.GradientStops)
        {
            stops.Add(FormattableString.Invariant(
                $"{ToCssColor(stop.Color)} {stop.Offset * 100d:0.###}%"));
        }

        return FormattableString.Invariant(
            $"linear-gradient({projection.AngleDegrees:0.###}deg, {string.Join(", ", stops)})");
    }

    /// <summary>
    /// 生成 <c>radial-gradient(...)</c> 的值部分。
    ///
    /// <para>
    /// <b>这是所有后端里唯一能完整表达 <see cref="RadialGradientBrush"/> 的一条路</b>：
    /// CSS 的 <c>radial-gradient(&lt;shape&gt; &lt;size&gt; at &lt;position&gt;)</c>
    /// 既有独立的椭圆半径、又有独立的焦点位置。
    /// 所以这里刻意<b>不走</b> <see cref="RadialGradientProjection"/> ——
    /// 相对坐标正是 CSS 的原生模型，直接用，连一次乘除都不需要，
    /// 也就不会被"盒子尺寸还没定"这类时序问题影响（渐变串只在尺寸变化时重生成）。
    /// </para>
    ///
    /// <para>
    /// 半径用 <c>ellipse &lt;Rx&gt;% &lt;Ry&gt;%</c> 显式声明，而不是交给
    /// <c>closest-side</c> 之类的关键字去猜：
    /// 关键字只在"圆心恰好在正中"时才等于我们要的 <c>0.5 / 0.5</c>，
    /// 圆心一挪语义立刻就变了（<c>closest-side</c> 会改成量到最近那条边），
    /// 而 <see cref="RadialGradientBrush.Center"/> 允许任意位置。
    /// 显式百分比没有这个问题，其含义也是 CSS 规范里定义得很死的：
    /// <c>Rx</c> 相对<b>宽度</b>、<c>Ry</c> 相对<b>高度</b> —— 与 Mxui 的约定逐字相同。
    /// </para>
    ///
    /// <para>
    /// 焦点用颜色中断语法（<c>&lt;color&gt; &lt;pos&gt;, &lt;color&gt; 0, &lt;color&gt; &lt;pos&gt;…</c>）
    /// 表达，这是 CSS 唯一能挪动焦点的方式。中心色标会被重复一次并压到偏移 <c>0</c>，
    /// 从而在焦点外形成一段纯色补丁 —— 这正是"焦点偏离圆心"在 CSS 里的标准写法。
    /// 焦点与圆心重合（默认）时走无中断的普通形式，字符串更短也更好读。
    /// </para>
    /// </summary>
    /// <summary>Radial gradient for a known box: a Reflect/Repeat spread is expanded for it (standard SpreadMethod).</summary>
    public static string ToCssRadialGradient(RadialGradientBrush gradient, Size box)
        => ToCssRadialGradient(MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, box));

    public static string ToCssRadialGradient(RadialGradientBrush gradient)
    {
        var stops = new List<string>(gradient.GradientStops.Count);
        foreach (var stop in gradient.GradientStops)
        {
            stops.Add(FormattableString.Invariant(
                $"{ToCssColor(stop.Color)} {stop.Offset * 100d:0.###}%"));
        }

        // 注意：FormattableString.Invariant 收的必须是<b>单个</b>插值字面量，
        // 用 '+' 拼两段会让整个表达式退化成 string 而编译失败（实测在这里踩到）。
        string geometry = FormattableString.Invariant(
            $"ellipse {gradient.RadiusX * 100d:0.###}% {gradient.RadiusY * 100d:0.###}% at {gradient.Center.X * 100d:0.###}% {gradient.Center.Y * 100d:0.###}%");

        if (gradient.Origin.Equals(gradient.Center))
        {
            return $"radial-gradient({geometry}, {string.Join(", ", stops)})";
        }

        // 焦点偏移：把首个色标复制一份钉在 0%，使焦点到第一个色标之间是纯色，
        // 视觉上等价于"发光的那个点被挪走了"。
        var focal = new List<string>(stops.Count + 1)
        {
            FormattableString.Invariant(
                $"{ToCssColor(gradient.GradientStops[0].Color)} {gradient.Origin.X * 100d:0.###}% {gradient.Origin.Y * 100d:0.###}%"),
            FormattableString.Invariant($"{ToCssColor(gradient.GradientStops[0].Color)} 0%"),
        };
        for (int i = 1; i < stops.Count; i++) focal.Add(stops[i]);

        return $"radial-gradient({geometry}, {string.Join(", ", focal)})";
    }
}
