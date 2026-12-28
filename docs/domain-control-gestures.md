# 扩展控件的默认手势和命令

本文列出墨迹、节点编辑、截图、打印、设计器、停靠、命令面板、资源编辑和属性编辑控件的默认手势、命令和交互，以及 `Viewport3D` 的交互入口。除 `Viewport3D` 外，这些控件都在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的包里。

## 通用规则

- 在 `CommandBindings` 中添加处理器可以接管命令，`CanExecute` 返回 `false` 可以否决。
- `InputBindings.Clear()` 删除手势，`InputBindings.ResetToDefaults()` 恢复。
- 交互集合（`Interactions`、`InkInteractions`、`GraphInteractions`、`SelectionInteractions`、`DockInteractions`、`ViewportInteractions`）的 `Clear()` 删除默认交互，`Reset()` 恢复。修改集合会取消正在进行的拖动。
- 交互的 `OnMoved` 与 `OnReleased` 返回是否已处理，返回 `false` 时事件继续路由。
- `Primary` 匹配 Ctrl 和 ⌘。含主修饰键的快捷键允许附加 Shift、Alt；不检查修饰键的动作接受各种组合。
- 复制、粘贴、剪切、全选、撤销和重做使用 Core 的 `ApplicationCommands`。命令从实际输入读取方向、连按和 Shift 步长。
- 控件原有的请求事件和业务 `ICommand` 照常可用。

下例仅保留重设后的下一页手势：

```csharp
preview.InputBindings.Clear();
preview.InputBindings.Add(new KeyBinding {
    Gesture = new KeyGesture(Key.F8, GestureModifiers.Primary),
    Command = DrawingPrintPreview.NextPageInputCommand
});
```

## 墨迹、节点、截图和打印

命令字段以 `InputCommand` 结尾，下表省略这个后缀。

|控件|默认手势与命令|交互|
|---|---|---|
|DrawingInkCanvas|Escape 取消，Primary+A/C/X/V 选中全部与剪贴板，Primary+Z 撤销、Primary+Shift+Z 或 Primary+Y 重做，Delete 删除，MoveLeft/Right/Up/Down 对应方向键，Shift 步长 10|InkInteractions 承载手写、框选和移动|
|DrawingNodeEditor|同样的选择、剪贴板、历史与取消动作，Delete 或 Backspace 对应 DeleteSelection|命令跳过独立文字编辑器和自有指针输入的子项，GraphInteractions 承载拖动与缩放|
|DrawingCaptureSelector|方向键移动，Shift 配合方向键调整右下角，Escape 对应 CancelGesture|SelectionInteractions 承载选区拖动|
|DrawingPrintPreview|PageUp 对应 PreviousPage，PageDown 对应 NextPage|仅获焦时翻页|
|PrintTemplateDesignSurface|Escape 取消、Delete 删除、Primary+Z/Y 及 Shift+Z 的历史快捷键，方向键移动，Shift 调尺寸|Interactions 的默认拖动处理选取、排序与尺寸拖动。Alt 临时关闭吸附|

## 设计器与停靠区

设计器的命令字段同样以 `InputCommand` 结尾。

|控件|默认手势和命令|交互|
|---|---|---|
|DrawingThemeDesignSurface|Escape 取消拖动，无修饰或带 Shift 的方向键微调，Shift 步长 10|Interactions 的默认拖动用于移动、调整大小和选择，Primary 切换选择，Alt 暂停吸附。装饰层与预览不拦截画布命中|
|DrawingThemeMotionTimeline|Escape 取消，Primary+C/V 复制粘贴，Delete 删除，左右键移动，Shift 扩大步长|默认拖动处理框选、帧移动和播放位置，遵守已有命令的 CanExecute|
|DrawingThemeEasingEditor|Escape 取消|默认拖动选近端手柄，松开调用 CommitCommand，取消不提交|
|DrawingDockWorkspace|Escape 取消或关闭临时面板，Primary+Z/Y 撤销重做，Primary+Tab 切换、加 Shift 反向，Primary+W 关闭且不重复|原生子视图使用工作区同一套绑定，单次命令携带焦点所在的组|
|DrawingDockPresenter 的标签|左右键考虑 RTL，Home/End 首末项，Return/Space 激活。命令为 MoveTabLeftCommand、MoveTabRightCommand、FirstTabCommand、LastTabCommand、ActivateTabCommand，绑定在标签实例上|DockInteractions 的默认拖动观察标签按压。两轴移动绝对值之和超过 6 DIP 开始预览，坐标为 presenter 的 DIP。移除默认项同时停用原生系统拖出|

### 从停靠区拖出系统窗口

原生系统拖出的准备接口只提供修饰键掩码。`DockInteractions` 中默认的 `GestureInteraction<DrawingTabHeader>` 用 `Gesture.Modifiers` 控制标签和浮动组是否允许拖出，默认值为 `None`，即不带修饰键才能拖出。改为 `Shift` 可要求按住 Shift，`null` 接受任意修饰组合。禁用或移除这个交互即禁止默认拖出。窗口内部的拖动用独立的手势判断，不受影响。准备系统拖出不会启动内部预览。

## 命令面板与资源编辑器

- `PalettePresenter` 的搜索框用 Return 执行 `RunSelectionCommand`，Escape 执行 `DismissPaletteCommand`，Up/Down 分别执行 `PreviousResultCommand` 与 `NextResultCommand`。搜索框通过 `RegisterKeyReservation` 让出面板已登记的键，应用自定义的编辑键优先。组合输入不触发。订阅随面板释放。
- `ResourceEditorPresenter` 的 ValueEditor 用 Return 执行 `ApplyDraftCommand`。组合输入、编辑器保留键和 `CanApply` 会限制执行。普通 Return 被宿主保留时不应用，未保留的 Alt+Return 可以触发。
- 两者的 `InputBindings`、`CommandBindings` 都在 presenter 实例上，可清空、改键、否决和恢复。

## 属性编辑器

`DrawingPropertyEditor` 的内建单行文本编辑器用 Return 提交当前字段（`CommitFieldCommand`），Escape 还原草稿（`CancelFieldCommand`）。多行编辑器保留换行，组合输入不执行动作。编辑器按当前绑定通过 `RegisterKeyReservation` 让键，搜索框和自定义编辑器不参加。字段卸载时释放转发和让键订阅。`DrawingPropertyGrid` 立即更新模型，`DrawingAutoForm` 要 Submit 后才写回模型。

## Viewport3D

框架没有内建相机命令。默认工厂 `CreateDefaultViewportInteractions()` 返回空序列，未被接管的事件继续送到指针订阅者。

用 `ViewportInteractions.Add(...)` 登记 `Interaction<Viewport3D>`：在 `OnPressed` 中选择是否接管，`OnMoved` 与 `OnReleased` 跟踪对应指针，`OnWheel` 返回 `true` 时处理滚轮。按住左键先松右键不结束左键拖动。隐藏、解绑、清空集合或 `Reset()` 时，未完成的拖动走 `OnCanceled`。`Reset()` 恢复空集合，应用订阅保持有效。
