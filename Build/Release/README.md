# Mxui

Mxui is a cross-platform UI framework for .NET 10 and later: WinForms, WinUI 3, GTK 3, GTK 4, macOS, iOS, Android, the browser and HarmonyOS.

## Start

```powershell
dotnet new install MicroSugar.Mxui.Templates::<version>
dotnet new mxui.single -o MyApp
```

Use the version of this package. `mxui.single` creates one project for all platforms with `Mxui.Sdk`; `mxui.multi` creates one project per platform. Add `--markup csharp` for layouts in C# (`Mxui.CSharpMarkup`).

An application selects its platform and its rendering backend: software, or the native GPU interface of the platform. Skia, Vulkan and other optional parts are separate packages with preview versions of their own.

## This release

- Versions `1.0.0-rc.N` are release candidates of 1.0. The public interface is meant to stay as it is. Please report what does not work before 1.0.0.
- The `Mxui.HarmonyOS` packages have `0.1.0-preview.N` versions. Their interface may still change.
- Packages of one release belong together. Do not mix them with packages of an earlier preview.
- Platforms need their .NET workloads and native libraries, for example GTK on Linux.

Mxui has the MIT license. Third-party parts keep their own licenses, which are in the packages that contain them.
