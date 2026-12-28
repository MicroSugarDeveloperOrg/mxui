using System;

using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

/// <summary>
/// 「按钮」的意图声明。
///
/// <para>
/// <see cref="Click"/> 与 <see cref="OnClick"/> 成对出现是本框架"平台 → 虚拟视图"
/// 上报事件的既定模式（与 <see cref="IWindow"/> 的 <c>Closing</c>/<c>OnClosing</c> 同一结构，
/// 连"事件参数类 + 带参的 On* 方法"这一形式也一致）：
/// 平台桥只引用 Core、看不到 Controls 层的 <c>Button</c> 具体类，
/// 所以原生点击到达时，桥对 <see cref="IVirtualView"/> 调 <see cref="OnClick"/>，
/// 由实现方（<c>Button</c> 或测试桩）自己决定"触发事件、执行命令"的后续。
/// </para>
///
/// <para>
/// <b>上报通道只负责"转述"，不负责"补全"</b>：平台给得出多少信息就报多少
/// （见 <see cref="ClickEventArgs"/>），Core 不会为了凑齐参数去搭一层输入系统 ——
/// 按钮是原生映射的叶子，点击在原生控件内部就已完成派发。
/// </para>
/// </summary>
public interface IButton : IView, IVirtualView, IForeground
{
    public string? Content { get; set; }

    /// <summary>
    /// 按钮上<b>文字</b>的颜色。默认 <c>null</c>，含义是"<b>不干预</b>" ——
    /// 框架不写平台的文字色属性，文字由平台自身的默认外观决定
    /// （通常是主题前景色 / 系统 tint）。
    ///
    /// <para>
    /// <b>为什么需要它</b>：这是"设了背景之后按钮反而变得难看"的直接解药。
    /// 各平台的原生按钮文字色都跟着<b>主题</b>走 —— 主题的前景色是为浅色底配的，
    /// 一旦把 <see cref="IView.Background"/> 设成深色，文字就糊在底上。
    /// 在 <c>Foreground</c> 出现之前，这件事在各个平台上都<b>无解</b>
    /// （iOS 桥的 <c>SetBackground</c> 注释里当时就留了一句"这要等框架长出'文字颜色'才会有解"）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么定义在 <see cref="IButton"/> 而不是 <see cref="IView"/></b>
    /// （与 <see cref="IView.Background"/> 不同）：前景只对<b>能画内容的控件</b>成立。
    /// 八个平台里，<c>Background</c> 人人都有（<c>BackColor</c> / <c>Background</c> /
    /// <c>backgroundColor</c> / <c>UIView.BackgroundColor</c> / layer 底色），
    /// 而"文字颜色"只住在内容载体上 —— UIKit 的 <c>UIView</c>、AppKit 的 <c>NSView</c>、
    /// Android 的 <c>View</c> 都没有这个概念，只有 <c>UIButton</c> / <c>NSButton</c> /
    /// <c>TextView</c> 这些才有。所以它属于<b>内容型控件</b>的意图接口，
    /// 映射键也注册在各桥的 <c>ButtonMapper</c> 上，<b>不进全局 <c>ViewMapper</c></b>。
    /// 完整理由见 <see cref="IForegroundSetter"/> 的类型注释。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不是 <see cref="Brush"/></b>：文字颜色就是一个颜色，没有"渐变文字/贴图文字"
    /// 这种形态 —— 八个平台的原生文字着色入口<b>全部</b>只收一个颜色，
    /// 唯一能收画刷的只有 WinUI（1/8）。收 <see cref="Brush"/> 会凭空多出
    /// 七条"这个形态我画不了"的降级分支，而<b>降级分支正是静默失效的温床</b>。
    /// 收 <see cref="Color"/> 时八个平台全部能落地，一条降级路径都不需要。
    /// 理由与将来的演进路径见 <see cref="IForegroundSetter"/>。
    /// </para>
    ///
    /// <para>
    /// <b><c>null</c> 是"不干预"而不是"黑色"</b>：与 <see cref="IView.Background"/> 同一个立场 ——
    /// 默认值若是具体颜色，框架就会在每个按钮上都写一遍文字色，
    /// 把平台原生控件自带的主题前景色覆盖掉。这与"原生映射保留原生观感"的立场冲突。
    /// </para>
    ///
    /// <para>
    /// <b>不上全局映射通道，但上 <c>ButtonMapper</c> 通道</b>：
    /// 八个平台的 <c>ButtonMapper</c> 注册了 <c>nameof(IButton.Foreground)</c> 这个键，
    /// 键的落地由 <see cref="IForegroundSetter"/> 决定；handler 没声明该接口就静默无操作
    /// （可降级，不是错误）。
    /// </para>
    /// </summary>
    public new Color? Foreground { get; set; }

