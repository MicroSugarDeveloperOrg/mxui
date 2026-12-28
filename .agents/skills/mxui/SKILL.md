---
name: mxui
description: Build and diagnose Mxui applications using Mxui.Sdk, Mxui templates, Drawing controls, MXAML, MXCSS, C# Markup, and platform WebView. Use for Mxui build, runtime, or AOT questions.
---

# Mxui application development

Check the application's SDK and package references first. In a single-project application the versioned project SDK is `Mxui.Sdk` and `MxuiVersion` controls the framework packages. Use examples and compiler metadata for those versions. For a new app, install the matching `MicroSugar.Mxui.Templates` and start with `dotnet new mxui.single`. Choose the user's markup preference with `--markup xaml` or `--markup csharp`.

Keep shared views, view models, and resources outside platform folders. Register shared services and themes in `MxuiApplication.OnConfigureApplication`. Register native handlers and platform services in the platform entry point. Put entry points and platform-specific artifacts in `Platforms/<MxuiPlatform>`. Preserve the application's existing startup pattern. In iOS templates the application delegate forwards process lifecycle events and the scene delegate attaches the window to its `UIWindowScene`.

Use Drawing controls for shared rendered UI. Expose app state and actions through bindings and commands. Read the actual public type, existing examples and package metadata before writing MXAML properties or MXCSS selectors. MXAML, MXCSS and C# Markup can coexist in the same app. Keep compile-time resource and control registration intact for AOT. With WebView, register the provider for the selected platform and verify that platform's navigation and runtime dependencies.

Pass `MxuiPlatform`, `MxuiTargetFramework` and `MxuiRenderMode` at the single project's build command when needed. To check the evaluated selection, run `dotnet msbuild App.csproj -t:MxuiDescribeTarget` with the same properties. Use a RID appropriate to the deployment architecture. On Apple platforms match Xcode and the .NET workload. Verify the built app in the target environment before reporting runtime or AOT support.

## Reference lookup

With the Mxui MCP server connected, call `find_mxui_docs` with the task's terms, then `read_mxui_doc` on the returned document ID and line range. Check the returned reference version against the application. The same source material is available in a matching Mxui checkout.

| Task | MCP document IDs | Repository files |
| --- | --- | --- |
| Scaffold an app | `single-project`, `overview` | `Source/Tools/Mxui.Templates/content/singleproject/README.md`, `README.md` |
| Build, run, publish or choose AOT | `build` | `docs/single-project-build-commands.md` |
| Resolve markup, resources or theme behavior | `mxaml`, `mxcss`, `themes` | `docs/drawing-xaml-type-discovery.md`, `docs/drawing-css-design.md`, `docs/drawing-default-styles-and-mixed-xaml.md` |
| Author fluent C# UI | `csharp-markup` | `docs/csharp-markup.md` |
| Check layout, a popup host or a hierarchical grid | `user-controls`, `popup`, `tree-data-grid` | `docs/drawing-user-control-layout.md`, `docs/popup-capability-matrix.md`, `docs/treedatagrid.md` |
| Use brushes, window materials, a web view, the system theme or the global pointer | `framework-guide` | `docs/framework-guide.md` |
