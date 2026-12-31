using System;

using System.Windows.Input;

using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

/// <summary>
/// 按钮：显示文字、响应点击。
///
/// <para>
/// <b>点击的整条链路</b>：用户按下 → 平台原生事件 → 桥调 <see cref="OnClick"/> →
/// 这里触发 <see cref="Click"/> 并执行 <see cref="Command"/>。
/// 命令不在桥上 —— 各桥只认 <see cref="IButton"/> 的三个成员，
/// <c>Command</c> 是 Controls 层的纯框架实现，八个平台免费获得同一语义。
/// </para>
///
/// <para>
/// <b>本类的属性全部是依赖属性</b>，与 <see cref="Window"/> / <see cref="Grid"/> /
/// <see cref="Border"/> 等一致。
/// 其中 <see cref="Content"/> 与 <see cref="IsEnabled"/> 上映射通道
/// （八个平台的 <c>ButtonMapper</c> 注册了同名的键）；
/// <see cref="Foreground"/> 与 <see cref="TextStyle"/> 同样走 <c>ButtonMapper</c> 通道
/// （<see cref="Foreground"/> 的落地还要平台声明 <see cref="IForegroundSetter"/>；
/// <see cref="TextStyle"/> 的落地是各桥自己的映射体，
/// 两个属性"上不上通道"与"平台接不接得住"的区别见
/// <see cref="IForegroundSetter"/> 的类型注释）；
/// <see cref="Command"/> 与 <see cref="CommandParameter"/> <b>不上</b>映射通道 ——
/// 它们是纯粹的命令语义，各平台不需要知道。
/// </para>
///
/// <para>
/// <b>平台读的是 <see cref="IsEnabledEffective"/> 而不是 <see cref="IsEnabled"/></b>：
/// 前者是"用户意图 且 命令可执行"的合成值，通知仍走 <c>IsEnabled</c> 这个映射键。
/// 这是本类唯一一处"属性名与映射语义词不一一对应"的地方，理由与规则见
/// <see cref="IsEnabledEffective"/>。
/// </para>
/// </summary>
public class Button : PointerView, IButton
{
    /// <summary>
    /// 按钮上的文字。默认 <c>null</c>（空按钮）。
    ///
    /// <para>
    /// <b>改文字会触发重新测量，但失效点不在本属性的 <c>propertyChanged</c> 上</b> ——
    /// 本类是唯一"尺寸由原生控件自己决定"的控件（见 <see cref="GetNaturalSize"/>：
    /// 它经 <see cref="IIntrinsicSizeReporter"/> 直接问那个原生按钮），
    /// 而把新文字写进原生控件的正是 Handler 下发那一步。
    /// 顺序必须是<b>先下发、再失效</b>，否则量到的还是旧文字。
    /// 所以这件事落在 <see cref="OnBindablePropertyValueChanged"/> 的本属性分支里。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Button, string?> ContentProperty =
        BindableProperty<Button, string?>.Create(
            nameof(Content),
            defaultValue: null);

    /// <inheritdoc cref="ContentProperty" />
    public string? Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    /// <summary>
    /// 按钮上文字的填充色。默认 <c>null</c>，含义是"<b>不干预</b>" ——
    /// 框架不写平台的文字色属性，文字由平台自身的默认外观决定（主题前景色 / 系统 tint）。
    ///
    /// <para>
    /// <b>它解决的是"设了背景之后按钮反而更难看"</b>：各平台的原生按钮文字色都跟着主题走，
    /// 主题的前景色是给浅色底配的，所以 <see cref="IView.Background"/> 一设成深色，
    /// 文字就糊在底上。典型用法是两个属性一起用：
    /// <c>new Button { Background = Brushes.DodgerBlue,
    /// Foreground = Colors.White }</c>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么是 <see cref="Color"/> 而不是 <see cref="Brush"/></b>
    /// （与 <see cref="IView.Background"/> 刻意不对称）、
    /// <b>为什么定义在这里而不是 <see cref="IView"/> 上</b> ——
    /// 两条设计决定的完整理由都写在 <see cref="IButton.Foreground"/> 与
    /// <see cref="IForegroundSetter"/> 的类型注释里，这里不重复。
    /// 一句话：文字颜色没有形态（八平台全部只收一个颜色），
    /// 而"前景"只对能画内容的控件成立。
    /// </para>
    ///
    /// <para>
    /// <b>不需要 <c>propertyChanged</c> 回调</b>：文字色不改变任何布局尺寸
    /// （与 <see cref="Content"/> 同理），通知 Handler 那一步由
    /// <see cref="MxObject.OnBindablePropertyValueChanged"/> 自动完成。
    /// </para>
    ///
    /// <para>
    /// <b>平台的已知差异（都在各自的 <c>SetForeground</c> 注释里）</b>：
    /// <b>禁用态</b>由平台自己决定 —— WinForms / WinUI 会在禁用时无视本属性、
    /// 画出自己的灰字（观感正确）；而 Android 走 <c>SetTextColor</c> 时会连主题的
    /// 状态列表一起换掉，禁用态可能不再变灰。
    /// 另外 WinForms 的 <c>FlatStyle.System</c> 会同时吞掉背景与前景
    /// （平台行为，框架如实透传）。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Button, Color?> ForegroundProperty =
        BindableProperty<Button, Color?>.Create(
            nameof(Foreground),
            defaultValue: null);

