# 鼠标指针与状态样式

自绘控件的鼠标指针由 `DrawingElement.Cursor` 设置，取值是 `CursorShape`，可以像其他外观属性一样写在主题和样式中。原生控件使用 `View.Cursor`。不需要额外的 Use 注册。

## 设置方式

在控件的 ControlTheme 中声明正常和状态指针，例如：

```xml
<Setter Property="Cursor" Value="Hand" />
<Style Selector="^:disabled">
  <Setter Property="Cursor" Value="No" />
</Style>
```

普通应用样式也可以设置 `DrawingElement.CursorProperty`。属性遵守主题、样式、模板与本地值的优先级；例如本地 `button.Cursor = CursorShape.Arrow` 会覆盖上述主题。

`null` 表示向视觉祖先查找，`Default` 明确请求平台默认指针，两者含义不同。

## 默认主题的指针

Ant Design 主题中：

- 按钮、切换按钮、复选框、单选按钮、开关、页签、下拉选择、分段控件、滑块等使用 Hand。
- 输入框使用 IBeam。
- 普通 Thumb 使用 SizeAll。
- 禁用状态统一为 No。
- 正在加载的按钮和开关使用 Default，同时禁用时以禁用状态为准。

停靠扩展的分隔条带有 `dock-split-horizontal`／`dock-split-vertical` 样式类，分别使用左右和上下调整指针，应用样式可以覆盖。

## 指针怎样确定

- 禁用的控件不响应点击、键盘和焦点，但仍会显示自己的指针。
- 禁用控件的模板内部元素不会覆盖控件本身的禁用指针。
- 查询遵守可见性、IsHitTestVisible、变换、裁剪和视觉顺序。
- IsEnabled、祖先禁用状态、CanExecuteChanged、样式和本地 Cursor 变化后，指针自动更新，不需要再次移动鼠标。鼠标移出场景后恢复宿主指针。
- 拖动捕获期间，指针仍取决于鼠标实际所在的元素，不强制跟随被捕获的元素。

## 平台差异

| 平台 | 说明 |
| --- | --- |
| WinForms | 支持，软件与 GPU 绘制相同 |
| GTK3／GTK4 | 支持，使用 GDK 指针；图案随光标主题变化 |
| WinUI | 支持 |
| Android | API 24 及以上，使用鼠标时生效 |
| macOS | 支持；Wait／SizeAll／Help／UpArrow 使用近似图案 |
| Wasm | 支持，使用 CSS cursor |
| iOS | 不支持设置系统指针形状 |

操作系统不同，同一形状的图案可能不同。
