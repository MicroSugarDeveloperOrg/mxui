import { dotnet } from '../_framework/dotnet.js';
const options = new URLSearchParams(location.search);
const selectedDrawing = options.get('mxuiDrawing') ?? document.querySelector('meta[name=mxui-default-drawing]')?.content ?? 'software';
if (!['software', 'gpu', 'skia-gpu'].includes(selectedDrawing)) throw new Error('Unknown drawing mode: ' + selectedDrawing);
const gpuDrawing = selectedDrawing === 'gpu';
const skiaDrawing = selectedDrawing === 'skia-gpu';
dotnet.withEnvironmentVariable('MXUI_RENDER_DRAWING', skiaDrawing ? 'skia-gpu' : gpuDrawing ? 'webgl2' : 'software');
if (options.get('mxuiPage') === 'datagrid') dotnet.withEnvironmentVariable('MXUI_RENDER_PAGE', 'datagrid');
const mode = document.getElementById('drawing-mode');
mode.value = skiaDrawing ? 'skia-gpu' : gpuDrawing ? 'gpu' : 'software';
const performanceLink = document.getElementById('datagrid-performance-link');
const performanceUrl = new URL(performanceLink.href);
performanceUrl.searchParams.set('mxuiDrawing', mode.value);
performanceLink.href = performanceUrl.href;
// The native Wasm window owns/clears body. Keep this sample toolbar outside that
// host so switching remains available after the managed window is created.
document.documentElement.appendChild(mode.parentElement);
document.documentElement.appendChild(document.getElementById('error-display'));
mode.addEventListener('change', () => {
    const url = new URL(location.href); url.searchParams.set('mxuiDrawing', mode.value);
    location.href = url.href; // A fresh canvas/context and independent resource lifetime.
});
// Opt-in comparison using the same managed assemblies, without debugger support.
// Keep ordinary Debug launches debuggable. This is not Release/AOT or an acceptance result.
if (options.get('mxuiPerformance') === '1') {
    dotnet.withDebugging(0);
    const performanceReport = await import('./performance.js');
    const drawing = await import(skiaDrawing ? '/Mxui.Wasm.Render.Skia/skia-gpu.js' : gpuDrawing ? '/Mxui.Wasm.Render.WebGL2/gpu2d.js' : '/Mxui.Wasm.Render/drawing.js');
    drawing.configureTimings?.(true);
    performanceReport.configureDrawingDiagnostics(drawing.getDiagnostics, drawing.getTimings);
}
// Opt-in, one-shot samples after navigation, not a polling/acceptance loop.
// Works with both `dotnet run` and published assets: ?mxuiDiagnostics=1.
if (options.get('mxuiDiagnostics') === '1') {
    dotnet.withEnvironmentVariable('MXUI_RENDER_TRACE', '1');
    const render = await import('/Mxui.Wasm.Render/render.js');
    const drawing = await import(skiaDrawing ? '/Mxui.Wasm.Render.Skia/skia-gpu.js' : gpuDrawing ? '/Mxui.Wasm.Render.WebGL2/gpu2d.js' : '/Mxui.Wasm.Render/drawing.js');
    document.addEventListener('click', event => {
        if (!event.target.closest?.('button, canvas')) return;
        const started = performance.now(), before = drawing.getDiagnostics();
        requestAnimationFrame(() => setTimeout(() => {
            const current = drawing.getDiagnostics();
            const snapshot = {
                eventToNextFrameMs: performance.now() - started,
                render: render.getDiagnostics(), drawing: current,
                mode: skiaDrawing ? 'Skia GPU' : gpuDrawing ? 'WebGL2' : 'Canvas2D',
                commandBatches: (current.totalCommandBatches ?? current.commandBatches) - (before.totalCommandBatches ?? before.commandBatches),
                batchedCommands: (current.totalBatchedCommands ?? current.batchedCommands) - (before.totalBatchedCommands ?? before.batchedCommands),
                elements: document.querySelectorAll('*').length
            };
            // Also expose the last one-shot report as DOM data: long synchronous
            // Debug handlers can time out browser tooling before console collection.
            // No polling, no change to normal launches, no application-private JS state.
            document.body.dataset.mxuiPerformance = JSON.stringify(snapshot);
            console.info('[Mxui.Wasm.Resources]', JSON.stringify(snapshot));
        }, 0));
    }, true);
}
// Explicit lifecycle probe; never enabled during ordinary launches or benchmarks.
if (options.get('mxuiGpuLifecycle') === '1' && (gpuDrawing || skiaDrawing)) {
    const drawing = await import(skiaDrawing ? '/Mxui.Wasm.Render.Skia/skia-gpu.js' : '/Mxui.Wasm.Render.WebGL2/gpu2d.js');
    const panel = document.createElement('div');
    panel.style.cssText = 'position:fixed;right:8px;top:8px;z-index:10001;background:white;padding:8px;font:14px sans-serif';
    const output = document.createElement('output');
    let extension;
    for (const [label, action] of [['丢失 GPU 上下文', () => {
        const canvases = [...document.querySelectorAll('canvas')].filter(c => c.isConnected && c.width && c.height);
        if (canvases.length !== 1) throw new Error('Lifecycle probe requires exactly one live render canvas.');
        extension = canvases[0].getContext('webgl2')?.getExtension('WEBGL_lose_context');
        if (!extension) throw new Error('WEBGL_lose_context is unavailable.');
        extension.loseContext();
    }], ['恢复 GPU 上下文', () => {
        if (!extension) throw new Error('Lose the context first.');
        extension.restoreContext();
    }], ['读取 GPU 资源', () => {
        output.textContent = JSON.stringify(drawing.getDiagnostics());
        document.body.dataset.mxuiGpuLifecycle = output.textContent;
    }]]) {
        const button = document.createElement('button');button.textContent = label;
        button.addEventListener('click', () => { try { action(); } catch (error) { output.textContent = String(error); } });
        panel.appendChild(button);
    }
    output.style.display = 'block';output.style.maxWidth = '600px';panel.appendChild(output);
    document.documentElement.appendChild(panel);
}
await dotnet.run();
