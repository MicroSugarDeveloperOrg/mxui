# Native 3D browser regressions

## Retained text baselines

`text-baseline.html` compares Canvas2D, WebGL2 and CanvasKit ink against an independent native Canvas reference at the published alphabetic baseline. Serve it with the bridge roots at `/Mxui.Wasm.Render/`, `/Mxui.Wasm.Render.WebGL2/` and `/Mxui.Wasm.Render.Skia/` (including local CanvasKit assets). The self-running fixture publishes JSON in `#result` and sets `body[data-test-complete="true"]` only after all backends finish.

The 192-case matrix checks all four edges: line heights 14/22/96, session raster scales 1/2, sizes 14/32, Latin, CJK/emoji and RTL, italic accents, start/center/end alignment, fill/stroke, clipping and multi-tile lines. Integrated column alpha also guards against dropped or doubled tiled ink. It checks glyph-cache reuse across leading changes and terminal session/layout/texture release. Session scales are separate from physical display DPI. These are pixel/resource contracts, not full Gallery performance acceptance.

The dedicated `wasm-text-pixels` CI job runs the complete matrix at browser DPR 1 and 2 using pinned test-only Playwright and CanvasKit dependencies, with Chromium software GL. Missing dependencies, failed backends or incomplete case counts fail this job; it does not silently skip. JSON and screenshots are saved to `TestResults/wasm-text-pixels` (override with `MXUI_TEXT_PIXEL_RESULTS`). This separate job does not launch all optional browser suites in the ordinary Node gate.

```sh
npm ci --prefix Source/Tests/Wasm.Render.Tests/browser-tools --ignore-scripts
node Source/Tests/Wasm.Render.Tests/browser-tools/node_modules/playwright/cli.js install chromium
dotnet build Source/Bridges/Mxui.Wasm.Render.Skia/Mxui.Wasm.Render.Skia.csproj -c Release
node Source/Tests/Wasm.Render.Tests/browser-text-baseline.mjs
```

The bridge build restores its locked CanvasKit assets. CI copies the same `bin/canvaskit.js`, `bin/canvaskit.wasm` and `LICENSE` files from its locked npm package. The pure Node suites separately guard numeric/caret geometry, final wrapped/trimmed ink, fill/stroke baselines and font scaling.

For the optional DOM presentation tests, run
`node --test Source/Tests/Wasm.Render.Tests/dom-render.test.mjs` for protocol,
retention, input-focus and bounded commit tests. These DOM doubles are not browser
performance acceptance; the full Gallery computer-use measurements are recorded
separately and do not currently establish a switching/scrolling improvement.

`browser-native3d.test.mjs` serves the bridge modules itself and checks real WebGL2 pixels and release. `webgl3d.test.mjs` checks packet/resource contracts without a browser.

`browser-native3d-sample.test.mjs` additionally exercises the managed .NET sample. Build and start `Source/Samples/Render/RenderSample.3D.Wasm/RenderSample.3D.Wasm.csproj`, then set `MXUI_NATIVE3D_SAMPLE_URL` to the HTTP URL printed by the dev server. Restart that server after rebuilding the sample so its asset index is current.

```powershell
$env:MXUI_NATIVE3D_SAMPLE_URL = 'http://127.0.0.1:<dev-server-port>/'
# Optional overrides when Playwright or Chrome are outside the default installation:
$env:MXUI_PLAYWRIGHT_PATH = '<absolute path to playwright package>'
$env:MXUI_CHROMIUM_PATH = '<absolute path to Chrome executable>'
node --test Source/Tests/Wasm.Render.Tests/browser-native3d-sample.test.mjs Source/Tests/Wasm.Render.Tests/browser-native3d.test.mjs Source/Tests/Wasm.Render.Tests/webgl3d.test.mjs
```

The managed test skips when no sample URL is configured. Its canvas resizing, real WebGL context loss, detach/remount and final application shutdown check resource counters; optional `MXUI_NATIVE3D_SCREENSHOT` saves the restored scene before shutdown. Synthetic pagehide dispatch verifies application callbacks, including the persisted branch, and does not prove real BFCache navigation. This is a lifecycle/display regression, not an AOT performance benchmark or proof of physical hardware acceleration.

## Optional native 3D Worker

`browser-worker-webgl3d.test.mjs` serves modules itself and uses a real Worker-owned WebGL2 context. It checks pixels, target ownership, upload reuse, two outstanding recordings, backing-store resize, real context loss/recovery and shutdown. `worker-webgl3d-fault-fixture.js` is test-only and is never deployed with bridge assets.

`browser-worker-native3d-sample.test.mjs` uses the same `MXUI_NATIVE3D_SAMPLE_URL` but appends `?background3d=worker`. It verifies scene changes, 12 resizes, two deliberately blocked recordings followed by 5 more resizes, stale-result retirement, hide/show, four remounts and final worker/resource release. Native worker execution is delayed only by a Playwright test fixture; production contains no fault hooks.

```powershell
node --test --test-concurrency=1 Source/Tests/Wasm.Render.Tests/browser-worker-webgl3d.test.mjs Source/Tests/Wasm.Render.Tests/browser-worker-native3d-sample.test.mjs
```

This is an optional native viewport owner, not a Worker texture-import feature for CanvasKit or GPU2D. HTML canvas transfer is irreversible, so mode switches need a new host/canvas. Promise/barrier replies indicate CPU command submission, not GPU completion. Hidden/remountable hosts retain one idle worker; terminal shutdown releases it. The tests use non-AOT .NET and do not resume the deferred Wasm scrolling benchmark work.

