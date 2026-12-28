import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
let serial = 0;
async function fixture({mode = 'modern', primary = 'fine'} = {}) {
    const queries = new Map(); let preference = primary, additions = 0, failure = 0;
    globalThis.window = {maxTouchPoints: 10, matchMedia(query) {
        assert.match(query, /^\(pointer: (fine|coarse)\)$/, 'Only the primary pointer is evidence of a preference.');
        if (queries.has(query)) return queries.get(query);
        const kind = query.slice(10, -1); const handlers = new Set();
        const item = {handlers, get matches() { return preference === 'both' || preference === kind; }};
        const add = handler => { handlers.add(handler); if (++additions === failure) throw Error('native add'); };
        if (mode === 'modern') { item.addEventListener = (_, handler) => add(handler); item.removeEventListener = (_, handler) => handlers.delete(handler); }
        if (mode === 'legacy' || mode === 'mixed') { item.addListener = add; item.removeListener = handler => handlers.delete(handler); }
        if (mode === 'mixed') item.addEventListener = () => assert.fail('An incomplete modern pair must use the legacy pair.');
        queries.set(query, item); return item;
    }};
    const api = await import('data:text/javascript;base64,' + Buffer.from(source + `\n// adaptive-${++serial}`).toString('base64'));
    return {api, queries, count: () => [...queries.values()].reduce((count, item) => count + item.handlers.size, 0),
        failAt(value) { failure = value; },
        set(value, emit = true) { preference = value; if (emit) for (const item of queries.values()) for (const handler of [...item.handlers]) handler(); }};
}
test('a hybrid touch-capable desktop keeps the explicit fine primary pointer', async () => {
    const f = await fixture(); const handle = f.api.watchAdaptiveInteraction(() => assert.fail('No callback before registration returns.'));
    assert.equal(f.api.getAdaptiveInteraction(handle), 1); assert.equal(f.count(), 2);
    f.api.unwatchAdaptiveInteraction(handle); assert.equal(f.count(), 0);
});
test('primary pointer changes notify once while unknown/conflicting observations stay unknown', async () => {
    const f = await fixture(); const changes = []; let handle;
    handle = f.api.watchAdaptiveInteraction(() => changes.push(f.api.getAdaptiveInteraction(handle)));
    f.set('coarse'); f.set('coarse'); f.set('none'); f.set('both'); f.set('fine');
    assert.deepEqual(changes, [2, 0, 1]); f.api.unwatchAdaptiveInteraction(handle);
});
test('missing browser or media feature never guesses a Phone/Tablet or touch preference', async () => {
    const f = await fixture({primary: 'unsupported'}); const handle = f.api.watchAdaptiveInteraction(() => {});
    assert.equal(f.api.getAdaptiveInteraction(handle), 0); f.api.unwatchAdaptiveInteraction(handle);
    globalThis.window = {}; const queryless = f.api.watchAdaptiveInteraction(() => assert.fail('No media source.'));
    assert.equal(f.api.getAdaptiveInteraction(queryless), 0); f.api.unwatchAdaptiveInteraction(queryless);
    delete globalThis.window; assert.equal(f.api.watchAdaptiveInteraction(() => {}), 0);
});
test('legacy media listeners and query-only browsers retain honest read and cleanup semantics', async () => {
    for (const mode of ['legacy', 'mixed', 'query-only']) {
        const f = await fixture({mode}); let changes = 0;
        const handle = f.api.watchAdaptiveInteraction(() => changes++);
        f.set('coarse'); assert.equal(f.api.getAdaptiveInteraction(handle), 2);
        assert.equal(changes, mode === 'query-only' ? 0 : 1);
        f.api.unwatchAdaptiveInteraction(handle); assert.equal(f.count(), 0);
    }
});
test('independent runs revoke listeners, ignore late callbacks and restart cleanly', async () => {
    const f = await fixture(); let firstChanges = 0, secondChanges = 0;
    const first = f.api.watchAdaptiveInteraction(() => firstChanges++), second = f.api.watchAdaptiveInteraction(() => secondChanges++);
    const late = [...f.queries.values()][0].handlers.values().next().value;
    f.api.unwatchAdaptiveInteraction(first); f.api.unwatchAdaptiveInteraction(first); late();
    f.set('coarse'); assert.equal(firstChanges, 0); assert.equal(secondChanges, 1);
    f.api.unwatchAdaptiveInteraction(second); assert.equal(f.count(), 0); assert.equal(f.api.getAdaptiveInteraction(first), 0);
    const third = f.api.watchAdaptiveInteraction(() => {}); assert.equal(f.api.getAdaptiveInteraction(third), 2);
    f.api.unwatchAdaptiveInteraction(third); assert.equal(f.count(), 0);
});
test('add-then-throw registration releases every acquired media listener', async () => {
    const f = await fixture(); f.failAt(2);
    assert.throws(() => f.api.watchAdaptiveInteraction(() => {}), /native add/); assert.equal(f.count(), 0);
});