    /// <summary>
    /// 按钮上<b>文字</b>的排版样式（族 / 字号 / 粗体 / 斜体）。默认
    /// <c>new <see cref="FontDescriptor"/></c> 使用应用默认字族；未配置时保留平台主题字体。
    ///
    /// <para>
    /// <b>为什么需要它</b>：在它出现之前，<see cref="IButton"/> 只有 <see cref="Content"/>，
    /// 按钮文字<b>只能用平台主题的默认字体</b> —— 这是按钮最后一个"连入口都没有"的文字属性
    ///（颜色早就有 <see cref="Foreground"/>、可用态有 <see cref="IsEnabled"/>）。
    /// 与 <see cref="Foreground"/> 的分工很干净：<b>那个管颜色，本属性管字形</b>。
    /// </para>
    ///
    /// <para>
    /// <b>默认实例 = "不干预"</b>：与 <see cref="IView.Background"/> / <see cref="Foreground"/>
    /// 同一个立场 —— 应用未配置默认字族，或显式请求 FontFamily.System 时，撤下本地值。
    /// 应用配置 Fonts.DefaultFamily 后，默认描述符通过 FontFamilyResolver 展开应用候选。
    /// </para>
    ///
    /// <para>
    /// <b>平台落地</b>：八平台全部原生，不需要自绘。<see cref="FontDescriptor.FontSize"/> 的单位是
    /// <b>逻辑像素</b>，只有"目标 API 收磅"的桥才需要换算（见 <see cref="FontUnits"/>）。
    /// ⚠️ <b>iOS 是唯一结构不同的</b>：字体设在 <c>UIButton.TitleLabel</c> 上，不在按钮自身。
    /// </para>
    ///
    /// <para>
    /// <b>不上全局映射通道，上 <c>ButtonMapper</c> 通道</b>（与 <see cref="Foreground"/> 同款）：
    /// 八个平台的 <c>ButtonMapper</c> 注册 <c>nameof(IButton.TextStyle)</c>，
    /// 键的落地由各桥的映射体决定。
    /// </para>
    ///
    /// <para>
    /// ★★ <b>失效必须排在"下发之后"</b>：本按钮的尺寸是<b>问原生按钮要</b>的
    ///（<c>IIntrinsicSizeReporter</c>），换字体会改变内容尺寸 ⇒ 必须在<b>字体已写进原生控件之后</b>
    /// 才重新测量，否则量到的是旧字体的尺寸。这是一条<b>实现方义务</b>（<c>Button</c> 已照办）：
    /// 属性<b>不能</b>挂 <c>propertyChanged → InvalidateMeasure</c>，必须排在
    /// <c>OnBindablePropertyValueChanged</c> 的 <c>base</c> 之后 —— 与 <see cref="Content"/>
    /// 完全同源的理由（见 <c>Button.OnBindablePropertyValueChanged</c> 的注释）。
    /// </para>
    /// </summary>
    public FontDescriptor TextStyle { get; set; }