## Optional copied Worker triangles in GPU2D / CanvasKit

`browser-worker-mesh.test.mjs` serves the bridge modules and checks real ImageBitmap
transfer into both UI GPU backends: orientation, premultiplied transparency, clip,
subsequent 2D drawing, fractional DPI, UI context loss/recovery and resource release.
`worker-triangle-transfer.test.mjs` tests capacity, exact target/one-time consumption,
late replies, failed upload/post, invalid dimensions, deadlines and bounded shutdown
with protocol doubles; it does not claim real GL execution.

`browser-worker-mixed-sample.test.mjs` uses `MXUI_NATIVE3D_SAMPLE_URL` for the actual
managed sample and selects `mxuiDrawing=webgl2` and `mxuiDrawing=skia-gpu`, each with
`background3d=worker`. It exercises scene changes, two deliberately held recordings
during repeated resize, stale snapshots, hide/show, remount and terminal shutdown.
Only the test routes inject delay; production has no fault hooks.

```powershell
node --test --test-concurrency=1 Source/Tests/Wasm.Render.Tests/worker-triangle-transfer.test.mjs Source/Tests/Wasm.Render.Tests/browser-worker-mesh.test.mjs Source/Tests/Wasm.Render.Tests/browser-worker-mixed-sample.test.mjs
```

Without Playwright the pixel test skips; a configured managed URL requires Playwright.
Without a sample URL managed tests skip. This separate capability copies a bounded
3D region; it never shares Worker GL handles or transfers the UI canvas. Test results
do not establish AOT throughput, a GPU speedup or cross-device fence semantics.

`browser-worker-transfer-recovery.test.mjs` adds managed capability, retry and
profiling coverage for both UI GPU backends. It loses the actual idle Worker GL
context, throws a Worker error, rejects a subsequent startup probe, and holds a
recording with an accelerated test-only deadline; explicit retry restores each.
It checks query feedback, persistent retry/failure counters, disabled timings,
enabled stage samples and terminal release. Run with the same configured sample
URL and Playwright/Chrome paths. Startup rejection and shortened timers are test
fixtures; production retains 10-second startup and 30-second recording deadlines.
Neither these checks nor counters establish GPU completion time or a speedup.

```powershell
node --test --test-concurrency=1 Source/Tests/Wasm.Render.Tests/browser-worker-transfer-recovery.test.mjs
```

## Copied Worker continuous lifecycle stress

`browser-worker-transfer-soak.test.mjs` runs the real managed WebGL2 and CanvasKit
sample at DPR 1.5 for a fixed interval (120 seconds per backend by default, at least
60 cycles). It alternates camera edits, viewport sizes, visibility, detach/remount,
two deliberately blocked recordings, actual Worker GL loss and Worker errors with
explicit recovery. Every idle checkpoint checks bounded transfer ownership and
the combined UI/triangle admission counters. Hidden hosts may retain up to two
finished snapshots until the next visible owner frame; a detached remountable host
may retain its UI context. Terminal shutdown must retire them all.

The final Worker intentionally ignores shutdown with two pending recordings. This
checks the real five-second retirement fallback, without shortening production
timers. All delays, loss and missing acknowledgements are injected only through
test routes. The sample's error panel is also recreated after body replacement.

```powershell
# Same sample URL, Playwright and browser executable variables as above.
$env:MXUI_WORKER_SOAK_SECONDS = '300' # 30..3600 seconds per backend
node --test --test-concurrency=1 Source/Tests/Wasm.Render.Tests/browser-worker-transfer-soak.test.mjs
```

`browser-mesh-budget.test.mjs` verifies real GPU allocation admission in both
backends: a 48 MiB triangle pool cap, subsequent 2D image admission in the shared
64 MiB budget, failure rollback, usable next frames and terminal zero counters.
The protocol suite additionally checks 1000 failed epochs with held and pending
frames, late replies, stable failure state, deadline cancellation and one-time
termination. These are ownership and bounded-duration regressions; they do not
measure driver memory, prove a days-long soak or establish AOT performance.

## Managed application title bars

Build `RenderSample.Wasm` with current bridge/sample dependencies, then run:

```powershell
$env:MXUI_WASM_ASSET_MANIFEST = '<absolute path>/RenderSample.Wasm.staticwebassets.runtime.json'
$env:MXUI_PLAYWRIGHT_PATH = '<absolute path to playwright package>'
$env:MXUI_CHROMIUM_PATH = '<absolute path to Chrome or Edge executable>'
$env:MXUI_WASM_TITLEBAR_RESULTS = '<optional output directory>'
node --test Source/Tests/Wasm.Render.Tests/browser-titlebar.test.mjs
```

The three managed browser tests cover Canvas2D, WebGL2 and CanvasKit. They check
startup ownership, title visibility, separate/overlay layout, custom/default
content, page navigation and real text input, body-canvas identity, narrow/wide
viewports, and a viewport/DPR round trip including physical canvas dimensions.
They do not inject handler refresh calls. Chromium's metrics-only DPR override
without CSS-size changes emits no resize/resolution event; the tested zoom case
includes the viewport change. This is not a physical monitor or mobile keyboard
test. The suite skips without a configured manifest/Playwright; acceptance runs
must explicitly configure both and require all three tests to pass without skips.
