# 把控件行为改为可设定

写自己的控件，或者把已有控件中写死的按键和鼠标行为改为可替换时，看本文。

原则：控件只提供底层能力。某个按键或手势做什么、选择与标记的规则、点击后的动作，都是可替换的默认配置，应用可以增删、改键、接管、取消和恢复默认。

内置控件的默认手势见[常规控件的默认手势和命令](control-gestures.md)。

## 选择承载方式

| 行为 | 承载方式 | 参照 |
|---|---|---|
| 单个按键或单击、双击、滚轮直接触发一个动作（例如 Delete 关闭标签、Ctrl+A 全选） | **默认绑定 → 路由命令 → 控件类命令实现** | `DrawingTag.CloseTagCommand`、`DrawingExpander.ToggleExpandedCommand` |
| 跨多次输入、有状态的行为（按住再松开、拖动、框选、平移） | **控件的交互列表**（`DrawingElement.Interactions`，按类型登记默认交互） | `DrawingButtonKeyActivation`；图表 `DrawingChart.PlotInteractions` |
| 策略选择（加选／减选／替换、切换显隐、排序方式） | **请求事件**（继承 `InteractionRequestEventArgs`：可改动作、`Cancel`、`Handled`），默认处理在事件之后 | `DrawingChart.PointMarkingRequested`、`LegendItemRequested` |
| 控件固有语义（按钮被激活就触发 Click、文本框能插入文字、拇指能被拖动） | 保留为能力，不做配置 | — |

`DrawingChart` 在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的 `Mxui.DrawControls.Charts` 包里。

## 默认绑定和路由命令

命令机制在命名空间 `MicroSugar.Mxui.Input`，原生视图和绘制元素共用。

1. 在控件上声明命令：`public static readonly RoutedCommand XxxCommand = new("Xxx", typeof(TControl));`
2. 在静态构造函数中登记类实现：`CommandManager.RegisterClassCommandBinding(typeof(TControl), new CommandBinding(XxxCommand, executed, canExecute));`
   - `canExecute` 里写动作的前置条件；只对焦点在控件本身时生效的动作，加 `ReferenceEquals(e.Source, e.Target)`，避免子元素的按键冒泡上来触发。
3. 登记默认手势：`InputDefaults.Register(typeof(TControl), () => new InputBinding[] { new KeyBinding { Gesture = ..., Command = XxxCommand } });`
   - 主修饰键用 `GestureModifiers.Primary`（Ctrl 或 ⌘），不要写死 Ctrl。
   - 如果动作对修饰键宽松（例如“包含 Ctrl 即可”），逐个列出需要的组合，或改用交互。
4. 删除 `OnKeyDown`／`KeyDown +=` 中对应的分支。
5. 单击、双击、右键单击、滚轮触发的动作用 `PointerBinding`（`PointerGesture.Parse("Primary+LeftClick")` 等）；拖动不能用绑定。

应用侧能做的：

- 编辑 `InputBindings` 改键，用 `InputBindings.ResetToDefaults()` 恢复。
- 在元素的 `CommandBindings` 里接管命令。`Handled = false` 时控件默认实现照常执行，`CanExecute = false` 禁用。
- 用 `InputDefaults.Register` 改整个应用的默认手势。

写命令时注意：

- **优先用通用命令。** 复制、剪切、粘贴、全选、撤销、重做、查找用 `ApplicationCommands`；文字编辑用 `EditingCommands`（按字符／按词／按行／按页移动和选择、行首尾、文档首尾、退格、删除、删词、换行、Tab）。控件不要自建同类命令。文档编辑器特有的动作（例如开始编辑、应用源码、移动块）留在控件自己的命令类里。
- **按平台给默认键位。** 按词移动用 `KeyboardConventions.WordModifier`（Windows、Linux 为 Ctrl，Apple 平台为 Option）；Apple 平台上 ⌘+左右到行首尾、⌘+上下到文档首尾。默认绑定工厂按 `KeyboardConventions.Current` 生成，不要把一个动作绑到“方向键 + 任意修饰键”再在处理器里看修饰键分支。
- **读取真实按键。** 需要按键信息时读 `e.Key`（真实修饰键、是否连按），不要按登记的键重新构造 `KeyEventArgs`。
- 事件参数里的 `Source`／`Target` 类型是 `ICommandTarget`，可以强转到控件类型。绘制树没人处理的命令，会继续传到承载它的原生视图和窗口。

## 有状态的交互

1. 写一个继承 `Interaction<DrawingInteractionContext>` 的公开类，按需重写 `OnKey`、`OnKeyUp`、`OnPressed`／`OnMoved`／`OnReleased`、`OnClick`、`OnDoubleClick`、`OnWheel`、`OnHover`、`OnCanceled`。可配置项（键、手势、阈值）做成属性。
   - `OnMoved`／`OnReleased` 返回 `bool`：`true`（默认）吞掉这次移动或松开；返回 `false` 时，路由事件照常传给控件自己的处理器和订阅者，拖动本身不受影响。控件在指针事件里做的默认拖动应放进交互列表；需要让订阅者收到松开时返回 `false`。
2. 控件内部保留状态机等能力，交互只负责“哪个输入触发它”。需要给子类留扩展点时，加受保护的虚方法（参照 `DrawingButton.OnKeyActivationStarted/Ended`，`DrawingRepeatButton` 用它们实现键盘重复）。
3. 在静态构造函数中登记：`DrawingInteractionDefaults.Register(typeof(TControl), () => new Interaction<DrawingInteractionContext>[] { new XxxInteraction() });`
4. 拖动类交互返回 `true` 后默认独占该指针（`OwnsPointerAfterPress`）；只有按下的那个键松开才结束；焦点丢失等情况调用 `CancelInteractions()`。

## 输入顺序

1. 场景先发隧道阶段（`AddHandler(..., DrawingRoutingStrategy.Tunnel)`），已处理则场景级行为与控件都不执行。
2. 冒泡阶段在每个元素上：先该元素的 `InputBindings`（含默认绑定），再该元素的 `Interactions`，再类处理器（`OnKeyDown` 等）和实例处理器。
3. 焦点元素自己的绑定可以拿走它为文字编辑保留的键；祖先的绑定不能。
4. 直接调用元素的 `OnKeyDown`／`OnKeyUp`／`OnPointer*`（不经场景）时，在入口执行同样的绑定与交互，每次输入只执行一次。

## 检查改造结果

- **默认行为不变**：改造前后，同一组按键、点击、选择的结果一致。
- **可设定**：清空、改键、增加、接管（`CommandBindings`）、取消（`CanExecute = false` 或请求事件 `Cancel`）、恢复默认（`ResetToDefaults` 或 `Interactions.Reset()`）各有测试。
- **平台**：Mac 上主修饰键为 ⌘。
- **文档**：写明默认手势、命令名、交互类名与请求事件。

## 旧名称对照

使用过早期预览版的代码，按下表改名：

| 旧名（DrawControls） | 现名（`MicroSugar.Mxui.Input`） |
|---|---|
| `DrawingRoutedCommand` | `RoutedCommand` |
| `DrawingCommandBinding`／`DrawingCommandBindingCollection` | `CommandBinding`／`CommandBindingCollection` |
| `DrawingCommandManager` | `CommandManager` |
| `DrawingInputDefaults` | `InputDefaults` |
| `DrawingExecutedEventArgs`／`DrawingCanExecuteEventArgs` | `ExecutedRoutedEventArgs`／`CanExecuteRoutedEventArgs` |
