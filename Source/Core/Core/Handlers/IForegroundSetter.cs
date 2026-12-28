using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// 「能给自己平台视图上的文字设置颜色」的能力声明。
///
/// <para>
/// <b>它对应 <see cref="IButton.Foreground"/>，而那个属性为什么不在 <see cref="IView"/> 上</b>
/// （这是本接口与 <see cref="IBackgroundSetter"/> 最本质的差别，值得先想清楚）：
/// <c>Background</c> 的语义在<b>任何</b>视图上都成立 —— 每个平台的原生视图都有"这一块矩形填什么"
/// 的概念（<c>BackColor</c> / <c>Background</c> / <c>backgroundColor</c> /
/// <c>UIView.BackgroundColor</c> / layer 底色）。
/// 而"前景"的语义<b>只对能画内容的控件成立</b>：UIKit 的 <c>UIView</c>、
/// AppKit 的 <c>NSView</c>、Android 的 <c>View</c> <b>都没有</b>"文字颜色"这种属性 ——
/// 那是 <c>UILabel</c>/<c>UIButton</c>、<c>NSButton</c>、<c>TextView</c> 这些
/// <b>内容载体</b>才有的东西。
/// </para>
///
/// <para>
/// 于是 <c>Foreground</c> 挂在<b>内容型控件</b>的意图接口上
/// （今天的 <see cref="IButton"/> 与 <see cref="ITextBlock"/>，公共取值通道见
/// <see cref="IForeground"/>），
/// 映射键也注册在<b>各桥自己的控件 mapper</b> 上，
/// <b>而不进全局共享的 <see cref="ViewHandler.ViewMapper"/></b>。
/// 往全局上游加键等于宣称"所有视图、所有平台都有这个东西"，对前景而言那是一句不成立的话 ——
/// 八个平台里有一半根本没有这个层级的属性。全局上游的键空间闸门
/// （<c>MapperContractTests.ViewMapper_键空间必须保持最小</c>）正是为拦这类断言而立的。
/// </para>
///
/// <para>
/// <b>能力查询而不是类型嗅探</b>：与 <see cref="IBackgroundSetter"/> 同构 ——
/// 框架侧在 <see cref="IViewHandler"/> 这一层拿不到平台视图的具体类型
/// （<see cref="IPlatformView.View"/> 是无类型的 <c>object?</c>），
/// 所以 handler 想支持前景就实现本接口，框架侧
/// <c>if (handler is IForegroundSetter setter)</c> 一判即可。
/// 没实现的 handler 静默不画 —— 与"没注册的命令 <c>Invoke</c> 返回 false"是同一种可降级态度。
/// </para>
///
/// <para>
/// <b>本接口的参数为什么是 <see cref="Color"/> 而不是 <see cref="Brush"/></b>
/// （与 <see cref="IBackgroundSetter.SetBackground"/> 收 <c>Brush</c> 刻意不同）：
/// 填充有形态（纯色 / 线性渐变 / 径向渐变 / 贴图），而<b>文字颜色就是一个颜色</b>。
/// 八个平台的原生文字着色入口全部只收一个颜色 ——
/// WinForms <c>ForeColor</c>、GTK CSS <c>color</c>、Wasm 内联 <c>color</c>、
/// Android <c>TextView.SetTextColor</c>、iOS <c>UIButton.SetTitleColor</c>、
/// macOS <c>NSButton.ContentTintColor</c>；
/// 唯一能接受画刷的只有 WinUI 的 <c>Control.Foreground</c>（1/8）。
/// 为那一个平台把签名做成 <see cref="Brush"/>，代价是给其余七个平台
/// 凭空加一条"这个形态我画不了"的降级分支 —— 而<b>降级分支正是静默失效的温床</b>
/// （<c>Background</c> 当初在按钮上无声无息，就是"键在链上、没人接"这一类）。
/// 用 <see cref="Color"/> 时八个平台全部能落地，<b>一条降级路径都不需要</b>。
/// 将来若真要渐变文字，落点与 <c>Background</c> 当年一样：<c>Color?</c> → <see cref="Brush"/>，
/// 那条路已经走过一次，代价是已知的。
/// </para>
/// </summary>
public interface IForegroundSetter
{
    /// <summary>
    /// 设置内容（文字）颜色。<paramref name="color"/> 为 <c>null</c> 表示
    /// <b>不干预</b>（撤下框架设过的文字色，交还给平台自身的默认外观 ——
    /// 通常是主题色 / 系统 tint）。
    ///
    /// <para>
    /// <b>实现要求</b>：
    /// <list type="number">
    /// <item>平台视图类型不符时静默返回（本方法可能被非目标类型的 handler 调到）。</item>
    /// <item>值未变化时不要写原生属性 —— 那会触发无谓的重绘。</item>
    /// <item>允许被重复调用（同一值重复传入应当是无操作）。</item>
    /// <item>
    /// <b>绝不能抛异常 —— 平台表达不了的值由平台自己降级。</b>
    /// 这是硬约束，理由与 <see cref="IBackgroundSetter"/> 完全相同：
    /// 前景是纯外观属性，不配让一次属性赋值变成整个应用的崩溃。
    /// （本平台<b>能</b>表达一切 <see cref="Color"/> 值，所以正常情况下没有降级分支；
    /// 但"平台视图还没建好/已经拆掉"这类情况下静默返回仍然是必须的。）
    /// </item>
    /// <item>
    /// <b>必须在 XML 注释里写清楚本平台的"撤下"动作与已知代价</b>，
    /// 尤其是<b>禁用态</b>由谁负责：有的平台会在禁用时无视我们的颜色、自己画成灰的
    /// （WinForms / WinUI 实测如此，观感正确）；有的平台一次写入就吃掉了
    /// 主题的状态列表，禁用态可能不再变灰（Android）。这类差异是平台行为，
    /// 框架如实透传，但<b>必须让使用者查得到</b>，而不是自己去试。
    /// </item>
    /// </list>
    /// </para>
    /// </summary>
    void SetForeground(Color? color);
}

