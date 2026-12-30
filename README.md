<div align="center">

# Mxui

**Build one user interface in C# and run it on Windows, Linux, macOS, iOS, Android, the browser and HarmonyOS.**

[中文](README.zh-CN.md) · [Get started](docs/getting-started.en.md) · [Supported platforms](docs/supported-platforms.md) · [Contributing](CONTRIBUTING.md)

</div>

Mxui is a UI framework for .NET 10 and later. If you know WPF or Avalonia, its markup, bindings, styles and control templates will look familiar.

> **1.0.0-rc.3 is a release candidate.** Existing public interfaces are meant to stay as they are until 1.0.0. The HarmonyOS packages are a preview.

## What it offers

- **Controls drawn by Mxui.** They look and behave the same everywhere: buttons, text input, lists, trees, data grids, pickers, menus, dialogs and more. An Ant Design theme is included.
- **Native controls when you want them.** `Mxui.Controls` maps to the real controls of each platform, and both kinds can share one window.
- **Markup checked by the compiler.** MXAML and CSS become C# at build time. A misspelled binding is a build error. Prefer code? Write the layout in C#.
- **GPU drawing through the platform's own interface.** Direct3D and Direct2D, Metal, OpenGL or WebGL 2. Software drawing works everywhere. Skia is an optional package.
- **Ready for NativeAOT and trimming.** No reflection is needed for bindings and templates.
- **Tests without a window.** `Mxui.Headless` simulates input, advances time and takes pictures.

## Try it

You need the .NET SDK 10.0.4xx or 11.

```powershell
dotnet new install MicroSugar.Mxui.Templates::1.0.0-rc.3
dotnet new mxui.single -n MyApp
cd MyApp
dotnet run
```

A view and its view model:

```xml
<DrawingStack Spacing="16" Margin="24">
  <DrawingTextBlock Text="{Binding CountText}" />
  <DrawingButton Content="Increment" Command="{Binding IncrementCommand}" />
</DrawingStack>
```

The [guide](docs/getting-started.en.md) shows how to add platforms and choose a drawing backend.

## Platforms

| Platform | Host | GPU drawing |
|---|---|---|
| Windows | WinForms, WinUI 3 | Direct2D, Win2D |
| Linux | GTK 3, GTK 4 | OpenGL |
| macOS, iOS | AppKit, UIKit | Metal |
| Android | Android views | OpenGL ES |
| Browser | WebAssembly | WebGL 2 |
| HarmonyOS (preview) | ArkUI | OpenGL ES |

[Supported platforms](docs/supported-platforms.md) lists the oldest system versions and says plainly what has been tested and what has not.

## More packages

[mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) has what not every application needs: charts, printing, Markdown and formulas, SVG and Lottie, audio and video, camera, microphone and barcode scanning, screen capture, docking, a web view, Skia and Vulkan. They have the same version number as Mxui. Its source repository is not public yet; the packages are on NuGet.

[mxui-compositions](https://github.com/MicroSugarDeveloperOrg/mxui-compositions) helps to compose applications from modules, regions and dialogs.

[mxui-interactivity](https://github.com/MicroSugarDeveloperOrg/mxui-interactivity) adds triggers, actions and behaviors in the style of Microsoft.Xaml.Behaviors, and dragging of list items.

## Help and contributions

Found a problem? Open an issue with the version, the platform and the steps to see it. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to build, test and propose changes. Please report security problems [privately](SECURITY.md).

Most documents are in Chinese for now. Translations are welcome.

## License

[MIT](LICENSE). Third-party parts keep their own licenses, which are in the packages that contain them.
