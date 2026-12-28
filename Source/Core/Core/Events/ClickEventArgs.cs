using System;

namespace MicroSugar.Mxui;

/// <summary>
/// 一次点击上报所携带的信息。
///
/// <para>
/// <b>本类型刻意不包含坐标</b>。按钮在八个平台上都是<b>原生映射的叶子控件</b>，
/// 点击在原生控件内部就已派发完成，Core 从头到尾不在事件路径上 ——
/// 它能拿到的，只有各平台愿意通过 "Clicked / Click / TouchUpInside" 这类
/// <b>高阶层事件</b>告诉它的那点东西。而这些事件的强弱在平台间差异极大：
/// <list type="bullet">
/// <item>WinForms <c>Click</c> / Android <c>Click</c> / iOS <c>TouchUpInside</c> /
/// GTK <c>Clicked</c> / macOS <c>Activated</c> —— <b>只有 sender，没有坐标</b>；</item>
/// <item>WinUI <c>Click</c> —— 有 <c>RoutedEventArgs</c>，但同样不含指针坐标；</item>
/// <item>Wasm DOM <c>click</c> —— <b>只有它</b>真能拿到 <c>MouseEvent</c>（含坐标）。</item>
/// </list>
/// 若把 <c>Position</c> 放进本类型，七个平台就只能填 <c>null</c> 或伪造 <c>(0,0)</c>：
/// 前者让参数看起来像坏的，后者是撒谎。这与框架"<b>只在部分平台有的属性就只在部分平台生效，
/// 降级是正当结果</b>"的立场一致 —— 所以坐标<b>不进本类型</b>。
/// 需要可靠坐标时，正确做法是在 Core 引入指针输入层
/// （按下 / 抬起成对上报，由 Core 合成"点击"），那是一个独立议题，不在本类型的职责内。
/// </para>
///
/// <para>
/// <b>本类型是可增长的</b>。将来某个平台补齐了更低层的事件（例如 Wasm 补上
/// <c>button</c> / 修饰键，或某平台开始提供按下时刻），就往这里<b>加属性</b>、
/// 由该平台自行填充，能力不足的平台留默认值即可 —— 不改 <see cref="IButton.OnClick"/>
/// 的签名，八个桥里没填的平台也不必动。属性类型从一开始就定成类而不是散参数，
/// 正是为了这一点（同 <see cref="IView.Background"/> 选 <c>Brush</c> 而不是 <c>Color</c> 的理由）。
/// </para>
/// </summary>
public sealed class ClickEventArgs : EventArgs
{
    /// <summary>
    /// 平台原始事件数据，按平台不同而异：
    /// WinUI 的 <c>RoutedEventArgs</c>、Wasm 的 <c>MouseEvent</c>、
    /// 各平台原生控件的 <c>sender</c>，等等。
    ///
    /// <para>
    /// <b>为什么是 <c>object?</c> 而不是某个共同基类</b>：各平台能提供的事件类型
    /// <b>毫无交集</b>（WinForms 的 <c>EventArgs</c>、GTK 的 <c>GObject</c>、
    /// DOM 的 <c>JSObject</c> 之间没有任何可用的抽象），写一个共同基类只会伪装出
    /// 一种并不存在的"统一"。声明为 <c>object?</c> 是诚实的：
    /// 它的用途是<b>逃生舱</b> —— 明确知道自己在哪个平台时，自行向下转型取平台特有信息，
    /// 代价是承担平台耦合。跨平台代码不应读它。
    /// </para>
    ///
    /// <para>
    /// 可能为 <c>null</c>（平台不提供任何原始数据时）。取自原生事件的
    /// <b>sender</b> 或事件参数对象本身，各桥自行决定哪个更有用。
    /// </para>
    /// </summary>
    public object? NativeEvent { get; }


    public object? NativeArgs { get;}

    /// <summary>
    /// 触发时刻的时间戳（毫秒），相对某个平台相关的起点。
    ///
    /// <para>
    /// <b>只可用于比较，不可用于换算绝对时间</b> —— 各平台的起点不同
    /// （Unix 纪元 / 开机时刻 / 页面加载时刻），框架不做统一归一化，因为那需要
    /// 把单调时钟和墙上时钟混在一起，是另一个层面的问题。
    /// 典型用途：判断"两次点击是否落在双击窗口内"。
    /// </para>
    ///
    /// <para>
    /// 拿不到时间戳的平台为 <c>null</c>（而非 0）—— 0 是一个合法的相对时刻，
    /// 用它冒充"不知道"会让调用方无法区分。桥侧拿不到就传 <c>null</c>。
    /// </para>
    /// </summary>
    public double? Timestamp { get; }

    /// <summary>
    /// 本次点击是否由<b>键盘等价操作</b>触发（空格 / Enter 激活焦点按钮），而非指针点击。
    ///
    /// <para>
    /// 能区分的平台才报 <c>true</c>：macOS 的 <c>Activated</c> 与 WinUI 的 <c>Click</c>
    /// 会把键盘激活与鼠标点击合并到同一个事件里上报；其余平台在能被区分时会报 <c>true</c>，
    /// <b>分不出的一律 <c>false</c></b>（不猜 —— 宁可漏报也不误报，否则无障碍相关的
    /// 分支逻辑会在错误的前提下执行）。
    /// </para>
    /// </summary>
    public bool IsKeyboardOriginated { get; }

    /// <summary>
    /// 构造一次点击上报的数据。三个参数全部可选 ——
    /// 平台能提供多少就传多少，不提供的走默认值（<c>null</c> / <c>null</c> / <c>false</c>）。
    /// </summary>
    /// <param name="nativeEvent">平台原始事件Arg，见 <see cref="NativeEvent"/>。</param>
    /// <param name="nativeArgs">平台原始事件Arg，见 <see cref="NativeArgs"/>。</param>
    /// <param name="timestamp">相对时间戳（毫秒），见 <see cref="Timestamp"/>。</param>
    /// <param name="isKeyboardOriginated">是否键盘等价触发，见 <see cref="IsKeyboardOriginated"/>。</param>
    public ClickEventArgs(
        object? nativeEvent = null,
        object? nativeArgs = null,
        double? timestamp = null,
        bool isKeyboardOriginated = false)
    {
        NativeEvent = nativeEvent;
        NativeArgs = nativeArgs;
        Timestamp = timestamp;
        IsKeyboardOriginated = isKeyboardOriginated;
    }

    /// <summary>
    /// 各平台最朴素的构造入口：只知道原生 sender，别的什么都没有。
    /// 八个桥里有七个就停在这一档（见类型注释的平台差异说明）。
    /// </summary>
    public static ClickEventArgs FromNativeEvent(object? nativeEvent, object e) => new(nativeEvent, e);
}
