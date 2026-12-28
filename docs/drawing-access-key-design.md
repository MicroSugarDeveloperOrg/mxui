# 自绘助记符（AccessKey）

助记符让用户用 Alt+字母激活按钮、勾选框等控件。写法沿用 Avalonia 的习惯：`_Save` 中的 `S` 是助记符，`__` 表示一个普通下划线。

## 使用

```xml
<DrawingButton Content="_Save" />
<DrawingContentPresenter Content="_Save" RecognizesAccessKey="True" />
<AccessText Text="File__name (_N)" ShowAccessKey="True" />
```

- DrawingButton 默认识别助记符。Ant Design 的 Button、CheckBox、RadioButton 的主内容已开启识别。
- 普通 `DrawingContentPresenter` 默认不识别。设置 `RecognizesAccessKey=True` 后，没有 DataTemplate 的字符串会显示为 `DrawingAccessText`。显式模板和借用的控件优先，不会被改写。
- `AccessText` 是 XAML 中的内置别名，实际类型是 `DrawingAccessText`。使用 `using:MicroSugar.Mxui.DrawControls` 时请写实际类型名。
- CSS 支持 `show-access-key` 和 `recognizes-access-key`。
- 首个未转义的下划线决定助记符，末尾的下划线和后续的单下划线保留。识别以文本元素为单位，不拆分代理对。
- `DrawingLabel.Target` 指定的控件会在按下标签的助记符时获得焦点，但不会被激活。

`DrawingAccessText` 继承 DrawingTextBlock，保留原始 `Text`，测量和绘制时去掉助记符标记。下划线的位置来自后端的真实文本范围。后端不支持时只省略下划线，文字和助记符仍然有效。独立使用时它有自己的默认主题，在内容呈现器内生成时沿用内容宿主的外观。

## 按键行为

- 由当前有焦点的场景处理 Alt+键，不影响其他 DrawingScene。修饰键由 `DrawingScene.AccessKeyModifiers` 设置，默认为 Alt。
- 按下 Alt 显示提示，松开 Alt、按 Escape、按下指针或失去焦点时清除提示。
- Ctrl+Alt 和 Command+Alt 不激活助记符，以避免与 AltGr 冲突。
- 焦点控件已处理的键优先。按键重复只会被消费，不会再次点击。
- 只有一个目标时激活它，按钮执行原有的 OnClick 和 Command，并标记 `IsKeyboardOriginated`。多个目标使用相同助记符时只轮换焦点，不执行操作。
- 目标没有专用处理时，焦点交给最近的可聚焦祖先。
- 隐藏、禁用、已释放或移出场景的控件不匹配。模板中 `IsHitTestVisible=False` 的层不影响键盘识别。
- 按钮的自动无障碍名称会去掉标记，`AutomationName` 优先。

### 字母与键盘布局

平台按键事件没有提供 `KeyEventArgs.KeySymbol` 时，只识别 A–Z 和 0–9，不猜测 Unicode 或输入法字符。需要识别与键盘布局相关的字符时，由平台桥提供 `KeySymbol`，或者调用场景的 `ProcessAccessKey`。

## 自定义处理

匹配的文本先冒泡 `DrawingAccessKeyHandler.AccessKeyPressedEvent`，控件或第三方模板可以在这里指定 `Target`，或设置 `FocusOnly` 只移动焦点。随后向目标冒泡 `AccessKeyEvent`。用 `DrawingTree.AddHandler` 注册处理器，不再需要时释放。

场景只在按下助记符时查找匹配的控件，不需要注册或注销控件。更换模板、修改文字和回收容器都会自动反映到下一次按键。

Core 的 `AccessKeyText.Parse` 可以单独使用，提供显示文本、助记符及其在显示文本中的 UTF-16 范围。

## 示例

RenderSampleAccessKeys 演示了保存、勾选、重复助记符、动态改名、禁用、关闭识别和下划线转义。

## 限制

助记符不跨表面工作，没有窗口级的全局助记符，也不提供完整的 Avalonia AccessKeyHandler API。

参考：[Avalonia AccessText](https://docs.avaloniaui.net/api/avalonia/controls/primitives/accesstext)、[ContentPresenter.RecognizesAccessKey](https://api-docs.avaloniaui.net/docs/P_Avalonia_Controls_Presenters_ContentPresenter_RecognizesAccessKey)、[AccessKeyHandler 源码](https://github.com/AvaloniaUI/Avalonia/blob/master/src/Avalonia.Base/Input/AccessKeyHandler.cs)。
