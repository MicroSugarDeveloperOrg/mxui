# Get started with Mxui

[中文](getting-started.md)

This page takes you from nothing to a running application.

## Before you start

- The [.NET SDK](https://dotnet.microsoft.com/download) 10.0.4xx or 11.
- What the platforms you want need. Install only those:

| Platform | Also needed |
|---|---|
| WinForms, WinUI | Nothing; build on Windows |
| Linux with GTK 3 or GTK 4 | The GTK libraries of your distribution |
| Android | `dotnet workload install android`, a JDK and the Android SDK |
| iOS, macOS | A Mac, Xcode, `dotnet workload install ios macos` |
| Browser | `dotnet workload install wasm-tools` |
| HarmonyOS (preview) | DevEco Studio |

[Supported platforms](supported-platforms.md) lists the oldest system versions.

## Create an application

```powershell
dotnet new install MicroSugar.Mxui.Templates::1.0.0-rc.6
dotnet new mxui.single -n MyApp
cd MyApp
dotnet run
```

The project has only the platform of your computer: WinForms on Windows, macOS on a Mac, GTK 3 elsewhere. Repeat `--platform` for more:

```powershell
dotnet new mxui.single -n MyApp --platform winforms --platform android --platform wasm
```

| Option | What it does |
|---|---|
| `--platform` | `winforms`, `winui`, `gtk`, `gtk4`, `android`, `ios`, `macos`, `wasm`, `harmonyos`, `linuxdrm`; `all` means the first eight |
| `--backend nativegpu` | Draw with the GPU interface of the platform; the default is software |
| `--markup csharp` | Write layouts in C# instead of markup files |

`dotnet new mxui.multi` creates one project per platform instead.

## What is in the project

| File | Purpose |
|---|---|
| `App.cs` | The entry of the application: theme and services |
| `MainWindow.cs` | The main window |
| `Views/MainView.mxaml` | The user interface |
| `ViewModels/MainViewModel.cs` | Data and commands |
| `Platforms/<platform>` | Code and manifests of one platform; only the selected platform is compiled |
| `Mxui.Platform.props` | Which platforms, and how to draw |

## Change the interface

`Views/MainView.mxaml` is bound to `MainViewModel`, much like in WPF and Avalonia:

```xml
<DrawingStack Spacing="16" Margin="24">
  <DrawingTextBlock Text="{Binding CountText}" />
  <DrawingButton Content="Increment" Command="{Binding IncrementCommand}" />
</DrawingStack>
```

The compiler checks the markup. A wrong binding is a build error.

## Choose platform and drawing

When the project has several platforms, `MxuiPlatform` selects the one to build. These examples need a project created with `--platform android --platform winui`:

```powershell
dotnet build -p:MxuiPlatform=Android
dotnet run -p:MxuiPlatform=WinUI -p:MxuiRenderMode=NativeGpu
```

A platform that the project does not have stops the build with `MXUISDK003`. The README in the project explains how to add one.

In Visual Studio, choose the platform in the platform selector.
