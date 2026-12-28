import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
let serial = 0;
async function fixture({mode = 'modern', unsupported = []} = {}) {
    const values = new Map([['prefers-contrast','no-preference'],['prefers-reduced-motion','no-preference'],['forced-colors','none']]);
    const queries = new Map(); let additions = 0, failAt = 0;
    globalThis.window = {matchMedia(query) {
        if (queries.has(query)) return queries.get(query);
        const [, key, value] = query.match(/^\((.*): (.*)\)$/); const handlers = new Set();
        const item = {handlers, get matches() { return !unsupported.includes(key) && values.get(key) === value; }};
        const add = handler => { handlers.add(handler); if (++additions === failAt) throw new Error('native add'); };
        if (mode === 'modern') { item.addEventListener = (_, handler) => add(handler); item.removeEventListener = (_, handler) => handlers.delete(handler); }
        if (mode === 'legacy' || mode === 'mixed') { item.addListener = add; item.removeListener = handler => handlers.delete(handler); }
        if (mode === 'mixed') item.addEventListener = () => assert.fail('Incomplete modern pair must use legacy listener');
        queries.set(query, item); return item;
    }, devicePixelRatio: 3};
    const api = await import('data:text/javascript;base64,' + Buffer.from(source + `\n// prefs-${++serial}`).toString('base64'));
    return {api, queries, values, count: () => [...queries.values()].reduce((sum, item) => sum + item.handlers.size, 0),
        failAddAt(index) { failAt = index; },
        set(key, value, emit = true) {
            values.set(key, value);
            if (emit) for (const item of queries.values()) for (const handler of [...item.handlers]) handler();
        }};
}
test('initial supported no-preference values are not unknown, no DPR/text zoom proxy', async () => {
    const f = await fixture(); const handle = f.api.watchSystemUiPreferences(() => assert.fail('Registration must not call back before handle exists'));
    assert.equal(f.api.getSystemUiPreferences(handle), '19|19|1|0|0'); assert.equal(f.count(), 8);
    f.api.unwatchSystemUiPreferences(handle); assert.equal(f.count(), 0);
});
test('contrast more/less/custom and forced colors are independent; duplicate changes are coalesced', async () => {
    const f = await fixture(); const states = []; let handle;
    handle = f.api.watchSystemUiPreferences(() => states.push(f.api.getSystemUiPreferences(handle)));
    f.set('prefers-contrast','more'); assert.deepEqual(states, ['19|19|2|0|0']);
    f.set('prefers-contrast','less'); assert.equal(states.at(-1), '19|19|3|0|0');
    f.set('prefers-contrast','custom'); assert.equal(states.at(-1), '19|19|4|0|0');
    f.set('forced-colors','active'); assert.equal(states.at(-1), '19|19|4|0|1');
    f.set('prefers-reduced-motion','reduce'); assert.equal(states.at(-1), '19|19|4|1|1');
    const count = states.length; f.set('prefers-reduced-motion','reduce'); assert.equal(states.length, count);
    f.api.unwatchSystemUiPreferences(handle);
});
test('unsupported features cannot masquerade as explicit false/no-preference', async () => {
    const f = await fixture({unsupported:['prefers-contrast','prefers-reduced-motion','forced-colors']});
    const handle = f.api.watchSystemUiPreferences(() => {});
    assert.equal(f.api.getSystemUiPreferences(handle), '0|0|0|u|u'); assert.equal(f.count(), 0); f.api.unwatchSystemUiPreferences(handle);
    const partial = await fixture({unsupported:['prefers-contrast']}); const h = partial.api.watchSystemUiPreferences(() => {});
    assert.equal(partial.api.getSystemUiPreferences(h), '18|18|0|0|0'); partial.api.unwatchSystemUiPreferences(h);
});
test('query support without notification API stays query-only but explicit read refreshes', async () => {
    const f = await fixture({mode:'query-only'}); const handle = f.api.watchSystemUiPreferences(() => assert.fail('No native listener'));
    assert.equal(f.api.getSystemUiPreferences(handle), '19|0|1|0|0'); assert.equal(f.count(), 0);
    f.set('prefers-reduced-motion','reduce',false); assert.equal(f.api.getSystemUiPreferences(handle), '19|0|1|1|0');
    f.api.unwatchSystemUiPreferences(handle);
});
test('legacy API and incomplete modern API correctly bind/revoke matching method pairs', async () => {
    for (const mode of ['legacy','mixed']) {
        const f = await fixture({mode}); let calls = 0; const handle = f.api.watchSystemUiPreferences(() => calls++);
        f.set('prefers-reduced-motion','reduce'); assert.equal(calls, 1); assert.equal(f.count(), 8);
        f.api.unwatchSystemUiPreferences(handle); assert.equal(f.count(), 0);
    }
});
test('stop gates captured callbacks; leases unregister independently and can restart', async () => {
    const f = await fixture(); let a = 0, b = 0;
    const first = f.api.watchSystemUiPreferences(() => a++), second = f.api.watchSystemUiPreferences(() => b++);
    const late = [...f.queries.values()][0].handlers.values().next().value;
    f.api.unwatchSystemUiPreferences(first); f.api.unwatchSystemUiPreferences(first); late(); assert.equal(a, 0);
    f.set('prefers-reduced-motion','reduce'); assert.equal(a, 0); assert.equal(b, 1); assert.equal(f.count(), 8);
    f.api.unwatchSystemUiPreferences(second); assert.equal(f.count(), 0); assert.equal(f.api.getSystemUiPreferences(second),'0|0|0|u|u');
    const third = f.api.watchSystemUiPreferences(() => {}); assert.equal(f.api.getSystemUiPreferences(third),'19|19|1|1|0');
    f.api.unwatchSystemUiPreferences(third); assert.equal(f.count(), 0);
});
test('partial registration including add-then-throw revokes every acquired listener', async () => {
    const f = await fixture(); f.failAddAt(3);
    assert.throws(() => f.api.watchSystemUiPreferences(() => {}), /native add/); assert.equal(f.count(), 0);
});
test('callback can synchronously unsubscribe without retaining media listeners', async () => {
    const f = await fixture(); let calls = 0, handle;
    handle = f.api.watchSystemUiPreferences(() => { calls++; f.api.unwatchSystemUiPreferences(handle); });
    f.set('prefers-reduced-motion','reduce'); assert.equal(calls, 1); assert.equal(f.count(), 0);
});
