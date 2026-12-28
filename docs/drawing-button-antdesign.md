# DrawingButton：Ant Design 外观、加载状态与焦点装饰

`DrawingButton` 是自绘按钮。控件层提供内容、命令、激活和加载状态；默认主题提供 Ant Design 的外观、尺寸、形状和动效，
设计参考 [Ant Design Button](https://ant.design/components/button/)，命令、绑定、模板、样式和帧时钟使用 Mxui 自身的实现。
不支持 Ant Design 的完整 Color × Variant / 预设颜色矩阵、加载显示延迟和加载图标宽度进出动画。

## 使用

```csharp
var submit = new DrawingButton { Content = "提交", Command = viewModel.Submit };
submit.StyleClasses.Add("primary");
submit.SetBinding(DrawingButton.IsLoadingProperty,
    new TypedBinding<MyViewModel, bool>(viewModel,
        static m => m.IsLoading, nameof(MyViewModel.IsLoading)));

ButtonAssist.SetSize(submit, ButtonSize.Large);
ButtonAssist.SetShape(submit, ButtonShape.Round);
ButtonAssist.SetIsBlock(submit, true);
ControlAssist.SetInnerLeftContent(submit, myIcon);
```

| 外观选项 | 对应设置 |
| --- | --- |
| 默认 / 主要 / 虚线 / 文字 / 链接 | 无 class / `primary` / `dashed` / `text` / `link` |
| 危险操作 | 上述外观组合 `error` |
| 幽灵 | 默认、主要、虚线外观组合 `ghost`，用于有色背景 |
| Small / Medium / Large | `ButtonAssist.Size`：24/32/40 高度，字号 14/14/16 |
| 默认 / 圆形 / 胶囊 / 直角 | `ButtonAssist.Shape`：Default/Circle/Round/Square |
| 纯图标 | `ButtonAssist.IsIconOnly=true`；补充 `AutomationName` |
| 充满可用宽度 | `ButtonAssist.IsBlock=true`，也可用本地 HorizontalAlignment |
| 图标间距 | `ButtonAssist.IconGap`，默认 8 |

上述附加属性均可绑定；也提供 `small`、`large`、`circle`、`round`、`icon-only`、`block` class 简写，`right-angle` 对应 Square。
另有 `error`、`warning`、`success` 状态 class。

按钮默认按内容宽度排列，显式使用 Block 才拉伸。空插槽不留间距，整体内容按宿主内容对齐排列，支持 RTL。
普通按钮使用动态 `antd.surface` 表面色；危险描边和危险文字按钮使用相应文字色；文字/链接禁用时保持透明背景。
主要按钮保留 1px 边框，使不同外观的内容盒尺寸一致。

## 加载状态

- `DrawingButton.IsLoading` 是控件层可绑定业务状态，输出 `:loading`。
- `IsEnabledEffective` 只反映继承的有效输入状态和 `Command.CanExecute`，不受加载影响。
- `CanActivate = !IsLoading && IsEnabledEffective`；点击、键盘、访问键、快捷键、语义激活和命令入口均检查它。加载时取消尚未完成的按下交互，不把普通按钮的加载态当作禁用态。
- 切换、重复、分裂和单选按钮继承的激活入口也遵守加载状态。Switch 不同：加载时有效状态为禁用。
- Switch 的加载属性与基类是同一属性，经基类绑定和经 Switch 绑定得到同一个值。`DrawingSwitch.IsLoadingProperty` 字段的泛型 owner 类型是 `DrawingButton`。

加载时默认图标替换前置插槽，但不会销毁用户图标。加载期间命令仍需有自己的业务重入策略，尤其是在命令可从其他入口调用时。
框架不会替 ViewModel 启动任务或决定何时完成请求。

## 模板与样式的边界

- `AntDesignButtonContent` 只负责默认模板中的尺寸、形状和插槽布局；`AntDesignButtonLoading` 只负责默认加载图标；输入与命令不依赖这两者。第三方可仅提供自己的模板，不引用 Ant Design Styles。
- 外观贡献采用 provider 优先级，不向宿主写本地值；模板退休或卸载时撤销贡献。应用本地尺寸、颜色、圆角等优先。
- 修改模板的代码应通过 NameScope 查找 `PART_Container`／`PART_FocusAdorner`，不要假设 TemplateRoot 必须为某个边框类型。

背景/边框/文字过渡、点击波纹与加载旋转均在 Styles/模板层；普通和主要按钮带轻微阴影。加载旋转使用共享 `IDrawingFrameClock`，没有独立计时器。
全局关闭动效或减少动效时，保留静态加载图标和输入控制。完成、隐藏、卸载、替换模板或 Dispose 时停止相关帧订阅；重新显示后按当前动效偏好恢复。

## 焦点提示

键盘焦点使用外侧 2px 轮廓，与按钮之间留空隙，不改变布局边框宽度。

- 普通字母、数字、修饰键、孤立松键及 IME 按键不会把鼠标焦点改为键盘焦点。
- Tab、方向键、Home／End、PageUp／PageDown、Enter／空格激活，以及实际命中的助记键／键盘菜单与输入会话入口会显示键盘焦点提示。
- 已经通过键盘导航建立的提示不会因随后打字或单纯移动鼠标而被清除。
- 启动时还没有输入来源；首次鼠标进入／移动后，不为自动恢复的逻辑焦点显示键盘外框。

### DrawingFocusAdorner

`DrawingFocusAdorner` 继承 `DrawingAdorner`，可放在控件模板中，或交给 `DrawingAdornerLayer`。它只绘制装饰，不抢焦点、不接收命中、不创建计时器，不需要 Use 注册。
它的期望尺寸为零，不挤压被装饰内容；外侧绘制范围计入 LocalInkBounds。

默认按钮模板将它作为独立的 `PART_FocusAdorner`，由 `:focus-visible` 样式控制显示，点击波纹由 AntDesignInteractionBorder 负责。
主题可修改 BorderBrush、BorderThickness、CornerRadius、Offset（轮廓内缘距目标边界的 DIP 间隔），可使用渐变／图片笔刷或 Child 承载其他视觉，
也可在自定义模板中完全省略该部件，它不是必需部件。FocusIndicatorBrush 提供默认颜色。
AntDesignInteractionBorder 的外框属性仍可供自定义模板使用，默认按钮模板不依赖它们。

例如，自定义模板使用重叠布局承载内容与装饰，并让样式控制显示：

```xml
<d:DrawingGrid ClipToBounds="False">
  <!-- 放入自己的按钮内容／边框模板 -->
  <d:DrawingFocusAdorner x:Name="PART_FocusAdorner" IsVisible="False"
      BorderBrush="{TemplateBinding FocusIndicatorBrush}" BorderThickness="2"
      Offset="2" CornerRadius="{TemplateBinding CornerRadius}" />
</d:DrawingGrid>
<!-- 此 Style 放在控件主题中 -->
<Style Selector="^:focus-visible /template/ d|DrawingFocusAdorner#PART_FocusAdorner">
  <Setter Property="IsVisible" Value="True" />
</Style>
```

DrawingAdornerLayer 可以将装饰单独放在覆盖层，目标的父节点与所有权不改变。

`IsInset` 默认 False，描边画在目标外侧。True 将描边完整放在目标内部，Offset 表示向内间隔，LocalInkBounds 不扩张；
尺寸小到容不下描边时跳过绘制。列表、菜单和尺寸较小的部件用它避免父级裁剪：

```xml
<d:DrawingFocusAdorner x:Name="PART_FocusAdorner" IsVisible="False"
    IsInset="True" Offset="1" BorderThickness="1"
    BorderBrush="{DynamicResource antd.focus}"
    CornerRadius="{TemplateBinding CornerRadius}" />
```

### 其他控件

ToggleButton、CheckBox、RadioButton、Switch、Thumb、CalendarDayButton、TabHeader、MenuItem、SplitButton、ComboBox、ListBox、DataGrid、Expander、ColorSpectrum、Segmented 和 Steps 的默认键盘焦点框也使用独立的 DrawingFocusAdorner。
焦点不覆盖控件的 BorderBrush／BorderThickness，选中、展开、错误和应用指定的边框保留各自状态。
复选／单选只装饰指示器，Segmented 的装饰随选中指示器移动，Steps 只装饰当前步骤。

输入框的编辑光晕、复合输入控件的 focus-within 边框、Slider／ColorSlider 的手柄提示，以及 Carousel 导航透明度各有自己的表现，不使用矩形框。

## 为外侧装饰预留空间

外侧焦点轮廓和水波纹仍受父级裁剪。**放在滚动视口、虚拟化行或其他裁剪容器中的按钮，要在布局中为外侧装饰留出空间。**
水波纹最大 6 DIP，因此给按钮设置 6 DIP 外边距即可；使用固定 ItemExtent 或 ItemHeight 时，把外边距计入行高，例如 36 DIP 高的按钮使用 48 的 ItemExtent。
不在裁剪容器中的行布局可以关闭边界裁剪。第三方模板若向布局边界外绘制装饰，也应计入相应空间。
部分滚出视口的条目仍按视口裁剪。

## 示例

共享示例的 Button 分类使用 `RenderSampleButtons`：五类外观、危险、禁用、三档尺寸、圆形和胶囊、图标插槽、Ghost、MVVM 加载、加载矩阵和 Block。
