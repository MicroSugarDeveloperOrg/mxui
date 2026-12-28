// Deterministic DOM doubles: validates the global mouse-polling logic in the main
// Wasm bridge JS (Bridges/Mxui.Wasm/wwwroot/mxui.js), not browser rendering.
//
// Regression target: clicking a mouse button without moving must update the polled
// button state. The poller historically listened to `mousemove` only, so a click with
// no movement never refreshed `buttons` — the readout kept showing the stale value.
// Button events must now be pushed to C# synchronously (not deferred to rAF).
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

function fixture() {
    const rafQueue = new Map();
    let next = 0;
    globalThis.document = new EventTarget();
    globalThis.requestAnimationFrame = fn => { rafQueue.set(++next, fn); return next; };
    // Reset any listener state left over from a previous test before reusing the module.
    api.stopGlobalMousePolling();
    return {
        flushRaf() {
            const pending = [...rafQueue.values()];
            rafQueue.clear();
            for (const fn of pending) fn(0);
        },
    };
}

function pointerEvent(type, props) {
    const ev = new Event(type);
    return Object.assign(ev, {
        clientX: 0, clientY: 0, buttons: 0, pointerType: 'mouse',
        ctrlKey: false, shiftKey: false, altKey: false, metaKey: false,
    }, props);
}

test('pointerdown pushes button state synchronously (no rAF wait)', () => {
    fixture();
    let calls = 0;
    api.startGlobalMousePolling(() => { calls++; });

    document.dispatchEvent(pointerEvent('pointerdown', { buttons: 1, clientX: 40, clientY: 50 }));

    assert.equal(calls, 1, 'pointerdown must notify C# synchronously');
    const state = JSON.parse(api.getPolledPointerState());
    assert.equal(state.buttons, 1, 'left button must be reported as pressed');
    assert.equal(state.clientX, 40);

    api.stopGlobalMousePolling();
});

test('pointerup clears button state synchronously', () => {
    fixture();
    let calls = 0;
    api.startGlobalMousePolling(() => { calls++; });

    document.dispatchEvent(pointerEvent('pointerdown', { buttons: 1 }));
    document.dispatchEvent(pointerEvent('pointerup', { buttons: 0 }));

    assert.equal(calls, 2);
    assert.equal(JSON.parse(api.getPolledPointerState()).buttons, 0);

    api.stopGlobalMousePolling();
});

test('mousemove stays rAF-throttled, not synchronous', () => {
    const f = fixture();
    let calls = 0;
    api.startGlobalMousePolling(() => { calls++; });

    document.dispatchEvent(pointerEvent('mousemove', { clientX: 7, buttons: 0 }));
    assert.equal(calls, 0, 'mousemove must not notify synchronously');
    f.flushRaf();
    assert.equal(calls, 1);
    assert.equal(JSON.parse(api.getPolledPointerState()).clientX, 7);

    api.stopGlobalMousePolling();
});

test('non-mouse pointer events do not feed the mouse poll cache', () => {
    fixture();
    let calls = 0;
    api.startGlobalMousePolling(() => { calls++; });

    document.dispatchEvent(pointerEvent('pointerdown', { buttons: 1, pointerType: 'touch' }));

    assert.equal(calls, 0, 'touch pointerdown must be ignored by the mouse poller');
    assert.equal(api.getPolledPointerState(), '');

    api.stopGlobalMousePolling();
});

test('stopGlobalMousePolling clears the cache and stops notifying', () => {
    fixture();
    let calls = 0;
    api.startGlobalMousePolling(() => { calls++; });
    document.dispatchEvent(pointerEvent('pointerdown', { buttons: 1 }));
    assert.equal(calls, 1);

    api.stopGlobalMousePolling();

    // Assert the cache immediately after stop, then the callback counter after a
    // further dispatch. NB: Node's EventTarget does not honour the boolean capture
    // flag in removeEventListener, so the listener may linger in this double — the
    // user-visible guarantee is that the callback is detached (counter stays put).
    assert.equal(api.getPolledPointerState(), '', 'cache cleared on stop');
    document.dispatchEvent(pointerEvent('pointerdown', { buttons: 1 }));
    assert.equal(calls, 1, 'no callbacks after stop');
});
