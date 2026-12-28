# DrawingUserControl 的内容布局

`DrawingUserControl` 用来编写自绘页面和组合控件。它自动测量并排列一个内容根，页面不需要重写 MeasureOverride 和 ArrangeOverride。

## 使用

```xml
<DrawingUserControl xmlns="http://www.microsugar.com/mxui"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    x:Class="Example.MyPage">
  <DrawingStack Spacing="12">
    <DrawingTextBlock Text="页面标题" />
    <DrawingButton Content="操作" />
  </DrawingStack>
</DrawingUserControl>
```

```csharp
public partial class MyPage
{
    public MyPage() => InitializeModule();
    // 在这里添加业务事件；不需要布局转发，也不必为布局给根面板命名。
}
```

- 父容器给页面分配空间。页面的 Width / Height、Min / Max、Margin 和对齐照常生效。
- 内容根通常是 DrawingStack 或 DrawingGrid，由它排布子控件。
- 尺寸约束在测量内容之前应用；内容根自己的 Margin 与对齐由内容根处理。

`DrawingPanel` 不同：它是绝对布局容器，不自动测量或排列子控件。

## 内容根的数量

- **零个**：自然尺寸为零，显式宽高或最小尺寸仍有效。
- **一个**：自动布局。隐藏的内容不计入自然尺寸，也不参与排列。
- **多个**：布局时抛出 `InvalidOperationException`。普通页面应在外面包一个 Stack 或 Grid；需要绝对定位时包一个 DrawingPanel，由专用的布局代码定位。

Resources、Styles、DataTemplates 和 LogicalOnlyChildren 中的非视觉内容不算内容根。

特殊布局可以重写 MeasureOverride 和 ArrangeOverride，不必调用默认实现。两者都重写后可以使用多个根。

## 所有权

页面借用手动加入的内容根，移除或 Dispose 页面不会 Dispose 它。由 XAML 生成的页面会释放自己创建的节点、资源和样式。
