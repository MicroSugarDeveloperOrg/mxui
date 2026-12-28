# WinForms rendering and drawing hosting

This project provides WinForms render surfaces, the drawing backend, platform input, and direct hosting of IDrawingContent (including DrawingScene) inside an existing WinForms Control.

`Hosting/WinFormsDrawingSceneMount.cs` is the integration layer that connects the IDrawingContent contract to the surface and input services without a DrawControls assembly dependency. The surface and drawing backend remain usable without constructing a drawing control tree. DrawControls never references this platform project.

The former Mxui.WinForms.DrawControls project has been merged here. Replace its project reference with Mxui.WinForms.Render and rebuild consumers. WinFormsDrawingSceneMount and DrawingScenePlacement retain the MicroSugar.Mxui.WinForms.DrawControls namespace for source compatibility; the old assembly is not retained as a binary compatibility shim.

The platform-neutral hosting adapter now belongs to Render/Hosting. Its DrawingContentView integrates with Mxui native layout, whereas the WinForms mount directly integrates with an existing System.Windows.Forms.Control without MxObject or an application singleton.

Mounts borrow the drawing content and own their native surface. Overlay placement is an opaque frontmost child, not transparent WebView composition or input passthrough. The merge does not change these capabilities or lifetime rules.
