# Render samples

2026-10-09：统一入口新增「数据录入 / 表单校验」和「高级 / 平台服务」，Select 页新增
可编辑 ComboBox、本地自动补全与取消式异步建议。页面、模型、资源全部由 RenderSampleCore 管理；
各平台只注册 ExternalOpen / PickedFileBookmarks Provider，不注入不同测试页面。
UI 偏好默认不启用，可在平台服务示例中显式切换；目录、书签和原子保存按真实能力显示降级。

第 4 项正在逐后端推进：可选 GPU worker、Windows DirectComposition、Wasm WAAPI、WinUI Composition
和 iOS/macOS 共用 Apple Core Animation、Android UI Animator（API 26+）
已接入整组时序、原子提交、暂停/恢复及撤销，
仍不宣称纹理位移与共享重绘像素等价。各平台示例入口和默认显示保持不变。
Android UI Animator 仍是 UI Looper，不冒充独立 GPU；下一项为跨后端能力门禁与整体回退收敛。

纯位移第 1—3 项已接入现有 Composition 示例的 opt-in 路径：框架完成整组同步协议、
完整运动/基值/DPI 界及隐藏快照交接。现有生产后端尚未声明全部精确整组和像素契约，故实际
CSS 位移仍报告共享；缩放也保持共享。用户不必直接使用发布 lease，平台入口不改变。
下文保留各历史阶段说明。

新页面「高级 / Composition 页面切换」提供 WinUI 风格的 Entrance、Slide、Drill / 返回、
Suppress，以及暂停、完成和重置操作。两页、资源与导航逻辑全部在 RenderSampleCore，
所有 2D 入口使用相同界面。采用共享交互 Composition，不表示原生矩阵卸载已开放。

Composition 页新增 CSS 位移、XAML 缩放和精确数学资格诊断，均来自 RenderSampleCore。
可表示的矩阵路径仍报告 Shared/TransformPublicationRequired；单标量原生支持不是完整
矩阵发布证明，不拆分卸载混合动画组。

## CSS/XAML 自动样式动画（2026-10-08）

Composition 页的 CSS/XAML opt-in、撤销与状态按钮操作同一完整非交互子树。
应用只激活普通选择器，框架持有隐藏快照、原生会话和共享回退。默认动画仍共享，只有
`DrawingComposition.PreferNativeStyleAnimations=True` 的目标尝试精确转换；关闭保持共享进度，
回退不轮询、不重新提升，Local/Binding/外部动画及应用显式会话优先。
所有平台仍使用 RenderSampleCore，不传入平台独有示例。设备部署/GTK4 探针/性能验收仍搁置。

The common Composition page also provides explicit `scene.Decorations.StartSubtree` capture,
replacement and restoration of a complete noninteractive subtree. The native snapshot stays
hidden until shared removal submission succeeds; original tree/model values stay intact.
Optional Skia snapshots use Skia's own backend/text owner. Other cases retain shared playback;
ordinary CSS/XAML animations remain shared unless the target explicitly opts in.

The generated-CSS decoration path now calls `scene.Decorations.Start`: the framework owns
the publication lease, host-native slot and shared fallback. Pages keep only an optional
control/diagnostic token, not a manual lease/fallback state machine. Direct native publishers
on the same host retire managed publications before creating their own pixels; external
layers remain caller-owned. Revocation seeks the original declarations to their logical
elapsed position, excluding pauses and avoiding a double-counted first shared frame.
This `Start` path remains explicit additive decoration dispatch, not ordinary CSS/XAML automatic
offload, subtree snapshot replacement or arbitrary native Z insertion.

Composition also exposes an explicit generated-CSS decorative publication and revocation demo
using a typed SurfaceOverlay contract (fixed, opacity-free, fully bounded output), not
a snapshot that replaces the adorned button. TargetOverlay eligibility additionally
checks the current shared paint slot, inherited clipping/group boundaries and explicit
coordination of other native layers; unknown conditions stay shared.
Lifetime changes retire native pixels and replay the same declarations on the shared
scene; the analysis-only button remains separate.

Composition now includes an analysis-only button for real build-generated XAML/CSS
animation declarations. Fixed decorative Opacity can become a finite typed candidate;
complex timelines, input, semantics and bindings remain shared. No automatic control
offload or platform-local sample is enabled.

Composition's native decoration example now negotiates a complete typed animation
group, distinguishes independent execution from Android's UI Looper, and really
starts shared animations when publication/start fails. All UI stays in RenderSampleCore.

Shape/Geometry's shared hot path now uses a single compound stroke fill instead
of boolean normalization on hover. Immutable sample boolean data is reused between
visits; control trees and input targets still retire normally.

The shared gallery includes **图形 / Shape 与 Geometry** (category 41): all six
shapes, holes, curves/arcs, gradient strokes, dashes and geometry replacement.
It also includes a shared subtree Geometry Clip demo and toggle: local null
overrides its CSS clip, while clearing the local value restores the style.
`RenderSampleShapes.mxaml/.mxcss/.cs` lives entirely in RenderSampleCore; Native and
optional Skia entries use the same page and existing surface.

