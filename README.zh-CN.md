<div align="center">

# Mxui

**用 C# 写一套界面，在 Windows、Linux、macOS、iOS、Android、浏览器和鸿蒙上运行。**

[English](README.md) · [开始使用](docs/getting-started.md) · [支持的平台](docs/supported-platforms.md) · [参与贡献](CONTRIBUTING.md)

</div>

Mxui 是 .NET 10 及以上版本的界面框架。用过 WPF 或 Avalonia 的话，它的标记、绑定、样式和控件模板都会很熟悉。

> **1.0.0-rc.3 是候选版。** 到 1.0.0 之前，已有的公开接口不再变化。鸿蒙的包是预览版。

## 能做什么

- **自己绘制的控件**，在每个平台上外观和行为一致：按钮、文本输入、列表、树、数据表格、选择器、菜单、对话框等，自带 Ant Design 主题。
- **需要时用系统的原生控件**：`Mxui.Controls` 对应每个平台真正的控件，两种控件可以放在同一个窗口里。
- **标记由编译器检查**：MXAML 和 CSS 在编译时变成 C#，绑定写错就是编译错误。也可以直接用 C# 写布局。
- **用平台自己的接口做 GPU 绘制**：Direct3D 和 Direct2D、Metal、OpenGL、WebGL 2。所有平台都能用软件绘制，Skia 是可选的包。
- **支持 NativeAOT 和裁剪**：绑定和模板不靠反射。
- **不开窗口也能测试**：`Mxui.Headless` 可以模拟输入、推进时间、截图。

## 试一试

需要 .NET SDK 10.0.4xx 或 11。

```powershell
dotnet new install MicroSugar.Mxui.Templates::1.0.0-rc.3
dotnet new mxui.single -n MyApp
cd MyApp
dotnet run
```

界面绑定到视图模型：

```xml
<DrawingStack Spacing="16" Margin="24">
  <DrawingTextBlock Text="{Binding CountText}" />
  <DrawingButton Content="Increment" Command="{Binding IncrementCommand}" />
</DrawingStack>
```

怎么加平台、选绘制方式，见[开始使用](docs/getting-started.md)。

## 平台

| 平台 | 宿主 | GPU 绘制 |
|---|---|---|
| Windows | WinForms、WinUI 3 | Direct2D、Win2D |
| Linux | GTK 3、GTK 4 | OpenGL |
| macOS、iOS | AppKit、UIKit | Metal |
| Android | Android 视图 | OpenGL ES |
| 浏览器 | WebAssembly | WebGL 2 |
| 鸿蒙（预览） | ArkUI | OpenGL ES |

最低系统版本，以及哪些验证过、哪些没有，都写在[支持的平台](docs/supported-platforms.md)里。

## 更多的包

[mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 放的是不是每个应用都要用的功能：图表、打印、Markdown 和公式、SVG 和 Lottie、音视频、相机、扫码、麦克风、截图录屏、停靠窗口、网页视图、Skia 和 Vulkan。这些包与 Mxui 用同一个版本号。源码仓库暂未公开，包可以从 NuGet 安装。

[mxui-compositions](https://github.com/MicroSugarDeveloperOrg/mxui-compositions) 用来把应用拆成模块、区域和对话框。

[mxui-interactivity](https://github.com/MicroSugarDeveloperOrg/mxui-interactivity) 提供与 Microsoft.Xaml.Behaviors 同形的触发器、动作和行为，以及列表项拖动。

## 帮助和参与

遇到问题请开 issue，写明版本、平台和重现的步骤。怎么编译、测试和提交改动，见 [CONTRIBUTING.md](CONTRIBUTING.md)。安全问题请[私下报告](SECURITY.md)。

## 许可

[MIT](LICENSE)。第三方部分保留各自的许可，放在包含它们的包里。
