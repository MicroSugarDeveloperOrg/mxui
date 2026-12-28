# MxuiProject

`MxuiProject.Shared` contains the application, windows, views and view models. Each selected platform has a small project of
its own with the entry point and native code. `MxuiVersion` in `Directory.Build.props` is the version of the framework packages,
`MxuiCompilerVersion` the version of the markup compiler.

## Build and run

Run the project of the platform, for example:

```powershell
dotnet run --project MxuiProject.WinForms
```

`dotnet build MxuiProject.slnx` builds every selected platform, and `-p:Platform=GTK3` only the shared project and that one.
Android, iOS, macOS and Wasm need their .NET workloads, and iOS and macOS a Mac with Xcode. GTK needs its system libraries.
Run the Wasm project with the WebAssembly development server of the IDE.

Markup files (`.mxaml`, `.mxcss`) are found and compiled automatically. Debug builds include Mxui Hot Reload; Release and
NativeAOT builds leave it out completely. Outside an IDE, use `dotnet watch --project <platform project> run`.

## Drawing mode

`--backend software|nativegpu|skia|skiagpu|vulkan` sets the default when the solution is created. Change it later in
`Directory.Build.props`, or for one build with `-p:MxuiRenderMode=Software|NativeGpu|SkiaSoftware|SkiaGpu`.

- `Software` is the default and works on every platform. `NativeGpu` uses the graphics interface of the platform.
- `SkiaSoftware` and `SkiaGpu` use the Skia packages of the Mxui extensions. Wasm has only `SkiaGpu`.
- `vulkan` selects `NativeGpu` for 2D and adds native Vulkan 3D; `--vulkan` adds it to another mode. Wasm has no Vulkan,
  and Apple platforms need the matching MoltenVK library.
- HarmonyOS supports `Software`, `NativeGpu` and Vulkan 3D; Skia is reported as `MXUISDK013`.

A combination that does not exist stops the build. There is no silent fallback.

## Add a platform

Without `--platform`, the solution has the platform of the computer that created it: WinForms on Windows, macOS on a Mac,
GTK 3 elsewhere. Repeat the option to select several, for example `--platform current --platform android`.
`all` stands for eight platforms and leaves out HarmonyOS, which needs DevEco Studio.

To add a platform to this solution, create one with the same name and that platform in another directory. Copy its platform
project, add it to the solution, and copy its platform and build mappings.

## HarmonyOS

The HarmonyOS project uses `Mxui.Sdk`, unlike the others: that package has the native and ArkTS host, the NativeAOT rules and
the packaging script. An ordinary build needs no HarmonyOS tools. To create an unsigned HAP, install DevEco Studio, set
`OHOS_NDK_HOME` and `OHOS_CLT_HOME`, and run:

```powershell
dotnet build MxuiProject.HarmonyOS -t:MxuiHarmonyOSHap -c Release -p:OhosAbi=arm64-v8a
```

Use `x86_64` for the emulator on x64 computers. Build once before opening `hap` in DevEco Studio, and configure signing there.
Do not commit `hap/mxui` or build output below `hap`.

## Use a checkout of Mxui

`-p:MxuiSourceRoot=/absolute/path/to/mxui` builds against the framework sources instead of the packages.
Skia and Vulkan also need `MxuiExtensionsSourceRoot`, a checkout of mxui-extensions.