    /// <inheritdoc cref="ForegroundProperty" />
    public Color? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>
    /// 按钮上<b>文字</b>的排版样式（族 / 字号 / 粗体 / 斜体）。
    ///
    /// <para>
    /// 默认 <c>new <see cref="FontDescriptor"/></c> = <b>平台默认字体</b>（"不干预"，
    /// 与 <see cref="Foreground"/> / <see cref="MxObject"/> 一族同一个立场）。
    /// 契约与平台落地见 <see cref="IButton.TextStyle"/>。
    /// </para>
    ///
    /// <para>
    /// <b>本属性没有 <c>propertyChanged</c> 回调，而且必须有</b>：
    /// 换字体会改变内容尺寸，而本按钮的尺寸是<b>问原生按钮要</b>的 ⇒ 重新测量必须发生在
    /// <b>字体已写进原生控件之后</b>。这与 <see cref="Content"/> 是<b>同一条</b>理由
    ///（见 <see cref="OnBindablePropertyValueChanged"/> 的注释），
    /// 所以两者的失效并排写在那个方法的 <c>base</c> 之后。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Button, FontDescriptor> TextStyleProperty =
        BindableProperty<Button, FontDescriptor>.Create(
            nameof(TextStyle),
            defaultValue: new FontDescriptor());

    /// <inheritdoc cref="TextStyleProperty" />
    public FontDescriptor TextStyle
    {
        get => GetValue(TextStyleProperty);
        set => SetValue(TextStyleProperty, value);
    }

    /// <summary>
    /// <b>用户意图</b>的启用态。默认 <c>true</c>。
    ///
    /// <para>
    /// <b>平台不读这个属性</b>，读 <see cref="IsEnabledEffective"/> ——
    /// 本属性只表达用户意愿，不含命令的 <c>CanExecute</c>。
    /// 两者为什么拆开、合成规则是什么，见 <see cref="IsEnabledEffective"/>。
    /// </para>
    ///
    /// <para>
    /// <b>本属性没有 <c>propertyChanged</c> 回调</b>：改用户意图不一定改变合成值
    /// （命令已判定不可执行时，用户再禁用一次，合成值仍是 false），
    /// 而"改完要不要通知平台"取决于合成值有没有变 ——
    /// 那个判断统一收在 <see cref="OnBindablePropertyValueChanged"/> 里。
    /// 本属性的映射键下发也被那里<b>独占</b>（不是"额外补发一次"）：
    /// 基类默认的逐属性转发会把"意图变了"当成"启用态变了"照发，
    /// 于是合成值没变时平台也要白读一遍 —— 详见该方法的注释。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Button, bool> IsEnabledProperty =
        BindableProperty<Button, bool>.Create(
            nameof(IsEnabled),
            defaultValue: true);

