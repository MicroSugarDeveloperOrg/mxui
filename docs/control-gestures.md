# 常规控件的默认手势和命令

控件的按键、滚轮和拖动都是可以替换的默认配置。本文列出每个控件的默认手势、对应的命令和交互，以及改键、接管和恢复默认的写法。

选择类控件（列表、表格、标签页、日历等）见[选择请求与可替换的键盘操作](selection-requests.md)，文本编辑见[文本编辑的默认手势和命令](text-editing-gestures.md)，墨迹、停靠、打印等扩展控件见[扩展控件的默认手势和命令](domain-control-gestures.md)。给自己的控件加上同样的能力，见[把控件行为改为可设定](control-behavior-migration.md)。

## 改键、接管和恢复

命令机制在命名空间 `MicroSugar.Mxui.Input`。

- `InputBindings` 保存手势与命令的对应关系。`Clear()` 删除全部绑定，`ResetToDefaults()` 恢复默认。
- `CommandBindings` 在控件的类处理之前执行，可以接管命令；`CanExecute` 返回 `false` 时动作不执行。
- `Interactions` 保存拖动等跨多次输入的交互。`Clear()` 停用并结束当前动作，`Reset()` 恢复默认。
- 控件原有的事件照常触发。会改变选择的操作先发送 `SelectionRequested`。

给分页器重设下一页键位：

```csharp
pager.InputBindings.Clear();
pager.InputBindings.Add(new KeyBinding {
    Gesture = new KeyGesture(Key.F8, GestureModifiers.Primary),
    Command = DrawingPagination.NextPageCommand
});
```

`GestureModifiers.Primary` 同时接受 Ctrl 与 ⌘。命令处理器通过 `e.Key` 读取真实按键：把 `MoveRightCommand` 绑定到 F9 后，订阅者读到的仍是 F9。从左到右、从右到左的方向换算由各控件按布局方向处理。

## 取值和按钮类控件

下表省略命令字段末尾的 `Command`。

|控件|默认手势|命令与说明|
|---|---|---|
|DrawingSlider 与派生滚动条|方向键，PageUp／Down，Home／End，范围模式 Tab／Shift+Tab|IncreaseSmall、DecreaseSmall、IncreaseLarge、DecreaseLarge、ToMinimum、ToMaximum、NextThumb、PreviousThumb。左右键保留物理方向参数，逻辑方向由控件按 RTL、反向和滚动条重写计算。清空 Interactions 会停止当前 DrawingControlDrag，Reset 恢复。|
|DrawingButtonSpinner|Up／Down、滚轮|SpinUp、SpinDown、SpinWheel。子编辑器未消费的保留方向键转交微调控件，滚轮要求焦点在控件内。|
|DrawingNumericUpDown|同上，Enter、Escape|复用 DrawingButtonSpinner 的三个动作，另有 CommitInput 和 CancelInput。编辑器保留键只从本控件的编辑部件转交。|
|DrawingSteps|方向键、Home／End、Space、Enter，可带 Shift|MoveLeft、MoveRight、MoveUp、MoveDown、FirstStep、LastStep、SelectStep、ConfirmStep。方向换算在 HandleKey 中。|
|DrawingPagination|Left／Right、PageUp／Down、Home／End|MoveLeft、MoveRight、PreviousPage、NextPage、FirstPage、LastPage。仅自身和本控件导航按钮参与。|
|DrawingRadioButton|四向，可带修饰键|MoveLeft、MoveRight、MoveUp、MoveDown。仅移动到可用同组项。|
|DrawingColorSpectrum|方向键、Home／End|MoveLeft、MoveRight、MoveUp、MoveDown、ToMinimum、ToMaximum。|
|DrawingColorGradientBar|Left／Right、Home／End、Delete|MoveLeft、MoveRight、ToMinimum、ToMaximum、DeleteSelectedStop。|
|DrawingGridSplitter|方向键，可带修饰键|ResizeLeft、ResizeRight、ResizeUp、ResizeDown。行列和步长由控件判断。|
|DrawingDrawerResizeThumb|同上，Escape|四个 Resize 动作及 CancelResize。边缘方向和限制由抽屉处理。|
|DrawingSplitButton|F4、Alt+Down|OpenDropDown。重复按键不重开。|
|DrawingSplitView|Escape，可带修饰键|DismissPane。仅活动的轻量遮罩可关闭。|

## 导航、弹层与滚轮

