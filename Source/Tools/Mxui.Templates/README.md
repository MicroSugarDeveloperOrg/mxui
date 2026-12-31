# Mxui creation templates

IDE item templates and `dotnet new` use the same sources in `content/`. These are development tools, not runtime dependencies. Generated UI uses drawing controls and automatic MXAML/MXCSS compilation; no per-file project entries are needed.

## Install

```powershell
dotnet new install MicroSugar.Mxui.Templates::1.0.0-rc.4
dotnet new list mxui
```

From a checkout, pack the project first and install the resulting file:

```powershell
dotnet pack Source/Tools/Mxui.Templates -o Binary/packages
```

Installation changes the current user's .NET template registration. Repository tests instead use an isolated template hive.

## Application projects: all nine platforms

For one project containing all platform folders, use `dotnet new mxui.single -n MyApp`.
It uses the separately packaged `Mxui.Sdk`. Select a host with `-p:MxuiPlatform=WinForms` or
`-p:MxuiPlatform=Android`, or use the generated solution's VS Platform selector.
The VS Code extension provides **Mxui: Select Single-Project Target** plus build/run commands.
See [the SDK guide](../Mxui.Sdk/README.md) for source-checkout mode, resources,
render-mode isolation and platform prerequisites. The `mxui.app` template below
continues as an alias of `mxui.multi`; `mxui.singleproject` remains an alias of `mxui.single`.

```powershell
dotnet new mxui.multi -n MyApp --platform winforms --backend software
dotnet new mxui.multi -n AllPlatforms --platform all --backend skiagpu
dotnet new mxui.single -n OneProject --backend nativegpu
```

For both templates, `--platform` accepts `current` (default: WinForms on Windows, macOS on a Mac, GTK3 elsewhere), `all`, `winforms`, `winui`, `gtk`, `gtk4`, `android`, `ios`, `macos`, `wasm` and `harmonyos`. `all` creates one shared App/Window/Views library and eight thin hosts in the solution, without HarmonyOS (see below); selecting one host excludes the other folders and solution entries. App extensions use `App.OnConfigureApplication`; native mapping and renderers use the platform entry's `UseXxx` calls.

Repeat `--platform gtk --platform gtk4` to generate just those two hosts. Build either solution with `dotnet build MyApp.slnx -p:Platform=GTK3`. In multi, Any CPU builds all generated hosts. In single, the solution lists the chosen hosts and their drawing modes. Pass `-p:MxuiArchitecture=x64` for a Windows CPU target.

To add a host, generate the same name in a separate directory with the desired `--platform`. For single, copy its folder under `Platforms` and add its name to `MxuiPlatforms` in `Mxui.Platform.props`. For multi, copy the host project and add it to the solution. Copy the corresponding platform mappings from the generated solution in both cases.

Both forms accept `--backend software|nativegpu|skia|skiagpu|vulkan` (default `software`). The choice generates the early build properties, conditional references, static macros and `UseXxx` registration together. It can be changed later in single's `Mxui.Platform.props` or multi's `Directory.Build.props`, or with `-p:MxuiRenderMode=Software|NativeGpu|SkiaSoftware|SkiaGpu`. Multi isolates generated files and output by mode; single also isolates the host and Windows CPU. This is build-time selection, not a runtime fallback.

WinForms `nativegpu` uses the direct `Mxui.WinForms.Render.Direct2D` bridge with `net10.0-windows`; WinUI retains Win2D and its versioned Windows target. Existing `UseNativeGPURender()` startup code remains valid. System media/WinRT features can independently require a versioned target.

`vulkan` is shorthand for `NativeGpu` 2D plus `MxuiEnableVulkan=true` and the native `UseVulkanRender()` 3D extension. Use `--vulkan` alongside another backend (for example `--backend skiagpu --vulkan`) to choose them independently. Vulkan does not replace the framework's 2D renderer or turn arbitrary controls into Vulkan content. The generated shared window remains ordinary 2D; use a 3D viewport for Vulkan content. Wasm rejects Vulkan and SkiaSoftware explicitly instead of falling back; select a supported backend or native host. Apple Vulkan requires an architecture-appropriate MoltenVK installation/archive; in source mode `MxuiMoltenVkLibrary` uses the existing native-link target. Templates do not install drivers.

