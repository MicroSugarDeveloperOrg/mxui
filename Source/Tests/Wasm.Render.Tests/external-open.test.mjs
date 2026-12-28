import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

function browser(active, open) {
    const navigator = Object.getOwnPropertyDescriptor(globalThis, 'navigator');
    const window = Object.getOwnPropertyDescriptor(globalThis, 'window');
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { userActivation: { isActive: active } } });
    Object.defineProperty(globalThis, 'window', { configurable: true, value: { open } });
    return () => {
        if (navigator) Object.defineProperty(globalThis, 'navigator', navigator); else delete globalThis.navigator;
        if (window) Object.defineProperty(globalThis, 'window', window); else delete globalThis.window;
    };
}
test('opening requires a live user gesture and does not queue a deferred popup', () => {
    let calls = 0; const restore = browser(false, () => calls++);
    try { assert.equal(api.openExternalUri('https://example.com/'), 5); assert.equal(calls, 0); }
    finally { restore(); }
});
test('accepted handoff severs the opener and preserves the requested external URI', () => {
    const tab = { opener: {} }; let target, destination;
    const restore = browser(true, (url, name) => { target = url; destination = name; return tab; });
    try { assert.equal(api.openExternalUri('https://example.com/'), 0); assert.equal(tab.opener, null); assert.equal(target, 'https://example.com/'); assert.equal(destination, '_blank'); }
    finally { restore(); }
});
test('blocked popup, invalid URI and prohibited schemes are distinct failures', () => {
    const restore = browser(true, () => null);
    try {
        assert.equal(api.openExternalUri('https://example.com/'), 5);
        assert.equal(api.openExternalUri('relative'), 6);
        for (const uri of ['javascript:alert(1)', 'data:text/html,x', 'file:///tmp/a', 'vbscript:x']) assert.equal(api.openExternalUri(uri), 3);
    } finally { restore(); }
});
test('custom protocol is a handoff, not proof that a handler exists', () => {
    const restore = browser(true, () => ({ opener: {} }));
    try { assert.equal(api.openExternalUri('mxui-demo:open'), 0); }
    finally { restore(); }
});
