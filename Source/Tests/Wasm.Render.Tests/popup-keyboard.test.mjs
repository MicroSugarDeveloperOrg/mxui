import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const bridge = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

function fixture() {
    const previous = globalThis.window;
    globalThis.window = new EventTarget();
    const handles = [];
    return {
        listen(callback) { const handle = bridge.onEscapeKey(callback); handles.push(handle); return handle; },
        route(callback) { const handle = bridge.onKeyboardEvent('keydown', callback); handles.push(handle); return handle; },
        press(properties = {}) {
            const event = Object.assign(new Event('keydown', { cancelable: true, bubbles: true }),
                { key: 'Escape', code: 'Escape', ...properties });
            window.dispatchEvent(event);
            return event;
        },
        dispose() {
            for (const handle of handles) bridge.off(handle);
            bridge.clearKeyboardState();
            globalThis.window = previous;
        }
    };
}

test('ordinary native popup closes for a fresh Escape and its listener detaches', () => {
    const f = fixture(); let closed = 0;
    try {
        const handle = f.listen(() => closed++);
        f.press({ key: 'Tab', code: 'Tab' }); assert.equal(closed, 0);
        f.press(); assert.equal(closed, 1);
        bridge.off(handle); bridge.off(handle);
        f.press(); assert.equal(closed, 1);
    } finally { f.dispose(); }
});

test('the earlier shared window route owns a handled Escape before native light dismiss', () => {
    const f = fixture(); const calls = [];
    try {
        f.route(() => {
            const event = JSON.parse(bridge.getLastKeyboardData());
            calls.push(['shared', event.code, event.repeat]);
            bridge.preventLastKeyboardDefault();
        });
        f.listen(() => calls.push(['native']));
        assert.equal(f.press().defaultPrevented, true);
        assert.deepEqual(calls, [['shared', 'Escape', undefined]]);
    } finally { f.dispose(); }
});

test('native fallback preserves IME cancellation and modified Escape', () => {
    const f = fixture(); let closed = 0;
    try {
        f.listen(() => closed++);
        for (const properties of [{ isComposing: true }, { keyCode: 229 },
            { ctrlKey: true }, { altKey: true }, { shiftKey: true }, { metaKey: true }])
            f.press(properties);
        const handled = Object.assign(new Event('keydown', { cancelable: true }), { key: 'Escape' });
        handled.preventDefault(); window.dispatchEvent(handled);
        assert.equal(closed, 0);
        f.press(); assert.equal(closed, 1);
    } finally { f.dispose(); }
});

test('holding Escape cannot close the next native popup opened before key release', () => {
    const f = fixture(); const closed = [];
    try {
        const first = f.listen(() => closed.push('first'));
        f.press(); bridge.off(first);
        f.listen(() => closed.push('next'));
        f.press({ repeat: true }); f.press({ repeat: true });
        assert.deepEqual(closed, ['first']);
        f.press({ repeat: false });
        assert.deepEqual(closed, ['first', 'next']);
    } finally { f.dispose(); }
});
