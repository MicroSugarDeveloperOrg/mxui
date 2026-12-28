// Sample-only diagnostics and an explicit RAF-paced comparison. No polling,
// external requests or retained managed controls.
const enabled = new URLSearchParams(location.search).get('mxuiDiagnostics') === '1';
const stages = [];
let sequence = 0;
let drawingDiagnostics;
let drawingTimings, timingBefore;

// Called by the sample at startup. Capture backend counters once, after the
// measured sequence; never add resource polling to the timed frames.
export function configureDrawingDiagnostics(read, readTimings) { drawingDiagnostics = read; drawingTimings = readTimings; }
export function beginMeasurement() { timingBefore = drawingTimings?.(); }

export function isEnabled() { return enabled; }
export function nextFrame() {
    if (document.hidden) throw new Error('Keep the DataGrid comparison tab visible; background RAF timing is not comparable.');
    return new Promise(resolve => requestAnimationFrame(() => resolve()));
}
export function reportRenderFailure(error) {
    const display = document.getElementById('error-display');
    if (display) { display.textContent = error; display.style.display = 'block'; }
}
export function reportBenchmark(result, cpuStagesJson) {
    const selected = new URLSearchParams(location.search).get('mxuiDrawing') ?? document.querySelector?.('meta[name=mxui-default-drawing]')?.content;
    const mode = selected === 'skia-gpu' ? 'Skia GPU' : selected === 'gpu' ? 'WebGL2' : 'Canvas2D';
    const display = document.getElementById('datagrid-benchmark-result');
    if (display) display.textContent = mode + ': ' + result;
    const report = {mode, result, devicePixelRatio: window.devicePixelRatio,
        viewport: [window.innerWidth, window.innerHeight], hidden: document.hidden};
    if (cpuStagesJson) report.cpuStages = JSON.parse(cpuStagesJson);
    if (drawingDiagnostics) report.drawing = drawingDiagnostics();
    if (drawingTimings && timingBefore?.enabled) {
        const after = drawingTimings();
        const measuredSteps = report.cpuStages?.measuredSteps;
        report.drawingStages = {clock:after.clock, gpuExecution:false, excludesWarmup:true,
            dispatchExcludesGlyphWork:true, stages:after.stages.map(value => {
                const before = timingBefore.stages.find(row => row.stage === value.stage);
                const calls = value.calls - (before?.calls ?? 0), totalMs = value.totalMs - (before?.totalMs ?? 0);
                return {stage:value.stage, calls, totalMs,
                    meanPerStepMs:measuredSteps > 0 ? totalMs / measuredSteps : null};
            })};
    }
    timingBefore = undefined;
    document.body.dataset.mxuiBenchmark = JSON.stringify(report);
    const download = document.getElementById('datagrid-benchmark-download');
    if (download) {
        download.href = 'data:application/json;charset=utf-8,' + encodeURIComponent(JSON.stringify(report, null, 2));
        download.hidden = false;
    }
}

export function record(stage, subject, milliseconds) {
    if (!enabled || !document.body || !Number.isFinite(milliseconds) || milliseconds < 0) return;
    stages.push({ sequence: ++sequence, stage, subject, milliseconds });
    if (stages.length > 64) stages.shift();
    document.body.dataset.mxuiStages = JSON.stringify(stages);
}