|控件|键位与动作|
|---|---|
|DrawingScrollViewer|方向键、Home、End、PageUp 和 PageDown 分别绑定 MoveLeft/Right/Up/Down、MoveFirst/Last、PageUp/Down。与 DrawingTabStripPresenter、DrawingDataGridPresenter 各自有 ScrollWheelCommand。滚到边界后按原规则交给父级。|
|DrawingMenuItem|方向、Home、End、Escape、F10、Return 绑定移动、边界、取消、退出和确认。助记符取原始符号。|
|DrawingToolBar 与 DrawingBreadcrumb|方向、Home、End 在本级导航。工具栏另有 F4、Alt+Down 打开或关闭溢出区。|
|DrawingPickerBase|F4、Alt+Down 切换，Return 提交，Escape 取消。独立子输入不参与。|
|DrawingTreeSelect|F4、Alt+Down 切换，Down、Return、Space 打开。|
|DrawingSegmented|方向、Home、End 移动，Space、Return 确认，保留 Shift。|
|DrawingComboBox|F4、Alt+Down 切换，下上方向打开或移动建议，Space、Return、Escape 按编辑状态打开、提交或取消。|
|DrawingNativeViewHost|Tab 或 Shift+Tab 执行 NavigateNative。|
|DrawingPopup 与 DrawingImagePreview|DismissPopupCommand 默认 Escape，由宿主决定关闭对象。Tab 的焦点导航和失焦关闭不受改键影响。图片预览方向键浏览和缩放，Home 复位。|

## 控件交互与嵌套输入

|控件|默认手势与可替换入口|行为和请求事件|
|---|---|---|
|DrawingRadioGroup|沿用 DrawingListBox 的 MoveLeft、MoveRight、MoveUp、MoveDown、MoveFirst、MoveLast、SelectCurrent。方向、Home、End、Space 可带 Shift。|双轴都可移动，跳过禁用项。键盘和鼠标先发 SelectionRequested，默认 Replace。|
|DrawingSegmented|SegmentMoveLeft、SegmentMoveRight、SegmentMoveUp、SegmentMoveDown、SegmentMoveFirst、SegmentMoveLast、ConfirmInput。|只在当前轴移动。移动先发 SelectionRequested，垂直于当前轴的键可继续路由。|
|DrawingComboBox、DrawingAutoCompleteBox|ToggleDropDown、OpenDropDown、NextSuggestion、PreviousSuggestion、AcceptSuggestion、CancelSuggestion。|编辑器和建议列表按实际绑定转交。弹层列表仅转交切换和提交，普通光标移动由列表负责。组合输入期间不触发。|
|DrawingPickerBase、DrawingTreeSelect|TogglePopup。选择器编辑区还有 ConfirmInput 与 CancelInput，树的检索框以 Down 执行 FocusTree，树内以 Enter 执行 CommitTree。|弹层单独保留时仍可改宿主的绑定。普通选择器弹层默认由 F4 切换，编辑区另接受 Alt+Down。|
|DrawingMenuFlyout、DrawingMenuItem|触发器 Down 或 Alt+Down 执行 OpenFirst，Up 或 Alt+Up 执行 OpenLast。菜单项的上下方向命令也适用于溢出入口。|悬停打开后，子菜单沿所属菜单项路由，由最深层处理。助记符看实际字符。|
|DrawingBreadcrumbItem、DrawingToolBar|面包屑项的 OpenMenu 为 F4 或 Alt+Down。工具栏以 TogglePopup 控制溢出区。|子编辑器保留键优先。|
|DrawingImageView、DrawingImagePreviewPresenter|聚焦时 Enter／Space 执行 ShowPreview。视口的 ZoomWheel 按滚轮方向放大或缩小 1.2 倍。|平移与背景点击使用视口的 DrawingControlDrag，拖过 4 DIP 时不按背景点击处理。|
|DrawingTabHeader、DrawingDataGridColumnHeader|DrawingControlDrag，默认拖过或达到 8 DIP 后重排，标签只认鼠标。|TabClosing、列头 SortRequested 等请求独立触发。关闭按钮与调整列宽的手柄不启动重排。|
|DrawingThumb 及其派生手柄、DrawingSlider、DrawingScrollBar、DrawingColorSpectrum、DrawingColorGradientBar|DrawingControlDrag，默认鼠标左键或触摸、笔接触，允许修饰键。|捕获期间释放其他按钮不结束当前拖动。DragStarted、DragDelta、DragCompleted、Scroll 事件照常触发。|
|DrawingOverlayPopup、DrawingNativeViewHost|弹层通过 DismissPopup 处理 Escape，工厂原生视图保留平台归还的 Escape。Tab／Shift+Tab 通过 NavigateNative 处理。|宿主决定关闭顺序，模态焦点循环与原生输入法的保留键不受影响。|

## 修改拖动手势

拖动手势改在实际接收指针的部件上。下面第一行只允许按住 Shift 拖动手柄。清空交互时会取消当前拖动。对于同时具备按钮行为的页头，单独移除拖动就能保留键盘激活。

```csharp
thumb.Interactions.Find<DrawingControlDrag>()!.Gesture = PointerGesture.Parse("Shift+LeftDrag");
header.Interactions.RemoveAll<DrawingControlDrag>();
header.Interactions.Reset();
```

`DrawingControlDrag` 在按下时匹配设备、修饰键和按键，控件在正常指针处理位置确认拖动。这样列排序和点击仍能观察按下，滚动条的 EndScroll 仍能在释放前后判断拖动状态。应用可在索引 0 插入自定义交互并接管输入。变更交互集合会结束当前动作。