    /// <summary>
    /// <b>用户意图</b>：默认 <c>true</c>。用户置 <c>false</c> 就是"我要这个按钮不可用"。
    ///
    /// <para>
    /// <b>平台不要读这个属性</b>，读 <see cref="IsEnabledEffective"/> ——
    /// 本属性只表达用户意愿，不包含命令的 <c>CanExecute</c>。
    /// 两者的分工见 <see cref="IsEnabledEffective"/> 的说明。
    /// </para>
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// <b>实际下发给平台的启用态</b> = <see cref="IsEnabled"/> 与命令 <c>CanExecute</c> 的合成。
    /// 只读；八个平台的原生启用态（<c>Enabled</c> / <c>IsEnabled</c> /
    /// <c>disabled</c> 属性 / <c>Sensitive</c>）都以它为准。
    ///
    /// <para>
    /// <b>为什么要有它</b>：启用态有两个来源 —— 用户意图（<see cref="IsEnabled"/>）
    /// 与命令可用性（<c>CanExecute</c>）。若只留一个可写属性，后写的一方会静默覆盖前一方：
    /// 用户手动禁用后，命令的 <c>CanExecuteChanged</c> 一到就把按钮改回可用，
    /// "按钮为什么可用"于是无从归因。拆成"意图 + 合成值"之后两边各占一层，
    /// 合成规则只有一条且不可覆盖：<b>任一为假则为假</b>（与 WPF 的
    /// <c>IsEnabled</c> / <c>CanExecute</c> 分工同一思路）。
    /// </para>
    ///
    /// <para>
    /// <b>实现方的义务</b>：合成值变化时必须下发
    /// <see cref="IButton"/> 的 <c>IsEnabled</c> 映射键 ——
    /// 平台只订阅那一个键（<c>ButtonMapper</c> 的注册名），键名不变、语义收窄，
    /// 所以八个平台的映射代码一行都不用改。
    /// </para>
    ///
    /// <para>
    /// <b>不上映射通道</b>：它是派生值，写平台的是它本身，而不是"它变了要通知平台改它"
    /// —— 通知走的是上面那个已有的 <c>IsEnabled</c> 键。
    /// </para>
    /// </summary>
    public bool IsEnabledEffective { get; }

    /// <summary>
    /// 原生点击到达后由实现方触发。订阅方通常是用户代码；
    /// 命令的执行也挂在同一条路上（见 <c>Button.OnClick</c>）。
    ///
    /// <para>
    /// <b>为什么带 <see cref="ClickEventArgs"/></b>：与 <see cref="IWindow.Closing"/>
    /// 同形 —— 平台上报的事件参数<b>原样透传</b>给订阅方，使用者不必去猜"这一下是鼠标还是键盘"。
    /// 参数里没有坐标，原因见 <see cref="ClickEventArgs"/> 的类型注释。
    /// </para>
    /// </summary>
    public event EventHandler<ClickEventArgs>? Click;

    /// <summary>
    /// 平台桥在原生点击事件里调用：把"用户点了一下"上报给虚拟视图。
    ///
    /// <para>
    /// <b>参数是"平台有什么就报什么"，不要求参数非空</b>：
    /// 桥侧应传 <see cref="EventArgs.Empty"/> 还是 <c>null</c> 由实现方决定 ——
    /// 但接收方（<c>Button</c>）必须对 <c>null</c> 容错，因为早先的无参调用点
    /// （第三方桥 / 程序化点击）会自然写出 <c>OnClick()</c> 这种形式。
    /// 契约与仓库其余部分一致：<b>绝不抛、能降级就降级</b>。
    /// </para>
    ///
    /// <para>
    /// <b>无返回值</b>：点击没有可取消语义（那属于将来的 pressed/released 细分事件），
    /// 桥侧也不需要读回任何东西。
    /// </para>
    /// </summary>
    public void OnClick(ClickEventArgs? e = null);
}
