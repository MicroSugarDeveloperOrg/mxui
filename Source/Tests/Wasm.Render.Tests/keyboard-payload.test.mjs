import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const bridge = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

test('virtual keyboard activation and selection keys reach both window event channels', () => {
    const previous = globalThis.window;
    const handlers = new Map();
    globalThis.window = { addEventListener: (type, handler) => handlers.set(type, handler),
        removeEventListener: type => handlers.delete(type) };
    const received = [];
    const handles = ['keydown', 'keyup'].map(type => bridge.onKeyboardEvent(type,
        () => received.push([type, JSON.parse(bridge.getLastKeyboardData())])));
    try {
        for (const [key, expected] of [[' ', 'Space'], ['Enter', 'Enter'], ['Home', 'Home'],
            ['End', 'End'], ['ArrowLeft', 'ArrowLeft'], ...Array.from({length:24}, (_, i) => [`F${i+1}`, `F${i+1}`])]) {
            for (const type of ['keydown', 'keyup']) handlers.get(type)({ code: '', key, shiftKey: true });
            assert.deepEqual(received.slice(-2).map(([type, payload]) => [type, payload.code, payload.shiftKey]),
                [['keydown', expected, true], ['keyup', expected, true]]);
        }
        for (const event of [{ code: 'KeyQ', key: 'a' }, { code: '', key: 'a' },
            { code: '', key: ' ', isComposing: true }, { code: '', key: 'Enter', keyCode: 229 },
            { code: '', key: 'F4', isComposing: true }, { code: '', key: 'F4', keyCode: 229 },
            ...['F0','F25','F04','f4','FF4'].map(key => ({code:'',key}))]) {
            handlers.get('keydown')(event);
            assert.equal(received.at(-1)[1].code, event.code || '');
        }
    } finally {
        for (const handle of handles) bridge.off(handle);
        globalThis.window = previous;
    }
    assert.equal(handlers.size, 0);
});

test('semantic preedit capture precedes native editing and keeps key-up paired after a commit', () => {
    const previous = globalThis.window;
    const handlers = new Map(), removed = [], calls = [];
    globalThis.window = {
        addEventListener(type, callback, capture) { handlers.set(type, { callback, capture }); },
        removeEventListener(type, callback, capture) {
            assert.equal(handlers.get(type).callback, callback); removed.push(capture); handlers.delete(type);
        }
    };
    let preedit = true, held = false;
    const handles = ['keydown', 'keyup'].map(type => bridge.onKeyboardEvent(type, () => {
        const payload = JSON.parse(bridge.getLastKeyboardData()); calls.push([type, payload]);
        if (payload.defaultPrevented || payload.isComposing) return;
        if (type === 'keydown' && payload.code === 'Space' && (preedit || held)) {
            preedit = false; held = true; bridge.preventLastKeyboardDefault();
        } else if (type === 'keyup' && held) { held = false; bridge.preventLastKeyboardDefault(); }
    }, true));
    const press = (type, properties = {}, semantic = true) => {
        const event = Object.assign(new Event(type, { cancelable: true }), { key: ' ', code: 'Space', ...properties });
        Object.defineProperty(event, 'target', { value: { hasAttribute: name => semantic && name === 'data-mxui-semantic-text' } });
        handlers.get(type).callback(event); return event;
    };
    try {
        assert.ok([...handlers.values()].every(handler => handler.capture === true));
        assert.equal(press('keydown', {}, false).defaultPrevented, false); assert.equal(calls.length, 0);
        assert.equal(press('keydown').defaultPrevented, true, 'Commit prevents native space insertion.');
        assert.equal(preedit, false);
        assert.equal(press('keydown', { repeat: true }).defaultPrevented, true);
        assert.equal(press('keyup').defaultPrevented, true, 'A retired session still releases the held commit.');
        assert.equal(held, false);
        assert.equal(press('keydown').defaultPrevented, false, 'Ordinary input remains browser-owned.');
        assert.equal(press('keydown', { isComposing: true }).defaultPrevented, false);
        assert.equal(calls.at(-1)[1].isComposing, true);
        assert.equal(press('keydown', { keyCode: 229 }).defaultPrevented, false);
        assert.equal(calls.at(-1)[1].isComposing, true);
    } finally {
        for (const handle of handles) bridge.off(handle);
        bridge.clearKeyboardState(); globalThis.window = previous;
    }
    assert.deepEqual(removed, [true, true]); assert.equal(handlers.size, 0);
});
