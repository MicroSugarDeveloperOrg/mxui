# 自绘软键盘使用指南

`DrawingSoftKeyboard` 是在应用界面里绘制的软键盘，可以输入字母、数字、符号，配合可选的输入法还能输入中文全拼。本文说明怎样接入、怎样按焦点自动开关，以及怎样控制系统自带的软键盘。

## 接入选择

| 需求 | 使用方式 |
| --- | --- |
| 保持系统输入 | 不创建自绘键盘，保留编辑器 `UseSystemSoftKeyboard=true` 默认值 |
| 应用内键盘 | 创建 `DrawingSoftKeyboard`，对目标编辑器设置 `UseSystemSoftKeyboard=false` |
| 中文全拼 | 引用 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 中可选的 `Mxui.Input.Pinyin` 扩展，设置 `InputMethod=PinyinInputMethod.Shared`、`Mode=Pinyin` |
| 字母／数字／符号 | 使用 `Latin`／`Numeric`／`Symbols`，无需拼音扩展 |
| 请求系统面板显隐 | 使用 `SoftKeyboard.For(window)`，检查能力和请求结果 |
| 有条件的全局自动显示 | Application 注册 `UseDrawingSoftKeyboard`；AutoShow 默认 false，只在硬件键盘明确不存在、系统面板明确隐藏且有合法编辑焦点时自动显示 |

`UseSystemSoftKeyboard=false` 不创建自绘键盘，不禁用实体键盘或系统 IME。自绘键盘仍是普通逻辑布局内容；默认 Ant Design 模板会按 Phone／Tablet 或真实紧凑视口，把同一按键子树投影到场景底部，宽屏桌面保留内嵌。第三方模板可以用 `DrawingSoftKeyboardViewportPresenter` 选择 Inline／ViewportBottom／Adaptive。`SoftKeyboard.Show()` 请求的是系统面板。

## 最小窗口内容

在已有平台入口与 `MxuiApplication` 的主窗口创建流程中使用：

```csharp
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Input.Pinyin;
using MicroSugar.Mxui.Rendering.Hosting;

static Window CreateInputWindow()
{
    var editor = new DrawingTextBox
    {
        Placeholder = "请输入姓名",
        UseSystemSoftKeyboard = false,
        Height = 44,
    };
    var keyboard = new DrawingSoftKeyboard
    {
        Mode = SoftKeyboardMode.Pinyin,
        InputMethod = PinyinInputMethod.Shared,
    };
    var form = new DrawingStack { Spacing = 8 };
    form.Children.Add(editor);
    form.Children.Add(keyboard);
    var scene = new DrawingScene { Content = form };
    return new Window
    {
        Title = "输入表单",
        Width = 1000,
        Height = 700,
        Content = new DrawingContentView(scene),
    };
}
```

沿项目原有 `UseXxx` 入口注册平台、绘制能力和主题，例如 `UseAntDesignTheme`，或提供自己的模板。没有专门的必需 `UseSoftKeyboard`；应用无需预加载词库、执行批处理、强制布局、转发平台按键或释放页面。窗口由原有应用流程显示。用户先聚焦输入框再输入；需要固定目标时设置 `keyboard.Target=editor`。

完整窗口、MVVM 和 native 混合布局见 [Gallery 共享示例](../Source/Samples/Render/RenderSampleCore/RenderSampleSoftKeyboard.cs)。

## 按焦点自动开关

单个控件的 `AutoHideOnFocusLost` 默认 true，是可用 Style Setter、MXAML 和 MVVM 绑定设置的依赖属性。离开可编辑区域后关闭；从编辑器 A 切换到 B、点击键盘自身、native 焦点交接中的短暂空隙不会让键盘关开一次。窗口停用、卸载和目标失效时会自动清理。设置 false 可保持手动键盘，Escape 仍可关闭；关闭键盘不要求必须先有编辑器焦点，模态边界和系统 IME 组合输入仍优先。

全局自动显示是独立的可选应用策略，不能仅凭 AutoHide 推导：

```csharp
protected override void OnConfigureApplication(ApplicationBuilder builder)
{
    builder.UseAntDesignTheme();
    builder.UseDrawingSoftKeyboard(options =>
    {
        options.AutoShow = false; // 全局默认关闭；允许应用在运行时开启
        options.InputMethodFactory = _ => PinyinInputMethod.Shared; // 可选Input.Pinyin模块
        options.KeyboardFactory = _ => new DrawingSoftKeyboard { Mode = SoftKeyboardMode.Pinyin };
    });
}

// 已注册应用在UI线程修改，不重新Build：
application.GetDrawingSoftKeyboardOptions().AutoShow = true;
```

