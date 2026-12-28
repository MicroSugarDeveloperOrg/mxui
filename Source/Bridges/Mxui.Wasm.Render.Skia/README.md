# Optional Wasm Skia GPU prototype

This separate bridge uses pinned `canvaskit-wasm` 0.42.0 on WebGL2. Reference it
explicitly and await `WasmSkiaGpuDrawingHost.InitializeAsync()` before creating
a host. Select `renderer.UseGpu2DRender()` and a `WasmSkiaGpuDrawingHost` together.
An unavailable hardware context fails explicitly; it never switches to a CPU
Skia surface or Canvas2D frame rendering.

The managed host, packet/session contracts and text-layout cache compile from
the framework `Source/Shared/ProjectWasmRenderShared`. Each backend has its own
namespace, JS module, canvas and caches. Canvas2D, direct WebGL2 and Skia GPU
remain independently selectable; changing the sample selector reloads the page
with a fresh canvas. The ordinary Wasm/Canvas2D bridge has no CanvasKit dependency.

Build requires Node/npm in addition to the .NET Wasm SDK. `npm ci` restores the
exact lockfile dependency; a target stages its JS, Wasm and license under the
bridge's physical static-web-assets content root. These generated engine files
and `node_modules` are ignored. Preserve the local `/Mxui.Wasm.Render.Skia/`
asset tree on deployment. Both CanvasKit files load only when Skia is selected;
there is no CDN request. Applications under a path base must route the bridge
asset paths and the shared `/Mxui.Wasm.Render/` module paths.

## Capabilities and ownership

| Capability | Implementation / current boundary |
| --- | --- |
| Geometry | GPU rectangles, ellipses, rounded rectangles, cubic paths, native caps/joins, Flat dashed paths |
| State | Affine transforms, rectangular/path clipping, EvenOdd and NonZero, complete scene frames |
| Brushes | Linear and focal radial gradients, straight-alpha RGBA images, source/destination rectangles and mirrored image tiles |
| Text | Shared paragraph/bidi measurement using browser fonts; individually rasterized glyph masks uploaded to GPU textures |
| Opacity | Native isolated layers; at most 16 nested layers and 64 MiB conservative aggregate layer estimate |
| Raster effects | Native Blur/DropShadow ImageFilter layers, bounded source regions, affine transforms, explicit source clips; maximum sigma 512 physical pixels, 16 nested layers |
| Triangle texture import | UI-owned, same-context RGBA8 target with depth; use TriangleSurfaceSession and GpuSurfaceRenderer |
| Optional Worker triangles | Explicit CopiedFrame transport via ImageBitmap; separate Worker context, bounded snapshots, no shared WebGL handles or fence |
| Retained damage / arbitrary foreign texture import / independent composition | Not advertised |

Glyph shaping/rasterization uses small Canvas2D masks for browser font fallback,
including CJK. Geometry, control drawing and compositing use the GPU. This is a
hybrid text implementation, not embedded-font Skia paragraph shaping. No complete
software scene is uploaded. `fullFrameCpuUploads` stays zero in diagnostics.

The optional `RenderSample.3D.Wasm` mode `?mxuiDrawing=skia-gpu&background3d=worker`
copies only the bounded 3D output region into a UI-owned target. This is distinct
from whole-scene CPU upload and same-device background rendering. Its Worker
module and ImageBitmap paths may involve browser copies or synchronization;
there is no zero-copy or performance claim.

`IGpuTriangleTransferControlFeature` provides owner-thread asynchronous probing,
state/error snapshots, events, explicit retry and per-host cumulative transfer
diagnostics. The probe creates actual Worker WebGL2 and ImageBitmap resources;
API presence alone is not a positive result. Retry retires a failed client and
rejects old epochs, with no software fallback or automatic retry loop. New stage
timers are opt-in, separate from mesh upload timings, and do not measure GPU
completion. The managed sample exposes query/profiling buttons and supports
`mxuiTransferDiagnostics=1`. Its existing retry button now recovers the Worker.

The optional `IGpuTriangleSurfaceLimitsFeature` caps the UI triangle output pool
at 48 MiB and 2048 pixels per axis. TriangleSurfaceSession fits physical output to
that limit while preserving logical layout; the shared UI resource admission cap
remains 64 MiB. Subsequent cached images and active filter layers include live
triangle targets in their admission calculation. The JS diagnostics expose
`activeMeshTargets` and `meshTargetBytes` separately from UI `textureBytes`.
These are estimated output/cache budgets, not driver-memory measurements.

The host owns the CanvasKit context and surface; cache entries own native image
wrappers. RGBA resources are copied synchronously from borrowed .NET memory;
Wasm heap views are not retained. Image/glyph caches are bounded by 64 MiB and
256 entries per cache; glyph tiles are at most 1024 physical pixels per axis.
This estimate is distinct from Skia internal allocations and the browser
backbuffer. Size/generation changes discard caches. Fractional DPI masks retain
their actual pixel extent to avoid a second resize.