    /// <inheritdoc cref="IsEnabledProperty" />
    public bool IsEnabled
    {
        get => GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    /// <summary>
    /// <b>实际下发给平台的启用态</b>，见 <see cref="IButton.IsEnabledEffective"/> 的完整说明。
    ///
    /// <para>
    /// 合成规则只有一条：<see cref="IsEnabled"/> <b>且</b> 命令可执行。
    /// 没有命令（或命令为 <c>null</c>）时后半项恒为真，于是退化为纯用户意图 ——
    /// 这正是"没设命令的按钮，启停完全由用户说了算"。
    /// </para>
    ///
    /// <para>
    /// 普通命令在读取时判断，目标命令在挂载、命令状态和参数变化时更新缓存。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="OnClick"/> 里的判断是同一条表达式</b>，两处共用
    /// <see cref="ComputeEffectiveEnabled"/> 一个实现 ——
    /// "灰着的按钮不执行命令"与"平台画成灰的"必须永远同真同假，
    /// 分成两份代码就会在改动时漂移。
    /// </para>
    /// </summary>
    public bool IsEnabledEffective => ComputeEffectiveEnabled();

    /// <summary>合成规则的唯一实现。见 <see cref="IsEnabledEffective"/>。</summary>
    bool ComputeEffectiveEnabled()
        => IsEnabled && (Command is IInputTargetCommand ? _targetEnabled : Command?.CanExecute(CommandParameter) ?? true);

    private bool _targetEnabled;
    private IDisposable? _targetSubscription;
    private void TargetChanged(object? sender, EventArgs e)
    {
        if (IsDisposed || Command is not IInputTargetCommand routed) return;
        _targetEnabled = routed.CanExecute(CommandParameter, this, null);
        NotifyEffectiveEnabledChanged();
    }

    private void SubscribeTarget(IInputTargetCommand? command)
    {
        if (_targetSubscription is not null)
        {
            _targetSubscription.Dispose();
            _targetSubscription = null;
            ParentChanged -= TargetChanged;
            Loaded -= TargetChanged;
            GotFocus -= TargetChanged;
            LostFocus -= TargetChanged;
        }
        if (command is null) return;
        ParentChanged += TargetChanged;
        Loaded += TargetChanged;
        GotFocus += TargetChanged;
        LostFocus += TargetChanged;
        _targetSubscription = new WeakEventSubscription<IInputTargetCommand, Button>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler,
            static (source, handler) => source.CanExecuteChanged -= handler,
            static (owner, sender, args) => owner.TargetChanged(sender, args));
    }

    /// <summary>
    /// 上一次下发给平台的合成值。仅用于去重 —— 合成值本身不存字段（见
    /// <see cref="IsEnabledEffective"/>）。用 <see cref="byte"/> 而不是 <c>bool</c>：
    /// 初值 0 表示"从没下发过"，首帧必须下发一次让更早的映射先落地。
    /// </summary>
    byte _lastEffectiveEnabled;

    /// <summary>
    /// 原生点击上报后的触发点。桥侧 <c>OnClick</c> 之外没有别的入口 ——
    /// 程序化点击将来若要支持（各平台语义不齐，见按钮能力矩阵文档），也从这里走。
    ///
    /// <para>
    /// 参数是平台原始数据的如实转述（见 <see cref="ClickEventArgs"/>）：
    /// 想知道"这一下是键盘还是鼠标"读 <c>IsKeyboardOriginated</c>，
    /// 想按下层原生细节读 <c>NativeEvent</c>（代价是平台耦合）。
    /// </para>
    /// </summary>
    public event EventHandler<ClickEventArgs>? Click;

    /// <summary>
    /// 按钮默认可聚焦（<see cref="IView.Focusable"/> 默认 false，交互控件在这里翻成 true）——
    /// 桌面心智模型：Tab 能走到按钮、空格/回车触发聚焦的按钮（平台的键盘等价点击
    /// 会上报成 <see cref="Click"/>，带 <c>IsKeyboardOriginated</c>）。
    ///
    /// <para>
    /// ⚠️ 构造期赋值<b>不触发</b>平台映射（handler 还没连上，SetValue 的变更通知无人接）；
    /// handler 连接时 mapper 会按当前值补发一次，所以最终状态正确 ——
    /// 这是构造期设默认值与运行期改值的已知差异，不是 bug。
    /// </para>
    /// </summary>
    public Button()
    {
        Focusable = true;
    }

