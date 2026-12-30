# 从 WPF ShaderEffect 迁移到 Mxui

macOS 和 GTK 的 Gallery 可用 `--gpu2d` 启动，Wasm 可设置 `MXUI_GALLERY_GPU=1`。
在 Gallery 搜索“着色器效果”。用支持自定义着色器的 GPU 后端打开，拖动四个滑块，勾选旋转预览，观察效果是否随图像一起转动。软件渲染显示原图。可直接查看[页面代码](../Source/Samples/Gallery/GallerySampleCore/Views/Pages/ShaderEffectsPage.cs)和[四个源文件](../Source/Samples/Gallery/GallerySampleCore/Shaders)。

## 从一个参数开始

在项目里新建 `Fade.mxshader`。用 `Mxui.Sdk` 的应用不用任何设置。共享工程和类库引用 `MicroSugar.Mxui.Drawing.Style.Compiler` 包（多项目模板已经引用），文件就会自动编译。1.0.0-rc.3 起可用。

```hlsl
param float Amount = 0.5;
float4 Main(float2 uv)
{
    return Source(uv) * (1.0 - Amount);
}
```

生成器用项目的根命名空间和文件名生成 `FadeEffect`。以下代码假定 preview 是 DrawingBorder，slider 的范围为 0 到 100。效果值不可变，更新参数时替换效果。若控件还使用其他效果，需要一起放入链中。

```csharp
void Apply() => preview.Effects = new DrawingEffectChain(
    new FadeEffect(slider.Value / 100.0));
slider.ValueChanged += (_, _) => Apply();
Apply();
```

输入颜色已经预乘透明度。例中四个通道一起缩放，滑块为 0 时保留原图，100 时完全透明。

## 对照表

| WPF 写法 | Mxui 写法和限制 |
| --- | --- |
| `UIElement.Effect` 和派生自 `ShaderEffect` 的类 | 把生成的 `DrawingShaderEffect` 放入 `DrawingElement.Effects` 的 `DrawingEffectChain`。 |
| `Input`、`RegisterPixelShaderSamplerProperty`、`tex2D(Input, uv)` | `Source(uv)` 读取当前图层。额外输入声明为 `image Night;`，用 `Night(uv)` 采样，构造时传入 DrawingImage。最多三张额外图片，不接受任意 WPF Brush 或寄存器绑定。 |
| `PixelShaderConstantCallback(n)`、`register(c0)` | 声明 `param float Amount = 0.5;`，按生成的构造函数传参。数字参数合计最多 64 个分量，不手排常量寄存器。 |
| `DdxUvDdyUvRegisterIndex` | 没有对应的导数寄存器。若只是沿局部 X 轴偏移一个纹素，可由宿主传入实际纹理宽度的倒数作为参数。它不能替代旋转、缩放、倾斜后的屏幕空间偏导数。依赖精确导数的算法需重写。 |
| `PaddingLeft/Top/Right/Bottom` | 用 `new FadeEffect(0.5) { Padding = new Thickness(8) }` 为向外采样预留逻辑尺寸。仍受上级裁剪和图层预算限制，不改变布局。 |
| `PixelShader.UriSource` 指向编译后的 .ps 文件 | 把原始算法改写成 .mxshader，由构建任务生成类型及后端代码。不加载 WPF 字节码，只有 .ps 文件时需要找回源码或重新实现。 |
| `fxc /T ps_3_0 /E main`、`float4 main(float2 uv : TEXCOORD) : COLOR` | 使用固定入口 `float4 Main(float2 uv)`。去掉 profile、语义标记和寄存器声明。可使用 float 向量、lerp、saturate 和固定上限循环，不能直接嵌入完整 HLSL、动态循环或顶点程序。 |

两图过渡示例的核心是 `mix(Source(uv), Night(uv), Amount)`。迁移时先检查 0 和 1 两个端点，再检查中间值及旋转。若始终是原图，先确认生成类型能被引用、效果确实加入链中，再检查当前后端是否支持着色器及编译诊断。首次异步编译时允许短暂显示原图。

WPF 属性定义见 [Microsoft Learn 的 ShaderEffect 文档](https://learn.microsoft.com/dotnet/api/system.windows.media.effects.shadereffect)。