Immutable solid-fill, glyph-tint and solid-stroke paints are reused per device
in one bounded 256-entry cache. Stroke keys include exact color, width, cap and
join; no settings are rounded or changed after admission. Mutable dash/path
effects, gradient and layer paints keep independent
temporary owners. Resize, context loss and disposal retire the cached paints;
diagnostics expose `activeCachedPaints` and `cachedPaintAllocations`. Failed glyph
draws restore both nested clip scopes before subsequent geometry can draw.
Additional fixed scalar counters report successful `nativePaintAllocations`,
temporary `strokePaintAllocations`, `gradientPaintAllocations`,
`opacityPaintAllocations`, `cachedStrokePaintAllocations`, and
`paintCacheHits`/`paintCacheMisses`. They are
cumulative per module, including warm-up/other scenes; they are neither active
ownership nor GPU execution time. They do not allocate per-command diagnostic
records or install polling. Cache misses can include failed admission; native
allocation counts advance only after the Paint constructor succeeds.

Existing DOM-host lifecycle notifications cancel frames while a context is lost
and invalidate generation on restore. Skia retires resources while WebGL is
still lost, before the restored context can reuse IDs. The next frame creates
a new device and repaints the full scene. Disposal attempts every native cleanup
step, even if one fails, and preserves the first exception. Diagnostics count
framework ownership, not driver memory release after a failing native delete.

Bounded raster effects charge the physical union of transformed source and shadow
output, expanded by three sigma using the largest affine scale and rounded
outward, at eight bytes per pixel. The supplied source bounds must contain the
complete subtree, including outputs of inner effects. Source pixels outside the
host can cast a shadow into it; explicit user rectangle/path clips still restrict
the source. Unbounded effects retain a conservative full-frame estimate.
Image/glyph caches and live layers share the 64 MiB admission budget; opacity
uses one RGBA layer at the device clip. These are framework estimates, not a
measurement of driver/Skia internal peak memory. Parameters cross managed JS
interop in logical units, with the native matrix applying DPI once. Layer failure
rolls back state/reservations, attempts all temporary handle releases and preserves
the first error. Canvas2D and direct WebGL2 keep their independent implementations.

## Running and verification

Run the standalone `RenderSample.Skia.Wasm` project (Skia GPU by default), or
use `RenderSurface.Wasm` with `?mxuiDrawing=skia-gpu`. Both import the sample-only
`ProjectWasmRenderSampleShared` entry point and browser reporting assets.
The Canvas2D selector entry is not a CanvasKit CPU/Skia software implementation.
Add
`&mxuiPage=datagrid&mxuiPerformance=1` for the shared 20,000-row comparison.
Each measured step waits for an actual completed render. Pacing and CPU
draw/submission time do not measure GPU execution. Compare identical viewport,
DPR, build and foreground visibility. Results can be exported as JSON.
With `mxuiPerformance=1`, fixed scalar accumulators additionally time packet
copy/validation, batched command dispatch, glyph-mask rasterization, glyph
upload/cache admission and surface flush. The sample takes two snapshots at
the measured boundary, excluding warm-up. Dispatch excludes nested glyph work;
it includes native draw calls, Paint lookup, packet argument views and path
construction. Direct non-packet image/gradient operations are outside that
dispatch scope. `Native.Flush` measures CPU submission, not GPU completion.
Timer precision/overhead limits interpretation of very small durations. Timers
are disabled by default; normal frames do not read a profiling clock. The
whole packet is validated before any native call, including on failed decode.
The shared managed bridge also reports `Wasm.Packet.Submit` (inclusive of
interop/JS execution and layout-lease cleanup) and `Wasm.Text.CacheMiss`
(browser measurement, metrics parsing and cache admission). These use the
existing optional diagnostic sink; cached text hits have no added timer.
Do not add the JS packet/glyph stages to `Wasm.Packet.Submit`, or add either
to the enclosing `Scene.PaintAndSubmit` duration.
The selector reloads the document. The shared Wasm application closes resources
on non-persisted `pagehide` while leaving Main pending until browser disposal;
this avoids asynchronous runtime exit racing queued native timers. Persisted
documents keep their application alive ([pagehide semantics](https://developer.mozilla.org/en-US/docs/Web/API/Window/pagehide_event)).

Add `&mxuiGpuLifecycle=1` for explicit loss/restore/resource probe buttons;
ordinary launches do not install the probe. Windows Chromium with Intel
Arc/ANGLE has passed initial gallery, canvas button navigation/clicks,
narrow/wide resize, and loss/restore with automatic repaint and working clicks.
Native deletion failures, mirror reflection, malformed packets and layer
budgets have Node regression coverage. Real Chromium also verifies bounded
blur/shadow pixels on a 3840x2160 surface, outside-host source contributions,
explicit path clipping, 2x3 transforms, nested opacity/filters and fresh frames
after failure. The complete managed sample verifies multiline input, mixed bidi
navigation across soft wraps, selection, grapheme deletion and undo/redo in all
three modes at DPR 1.5. Run `Source/Tests/Wasm.Render.Tests/*.test.mjs` with
`MXUI_PLAYWRIGHT_PATH`, `MXUI_CHROMIUM_PATH` and `MXUI_WASM_ASSET_MANIFEST`
(the built RenderSurface.Wasm staticwebassets.runtime.json) set to include these
browser regressions; without the runtime manifest the managed test is skipped. Pixel acceptance of every primitive,
cross-browser/DPR coverage and long-running GPU memory remain separate
acceptance work. The published Release/AOT comparison now passes on the same
machine, but demonstrates no DataGrid GPU performance benefit.
