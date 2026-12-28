# 文本编辑的默认手势和命令

本文说明文本框、可选择文字、软键盘和文档编辑器的默认键位，以及怎样改键和接管命令。

在编辑器的 `InputBindings` 上修改手势，在 `CommandBindings` 上处理命令。复制等通用动作来自 `ApplicationCommands`，移动和删除等细分操作来自 `EditingCommands`。`Primary` 对应 Ctrl 或 ⌘。

## DrawingTextBox

|按键|动作|
|---|---|
|Primary+A|全选|
|Primary+C、X、V|复制、剪切、粘贴|
|Primary+Z|撤销|
|Primary+Shift+Z 或 Primary+Y|重做（Primary+Y 不用于 Apple 平台）|
|方向键、PageUp／PageDown|移动、翻页；加 Shift 扩选|
|到行边界、文档边界，按词移动|见下面的平台差异|

换行、Tab、退格、删除和只读条件由编辑器执行。

给全选加一个键位，其余命令不变：

```csharp
editor.InputBindings.Add(new KeyBinding {
    Gesture = new KeyGesture(Key.F8), Command = ApplicationCommands.SelectAll
});
```

`InputBindings.Clear()` 移除手势，`ResetToDefaults()` 重建默认键位。应用可以在 `CanExecute` 否决命令，或在 `Executed` 里处理并设置 `Handled`。

宿主通过 `RegisterKeyReservation` 声明需要保留的键，编辑器的默认绑定会让出这些键（按 `IsDefault` 和 `YieldsDefaultKey` 判断）。应用手工添加的绑定不受让键限制。组字期间的按键仍归输入法。

## 平台差异

绘制文本编辑器从 `TextEditingGestures.CreateBindings()` 取默认键位：

|动作|Apple 平台|其他平台|
|---|---|---|
|按词移动|Option+左右|Ctrl+左右|
|到行首、行尾|⌘+左右|Home、End|
|到文档首、尾|⌘+上下|Ctrl+Home、Ctrl+End|

Shift 配合这些方向动作扩选。原生 `TextBox` 使用同一张默认键位表，也可以用命令编程编辑。

## DrawingTextBlock

可选择且获焦时使用同一组选择、移动和复制命令。文字是只读的，改键不会增加编辑能力。拖选不受改键影响。

## DrawingSoftKeyboard

Escape 对应 `DismissCommand`。先处理预编辑，释放前的重复按键不会再次关闭。只向当前键盘转交它可以处理的 Escape。

## DrawingDocumentView 和 DrawingMarkdownEditor

这两个控件在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的 `Mxui.DrawingDocuments` 包里。

- 文档：Primary+F、F3、Shift+F3 分别对应 Find、FindNext、FindPrevious，F2 开始编辑，Escape 结束。文档选择与编辑共用 `EditingCommands`。
- Markdown 源码：Primary+Enter 应用，Alt+Up／Down 移动块。
- 动作是否可用取决于编辑会话、选区和焦点。内联编辑器、查找栏和大纲的局部快捷键绑定在对应子控件上。