    /// <summary>
    /// 点击时执行的命令。非空且不可执行时，按钮进入禁用态（见
    /// <see cref="IsEnabledEffective"/>）；<c>CanExecuteChanged</c> 时自动刷新。
    ///
    /// <para>
    /// <b>不覆写 <see cref="IsEnabled"/></b>：命令只参与合成，不修改用户意图。
    /// 所以"用户设了命令又手动禁用"的结果是<b>禁用</b>（任一为假则为假），
    /// 而不是像早期实现那样被 <c>CanExecute</c> 翻回可用 ——
    /// 那会让用户意图静默丢失，也使"按钮为什么灰着"无法归因。
    /// 需要按钮跟命令走时，别手动动 <see cref="IsEnabled"/> 就行。
    /// </para>
    ///
    /// <para>
    /// <b>不上映射通道</b>：各平台的原生 <c>Command</c>（WinForms / WinUI 有）
    /// 语义与框架的 <c>ICommand</c> 不完全对齐，强行映射会让"命令在哪个平台生效"变得不可预测。
    /// 命令统一在 Core 执行，平台只当自己是"被点了一下"。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Button, ICommand?> CommandProperty =
        BindableProperty<Button, ICommand?>.Create(
            nameof(Command),
            defaultValue: null,
            propertyChanged: (b, oldValue, newValue) =>
            {
                // 订阅迁移：先退掉旧命令，再挂上新命令。
                // 放在 propertyChanged 而不是 setter 里，是为了让"直接调 SetValue"这条路径
                // 也享有同样的订阅维护 —— 否则 XAML / 绑定赋值会留下悬挂的订阅。
                //
                // 合成值的下发<b>不在这里</b>：OnBindablePropertyValueChanged 已统一处理
                // 三个输入键（IsEnabled / Command / CommandParameter），
                // 这里再调一次会造成一次变更下发两次。
                if (oldValue is not null and not IInputTargetCommand) oldValue.CanExecuteChanged -= b.Command_CanExecuteChanged;
                b.SubscribeTarget(newValue as IInputTargetCommand);
                if (newValue is not null and not IInputTargetCommand) newValue.CanExecuteChanged += b.Command_CanExecuteChanged;
            });

    /// <inheritdoc cref="CommandProperty" />
    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <summary>
    /// 传给 <see cref="Command"/> 的参数。默认 <c>null</c>。
    ///
    /// <para>
    /// <b>不需要相等短路</b>：<see cref="BindableObject.SetValue(BindableProperty, object?)"/>
    /// 已经内建了值比较（<c>AreValuesEqual</c>），赋相同值不会重复触发合成值重算。
    /// 转换前手写的 setter 缺这一步，是本次改造顺带修掉的问题之一。
    /// </para>
    ///
    /// <para>
    /// <b>为什么参数变了要重算启用态</b>：命令的 <c>CanExecute</c> 是接收参数的 ——
    /// 同一个命令对不同的目标是"能不能点"的两种答案（典型：列表里"删除这一项"
    /// 对可删项为真、对最后一项为假）。重算入口见 <see cref="OnBindablePropertyValueChanged"/>。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Button, object?> CommandParameterProperty =
        BindableProperty<Button, object?>.Create(
            nameof(CommandParameter),
            defaultValue: null);

    /// <inheritdoc cref="CommandParameterProperty" />
    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    /// <inheritdoc cref="IButton.OnClick" />
    public void OnClick(ClickEventArgs? e = null)
    {
        // 参数可空（见 IButton.OnClick 的契约说明）：缺省时补一个空的，
        // 让订阅方永远拿到非 null 的 e，不必各自写判空。
        Click?.Invoke(this, e ?? new ClickEventArgs());

        // 合成值现查现执行：Click 订阅方可能在事件里改了 CommandParameter。
        // 判断共用 ComputeEffectiveEnabled，"平台画成灰"与"这里不执行"永远同源。
        if (Command is IInputTargetCommand routed)
        {
            if (IsEnabled && routed.CanExecute(CommandParameter, this, null)) routed.Execute(CommandParameter, this, null);
            TargetChanged(this, EventArgs.Empty);
        }
        else if (Command is { } command && ComputeEffectiveEnabled())
            command.Execute(CommandParameter);
    }

