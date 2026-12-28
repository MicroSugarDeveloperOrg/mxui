import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);
class Events {
    listeners = new Map(); removes = 0; failAdd = false; failRemove = false;
    addEventListener(type, callback) {
        if (this.failAdd) throw Error('add');
        (this.listeners.get(type) ?? this.listeners.set(type, new Set()).get(type)).add(callback);
    }
    removeEventListener(type, callback) {
        this.removes++;
        if (this.failRemove) throw Error('remove');
        this.listeners.get(type)?.delete(callback);
    }
    emit(type) { for (const cb of this.listeners.get(type) ?? []) cb(); }
}
function setup() {
    const window = new Events(); const visual = new Events();
    Object.assign(visual, { offsetLeft: 10, offsetTop: 20, width: 300, height: 400 });
    window.visualViewport = visual; globalThis.window = window;
    globalThis.document = { documentElement: { clientWidth: 800, clientHeight: 600 } };
    return { window, visual };
}
test('window metrics are CSS pixels and visual pan/zoom is not keyboard visibility', () => {
    setup(); window.devicePixelRatio = 2; window.scrollX = 100;
    assert.deepEqual(api.getWindowEnvironment(), [800, 600, 10, 20, 300, 400]);
});
test('unsupported visual viewport and absent document remain distinguishable', () => {
    setup(); delete window.visualViewport;
    assert.deepEqual(api.getWindowEnvironment(), [800, 600]);
    delete globalThis.document; assert.deepEqual(api.getWindowEnvironment(), []);
});
test('invalid visual metrics do not erase valid layout metrics', () => {
    setup(); window.visualViewport.height = NaN;
    assert.deepEqual(api.getWindowEnvironment(), [800, 600]);
    document.documentElement.clientWidth = -1; assert.deepEqual(api.getWindowEnvironment(), []);
});
test('browser viewport segments report a zero-width fold or a reserved gap without inventing a posture', () => {
    const { window } = setup();
    const rect = (left, top, right, bottom) => ({ left, top, right, bottom });
    assert.deepEqual(api.getWindowViewportDivision(), []);
    window.viewport = { segments: [rect(0, 0, 800, 600)] };
    assert.deepEqual(api.getWindowViewportDivision(), [0]);
    window.viewport.segments = [rect(420, 0, 800, 600), rect(0, 0, 400, 600)];
    assert.deepEqual(api.getWindowViewportDivision(), [1, 400, 0, 20, 600, 0]);
    window.viewport.segments = [rect(0, 300, 800, 600), rect(0, 0, 800, 300)];
    assert.deepEqual(api.getWindowViewportDivision(), [2, 0, 300, 800, 0, 0]);
    window.navigator = { devicePosture: { type: 'folded' } };
    assert.deepEqual(api.getWindowViewportDivision(), [2, 0, 300, 800, 0, 2]);
    window.navigator.devicePosture.type = 'continuous';
    assert.deepEqual(api.getWindowViewportDivision(), [2, 0, 300, 800, 0, 1]);
    window.viewport.segments = [rect(0, 0, 401, 600), rect(400, 0, 800, 600)];
    assert.deepEqual(api.getWindowViewportDivision(), []);
});
test('explicit keyboard overlap and posture changes are observed without treating zoom as a keyboard', () => {
    const { window } = setup();
    window.navigator = { devicePosture: new Events(), virtualKeyboard: new Events() };
    const { devicePosture, virtualKeyboard } = window.navigator;
    assert.deepEqual(api.getWindowInputPane(), []);
    virtualKeyboard.boundingRect = { x: 0, y: 380, width: 800, height: 220 };
    assert.deepEqual(api.getWindowInputPane(), [0, 380, 800, 220]);
    let changes = 0;
    const handle = api.watchWindowEnvironment(() => changes++);
    devicePosture.emit('change');
    virtualKeyboard.emit('geometrychange');
    assert.equal(changes, 2);
    virtualKeyboard.boundingRect.height = 0;
    assert.deepEqual(api.getWindowInputPane(), []);
    virtualKeyboard.boundingRect.height = Infinity;
    assert.deepEqual(api.getWindowInputPane(), []);
    api.unwatchWindowEnvironment(handle);
    devicePosture.emit('change');
    virtualKeyboard.emit('geometrychange');
    assert.equal(changes, 2);
});
test('segment media queries invalidate geometry even with the same window size', () => {
    const { window } = setup();
    const query = new Events(); window.matchMedia = () => query;
    let changes = 0;
    const handle = api.watchWindowEnvironment(() => changes++);
    query.emit('change'); assert.equal(changes, 1);
    api.unwatchWindowEnvironment(handle);
    query.emit('change'); assert.equal(changes, 1);
});
test('watch observes resize and pan on both sources and unwatch is idempotent', () => {
    const { window, visual } = setup(); let changes = 0;
    const handle = api.watchWindowEnvironment(() => changes++);
    window.emit('resize'); window.emit('scroll'); visual.emit('resize'); visual.emit('scroll');
    assert.equal(changes, 4);
    api.unwatchWindowEnvironment(handle); api.unwatchWindowEnvironment(handle);
    window.emit('resize'); visual.emit('scroll'); assert.equal(changes, 4);
    assert.equal(window.removes, 2); assert.equal(visual.removes, 2);
});
test('partial subscription failure unwinds existing source listeners', () => {
    const { window, visual } = setup(); visual.failAdd = true;
    assert.throws(() => api.watchWindowEnvironment(() => {}), /add/);
    assert.equal(window.listeners.get('resize').size, 0);
    assert.equal(window.listeners.get('scroll').size, 0);
});
test('failed removal still retires callbacks and attempts all removals', () => {
    const { window, visual } = setup(); let changes = 0;
    const handle = api.watchWindowEnvironment(() => changes++);
    window.failRemove = true;
    assert.throws(() => api.unwatchWindowEnvironment(handle), /remove/);
    window.emit('resize'); visual.emit('scroll'); assert.equal(changes, 0);
    assert.equal(window.removes, 2); assert.equal(visual.removes, 2);
    assert.doesNotThrow(() => api.unwatchWindowEnvironment(handle));
});