Use .NET 10 and the corresponding workloads/native prerequisites: Android SDK, macOS/Xcode for Apple targets, or GTK native libraries. Windows hosts default to x64; choose the required CPU before building. Runtime and render dependencies stay explicit and software/GPU initialization remains independent.

Generated projects reference the runtime `Mxui.*` packages of the same release as the templates. Override with `--mxui-version <version>` at creation, or `MxuiVersion` later. `MicroSugar.Mxui.Drawing.Style.Compiler` has its own `MxuiCompilerVersion`. Configure a feed containing the framework packages: template creation does not publish, download or restore them.

Project files, solution entries and project references preserve the name supplied with `-n`.
For `my-app`, both application templates keep `my-app` in paths and use `my_app` as the root C# namespace.
The default mobile and Apple application IDs use `com.example.` followed by a lowercase ASCII stem from the project name.
Punctuation is removed and `app` is prefixed when the stem would otherwise be empty or start with a digit.
The multi-project macOS template adds `.macos` to its bundle ID.
Set the generated ID to your own registered identifier before distribution.

To use this framework checkout instead:

```powershell
dotnet build ./MyApp/MyApp.WinForms/MyApp.WinForms.csproj -p:MxuiSourceRoot=D:/MicroSugar-Mxui/mxui
```

Or set `MXUI_SOURCE_ROOT` before opening/building the project. Source mode uses project references and the checkout's compiler targets; ordinary package mode needs no source path. Select the platform project as startup; Wasm uses the WebAssembly development server.

### HarmonyOS

Use `--platform harmonyos`, alone or with other hosts. `all` leaves HarmonyOS out, because a machine without DevEco Studio cannot package it. To add it to an existing application, generate a project of the same name with `--platform harmonyos` in another directory, copy its `MyApp.HarmonyOS` folder next to the other hosts and add the project to the solution.

`MyApp.HarmonyOS` is the only multi-project host that uses `Mxui.Sdk` instead of `Microsoft.NET.Sdk`. A HarmonyOS application is a NativeAOT library inside a HAP, and that package carries what this takes: the native and ArkTS host, the NativeAOT rules and the packaging script. It also selects the platform packages and the renderer.

An ordinary `dotnet build` only compiles C# and needs no HarmonyOS tools. It also copies the host into `hap/mxui`, so build once before opening `hap` in DevEco Studio. To package, install DevEco Studio, set `OHOS_NDK_HOME` and `OHOS_CLT_HOME`, and run:

```powershell
$env:OHOS_CLT_HOME = 'C:/path/to/DevEco Studio'
$env:OHOS_NDK_HOME = "$env:OHOS_CLT_HOME/sdk/default/openharmony/native"
dotnet build ./MyApp/MyApp.HarmonyOS/MyApp.HarmonyOS.csproj -t:MxuiHarmonyOSHap -c Release -p:OhosAbi=arm64-v8a
dotnet build ./OneProject/OneProject.csproj -t:MxuiHarmonyOSHap -c Release -p:MxuiPlatform=HarmonyOS -p:OhosAbi=arm64-v8a
```

`OhosAbi` is `arm64-v8a` for devices and `x86_64` for the emulator on x64 computers. The HAP is written below `hap/entry/build` and is not signed. The templates contain no signing material: configure signing in DevEco Studio, which records it in `hap/build-profile.json5`. The bundle name, version, permissions and device types are in `hap/AppScope/app.json5` and `hap/entry/src/main/module.json5`; they are not taken from `ApplicationId`.

HarmonyOS supports `software`, `nativegpu` (OpenGL ES) and `vulkan` (`nativegpu` plus 3D). `skia` and `skiagpu` fail with `MXUISDK013`. Do not commit the generated directories `hap/mxui`, `hap/entry/src/main/ets/mxui`, `hap/entry/libs`, `hap/**/build`, `hap/**/oh_modules`, `hap/.hvigor` and `hap/entry/.cxx`.

## New files

Run inside the owning, restored SDK project:

| Command | Default output |
| --- | --- |
| `dotnet new mxui.usercontrol` | `UserControl.mxaml`, `UserControl.cs` |
| `dotnet new mxui.styles` | `Styles.mxaml` |
| `dotnet new mxui.css` | `Styles.mxcss` |
| `dotnet new mxui.resources` | `Resources.mxaml` |
| `dotnet new mxui.theme` | `ControlTheme.mxaml` |

All accept `-n <custom-name>` without extension. UserControl uses a partial class, `x:Class` and generated `InitializeModule()`. Styles/resources/themes generate existing compiler factories; creating one does not attach it globally.

```powershell
dotnet new mxui.usercontrol -n CustomerView -o Views --namespace MyApp.Views
dotnet new mxui.css -n CustomerStyles -o Views
```

For UserControl, the template engine reads the owning project's evaluated `RootNamespace`. Restore that project with the default configuration before adding an item without `--namespace`. A Release-only restore can leave Debug-only dependencies unresolved during template evaluation. The template uses `MxuiApp` when project context is unavailable. Supply `--namespace` to set the namespace explicitly, including for subfolders. `--project <path.csproj>` selects project context when needed. IDE UserControl creation additionally infers the namespace from the destination folder. Style/resource/theme files have no code-behind namespace; their generated factories follow the compiler's existing RootNamespace + directory defaults or explicit project metadata. Existing files are protected; use `--force` only when replacement is intentional.

## IDE entry points

- **Visual Studio 0.1.17+**: install `Mxui.VisualStudio-0.1.17.vsix`, choose **Add → New Item**, search **Mxui**. Enter a custom filename; VS supplies the project/folder namespace. UserControl's second file follows that base name.
- **VS Code 0.1.3+**: install `Mxui.VSCode-0.1.3.vsix`. Right-click a project folder → **New Mxui Item**, or use **Mxui: New …** commands. A trusted workspace and .NET SDK are required for namespace evaluation. Multiple projects in a folder prompt for the owner. Existing markup/code-behind is protected from overwrite.

The owning project must enable the compiler/default item discovery. Creation does not add runtime packages or rewrite arbitrary projects. Debug non-AOT app templates opt into Hot Reload; VS watches shared-library inputs during F5. VS Code and standalone use retain the existing watcher/script route. Release/AOT omit Hot Reload dependencies, handlers and calls; normal static compilation still processes markup.

## Targeted checks

```powershell
./Source/Tools/Mxui.Templates/Test-Templates.ps1 -BuildWinForms
./Source/Tools/Mxui.Templates/Test-Backends.ps1 -BuildWinForms -ExtensionsSourceRoot ../mxui-extensions
node --test Source/Tools/Mxui.Ide/tests/item-templates.test.cjs
```

CLI checks use an isolated hive, create all nine platform choices and all item types, and optionally build the generated WinForms host in Debug/Release against this checkout. They do not run devices or publish AOT. IDE archive checks and isolated VS Code host tests live in `Source/Tools/Mxui.Ide`.

The naming checks generate both application templates with mixed-case, hyphenated, dotted, underscored and plain names.
Pass `-BuildNaming` to build both the generated solution and standalone projects for WinForms and GTK3.
`-NamingBuildPlatforms GTK3,GTK4` runs the Linux selection. `-ScratchRoot` selects the output directory.
The naming build requires a feed containing `Mxui.Sdk/0.1.12` and uses the published `0.1.0-preview.3` framework unless `-NamingMxuiVersion` is supplied.

### WinUI dependencies

The generated WinUI host receives WindowsAppSDK and Windows SDK BuildTools through `Mxui.WinUI`. It does not pin a second, potentially older version. If your application explicitly overrides either package, keep it compatible with the selected platform package; package downgrade errors are not suppressed.

WinUI application PRI resources, including embedded XBF, are included in the publish directory automatically. NuGet consumers and source-mode SDK/multi-project hosts use the same publish rule.

### Linux DRM/KMS

Use `--platform linuxdrm --backend software` explicitly with mxui.single or mxui.multi.
The default and `all` omit this host. Supply the matching Mxui.Linux.Drm package
using `-p:RestoreAdditionalProjectSources=/absolute/path/to/feed`. Build the generated
LinuxDrm startup project for mxui.multi or set `-p:MxuiPlatform=LinuxDrm` for mxui.single.