/// <summary>
/// 「有文字前景色的内容型控件」的公共意图：把 <see cref="IForegroundSetter"/>
/// 消费的取值通道从 <see cref="IButton"/> 泛化出来。
///
/// <para>
/// <b>为什么存在</b>：<see cref="ForegroundMapping.Map"/> 原先只收 <see cref="IButton"/>，
/// 第二个内容型控件（<see cref="ITextBlock"/>）一出现，"前景 = 取值 + 闸门 + 转交"
/// 这条链就得复制一份 —— 而闸门恰恰是那条链的要害（见 <see cref="ForegroundMapping"/>
/// 的注释），复制它等于重新打开"八个各自漂移"的门。于是取值泛化成一个意图接口：
/// <see cref="IButton"/> 与 <see cref="ITextBlock"/> 都声明实现它，
/// 映射体只有一份，签名从 <c>IButton</c> 放宽到 <see cref="IForeground"/>
/// （方法组转换的参数逆变允许既有注册原样编译）。
/// </para>
///
/// <para>
/// <b>成员语义</b>与 <see cref="IButton.Foreground"/> 完全一致：
/// 类型是 <see cref="Color"/>（文字颜色没有形态，理由见该属性注释），
/// 默认 <c>null</c> = <b>不干预</b>（撤下框架设过的颜色，交还平台主题外观）。
/// 映射键注册在各桥<b>自己的控件 mapper</b> 上（<c>ButtonMapper</c> /
/// <c>TextBlockMapper</c>），<b>不进全局 <see cref="ViewHandler.ViewMapper"/></b> ——
/// "前景只对内容型控件成立"这条边界不变。
/// </para>
/// </summary>
public interface IForeground : IView
{
    /// <summary>文字颜色。语义与 <see cref="IButton.Foreground"/> 相同：<c>null</c> 表示不干预。</summary>
    Color? Foreground { get; set; }
}

/// <summary>
/// 内容型控件（<see cref="IButton"/>、<see cref="ITextBlock"/>）前景色的框架侧映射入口：
/// <b>取值 + 能力查询 + 转交</b>，三步之外什么都不做。
///
/// <para>
/// <b>八个桥的 <c>ButtonMapper</c> 全都注册同一个动作</b>：
/// <c>[nameof(IButton.Foreground)] = ForegroundMapping.Map</c>。
/// </para>
///
/// <para>
/// <b>为什么把闸门收在这里、而不是让每个桥各写一个 <c>MapForeground</c></b>：
/// 因为<b>闸门本身就是要害</b> —— <c>Background</c> 当初在按钮上无声无息，
/// 坏的不是映射键、也不是属性，而是"<c>if (handler is not IXxxSetter) return;</c>"
/// 那一句早退没人接。这类逻辑写八遍就是八个各自漂移的机会，
/// 而它一旦漂移的表现是<b>静默的</b>（不抛、不警告、什么都不发生），
/// 排查成本极高。收成一份之后，"每桥复制粘贴时少写一行"这种事故在结构上不可能发生。
/// </para>
///
/// <para>
/// <b>新增一个桥要支持前景时的完整清单</b>（本方法让第 ② 步统一，只剩两处手工）：
/// <list type="number">
/// <item>该平台的 <c>ButtonHandler</c> 声明实现 <see cref="IForegroundSetter"/>；</item>
/// <item>在它的 <c>ButtonMapper</c> 里加
/// <c>[nameof(IButton.Foreground)] = ForegroundMapping.Map,</c>；</item>
/// <item>在 <c>DisconnectHandler</c> 里把"我干预过"的记账归零。</item>
/// </list>
/// 第 ① 步漏了会静默无操作，第 ② 步漏了同样静默 —— 两条都查不出来，
/// 所以它们同时写在 skill 的能力接口清单里，改 handler 时对着那行清单核。
/// </para>
/// </summary>
public static class ForegroundMapping
{
    /// <summary>
    /// <see cref="IForeground.Foreground"/> 的映射体（<see cref="IButton"/> 与
    /// <see cref="ITextBlock"/> 共用）。真正的落地在平台的
    /// <see cref="IForegroundSetter.SetForeground"/> 里。
    ///
    /// <para>
    /// <b>不替平台做"统一判定"</b>：与 <see cref="ViewHandler.MapBackground"/> 同一条立场 ——
    /// 框架侧只负责取值与转交，"这个值能不能画、画成什么样"由平台自己决定。
    /// </para>
    ///
    /// <para>
    /// <b><paramref name="view"/> 为 <c>null</c> 时直接返回</b>：
    /// 映射在装配时会被无条件跑一遍，而 <c>PlatformView</c> 尚未建出来的窗口期是存在的。
    /// </para>
    /// </summary>
    public static void Map(IViewHandler handler, IForeground view)
    {
        // 平台侧没声明自己会给文字上色，就什么都不做
        //（可降级能力，与 LayoutCommands "没注册的命令 Invoke 返回 false" 同一态度）。
        if (handler is not IForegroundSetter setter) return;

        setter.SetForeground(view.Foreground);
    }
}
