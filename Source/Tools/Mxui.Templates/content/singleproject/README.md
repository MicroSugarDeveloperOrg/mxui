# MxuiSingleProject

One project with the shared application and one folder for each selected platform. `Mxui.Sdk` in the
first line of the project file selects the packages and entry point for the platform being built.
`MxuiVersion` in the project file is the version of the framework packages.

## Build and run

```powershell
dotnet run
```

This runs the platform of this computer, or the first one in `Mxui.Platform.props` when it is not selected, with the drawing
mode from that file. Name another one on the command line:

```powershell
dotnet build -p:MxuiPlatform=Android
dotnet run -p:MxuiPlatform=WinForms -p:MxuiRenderMode=NativeGpu
```

In Visual Studio, open `MxuiSingleProject.slnx` and choose the platform in the standard Platform selector.
In VS Code, use **Mxui: Select Single-Project Target** and then **Build Selected Target** or **Run Selected Target**.
Android, iOS, macOS and Wasm need their .NET workloads, and iOS and macOS a Mac with Xcode.

## Files

| File | Purpose |
| --- | --- |
| `App.cs` | Application: themes and services |
| `MainWindow.cs`, `Views`, `ViewModels` | The shared user interface |
| `Resources` | Images, fonts and other files for every platform |
| `Platforms/<platform>` | Entry point, manifest and native code; only the selected platform is compiled |
| `Mxui.Platform.props` | Selected platforms and the default drawing mode |

## Drawing mode

`--backend software|nativegpu|skia|skiagpu|vulkan` sets the default when the project is created. Change it later in
`Mxui.Platform.props`, or for one build with `-p:MxuiRenderMode=Software|NativeGpu|SkiaSoftware|SkiaGpu`.

- `Software` is the default and works on every platform. `NativeGpu` uses the graphics interface of the platform.
- `SkiaSoftware` and `SkiaGpu` use the Skia packages of the Mxui extensions. Wasm has only `SkiaGpu`.
- `vulkan` selects `NativeGpu` for 2D and adds native Vulkan 3D; `--vulkan` adds it to another mode. Wasm has no Vulkan.
- HarmonyOS supports `Software`, `NativeGpu` and Vulkan 3D.

A combination that does not exist stops the build with `MXUISDK012` or `MXUISDK013`. There is no silent fallback.

## Add a platform

Without `--platform`, the project has the platform of the computer that created it: WinForms on Windows, macOS on a Mac,
GTK 3 elsewhere. Building any other one reports `MXUISDK003`. Repeat the option to select several:

```powershell
dotnet new mxui.single -n MxuiSingleProject --platform current --platform android
```

`all` stands for eight platforms and leaves out HarmonyOS, which needs DevEco Studio.
To add a platform to this project, create one with the same name and that platform in another directory. Copy its folder under
`Platforms`, add its name to `MxuiPlatforms` in `Mxui.Platform.props`, and copy the platform mappings of its solution.

## HarmonyOS

An ordinary build compiles the C# code and copies the native host to `Platforms/HarmonyOS/hap/mxui`. To create an unsigned
HAP, install DevEco Studio, set `OHOS_NDK_HOME` and `OHOS_CLT_HOME`, and run:

```powershell
dotnet build -t:MxuiHarmonyOSHap -c Release -p:MxuiPlatform=HarmonyOS -p:OhosAbi=arm64-v8a
```

Use `x86_64` for the emulator on x64 computers. After the first build, open `Platforms/HarmonyOS/hap` in DevEco Studio and
configure signing there; the template contains no signing material. Do not commit `hap/mxui` or build output below `hap`.

## Use a checkout of Mxui

`-p:MxuiSourceRoot=/absolute/path/to/mxui` builds against the framework sources instead of the packages.
Skia and Vulkan also need `MxuiExtensionsSourceRoot`, a checkout of mxui-extensions.
