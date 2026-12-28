import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
let serial = 0;
async function fixture(freeze = false) {
    function target() {
        const listeners = new Map();
        return {listeners, addEventListener(type, handler) {
            if (!listeners.has(type)) listeners.set(type, new Set());
            listeners.get(type).add(handler);
        }, removeEventListener(type, handler) { listeners.get(type)?.delete(handler); },
        emit(type, event = {}) { for (const handler of [...(listeners.get(type) ?? [])]) handler(event); },
        count() { return [...listeners.values()].reduce((sum, handlers) => sum + handlers.size, 0); }};
    }
    const win = globalThis.window = target();
    const doc = globalThis.document = {...target(), visibilityState: 'visible', focused: true, hasFocus() { return this.focused; }};
    if (freeze) doc.onfreeze = null;
    const api = await import('data:text/javascript;base64,' + Buffer.from(source + `\n// state-${++serial}`).toString('base64'));
    return {api, win, doc};
}
test('initial snapshot, duplicate event suppression, blur is not background', async () => {
    const {api, win, doc} = await fixture(); const states = []; let handle;
    handle = api.watchApplicationState(() => states.push(api.getApplicationState(handle)));
    assert.equal(api.getApplicationState(handle), '111'); assert.deepEqual(states, []);
    win.emit('blur'); win.emit('blur'); assert.deepEqual(states, ['121']);
    win.emit('focus'); assert.deepEqual(states, ['121', '111']);
    doc.visibilityState = 'hidden'; doc.emit('visibilitychange');
    assert.equal(api.getApplicationState(handle), '221'); // Background, Inactive, still Running.
    win.emit('focus'); assert.equal(api.getApplicationState(handle), '221');
    api.unwatchApplicationState(handle); assert.equal(win.count() + doc.count(), 0);
});
test('persisted pagehide suspends; pageshow resumes without closing app', async () => {
    const {api, win} = await fixture(); let closes = 0, handle;
    handle = api.watchApplicationState(() => {}); const discard = api.onDocumentDiscard(() => closes++);
    win.emit('pagehide', {persisted: true}); assert.equal(api.getApplicationState(handle), '222'); assert.equal(closes, 0);
    win.emit('pageshow', {persisted: true}); assert.equal(api.getApplicationState(handle), '111'); assert.equal(closes, 0);
    win.emit('pagehide', {persisted: false}); assert.equal(closes, 1);
    api.unwatchApplicationState(handle); api.off(discard); assert.equal(win.count(), 0);
});
test('freeze/resume only registered when API available; hidden resume stays background', async () => {
    const {api, win, doc} = await fixture(true); const handle = api.watchApplicationState(() => {});
    doc.visibilityState = 'hidden'; doc.emit('visibilitychange'); doc.emit('freeze');
    assert.equal(api.getApplicationState(handle), '222');
    doc.emit('visibilitychange'); win.emit('focus'); assert.equal(api.getApplicationState(handle), '222');
    doc.emit('resume'); assert.equal(api.getApplicationState(handle), '221');
    api.unwatchApplicationState(handle); assert.equal(doc.count() + win.count(), 0);
    const f = await fixture(); const h = f.api.watchApplicationState(() => {});
    assert.equal(f.doc.listeners.has('freeze'), false); f.api.unwatchApplicationState(h);
});
test('unsubscribe is idempotent, cached native callbacks are gated, restart has its own snapshot', async () => {
    const {api, win, doc} = await fixture(); let calls = 0;
    const handle = api.watchApplicationState(() => calls++);
    const late = [...win.listeners.get('blur')][0]; api.unwatchApplicationState(handle); api.unwatchApplicationState(handle);
    late(); assert.equal(calls, 0); assert.equal(api.getApplicationState(handle), '000');
    doc.focused = false; const fresh = api.watchApplicationState(() => calls++);
    late(); assert.equal(api.getApplicationState(fresh), '121'); assert.equal(calls, 0);
    api.unwatchApplicationState(fresh); assert.equal(win.count() + doc.count(), 0);
});
test('callback can unsubscribe itself without retaining any listeners', async () => {
    const {api, win, doc} = await fixture(); let handle, calls = 0;
    handle = api.watchApplicationState(() => { calls++; api.unwatchApplicationState(handle); });
    win.emit('blur'); assert.equal(calls, 1); assert.equal(win.count() + doc.count(), 0);
    win.emit('focus'); assert.equal(calls, 1);
});
test('partial native registration failure rolls back all already acquired listeners', async () => {
    const {api, win, doc} = await fixture(); const add = win.addEventListener;
    const original = new Error('registration');
    win.addEventListener = function(type, callback) { if (type === 'blur') throw original; add.call(this, type, callback); };
    assert.throws(() => api.watchApplicationState(() => {}), error => error === original);
    assert.equal(win.count() + doc.count(), 0);
});
test('multiple app-state leases unsubscribe independently', async () => {
    const {api, win, doc} = await fixture(); let first = 0, second = 0;
    const a = api.watchApplicationState(() => first++), b = api.watchApplicationState(() => second++);
    api.unwatchApplicationState(a); win.emit('blur'); assert.equal(first, 0); assert.equal(second, 1);
    assert.equal(api.getApplicationState(b), '121'); api.unwatchApplicationState(b); assert.equal(win.count() + doc.count(), 0);
});
