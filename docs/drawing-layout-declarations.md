# 枚举、整数与布局附加属性

本文说明怎样在 XAML 和 CSS 中写整数、枚举值，以及 DrawingGrid.Row 这类附加属性。枚举使用 Core 的 Orientation、ImageStretch/ImageSampling 和 Rendering 中的文本布局枚举，没有自绘专用的重复类型。

## 可以声明的属性

- 整数（有符号 Int32）：ZIndex、DecodePixelWidth/DecodePixelHeight，以及 DrawingGrid.Row/Column/RowSpan/ColumnSpan。
- `Orientation`：DrawingStack 与原生 Stack。原生 Stack 只支持 XAML 属性赋值，不接入自绘样式。
- `ImageStretch`、`ImageSampling`：DrawingImageView.Stretch/Sampling。
- `TextLayoutWrapping`、`TextLayoutAlignment`、`TextLayoutTrimming`、`TextLayoutDirection`：DrawingTextBlock.Wrapping/TextAlignment/Trimming/Direction。

应用不需要为这些成员维护 symbols。

```xml
<DrawingGrid xmlns="urn:mxui:drawing"
             xmlns:d="using:MicroSugar.Mxui.DrawControls">
  <DrawingStack d:DrawingGrid.Column="1" Orientation="Horizontal" Spacing="8">
    <DrawingTextBlock Text="Layout" ZIndex="2" TextAlignment="Center"
                      Wrapping="Wrap" Trimming="WordEllipsis" Direction="Auto" />
  </DrawingStack>
</DrawingGrid>
```

附加属性支持无前缀 `DrawingGrid.Column` 和有效 `using:`/XmlnsDefinition 命名空间限定。命名空间必须解析到实际登记的附加属性拥有者。嵌套 DrawingGrid 上的 DrawingGrid.Row 仍按附加属性处理。可以使用附加属性的目标类型由元数据列出，自定义库类型需要显式补充目标声明。

混合 Window/UserControl 中的 DrawingScene 也可以使用这些附加属性。

## 样式、资源与绑定

XAML 对象、模板、Style/ControlTheme Setter 和 CSS 使用相同的转换规则。CSS 接受枚举名称及 kebab-case 写法，例如 `uniform-to-fill`、`no-wrap`。整数只接受十进制有符号常量，拒绝溢出、小数、指数、calc 和代码表达式；枚举拒绝数字、未知项与 flags 列表。属性自身的取值范围由 BindableProperty 在运行时校验，例如 Grid 索引、跨度及解码尺寸。

```css
:root {
  --axis: orientation(horizontal);
  --layer: integer(2);
}
DrawingStack { orientation: var(--axis, vertical); z-index: var(--layer, 0); }
DrawingTextBlock { grid-column: 1; grid-row-span: 2; text-alignment: center; }
```

CSS 自定义变量中的裸数字是 double。整数和枚举变量使用显式类型函数：integer、orientation、image-stretch、image-sampling、text-layout-wrapping/alignment/trimming/direction。输出是已类型化的静态对象，无运行时 CSS 文本转换；变量值必须匹配目标属性类型，不能将裸数字变量隐式截断为整数。

资源字典可声明 `<x:Int32 x:Key="layer">2</x:Int32>` 和 drawing 命名空间中的 `<Orientation x:Key="axis">Horizontal</Orientation>` 等上述枚举元素；StaticResource/DynamicResource 保持类型检查。整数和上述枚举也可用于登记的标量集合、x:Static、DataContext/source 绑定及静态转换器。整数与 double、以及不同的枚举之间都不能互相代替。

可空标量支持 x:Null，例如 DrawingTextBlock 的 MaxLines 和 LineHeight；Language 也可以声明。

## 限制

不支持 flags 枚举。第三方枚举的自动发现见 [XAML 类型自动发现](drawing-xaml-type-discovery.md)。

## 示例和相关文档

RenderSampleWindow 的布局区域和 RenderSampleWindow.mxcss 演示 Grid 列声明、两种 Stack 方向、文字枚举，以及用局部整数覆盖 CSS 变量。Grid 的行列定义见 [Grid 行列定义](drawing-grid-declarations.md)。
