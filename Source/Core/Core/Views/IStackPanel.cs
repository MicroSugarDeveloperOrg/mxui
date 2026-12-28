namespace MicroSugar.Mxui;

/// <summary>
/// 线性堆叠容器：子视图沿 <see cref="Orientation"/> 方向依次排列、子与子之间留 <see cref="Spacing"/> 像素。
///
/// <para>
/// 设计上 <see cref="IStackPanel"/> 与 <see cref="IPanel"/> 是两个独立接口：
/// 它们碰巧现在由同一个 <c>StackPanel</c> 类同时实现，但语义层级不一样 —— 
/// <see cref="IPanel"/> 表达「能装子视图」，<see cref="IStackPanel"/> 表达「装进去的子视图按线性规则布置」。
/// 让上层代码可以 <c>is IStackPanel stackView</c> 精确匹配，而不用扫类型或试 Run-time 去解析布局意图。
/// </para>
///
/// <para>
/// 布局算法（Measure / Arrange）由 <c>StackPanel</c> 类实现，平台侧不区分 StackPanel / 其他容器 —— 它们都接到一组
/// <see cref="LayoutCommands.SetFrame"/> 命令把子视图摆到指定位置。所以 <c>IStackPanelHandler</c> 不必存在：
/// 视觉树里需要一个 stackpanel panel 时注册 <c>StackPanel : Panel, IStackPanel</c>，HandlerProvider 走 <c>IPanel</c> 路径即可。
/// </para>
/// </summary>
public interface IStackPanel : IPanel
{
    /// <summary>堆叠方向。Vertical 时子视图纵向依次排列；Horizontal 时横向依次排列。</summary>
    Orientation Orientation { get; set; }

    /// <summary>相邻子视图之间的留白（逻辑像素）。不计入首尾两端；当子数量不足两个时忽略。</summary>
    double Spacing { get; set; }
}