    /// <summary>
    /// 本类的属性变更总闸门，两个职责：
    ///
    /// <list type="number">
    /// <item><b>合成启用态</b> —— 三个输入键（<see cref="IsEnabled"/> /
    /// <see cref="Command"/> / <see cref="CommandParameter"/>）从这里过一遍，
    /// 由"合成值有没有变"决定要不要通知平台（细节见方法体的注释）。</item>
    /// <item><b>内容变化后的重新测量</b> —— <see cref="Content"/> 变了要重测
    /// （理由见方法体末尾那段注释，关键是它不能写成 <c>propertyChanged</c>）。</item>
    /// </list>
    /// </summary>
    protected override void OnBindablePropertyValueChanged(
        BindableProperty property, object? oldValue, object? newValue)
    {
        bool isEnabledKey = property == IsEnabledProperty;

        // IsEnabled 是三个输入键里唯一上了映射通道的：基类会用它自己的名字
        // （也是 "IsEnabled"）转发一次。但平台要的是<b>合成值</b> ——
        // 意图变了而合成值没变时（命令已判定不可执行，用户又禁用/放开一次），
        // 那次转发会让平台白读一遍，且读到的可能是与新意图不符的旧值。
        // 所以这个键的转发由下面 NotifyEffectiveEnabledChanged 独占。
        //
        // 另外两个键（Command / CommandParameter）不上映射通道：
        // 基类会用它们各自的键名转发，八个平台没注册、静默丢弃，留着无害，也就不必拦。
        if (!isEnabledKey) base.OnBindablePropertyValueChanged(property, oldValue, newValue);

        if ((property == CommandProperty || property == CommandParameterProperty) && Command is IInputTargetCommand)
            TargetChanged(this, EventArgs.Empty);
        else if (isEnabledKey || property == CommandProperty || property == CommandParameterProperty)
            NotifyEffectiveEnabledChanged();

        // ★ 文字换了 / 字体换了 ⇒ 重新测量。**必须排在 base 之后**，这是本处唯一容易写错的地方：
        //
        // base 那一句（MxObject → Handler.UpdateValue → 平台的 MapContent）才是"把新文字
        // 写进原生控件"，而本按钮的尺寸是**问原生控件要**的（GetNaturalSize →
        // IIntrinsicSizeReporter → gtk_widget_get_preferred_size）。
        // 而 InvalidateMeasure 会**当场同步跑完整趟布局**（见 View.InvalidateMeasure：
        // 一路冒泡到根，根上调 PerformLayout）。两件事谁先谁后，决定了这趟测量量到的是
        // 新文字还是旧文字 —— 写成 propertyChanged 就必然是旧文字
        // （BindableObject.SetValue 里 metadata.PropertyChanged 先于本方法），
        // 症状是"框不跟着变大、长文字溢出框外"。
        //
        // TextStyle 是**同一条理由的第二个成员**（2026-09-30 加）：字号/字重都会改变内容尺寸，
        // 而"把字体写进原生控件"同样是 base 那一句（→ MapTextStyle）。所以两者的失效并排写在这里。
        //
        // ⚠️ 这也是本类**不能**照抄 TextBlock / Image 那个
        // `propertyChanged: (v, _, _) => v.InvalidateMeasure()` 的唯一原因：
        // 那两类的尺寸来自 IMeasureCapability（Core 直接问文本引擎 / 解码后的位图），
        // 与"Handler 下发"没有先后依赖。不要为了"看起来一致"把这里改过去。
        //
        // 反面的代价为零：InvalidateMeasure 自带"已经失效就直接返回"的短路，
        // 而内容没变时 SetValue 的相等比较根本不会走到这里。
        if (property == ContentProperty || property == TextStyleProperty) InvalidateMeasure();
    }

    /// <summary>命令可用性变化 → 重算并下发合成值（见 <see cref="Command"/> 的说明）。</summary>
    void Command_CanExecuteChanged(object? sender, EventArgs e) => NotifyEffectiveEnabledChanged();

    /// <summary>
    /// ★ 销毁时必须退订命令的 <c>CanExecuteChanged</c>。
    ///
    /// <para>
    /// <b>不退订的后果是一条很常见的泄漏</b>：<see cref="CommandProperty"/> 的订阅由
    /// <c>propertyChanged</c> 维护，而那条路只在"命令被换掉"时退订 —— 按钮被销毁时命令并没有被换掉，
    /// 于是订阅一直挂着。命令往往是<b>长命对象</b>（页面级 / 应用级的共享命令、ViewModel 上的命令），
    /// 它于是替一个已经死掉的按钮<b>保着强引用</b>，按钮连同它的 Handler 与整棵子树都回收不掉。
    /// 更直接的坏处是：命令每次喊 <c>CanExecuteChanged</c>，都还会走到一个已销毁按钮的
    /// <see cref="NotifyEffectiveEnabledChanged"/> 上，去碰一个已经断开（或正在断开）的 Handler。
    /// </para>
    ///
    /// <para>
    /// <b>只在 <c>disposing == true</c> 时退订</b>：终结器跑在 GC 线程上，而 <c>-=</c> 要碰托管对象
    /// （命令），那条路径上禁止触碰托管 / 原生对象 —— 与 <see cref="MxObject.Dispose(bool)"/> 里
    /// <c>ClearAllBindings()</c> / <c>DisconnectHandler()</c> 的处置规则同源。
    /// </para>
    /// </summary>
    protected override void OnDispose(bool disposing)
    {
        if (disposing) SubscribeTarget(null);
        if (disposing && Command is { } command and not IInputTargetCommand)
            command.CanExecuteChanged -= Command_CanExecuteChanged;
    }

