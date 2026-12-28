# Wasm Skia gallery

Run this project with F5 or `dotnet run`. The default is the optional CanvasKit
WebGL2 Skia GPU prototype. The selector explicitly reloads into Canvas2D,
direct WebGL2 or Skia GPU with independent canvas/context ownership.
Canvas2D is not Skia software rendering; a CanvasKit CPU backend is not implemented.

Gallery, DataGrid and performance reporting share
`Source/Samples/Shared/ProjectWasmRenderSampleShared` with RenderSurface.Wasm.
Use `?mxuiDrawing=skia-gpu&mxuiPage=datagrid&mxuiPerformance=1` for comparison.
See ../RenderSurface.Wasm/PERFORMANCE.md for measurement boundaries.
