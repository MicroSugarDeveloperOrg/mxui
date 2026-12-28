# 选择请求与可替换的键盘操作

列表、表格、树、标签页和日历在改变选择之前发送 `SelectionRequested`，应用可以改写、取消或接管这次选择。键盘操作都是命令，可以改键。

## 处理选择请求

`DrawingSelectionRequestedEventArgs` 的成员：

- `Item`、`Index`、`AnchorIndex`、`ColumnIndex` 表示目标与锚点，未指定的索引为 -1。
- `Modifiers` 是输入上报的修饰键。
- `Action` 是将要执行的动作：Replace（替换）、Toggle（切换）、Extend（扩展）、AppendRange（追加范围）、MoveCurrent（只移动游标）或 SelectAll（全选）。可以改写。
- 设 `Cancel` 取消，或自行处理并设 `Handled`。

取消订阅即恢复默认策略。编程调用 `Select` 和 `SelectAll` 不会发送请求。

## 改键及恢复

`DrawingListBox` 的命令字段为 MoveLeft、MoveRight、MoveUp、MoveDown、MoveFirst、MoveLast、PageUp、PageDown、SelectCurrent、SelectAll、Accept，均以 `Command` 结尾。表格另有 `CopyCommand`、`PasteCommand` 和编辑命令，标签页另有 `CycleTabCommand` 与 `CloseTabCommand`。

下面将列表的下一项改到 F8，最后一行恢复默认：

```csharp
list.InputBindings.Clear();
list.InputBindings.Add(new KeyBinding {
    Gesture = new KeyGesture(Key.F8),
    Command = DrawingListBox.MoveDownCommand,
    AllowRepeat = true
});
list.InputBindings.ResetToDefaults();
```

- `CommandBindings` 在类处理器之前接管。`CanExecute` 返回 `false` 禁用动作，`Executed` 中将 `Handled` 设为 `false` 可继续路由。
- `RoutedCommand` 和 `CommandBinding` 在 `MicroSugar.Mxui.Input` 下。SelectAll、Copy、Paste 与 `ApplicationCommands` 共用同一个对象。
- 命令参数的 `Key` 是真实输入。把 F8 绑到 `MoveDownCommand` 后，虚方法收到原始 F8 事件，内置导航仍向下。选择的扩展与切换读取当次事件的修饰键。
- `Primary` 匹配 Ctrl 或 ⌘。标签页快捷键要求二者恰好一个，关闭标签不接受 Shift。

## 各控件的默认行为

### DrawingListBox

鼠标按下、触摸或笔轻点、空格及导航选项在改动前发送请求。

|输入|动作|
|---|---|
|普通选择|Replace|
|切换模式或 Primary 选择|Toggle|
|Shift|Extend|
|Primary+Shift|AppendRange|
|Primary+方向键|MoveCurrent，仅移动游标|
|Primary+A（多选）|SelectAll|

横向布局和 RTL 的方向由列表换算。

### DrawingDataGrid

沿用列表的 `SelectionRequested`。单元格操作还报告目标列与锚行，Shift 导航扩展范围，Primary+A 选择所有单元格。拒绝按下请求后不启动框选。

### DrawingDataGridColumnHeader

Alt+Down 默认绑定 `OpenFilterCommand`，允许同时按 Shift、Primary。激活列头时在 LeftClick 后发送 `SortRequested`，按住 Shift 时 `Append` 默认为 `true`。可修改 `Append`，或设 `Cancel`、`Handled`。

### DrawingTabControl

标签头选择、方向键、Home、End、Primary+Tab 与 Primary+Shift+Tab 提出 Replace。取消后不执行默认选择。点击标签头的请求不带物理修饰键，键盘路径保留原始修饰键。

### DrawingTreeView

使用列表的方向、首尾、翻页、空格、全选及确认命令。左右键按阅读方向展开、折叠或移到父子节点。Enter 切换展开，Primary+A 只选可见且启用的项。请求指向当前可见行；回调导致该行过期时放弃默认操作。

### DrawingTreeDataGrid

方向键、Home、End、PageUp、PageDown 和 Primary+A 复用列表命令。F2、Esc、Tab 复用表格的 `BeginEditCommand`、`CancelEditCommand`、`AdvanceCellCommand`，Enter 使用 `AcceptCommand`。请求提供可见行、模型与列，Shift 扩展，指针 Primary 切换，Primary+Shift 追加范围。

### DrawingCalendar

方向键移动一天或一周，Home、End 移到月初或月末，PageUp、PageDown 翻月，Enter 确认，Escape 通过 `ReturnToMonthCommand` 回到月视图。日期选择请求的 `Item` 为 `DateTime`，`Index` 为 -1。按 Shift，或启用两次轻点选范围时可扩展。多段选择模式下点击扩展保留已有区间。

### DrawingMultiSelect

上下键移动候选，Enter 提交，关闭搜索时空格可提交。F4 与 Alt+Down 切换弹层，Esc 关闭，空查询下 Backspace 删除最后一个允许移除的值。提交候选在变更前发送 Toggle 请求，可改成 Replace。`Item` 为候选值，`Index` 为当前候选序号。