    /// <summary>
    /// 重算合成启用态，变了就把 <see cref="IButton.IsEnabled"/> 这个映射键下发一次。
    ///
    /// <para>
    /// <b>为什么复用旧的键名</b>：八个平台的 <c>ButtonMapper</c> 注册的是
    /// <c>nameof(IButton.IsEnabled)</c>，改成一个新键名要求八个桥同步改注册表 ——
    /// 而它们的映射体本来就读同一个成员，没有一处需要区分"意图"与"合成"。
    /// 键名不变、语义收窄，是本次修复零桥改动的全部原因。
    /// </para>
    ///
    /// <para>
    /// <b>为什么要自己调 Handler 而不是再走一遍 <c>SetValue</c></b>：合成值不是依赖属性
    /// （见 <see cref="IsEnabledEffective"/>），没有"给合成值赋值"这个动作。
    /// 用一个只读成员 + 一处分发代码，换掉"意图 / CanExecute / 合成值"三份状态的同步逻辑。
    /// </para>
    ///
    /// <para>
    /// 去重：合成值没变就不发。少了它，<see cref="IsEnabled"/> 的每一次赋值
    /// （哪怕与上次的合成结果相同，比如命令已不可执行时用户再禁用一次）
    /// 都会让八个平台各写一遍原生启用态。</para>
    /// </summary>
    void NotifyEffectiveEnabledChanged()
    {
        bool effective = IsEnabledEffective;
        if (_lastEffectiveEnabled != 0 && (effective == (_lastEffectiveEnabled == 2))) return;

        _lastEffectiveEnabled = effective ? (byte)2 : (byte)1;
        Handler?.UpdateValue(nameof(IButton.IsEnabled));
    }

    /// <summary>
    /// 内容固有尺寸：<b>显式尺寸优先</b>，缺哪一维才向平台要哪一维。
    ///
    /// <para>
    /// <b>为什么不能像 <see cref="TextBlock"/> 那样纯粹在 Core 里量</b>：
    /// <see cref="IButton"/> 只有 <see cref="Content"/> —— <b>没有字体、没有内边距</b>。
    /// "按钮看起来多大"由平台主题决定（按钮字体、内边距、最小触摸目标都在原生控件里），
    /// 而用框架默认字体去量只是近似；近似值会让 Core 把原生控件放进一个它容不下的框里，
    /// 表现为<b>文字被裁</b> —— 那是比"明显是 0"更难查的一类缺陷。
    /// 所以尺寸只能来自原生控件自己，经 <see cref="IIntrinsicSizeReporter"/> 取。
    /// </para>
    ///
    /// <para>
    /// <b>平台答不出就退回 0</b>（= <c>Button</c> 长期以来的行为）：没实现该接口的桥
    /// <b>行为逐位不变</b>，所以各桥可以逐个接入，不存在"半路上尺寸忽大忽小"的中间态。
    /// </para>
    ///
    /// <para>
    /// <b><c>Stretch</c> 仍然赢，既有用法不受影响</b>：本方法只喂 <c>DesiredSize</c>，
    /// 而 <c>View.ApplyAlignment</c> 里 <c>Stretch → 槽位</c>、与期望值无关 ——
    /// "靠 <c>Grid</c> Star 列 + 默认 <c>Stretch</c> 撑满"的按钮（示例里地址栏那一排就是）
    /// 行为不变。真正变化的是 <c>StackPanel</c> 与 <c>Grid</c> 的 <b>Auto</b> 行列 ——
    /// 那正是这个洞的受害处。
    /// </para>
    /// </summary>
    protected override Size GetNaturalSize(Size constraint)
    {
        // 两维都显式设了 ⇒ 不必问平台（与 TextBlock、以及叶子默认语义一致）。
        if (Width > 0 && Height > 0) return base.GetNaturalSize(constraint);

        var measured = Handler is IIntrinsicSizeReporter reporter && reporter.TryGetIntrinsicSize(out var size)
            ? size
            : Size.Zero;

        double w = Width > 0 ? Math.Min(Width, constraint.Width) : Math.Min(measured.Width, constraint.Width);
        double h = Height > 0 ? Math.Min(Height, constraint.Height) : Math.Min(measured.Height, constraint.Height);
        return new Size(w, h);
    }
}
