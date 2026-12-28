import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { runInNewContext } from 'node:vm';

const taskSource = await readFile(new URL('../../../Build/Tasks/MxuiPrepareWasmStartup.cs', import.meta.url), 'utf8');
const bootstrap = taskSource.match(/const string bootstrap = @"<script[^>]*>([\s\S]*?)<\/script>";/)[1];
const drawingSource = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url), 'utf8');
const domSource = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
let serial = 0;
function fixture(canvas = false) {
    const document = new EventTarget(), window = new EventTarget(), frames = [], marks = [];
    const status = { textContent: 'Loading' };
    const screen = { removed: false, querySelector: () => status, remove() { this.removed = true; } };
    document.getElementById = () => screen.removed ? null : screen;
    document.querySelector = () => canvas ? {} : null;
    runInNewContext(bootstrap, { document, window, performance: { mark: name => marks.push(name) }, requestAnimationFrame: fn => frames.push(fn) });
    return { document, window, screen, status, frames, marks };
}

test('native-only startup waits for DOM painting and drawing startup waits for an actual submitted frame', () => {
    const native = fixture(); native.document.dispatchEvent(new Event('mxui:application-ready'));
    assert.equal(native.screen.removed, false); native.frames.shift()(); assert.equal(native.screen.removed, false); native.frames.shift()();
    assert.equal(native.screen.removed, true);
    const drawing = fixture(true); drawing.document.dispatchEvent(new Event('mxui:application-ready'));
    assert.equal(drawing.frames.length, 0); assert.equal(drawing.screen.removed, false);
    drawing.document.dispatchEvent(new Event('mxui:first-frame')); assert.equal(drawing.screen.removed, true);
    assert.deepEqual(drawing.marks, ['mxui:startup-document','mxui:application-ready','mxui:first-frame']);
});

test('startup failure remains visible, successful completion removes temporary listeners', () => {
    const f = fixture(true); f.window.dispatchEvent(Object.assign(new Event('unhandledrejection'), { reason: new Error('bootstrap failed') }));
    assert.match(f.status.textContent, /bootstrap failed/); assert.equal(f.screen.removed, false);
    f.document.dispatchEvent(new Event('mxui:first-frame')); f.status.textContent='unchanged';
    f.window.dispatchEvent(Object.assign(new Event('error'), { message: 'late error' })); assert.equal(f.status.textContent,'unchanged');
    f.document.dispatchEvent(new Event('mxui:first-frame')); assert.equal(f.marks.filter(name=>name==='mxui:first-frame').length,1);
});

test('offscreen and zero-size frames cannot dismiss the loader, presentation reports once after paint', async () => {
    const api = await import(`data:text/javascript;base64,${Buffer.from(drawingSource).toString('base64')}#${++serial}`);
    const events=[], frames=[];globalThis.document={dispatchEvent:event=>events.push(event.type)};globalThis.requestAnimationFrame=fn=>frames.push(fn);
    api.notifyFirstFrame({width:100,height:100,isConnected:false});api.notifyFirstFrame({width:0,height:100,isConnected:true});
    assert.equal(frames.length,0);api.notifyFirstFrame({width:100,height:100,isConnected:true});api.notifyFirstFrame({width:100,height:100,isConnected:true});
    assert.equal(frames.length,1);assert.equal(events.length,0);frames.shift()();assert.deepEqual(events,['mxui:first-frame']);
    delete globalThis.document;delete globalThis.requestAnimationFrame;
});

test('native form identities are unique and do not overwrite submission names or application custom IDs', async () => {
    globalThis.document={createElement:tag=>({tagName:tag}),getElementById:id=>id==='mxui-field-1'?{}:null};
    const api=await import(`data:text/javascript;base64,${Buffer.from(domSource).toString('base64')}#${++serial}`);
    const input=api.createElement('input'),text=api.createElement('textarea'),select=api.createElement('select');
    assert.equal(new Set([input.id,text.id,select.id]).size,3);assert.notEqual(input.id,'mxui-field-1');assert.equal(input.name,undefined);
    input.id='business-email';api.createElement('input');assert.equal(input.id,'business-email');assert.equal(api.createElement('div').id,undefined);
    delete globalThis.document;
});