手动创建键盘无需注册该策略；未调用 Use 的应用不会安装自动显示观察器。`GetDrawingSoftKeyboardOptions()` 对未注册应用明确报错，可选嵌入组件使用 `TryGetDrawingSoftKeyboardOptions(out var options)`。公共配置优先放共享 Application，平台入口的显式配置随后应用。

自动显示要求同一时刻满足：`AutoShow=true`、`IHardwareKeyboardSource.HardwareKeyboard == Absent`、所属窗口 `IsInputPaneVisible == false`、当前窗口与已挂载绘图场景有合法可编辑焦点。Unknown／null 不当作不存在／隐藏，设备形态与收到按键也不证明硬件键盘存在性。系统面板已经显示时不抢占；策略不全局禁用系统 IME。

框架优先复用场景中能服务当前目标的手动键盘；缺少时才懒创建一个保留主题的自动实例。工厂只在需要时执行，InputMethod 为借用对象，不由服务 Dispose；工厂创建的键盘及内部承载随场景释放。自动实例需要包含 DrawingSoftKeyboardViewportPresenter 的主题，只有内嵌呈现的模板仍可手动使用，自动承载不兼容时明确诊断，不覆盖第三方 Template 或自动换渲染后端。

运行时关闭 AutoShow 只收回服务自行打开的键盘，不关闭此前由用户手动打开的键盘。Escape 手动关闭后，同一编辑器／同一焦点周期以及普通帧、能力通知不会自动重弹；切换编辑器或新焦点周期才重新允许自动显示。`AutoHideOnFocusLost=false` 不改变硬件／系统面板条件，但服务不会只因离开编辑器而强制关闭该键盘。

native 编辑器只在同窗口已经有 DrawingScene 时共享承载；多个场景使用单一窗口归属，避免为同一个 native 目标重复创建。没有绘图场景的纯 native 窗口不隐式创建绘图宿主；这类窗口可以手动创建键盘。

## MVVM、目标与动作键

- `Text`、`Target`、`Mode`、`IsShifted`、`IsOpen`、`InputMethod`、`ItemsSource` 和播报开关通过框架绑定使用。`IsOpen`、`SelectedCandidateIndex` 默认双向绑定；无候选时索引为 -1。绑定可以用 `TypedBinding.Create` 的静态 getter／setter，不反射读取业务模型。
- `Preedit`、`Candidates`、`IsBusy`、`InputError` 是呈现状态。自定义 UI 使用 `PressKeyCommand`、`SelectCandidateCommand`、`NextCandidatesCommand`、`PreviousCandidatesCommand` 及 `CanExecute`，不直接维护视觉按钮。
- `Target=null` 跟随所属窗口的 native 文本焦点；明确回到自绘控件后跟随同一场景文本焦点。显式 Target 可固定或绑定切换目标，但不能绕过 Drawer／Modal 输入范围；Next／Previous 不覆盖应用 Target 绑定。
- native TextBox 同样设置 `UseSystemSoftKeyboard=false`，键盘场景须属于对应窗口。native 仍是单行编辑器；其自绘拼音显示在键盘候选区。
- 编辑器提供 `ReturnKey`：Default、Return、Next、Previous、Done、Go、Search、Send。业务动作使用 `ReturnCommand`／`ReturnCommandParameter`，遵守 `CanExecute`。多行自绘输入使用 `AcceptsReturn=true` 和 `ReturnKey=Return`。
- 已有候选时动作键先提交候选，再按一次才执行输入框动作。实体 Enter 需松开再按，防止选词后连续执行原业务命令。

## 拼音与编辑行为