The gallery now also includes Switch, RepeatButton/Thumb/ScrollBar, InputNumber,
Calendar, DatePicker, TimePicker and Dock/Wrap/UniformGrid/Viewbox categories (29–35).
Each shared page uses compiled XAML plus its matching code-behind. The date/time
page releases non-selected sections before mounting, and picker body templates
are mounted lazily, then retained across open/close. A static XAML DateRange
declaration demonstrates blackout dates without runtime markup parsing.
Both Native and optional Skia entries use the same examples and existing single
DrawingContentView. See the [control scope](../../Core/DrawControls/README.md#基础输入日期时间与布局控件2026-10-05).

## Optional Windows Skia GPU (2026-10-08)

`RenderSample.Skia.WinForms` keeps software Skia as its default. Select the
`Skia GPU Gallery` F5 profile, or pass `--mode=skia-gpu`, for hardware WGL/Skia
Ganesh GL 3.3. The same complete control/DataGrid gallery is used in every mode.
Restart to switch; no automatic software fallback is performed.

| Argument | Optional Skia WinForms sample | Regular WinForms sample |
| --- | --- | --- |
| none / `--mode=software` | Software Skia | Software GDI+ |
| `--mode=gdi` | Software GDI+ | Rejected |
| `--mode=native-gpu` / `--gpu2d` | Native Win2D GPU | Native Win2D GPU |
| `--mode=skia-gpu` | Skia GL GPU | Rejected; no Skia dependency |

The regular sample retains `--gpu2d --primitives`. Its three existing F5
profiles remain available. Startup code is shared in
`Source/Samples/Shared/ProjectWindowsRenderSampleShared`; the WGL framework
implementation lives in `Source/Shared/ProjectWindowsOpenGlShared`.

Skia GPU owns an independent HWND DC, GL context and GPU resource caches.
GDI+ supplies native text layout and glyph coverage tiles only; full frames,
shapes, images and effects stay on the GPU. Input/IME/accessibility use the
existing WinForms host. Only native Win2D mode registers the D3D diagnostic
producer. Skia mode does not advertise native texture/3D interop or independent
composition; those sample diagnostics can report unsupported capability.
Optional apps carry Skia NativeAssets and Win2D/Windows App SDK dependencies
even when software mode is selected. Software framework libraries acquire no
Skia or WGL reference.

Real hardware WGL window tests cover pixel colors, native glyphs, cancellation,
context restoration, HWND recreation, hide/empty-size recovery and DataGrid
virtualization. This does not establish gallery F5 visual/DPI/IME acceptance,
driver compatibility or a performance improvement. This entry covers WinForms;
the WinUI ANGLE entry is described below.

## Optional WinUI Skia GPU (2026-10-08)

Set `RenderSample.Skia.WinUI` as the startup project, choose x64, and use one of
its unpackaged F5 profiles. Every mode opens the same RenderSampleCore gallery,
including DataGrid. Restart to switch modes; no automatic software fallback occurs.

If Visual Studio shows a project warning overlay and only `Start`, reopen the
solution, set this project as startup, and choose Debug/x64. The new sample and
ANGLE SharedProjects use the standard `SharedGUID` metadata; their identifiers
match the `.shproj` entries. Design-time evaluation includes `LaunchProfiles`,
and selecting `Skia GPU Smoke (Unpackaged)` with `dotnet run --launch-profile`
was verified. This CLI check does not confirm the live VS dropdown: if the
warning remains, inspect the project warning/load message for its actual cause.

| Argument | Renderer |
| --- | --- |
| none / `--mode=skia-gpu` | Hardware ANGLE D3D11 / Skia Ganesh GLES 3 |
| `--mode=software` | Software Skia, presented through the existing WinUI host |
| `--mode=native-gpu` / `--gpu2d` | Existing native Win2D GPU |
| `--skia-gpu-smoke` | Real WinUI window and mode-isolation regression; exits on completion |

The regular `RenderSurface.WinUI` retains its default Win2D route, existing F5
profiles and smoke flags; it has no Skia/ANGLE dependency. Both apps import
`Source/Samples/Shared/ProjectWinUIRenderSampleShared`. Framework ANGLE ownership
is shared through `Source/Shared/ProjectWindowsAngleShared` and uses BCL-only
interop; WinUI references stay in the WinUI bridge.

Each Skia GPU host owns a separate hardware D3D11 device, EGL device/display,
GLES context and GPU cache. It binds a renderer-owned swap chain to the existing
SwapChainPanel; it creates no child HWND. Software Skia creates no ANGLE context.
DirectWrite/Win2D generates bounded glyph coverage tiles; full scenes and effects
stay on Skia GPU. Input, IME and UIA continue through the existing host. Native
texture/3D interop and independent composition are not advertised in Skia mode.

Hardware ANGLE pixel tests passed (4/4). The real WinUI smoke passed on Intel Arc:
glyphs, frame cancellation, a 20k-row DataGrid, panel resize, hide/show, explicit
retry, unload/reload, close, and separate software/native GPU hosts. Its result
is written to `%TEMP%/mxui-winui-skia-smoke.log`; require a `PASS:` marker as well
as exit code zero. Original Win2D and window-lifetime smokes also passed.
All three complete gallery modes were launched and closed through their normal
startup path without a render error.
This is not full gallery visual/DPI/IME/driver acceptance or evidence of a
performance improvement.

## Optional Apple Skia Metal GPU (2026-10-08)

`RenderSample.Skia.iOS` / `RenderSample.Skia.macOS` use the same complete control
and DataGrid gallery. F5 selects `Skia Metal GPU 2D` (default), `Native Metal GPU 2D`
or `Software 2D`; command arguments are `--mode=skia-gpu`, `--mode=native-gpu`
and `--mode=software`. Restart to switch. Optional apps carry platform Skia
NativeAssets, but software mode creates no Skia GPU context or command queue.
Original `RenderSurface.iOS/macOS` retain software defaults and `--gpu2d` native
Metal; they have no Skia dependency and reject `--mode=skia-gpu`.

Framework Apple GPU sources stay in `Source/Shared`; sample startup sources live
in `Source/Samples/Shared/ProjectAppleRenderSampleShared`. All modes use separate
hosts, sessions and caches. The new optional bridges reuse CoreText/input/IME,
with their bitmap drawing disabled in GPU mode. Glyph coverage tiles still use CPU.
No native-window control becomes GPU-rendered solely by choosing this drawing mode.

Apple SDK binding and startup C# probes passed; GL/GLES regression does not certify
Metal pixels. Build/link/package/F5 on a Mac and device testing are still pending,
including queue ordering, Retina, RTL/IME, lifecycle, transparency and performance.
## Default: responsive component gallery

All entries now open `RenderSampleGalleryWindow`, with a single drawing surface and
one lazily-created component page. Navigation retains the native host, renderer and
scene, and replaces/disposes only the factory-owned page tree. Native and optional Skia entries share the same gallery;
the selected renderer decorator is preserved. The gallery uses compiled XAML and
code-behind, not runtime XAML parsing.

The gallery declares native-window InputBindings in XAML: Ctrl+Shift+F6 opens the
overview, F7 selects the previous page and F8 the next (all with Ctrl+Shift).
The Commands page's Ctrl+K remains local to its focused drawing branch; switching
pages removes it. Native navigation and optional Skia share the window routing.
Text-editing keys are reserved for editors; composition/marked-text processing
leaves keys to the platform. This is window-scoped, not an OS-global shortcut.

The gallery keeps the native category/navigation chrome, but all drawing examples
share **one retained DrawingContentView and DrawingScene**. Its DrawingScrollViewer
measures the page extent and clips to a finite window viewport; page height no
longer determines the native surface/Skia bitmap height. Wheel, page keys, Shift-wheel
horizontal scrolling and thresholded touch panning use the same drawing path.
Touch panning cancels a button click and leaves editor/slider gestures to those controls.

Set `MXUI_RENDER_SAMPLE=multi-surface` to open the separate two-surface example
(`RenderSampleMultiSurfaceWindow`): independently themed scenes, editors and counters.
This is an explicit cost/ownership example, not the default gallery architecture.
Multiple bounded hosts remain valid for native/drawing mixed regions or independent
windows. They have separate render targets, caches and input/accessibility bridges;
one host per button is not recommended. Android SurfaceView native z-order must
still be respected when mixing overlays with WebView/native controls.

The groupings follow the [Ant Design component overview](https://ant.design/components/overview-cn/),
but list only implemented Mxui controls: Button/ToggleButton, Typography, Input,
Checkbox, Radio, ListBox, Image, Grid/Stack, and local theme/content alignment.
The new Select/ComboBox, Collapse/Expander, Slider, Progress and Tabs pages share
`RenderSampleValueControls.mxaml` + `.cs`, with optional compiled page CSS. The
examples include dynamic choices, a 5,000-item virtual dropdown, retained editor
content, keyboard/tick input, indeterminate progress and dynamic tab pages. These
are shared by all native and optional Skia entries.
Existing DataTemplate, ItemsPanel, XAML/CSS, AccessKey, transitions and theme/resource
examples remain available as separate advanced pages; this is not a claim of complete
Ant Design component coverage.

At a client width below 720 logical pixels, the sidebar is removed and the toolbar
provides previous/next/overview navigation. The overview also links to every page.
Basic examples wrap to the available width and can scroll vertically. The existing
wide advanced pages retain their fixed-layout examples and can scroll horizontally
as well. Resizing or rotating updates the layout without recreating the current page.
`MXUI_SAMPLE_LAYOUT=mobile` or `desktop` can force a layout for demonstration;
otherwise layout follows the actual client width, including safe-area/inset changes.

Set `MXUI_RENDER_SAMPLE=legacy` to open the previous comprehensive page, including
raw surface/text-layout/effect diagnostics. Its intentional customizations remain
unchanged. The descriptions below of overlapping buttons and effect controls apply
to that legacy entry, rather than the new gallery's landing page.

### 2026-10-04 navigation lifetime fix

The reproduced `DrawingScrollViewer` disposal exception came from the gallery
destroying generated template parts before their ListBox owner removed its template.
Page cleanup now leaves generated trees to their template owners and disposes page
owners before their remaining authored nodes. Presenter detach is also idempotent
when a part has already been disposed; public setters still reject disposed access.
Popup/tool-tip/focus/capture state is cleared before page destruction, while callback
targets are alive. Navigation requests from those callbacks are queued, and closing
the window during a popup callback cannot attach the next page to a disposed scene.

The same scene/host survives previous/next/overview navigation, so platform input,
semantic and renderer adapters are not rebuilt on every page. Root-only style
selectors no longer subscribe to unrelated ancestor states or allocate impossible
scope sessions. Relational selectors, template owners, inherited input states,
dynamic resources and CSS variable dependencies retain their update paths.
The forty-row long menu is built on first opening rather than during page navigation.
`Sample.Page.Create` and `Sample.Page.Dispose` separate construction and teardown
from the existing total `Sample.Page` diagnostic.

Validation was limited to 62 relevant Core contracts (including all 28 gallery
categories, realized ListBox, open Flyout/long menu, reentrant navigation and window
closure), plus two Native/Skia WinForms mount lifetime cases. Both WinForms sample
entries build without warnings/errors. In one headless run, the all-category
navigation case fell from about 17 seconds to 4 seconds after the style/lazy-menu
changes. These timings exclude visible-window presentation and are not device
latency guarantees; retest the reported interactions in the real gallery.

### Startup and slow-frame timing

Debug samples log `[Mxui.Render +...ms]` for application initialization, gallery/page
creation, surface mounting, first frame, and slow rendering/semantic publication.
Repeated slow reports are throttled to at most one every two seconds. Release samples
enable the same sink only with `MXUI_RENDER_TRACE=1`; the framework sink is otherwise
disabled by default and does not allocate timing objects per control.

These timings start at sample construction and do not measure WebAssembly download,
runtime bootstrapping, native composition, or input-to-display latency. They help
distinguish expensive page construction from rendering and accessibility publication;
they are not a benchmark or an acceptance runner.

For a targeted pixel-drawing comparison, run
`DrawingDataGridPipelinePerformanceTests` in `WinForms.Render.Tests`.
It pairs the same viewport and real measured fonts with and without ink, retaining
native state operations. It reports control-update and full-frame costs separately;
the no-ink path is test-only and is not a production rendering mode or GPU benchmark. GPU acceleration does not remove managed template creation/disposal work.
The Wasm sample's `?mxuiDiagnostics=1` also exposes the last 64 internal stage
records in `document.body.dataset.mxuiStages`, alongside the existing one-shot
`mxuiPerformance` frame checkpoint. The opt-in recorder does not poll; its timings
are inclusive (for example `DataGrid.Realize` is inside `Sample.Page.Layout`) and
must not be summed. Ordinary launches do not attach it.

The related framework changes reuse valid drawing layout and Grid track calculations,
skip unchanged native input/cursor/editor updates, and merge semantic invalidations
at UI-frame completion on Wasm/Android/iOS. Root detachment still clears semantic peers
immediately, queries remain live before publication, and focus/caret changes retain
their immediate input path. iOS resolves text focus without an accessibility snapshot,
and builds accessibility elements only while an accessibility service is active.

Focused build checks do not demonstrate that the reported multi-minute startup or
interaction delays are eliminated on devices. No device acceptance or full test suite
is run for this change; the new regression sources are compiled only.

### Cross-platform performance follow-up

The follow-up removes repeated work without changing renderer selection or disabling accessibility:

- Native `View.Measure` reuses only a valid identical constraint, handler and density epoch.
  `BeginInit`/`EndInit` batch initialization layout; ordinary property changes retain synchronous
  layout and handler notification semantics. The gallery uses the batch when creating its shell,
  switching pages and adapting navigation to the viewport.
- WinForms/GTK3/GTK4 notify native expose through `IRenderSurfaceExposeHost`, not a fake surface
  lifecycle change. WinForms unions the native paint clip with pending logical damage, preserving
  partial repainting instead of resetting all input/editor caches on every paint.
- Desktop semantic invalidations are published once per frame; GTK peer changes run in an idle
  callback after native drawing. Root replacement/removal still clears peers immediately. Native
  geometry writes and accessibility notifications are skipped when their values have not changed.
  Shared semantic ID queries use the current snapshot's indexes rather than rescanning its tree.
- TextBox retains line-height, text and placeholder layouts until their request changes or the
  scene releases resources. GDI+ groups retained text-element geometry into batches of up to 32
  measurable ranges. Skia retains caret measurements; neither path approximates Unicode glyph
  widths to obtain these savings.
- WASM text-layout cache eviction releases only cache ownership. Live controls retain independent
  leases, so exceeding the 512-entry LRU cannot dispose their layouts.
- WinForms, GTK3/GTK4, macOS, iOS and Win2D share bounded native-upload cache semantics with
  frame leases. Native uploads have a 16 MiB per-cache retention budget; live leases can exceed
  that budget temporarily. iOS oversized uploads are now released reliably with their frame.
  One-shot presentation snapshots bypass persistent upload caches, including Android's cache.
- Raster readback buffers transfer private ownership to `DrawingImage`, avoiding another full
  RGBA clone. The public image factory still copies caller-owned data.
- Built-in append-only style membership changes visit new branches only. Removal, reparenting
  and custom collection notifications retain complete reconciliation for correctness.

This is not a zero-copy GPU pipeline: Win2D still reads back and converts its frame before XAML
submission; Skia still produces a CPU snapshot; Apple raster paths still publish bitmap frames.
Those structural costs require stage timings before selecting another presentation architecture.
The current checks compile affected libraries, sample entries and regression sources only; they
do not measure device startup, input latency, native accessibility or memory under a running UI.

## One application, eight platform entries and an optional Skia entry

`renderSampleCore` owns the only sample application, `RenderSampleApp`, and its entire
native layout, drawing-control scene and TextLayout validation renderer. The WinForms,
GTK3, GTK4, WinUI, Wasm, Android, iOS and macOS projects instantiate it without
platform-specific scenario parameters. Each entry registers only its native Core
services and a fresh Render surface host through `RegisterRenderSample`.

The sample mixes native buttons with two handler-free drawing buttons on one
`DrawingContentView`. Only that surface adapter enters the native layout tree.
Its host requires `IRenderSurfaceInputFeature`; all eight sample hosts provide it.
`RenderSurfaceDemo` remains a WinForms compatibility launch project.

The drawn buttons now overlap through `RenderTransform` and expose controls for
`ZIndex` and group `Opacity`. Where the entry opts in to raster effects, the
same scene also demonstrates a drop shadow on the first button and blur on the
second, with an on/off toggle. Those entries also show a shared gradient,
image-brush and dashed-path swatch below the buttons. The ordinary WinForms entry uses its native GDI+
effect path. `RenderSample.Skia.Winform` is a separate opt-in entry using
`UseSkiaRender()` for the drawn scene and `SkiaSharp.NativeAssets.Win32` for
deployment; it does not change the ordinary entry's dependencies. The
remaining platform entries keep the shared page and show `Effects: unavailable`
until their effects receive platform acceptance. The WinUI entry currently
selects experimental native Win2D command-list rasterization unconditionally
in `App.xaml.cs` by the project author's choice. It uses `UseWin2DRender()` and enables the effect toggle. Its
TextLayout diagnostic surface remains on the existing XAML Shape path. The
text-layout diagnostic surface likewise stays native in both WinForms entries.
WinUI 3 reads the still-parsed `--win2d` flag from the process command line, not
`OnLaunched` arguments, but the current unconditional sample selection takes precedence.
For other WinUI applications, a `DrawingContentView` without an application-supplied
renderer decorator now selects the same native Win2D path through its host by default;
this sample deliberately retains its explicit selection. A directly attached custom
renderer still needs an explicit `UseWin2DRender()` call for raster effects.
Use `--host-default-win2d` to exercise the WinUI host's default selection with
the same shared scene and effects; ordinary launches retain the author's explicit
Win2D selection, and `--win2d` takes precedence if both flags are present.
An additional `--win2d-smoke` flag runs window-free 64×64 and nonuniform-DPI pixel gates,
then 40 resize/effect frames across 10 scene attachments at simulated 100%–200% scales, and exits;
it writes `mxui-win2d-smoke.log` to the process temporary directory on success.
`--win2d-bench` runs a separate 765×225, 30-frame two-effect-button baseline and
writes `mxui-win2d-bench.log`. It reports the whole renderer call, effect graph setup,
snapshot, native readback, BGRA conversion and submission to its offscreen test host.
Native filters may execute during readback, so setup time is not filter execution time;
the test host does not measure WinUI XAML composition or input latency.

The two WinForms entries can be published independently. A normal Release
publish contains no Skia assemblies or native assets; the Skia entry's publish
contains `SkiaRender`, `SkiaSharp` and `runtimes/win-x64/native/libSkiaSharp.dll`.
This verifies packaging separation. The ordinary and Skia WinForms entries have also
passed a local 150% scaling visual comparison of the buttons, swatches, and effect toggle;
that does not replace other devices' acceptance checks.

The eight entries are intended to show the same logical page and interactions,
not identical font rasterization or antialiasing pixels. Platform-only diagnostics
must stay outside `RenderSampleApp` and cannot replace a shared test scenario.

## Run

From the repository root:

```powershell
dotnet run --project Source/Samples/Render/RenderSample.WinForms/RenderSample.WinForms.csproj
dotnet run --project Source/Samples/Render/RenderSample.WinForms/RenderSample.WinForms.csproj -- --gpu2d
dotnet run --project Source/Samples/Render/RenderSample.WinForms/RenderSample.WinForms.csproj -- --gpu2d --primitives
dotnet run --project Source/Samples/Render/RenderSample.Skia.WinForms/RenderSample.Skia.WinForms.csproj
dotnet run --project Source/Samples/Render/RenderSample.GTK/RenderSample.GTK.csproj
dotnet run --project Source/Samples/Render/RenderSample.GTK4/RenderSample.GTK4.csproj
```

WinForms 的软件图库、GPU 图库和底层 GPU 矩形演示统一归属 `RenderSample.WinForms`。
不传参数保持软件图库；`--gpu2d` 使用原生 Win2D/Direct3D11 整树 GPU 绘制；
`--gpu2d --primitives` 运行点击换色、窗口缩放和按需呈现的底层 Direct2D 示例。
F5 提供 `Software Gallery`、`GPU Gallery`、`GPU Primitives` 三个启动配置，切换模式需重启。
原 `RenderSample.Gpu2D.Gallery.WinForms` 与 `RenderSample.Gpu2D.WinForms` 工程已合并移除。
合并工程沿用原 GPU 图库的 Windows x64、`net10.0-windows10.0.19041.0` 和 Windows App SDK
self-contained 配置，因此此示例的所有模式都携带 GPU 运行时依赖；软件模式不创建 GPU
宿主或注册 GPU producer，框架软件工程仍不引用 Win2D。独立 `RenderSample.Skia.WinForms`
继续作为可选软件 Skia 示例保留。

GTK3 and GTK4 require their respective native runtimes. Mobile, Apple, WinUI and
Wasm entries require the corresponding platform tooling and launch environment.

If the Apple entries report `Host has no input feature`, first verify that the
device's checkout contains `IRenderSurfaceInputFeature` on both Apple Render host
types and that their `GetFeature<IRenderSurfaceInputFeature>()` branch returns the
host. Rebuild **the sample project and its Render bridge from that checkout**;
launching an older `.app` bundle will still contain the old host assembly even if
`renderSampleCore` has changed. A source build on another machine does not update
the device bundle.

## Add another platform entry

1. Reference `renderSampleCore`, the platform control bridge and Render bridge.
2. Register the native application services and `RegisterRenderSample` with a
   factory that creates a fresh host for each surface.
3. Ensure the host supports `IDrawingSurfaceFeature`, `ITextLayoutContext` and
   `IRenderSurfaceInputFeature` before running the shared page.
4. Start `new RenderSampleApp()` without injecting a platform page or scenario.

`RenderSampleOverlayTree` adds component pages for Decorator, Adorner, Flyout, ToolTip and Tree. Native and optional Skia entries use the same generated XAML and default theme; only the active section participates in layout. TreeDataTemplate is compiled to typed factories/accessors, without runtime reflection or a user symbol file.

The “导航 / Menu 菜单” component page (`RenderSampleMenus.mxaml/.cs`) is shared by Native and optional Skia. It demonstrates explicit and observable tree-data menus, static command/header bindings, Ctrl+N and a normal button's Ctrl+Alt+N, CanExecute, check/radio items, nested context menus, Button.Flyout, dynamic nodes, keyboard focus restoration, and a long menu with wheel/keyboard/touch scrolling. Mobile has an explicit context-menu button as well as long press. Label.Target is declared directly through ElementName in XAML. Only this selected page is created; the gallery reserves a vertically scrollable content area rather than mounting all menu examples at startup.

The “命令 / KeyBinding、ToolBar 与 SplitButton” page uses statically compiled
XAML DataContext command bindings. Ctrl+K is page-scoped, not a system-global
shortcut; text editors process their own keys first. ToolBar supports ordered borrowed
items and arrow/Home/End navigation. SplitButton separates its primary command
from its secondary Flyout; its default lookless template is in DrawControls.Styles.
The same page now includes an observable ItemsSource ToolBar with a statically compiled
XAML DataTemplate, Auto/Never/Always overflow policies, add/remove/move actions and a
width toggle. Native and optional Skia share this page. Resize keeps existing command
instances; overflow uses the same drawing scene and surface. An application must opt
into the default styles or supply its own template parts.

Wasm-specific optimization is paused at the user's request. New framework functionality
continues with focused layout/lifetime and rendering checks; this is not a claim that
the previously reported browser latency or all-platform performance has been resolved.

The overview directory is virtualized in a fixed-height drawing scroll viewer: adding
categories does not construct every button/template at startup. Navigation detaches the
old live branch before disposing its owners, while retaining the one scene/host. The scene
paints its own theme surface brush so dark headings and status remain visible even when
native navigation chrome has a light background. Full-suite, browser and GPU timing evidence
and the remaining Debug Wasm navigation latency are recorded in RENDER_SAMPLE_ACCEPTANCE.md.

The 2026-10-04 focused CPU pass reduced warm Debug Wasm Overview→Menu managed
navigation from 2497.3 to 1912.0 ms and Menu→Overview from 2008.0 to 1697.3 ms
(three-sample medians, same build settings). This does not certify smooth navigation
or other platforms: template initialization and binding notification fan-out remain
the next CPU targets. See the dated acceptance section for stages, raw samples and
verification boundaries; no sample page cache or backend selection was introduced.

The same-day template follow-up initializes generated template parts before visual
publication. Against a fresh preceding-state baseline, warm Debug Wasm Menu navigation
fell from 1921.2 to 1742.1 ms and Menu attach from 1162.2 to 973.0 ms. Return navigation
was roughly unchanged. Unhelpful property-notification indexing prototypes were removed;
the next hotspots are Menu detach and Overview item/template creation during layout.

The next same-day CPU pass preserves item containers when the selected data template
and factory scope are unchanged, and stops retiring built-in style observers before
withdrawing a host's values. Against another fresh preceding-state baseline, warm
Debug Wasm Menu navigation fell from 1711.0 to 1454.5 ms and return navigation from
1655.6 to 1497.2 ms. Overview disposal fell from 133.9 to 30.9 ms; Overview layout
remains about 800 ms, not a smooth-navigation pass. Focused contracts passed 295/295,
plus 6/6 additional ListBox selection/scrolling/template-lifecycle contracts;
raw samples and remaining Menu attachment/layout costs are in the acceptance log.

The DataTemplate/ItemsPanel/Menu follow-up shares per-target style notification
handling, narrows positional observation to the actual subjects, allocates setter
provider slots on first match and reuses Core inheritance registration metadata.
In fresh Debug Wasm three-sample medians, DataTemplate enter/return changed from
855.2/1200.6 to 748.6/878.9ms; ItemsPanel from 1189.6/1204.9 to 1012.0/877.0ms;
Menu from 1519.1/1589.8 to 1341.2/1214.5ms. These are managed navigation measurements,
not an all-platform or smooth-performance pass. File's first submenu opening still
takes about 1427ms, dominated by popup attachment/ancestry notifications (~1073ms),
not popup layout (~22ms). Optional Menu.Open/Menu.Prepare/Popup.Attach/Popup.Layout
diagnostics expose these boundaries through the existing sink. The next CPU priority
is that attachment path and remaining Overview realization/layout; raw samples,
focused test coverage and browser interaction evidence are in the acceptance log.

The popup follow-up batches scene invalidation across mount/removal and complete
menu activation, including sibling selection and focus changes, while keeping
property/tree/binding callbacks synchronous. Same-boundary Debug Wasm Menu.Activate
medians fell from 2431.2 to 384.1ms for first opening, and 2134.0 to 116.2ms for
retained-template reopening; Popup.Attach fell from 1087.1 to 44.7ms. Menu.Activate
includes final input validation, unlike inner Menu.Open under an outer batch;
neither is click-to-present. Focused contracts passed 236/236. First template
creation (~261ms), Overview layout and ItemsPanel replacement remain performance
work. Other platforms and Release/AOT are not certified; see the acceptance log.

The item follow-up batches scene publication around realization, source changes,
panel replacement, viewport publication and mounted ApplyTemplate. Collection,
ancestry and binding callbacks stay synchronous. Style hosts retain moved members
only when a current built-in collection path still reaches the scope root; unknown
edges and actual departure use full reconciliation. A 12-row contract panel swap
now publishes 3 scene notifications instead of 275; a viewport shift publishes 1
instead of 38. Related contracts passed 255/255. Final Debug Wasm ordinary-to-virtual
panel replacement measured 457.4/434.8/435.3ms internally and no longer timed out
during the checked browser interactions. These are not click-to-frame or AOT data.
Optional Items.Panel and Items.Realize stages use the existing disabled-by-default
sink. Overview first realization/layout remains about 522/591ms; repeated theme,
resource and ancestry coordination during first mounting is the next CPU priority.

The mounting follow-up shares named INPC dispatch for tree/TemplateBinding sources,
retains common ancestor/resource subscriptions, and matches variable declarations
without re-evaluating setter-only rules. Sheets in one cascade share the current
pseudo-class snapshot, not state across notifications. Resource graph emptiness
(not lookup values) has an invalidated fast path; layout dirty marking is linear
while preserving custom IView dispatch, revisions and notifications. Related
contracts passed 326/326 and WinForms host/input/offscreen checks 22/22. Retained
ancestors are compared by identity even if third-party nodes override equality.

For a same-assembly Wasm development comparison, append `?mxuiPerformance=1` (or
`?mxuiDiagnostics=1&mxuiPerformance=1`). This explicitly disables managed debugger
support for that page; remove it for normal Debug breakpoints. It is not an AOT
build or proof that first-mount performance meets the target. Debug configuration
keeps LINQ throughput specializations unless overridden; the Release/AOT size
policy is unchanged. See the mounting follow-up in RENDER_SAMPLE_ACCEPTANCE.md for
measurements and remaining CPU work. Temporary fine-grained probes were removed.

The next lifecycle follow-up avoids copy-on-every-registration binding snapshots,
temporary template traversal/presenter pipelines, and cross-sheet sorting for
single-sheet themes without variables/animations. Actual DataGrid retirement
disposes owned rows/cells while still attached; live recycling remains unchanged.
Cross-container moves invalidate both parents' retained snapshots before observers.
Wasm retained text now shares bounded numeric geometry packets with packet-local
layout leases (no global resource registry). The checked Debug DataGrid cold frame
used 2 packets rather than 95, but cold entry still took about 5 seconds: managed
realization, ancestry changes and retirement remain priorities, not a completed
performance pass. See the next acceptance-log entry for measurements/limitations.

The ordinary ScrollViewer follow-up fixes retained layout beyond DataGrid:
position-only arrangement no longer relays out descendants, and fitting finite
arrangement preserves an existing unbounded Stack/scroll measurement. Nested
viewport culling reduces emitted ink; immutable text requests and child snapshots
are reused without freezing inherited fonts, virtual text or resource generations.
Actual generated native/optional Skia sample checks preserve button templates,
live status and endpoints. Debug Wasm drag update frames fell from about 150ms
to about 33ms within the round (a final repeat varied to 39-43ms), but cold entry,
virtual template switching and whole-tree/semantic work still need improvement.
This is not a completed browser/mobile performance pass or a GPU/60fps claim;
see the ordinary ScrollViewer entry in RENDER_SAMPLE_ACCEPTANCE.md.

The Calendar follow-up keeps its 42 reusable date buttons and replaceable XAML
theme, but uses the existing retained button-text presenter instead of generating
another TextBlock per date. Gallery-owned pages, generated content and immediately
discarded item containers retire while still attached; borrowed content and opt-in
container recycling retain their existing lifetime semantics. Wasm reuses unchanged
semantic wire rows only for the current live snapshot, including live text-selection
state. Debug Calendar entry/exit improved modestly in the checked browser, but
mounting, template-value withdrawal and whole-tree work remain expensive. This is
not a completed mobile/browser performance pass; see the Calendar acceptance entry.

The shared-template follow-up replaces sibling scans with weak identity-keyed
dependency registration and reuses root-resolution scratch collections. Plain
TemplateBinding no longer republishes solely because the same owner receives an
ancestry notification; live inherited properties, converters, fallback values and
TwoWay behavior are preserved. Stable scenes retain a text-part topology plan;
structural changes release old arrays immediately, while custom collections use
conservative rediscovery. DataGrid scalar cells retain their font/layout requests.
These changes reduce managed allocations, not the remaining whole-tree paint,
damage and semantic snapshot work. Final Debug Wasm Calendar entry/exit still took
about 1.64/1.54 seconds in the checked browser, so the performance target remains
unmet. See the shared-template acceptance entry for measurements and limits.

The retained-DataGrid follow-up translates one shared row-content layer for vertical
scrolling and skips fixed-height cell work when the realized window is unchanged.
Row cell creation and owned-grid retirement coalesce style evaluation before
layout/after retirement; grouping, details, auto heights and geometry changes keep
their full refresh paths. Live damage captures reuse dictionary storage, and
axis-aligned paint/culling bounds avoid unnecessary affine work. External drawing
binding and DataGrid model/collection/column/group/page subscriptions are weak at
the publisher-to-UI edge, while owners retain disposable leases. Tree ownership,
template instances and backend resources remain strong and explicitly released.
Debug Wasm still spends seconds creating/retiring DataGrid templates: this is a
bounded shared optimization and lifetime audit, not a completed performance fix.
See the retained-DataGrid acceptance entry for measurements and remaining risks.

The bulk-template follow-up prepares the whole DataGrid viewport under one style
transaction and applies geometry after the cascade settles. Scope membership is
reconciled once per explicit transaction, not once per retired template part.
Template retirement stops internal binding/resource observation before withdrawing
values, without skipping restoration for borrowed nodes or live replacements.
Generated XAML pages retire declared controls before their styles/resources; the
gallery retires its owned content before containing panels can detach it alive.
In the checked Debug Wasm browser, tail-window realization fell from about 1.35s
to 0.57s and DataGrid page disposal from 3.42s to 1.84s. First entry still took
4.20s, and retained drawing frames about 85ms: the performance target is not met.
See the bulk-template acceptance entry for targeted tests, measurements and limits.

## Launch profiles and optional Wasm Skia GPU (2026-10-08)

`RenderSurface.WinUI` exposes Win2D/default, native GPU 2D and host-default Win2D
unpackaged profiles. `RenderSample.Android` exposes software, HWUI and OpenGLES;
`RenderSample.Skia.Android` also exposes Skia GPU. Android profiles supply
`MXUI_RENDER_DRAWING`; the activity gives the `mxui.render` Intent extra priority.
For deployment outside Visual Studio, supply that extra explicitly, for example
`adb shell am start -n <package>/<activity> --es mxui.render gles`.
Profiles describe startup selection, not live backend switching. Projects
declare LaunchProfiles capability; Android preserves the file through SDK targets.
Builds pass; native VS profile selection and device launch still require testing.

`RenderSurface.Wasm` now has Canvas2D, WebGL2 and optional Skia GPU in its mode
selector. Selecting a mode creates a fresh page/canvas and independent caches.
Use `?mxuiPage=datagrid&mxuiPerformance=1&mxuiDrawing=skia-gpu` for the same
20,000-row comparison; choose `software` or `gpu` for the other modes. Keep the
tab foreground and the viewport/DPR/build identical. The benchmark waits for
completed frames, reports CPU submission separately, and exports the result as
JSON. Skia is a WebGL2-only CanvasKit prototype with browser-shaped glyph masks;
see [its capabilities and resource ownership](../../Bridges/Mxui.Wasm.Render.Skia/README.md).

Completed JSON includes bounded overlapping
CPU stage summaries; do not sum nested scopes or treat CPU submission as GPU time.
