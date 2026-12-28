using CoreGraphics;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 自定义标题栏的窗口侧结构（模型 B，见 <see cref="IWindow.TitleBarContent"/>）。
///
/// <para>
/// <b>为什么需要一个中间根</b>：<c>NSWindow.ContentView</c> 是普通 <c>NSView</c>
/// （<c>IsFlipped = false</c>，Y 向上），而 Core 的布局统一是左上原点、Y 向下 ——
/// 与 <see cref="MxuiContainerView"/> / <see cref="BackgroundFillView"/> 覆写
/// <c>IsFlipped</c> 是同一条理由。不翻转的话，"标题带在顶部 28pt"这个几何
/// 在 ContentView 的坐标系里要写成 <c>y = H - 28</c>，每次 resize 都得倒一遍，
/// 而且内容根挂进去后其 handler 下发的 <c>SetFrame</c>（Core 语义 Y 向下）
/// 会被反向解释。引入这个翻转根之后，窗口内所有子视图都活在 Core 的坐标系里。
/// </para>
///
/// <para>
/// <b>几何分工</b>（由 WindowHandler.SyncChromeGeometry 每帧显式同步，
/// autoresizing 只作双保险 —— 与 PanelHandler 同步渐变图层是同一个理由：
/// 本机跑不了 macOS，"自动跟随到底生效没有"只有实机能证）：
/// <list type="bullet">
/// <item>标题带宿主（<see cref="TitleBarDragAreaView"/>）：
/// 按 TitleBarLayout.ContentBounds 放置，避让实际红绿灯占位。</item>
/// <item>内容宿主（<see cref="MxuiContainerView"/>）：
/// (0, 实际标题带高度, W, H-实际标题带高度)，客户区布局原样落入。</item>
/// </list>
/// 两个宿主都是本根的子视图，区域不重叠；宿主顺序上标题带在后（画在上），
/// 防御性避免内容溢出时被标题带盖住的反直觉 z 序。
/// </para>
/// </summary>
internal sealed class TitleBarChromeView : NSView
{
    public TitleBarChromeView() : base(new CGRect(0, 0, 0, 0))
    {
        // 跟随窗口客户区（ContentView）尺寸伸缩。
        AutoresizingMask = NSViewResizingMask.WidthSizable | NSViewResizingMask.HeightSizable;
    }

    public override bool IsFlipped => true;
}

/// <summary>
/// 标题带宿主：接受 <see cref="IWindow.TitleBarContent"/> 子树的挂载。
///
/// <para>
/// <b>拖拽语义</b>：覆写 <c>MouseDownCanMoveWindow</c> 显式返回 <c>true</c>
/// （NSView 默认对非 opaque 视图也返回 true，这里显式写出是为了把"标题带空白处
/// 可以拖动窗口"从"恰好成立"变成"声明出来的行为"）。带内的交互子控件
/// （NSButton 等）各自覆写返回 <c>false</c>，仍正常收点击 —— 系统按子视图优先。
/// </para>
/// </summary>
internal sealed class TitleBarDragAreaView : NSView
{
    public TitleBarDragAreaView() : base(new CGRect(0, 0, 0, 0))
    {
    }

    public override bool IsFlipped => true;

    public override bool MouseDownCanMoveWindow => true;
}