可选离线输入法支持全拼、词语、连续拼音组合、候选翻页；用 `v` 输入 ü，用 `'` 指定音节边界。首次查询按需加载，构建和应用启动不下载词库。来源及许可证见 [SOURCES.md](https://github.com/MicroSugarDeveloperOrg/mxui-extensions/blob/main/Source/Core/Input.Pinyin/Data/SOURCES.md)。不包含云候选、个人学习、模糊音、双拼或手写。

预编辑不提前写入已提交 Text；候选消费部分拼音后保留剩余输入。密码输入绕过拼音候选生成及播报。

| 预编辑期间的操作 | 结果 |
| --- | --- |
| 实体 ASCII 字母／`'` | 按实际文字输入续写拼音，不从虚拟键码猜字符 |
| 左右／上下 | 移动候选，上下每次四项 |
| Home／End、PageUp／PageDown | 首尾选择、候选翻页 |
| Enter／空格 | 提交当前候选；候选未就绪时不落入业务动作 |
| Escape | 首次取消预编辑，再次关闭自绘键盘且保持编辑焦点，随后才回到弹层或业务取消路由；每一步须先释放再按 |
| Backspace、Ctrl／Cmd+Backspace | 删除末尾一个拼音字符、清空拼音 |
| Delete／Ctrl+Delete | 追加输入末尾不向已提交文档继续删除 |
| Ctrl／Cmd+A、C、X、V、Z、Y | 结束自绘预编辑，再按原选区执行编辑器命令 |
| Ctrl+Insert、Shift+Delete、Shift+Insert | 复制、剪切、粘贴 |
| 非拼音文字、外部 Text／RichText 替换、真实系统 IME 接管 | 撤销旧自绘候选，沿对应输入通道处理 |

菜单打开时结束自绘预编辑，随后操作已提交文档。DrawingTextBox 的复制、剪切、撤销、重做 API 使用同一边界。剪切在剪贴板接受写入后才删除原选区；富文本保留样式和撤销快照。迟到的异步剪贴板结果不能覆盖变化后的选区、文档或输入会话。

关闭、切换模式／目标、卸载或目标变为只读／密码时撤销旧会话。异步候选通过取消和版本检查拒绝过期结果，正常应用不管理候选任务与控件订阅。

## 自定义与职责

`ItemsSource` 接受 `SoftKeyboardRow` 集合，每行包含不可变 `SoftKeyboardKey`。键位指定 Label、Text、Kind、Weight、IsEnabled；支持集合变化，更改键位时替换数据。邮箱等业务布局可自行组合键位。

第三方模板必需部件为 `PART_KeyboardPresenter`，类型为 `IDrawingSoftKeyboardPresenter`。可直接使用 DrawControls 中的 `DrawingSoftKeyboardPresenter`，无需引用 Ant Design 样式库，也可自行实现 Presenter。模板负责外观、布局与 `IsOpen` 可见性策略；控件负责输入和会话。默认 Ant Design 主题在 `IsOpen=false` 时隐藏键盘。

自定义 Presenter 从 `IDrawingSoftKeyboardPresentationContext` 读取状态与命令，通过可选 `IDrawingSoftKeyboardCandidateSelectionContext` 读取候选选择，处理挂接／撤销并保持文本逻辑焦点。仅绑定命令不会自动获得通用 Presenter 的长按退格与布局行为。

自定义 `ISoftKeyboardInputMethod.GetCandidatesAsync(preedit, page, pageSize, cancellationToken)` 返回不可变候选页；`ConsumedLength` 是消费的拼音长度，`HasMore` 表示可继续翻页。提供者应响应取消，控件仍拒绝过期结果。公共协议为静态类型，无需反射注册，不妨碍 AOT 发布。

在有界表单中使用 DrawingInputPaneAvoidance 和 DrawingScrollViewer，可在底部键盘或旋转使视口收缩时自动露出当前 caret。文字在首次布局后重排时，框架会等内容实际显示后再完成这次滚动；用户滚动、换焦点、卸载等会取消。应用不需要自己补滚动事件。短横屏底部键盘内部可滚动，默认保留表单空间。

## 长按、播报与系统面板

通用 Presenter 的退格按下立即执行，默认延迟 400 ms 后每 80 ms 重复；移出暂停，释放／取消／卸载等停止。候选具有可访问名称，`AreCandidateAnnouncementsEnabled` 默认 true，候选稳定后请求播报。请求不保证读屏器实际朗读。

业务需要显式控制系统面板时，在 UI 线程调用：

```csharp
var systemKeyboard = SoftKeyboard.For(window);
var capabilities = systemKeyboard.Capabilities;
var result = systemKeyboard.Hide();
bool? visible = systemKeyboard.IsVisible;
```

能力包括 Show、HideKeepingFocus、RequiresUserActivation；结果包括 Unsupported、NoFocusedEditor、Rejected、Submitted。Submitted 仅代表请求提交，IsVisible=null 表示没有可靠观测。显式隐藏保持文本焦点，普通 caret 更新不应立即重新显示。浏览器受能力和用户激活限制；GTK／macOS 不支持显式控制系统面板，自绘键盘仍可使用。

Android 的系统返回操作会先收起已打开的自绘键盘。Android API 33 及以上的返回回调由 MxuiActivity 管理，不提供预测返回动画。
