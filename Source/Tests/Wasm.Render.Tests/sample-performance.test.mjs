import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Samples/Shared/ProjectWasmRenderSampleShared/wwwroot/performance.js', import.meta.url), 'utf8');
let instance = 0;
async function fixture(search) {
    globalThis.location = { search };
    globalThis.document = { body: { dataset: {} } };
    return import(`data:text/javascript;base64,${Buffer.from(source + `\n// instance ${++instance}`).toString('base64')}`);
}

test('ordinary launches neither report stages nor change document data', async () => {
    const api = await fixture('');
    assert.equal(api.isEnabled(), false);
    api.record('Surface.Frame', 'scene', 10);
    assert.deepEqual(document.body.dataset, {});
});

test('opt-in stage history is bounded and stores only scalar data in order', async () => {
    const api = await fixture('?mxuiDiagnostics=1');
    assert.equal(api.isEnabled(), true);
    for (let index = 0; index < 1000; index++) api.record('Surface.Frame', `scene ${index}`, index / 10);
    const rows = JSON.parse(document.body.dataset.mxuiStages);
    assert.equal(rows.length, 64);
    assert.deepEqual(rows[0], { sequence: 937, stage: 'Surface.Frame', subject: 'scene 936', milliseconds: 93.6 });
    assert.equal(rows.at(-1).sequence, 1000);
});

test('invalid timing or missing body is ignored without scheduling or throwing', async () => {
    const api = await fixture('?mxuiDiagnostics=1');
    for (const duration of [-1, NaN, Infinity]) api.record('Surface.Frame', 'scene', duration);
    assert.deepEqual(document.body.dataset, {});
    document.body = null;
    assert.doesNotThrow(() => api.record('Surface.Frame', 'scene', 1));
});

test('all three explicit backends export the same measured viewport without retaining browser objects', async () => {
    for (const [query,mode] of [['software','Canvas2D'],['gpu','WebGL2'],['skia-gpu','Skia GPU']]) {
        const api = await fixture('?mxuiDrawing=' + query);
        const display={},download={hidden:true};
        document.getElementById = id => id==='datagrid-benchmark-result'?display:id==='datagrid-benchmark-download'?download:null;
        globalThis.window={devicePixelRatio:1.5,innerWidth:1280,innerHeight:800};document.hidden=false;
        api.reportBenchmark('180 completed frames');
        const report=JSON.parse(document.body.dataset.mxuiBenchmark);
        assert.deepEqual(report,{mode,result:'180 completed frames',devicePixelRatio:1.5,viewport:[1280,800],hidden:false});
        assert.equal(download.hidden,false);
        assert.deepEqual(JSON.parse(decodeURIComponent(download.href.split(',').slice(1).join(','))),report);
        assert.equal(display.textContent,mode+': 180 completed frames');
    }
});
test('background comparisons reject before registering a RAF', async () => {
    const api=await fixture('');document.hidden=true;
    globalThis.requestAnimationFrame=()=>assert.fail('A hidden tab must not schedule the comparison.');
    assert.throws(()=>api.nextFrame(),/visible/);
});
test('backend diagnostics are sampled only after the completed benchmark', async () => {
    const api=await fixture('?mxuiDrawing=skia-gpu');let reads=0;
    document.getElementById=()=>null;globalThis.window={devicePixelRatio:1,innerWidth:1280,innerHeight:800};document.hidden=false;
    api.configureDrawingDiagnostics(()=>{reads++;return {fullFrameCpuUploads:0,activeCachedPaints:12};});
    api.record('Surface.Frame','scene',20);assert.equal(reads,0);
    api.reportBenchmark('180 completed frames');assert.equal(reads,1);
    assert.deepEqual(JSON.parse(document.body.dataset.mxuiBenchmark).drawing,{fullFrameCpuUploads:0,activeCachedPaints:12});
});

test('completed stage aggregation is included unchanged in the exported result', async () => {
    const api=await fixture('?mxuiDrawing=gpu');const download={hidden:true};
    document.getElementById=id=>id==='datagrid-benchmark-download'?download:null;
    globalThis.window={devicePixelRatio:1,innerWidth:1280,innerHeight:800};document.hidden=false;
    const cpuStages={measuredSteps:180,overlappingScopes:true,droppedSamples:0,
        stages:[{stage:'Scene.Layout',calls:200,totalMs:90,meanPerStepMs:.5,maxCallMs:2}]};
    api.reportBenchmark('180 completed frames',JSON.stringify(cpuStages));
    const report=JSON.parse(document.body.dataset.mxuiBenchmark);
    assert.deepEqual(report.cpuStages,cpuStages);
    assert.deepEqual(JSON.parse(decodeURIComponent(download.href.split(',').slice(1).join(','))),report);
});

test('drawing stages exclude warm-up and use fresh boundaries for repeated comparisons',async()=>{
    const api=await fixture('?mxuiDrawing=skia-gpu');let total=100,calls=20;
    document.getElementById=()=>null;globalThis.window={devicePixelRatio:1,innerWidth:1280,innerHeight:800};document.hidden=false;
    api.configureDrawingDiagnostics(()=>({}),()=>({enabled:true,clock:'performance.now',stages:[{stage:'Native.Flush',calls,totalMs:total}]}));
    api.beginMeasurement();total+=36;calls+=180;
    api.reportBenchmark('run 1',JSON.stringify({measuredSteps:180}));
    let report=JSON.parse(document.body.dataset.mxuiBenchmark);
    assert.deepEqual(report.drawingStages.stages,[{stage:'Native.Flush',calls:180,totalMs:36,meanPerStepMs:.2}]);
    assert.equal(report.drawingStages.gpuExecution,false);assert.equal(report.drawingStages.excludesWarmup,true);
    total+=90;calls+=30;api.beginMeasurement();total+=18;calls+=180;
    api.reportBenchmark('run 2',JSON.stringify({measuredSteps:180}));
    report=JSON.parse(document.body.dataset.mxuiBenchmark);
    assert.equal(report.drawingStages.stages[0].totalMs,18);
    api.reportBenchmark('no boundary');
    assert.equal(JSON.parse(document.body.dataset.mxuiBenchmark).drawingStages,undefined);
});

test('standalone Skia sample default labels match the actual selected backend',async()=>{
    const api=await fixture('');document.querySelector=()=>({content:'skia-gpu'});
    document.getElementById=()=>null;globalThis.window={devicePixelRatio:1,innerWidth:1280,innerHeight:800};
    api.reportBenchmark('gallery');assert.equal(JSON.parse(document.body.dataset.mxuiBenchmark).mode,'Skia GPU');
});
