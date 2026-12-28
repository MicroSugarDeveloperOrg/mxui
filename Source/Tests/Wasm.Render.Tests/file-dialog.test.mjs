// Deterministic doubles for the browser file-picker primitive in the main Wasm bridge JS
// (Bridges/Mxui.Wasm/wwwroot/mxui.js — `pickFile`).
//
// Regression target: Chromium only opens a file picker while the page still holds
// *transient user activation*, and it enforces that SILENTLY — an expired activation makes
// `input.click()` a no-op that fires neither `change` nor `cancel`, leaving only a console
// warning. The C# side awaits a callback that then never arrives, so `ShowAsync` never
// returns: the presentation hangs, `_isShowing` stays true, and every later presentation
// returns null. The reachable trigger is completely ordinary code —
// `await ShowAsync(); await ShowAsync();` — because the user spends far more than the 5 s
// activation window inside the first dialog.
//
// Measured 2026-09-22 (headed Chromium + real system dialog + ESC): activation expired at
// t+5.2 s, closing the real dialog did NOT refresh it, and the follow-up click() was
// dropped. Playwright's `chooser.setFiles()` DOES refresh it, which is exactly why the
// browser probes had been unable to reproduce this.
//
// So `pickFile` asks before clicking and reports "blocked" when the browser would refuse.
// These tests pin that guard and the wire literals it emits.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

// `pickFile`'s `finish` touches `window` when it unwinds its listeners (the `focus`
// fallback lives there), so the harness needs a `window` double — same as
// message-box.test.mjs does for `window.alert` / `window.confirm`.
globalThis.window = {
    addEventListener() {},
    removeEventListener() {},
};

// A recording double for the <input type=file> element.
// `oncancel` is present so `pickFile` takes its `cancel` branch (the spec'd, race-free one)
// and never needs `window` — the `focus` fallback is only for browsers without `cancel`.
function inputDouble() {
    const listeners = new Map();
    return {
        oncancel: null,
        clicks: 0,
        listeners,
        addEventListener(type, fn) { listeners.set(type, fn); },
        removeEventListener(type) { listeners.delete(type); },
        click() { this.clicks++; },
        fire(type) { const fn = listeners.get(type); if (fn) fn(); },
    };
}

function navigatorDouble(userActivation) {
    const saved = Object.getOwnPropertyDescriptor(globalThis, 'navigator');
    Object.defineProperty(globalThis, 'navigator', {
        value: userActivation === undefined ? {} : { userActivation },
        configurable: true,
        writable: true,
    });
    return () => {
        if (saved) Object.defineProperty(globalThis, 'navigator', saved);
        else delete globalThis.navigator;
    };
}

test('pickFile is exported under the name C# imports', () => {
    assert.equal(typeof api.pickFile, 'function');
});

// The guard's whole point: no activation => do NOT click (the click would be silently
// dropped) and report it, so the caller gets a result instead of waiting forever.
test('没有有效的用户手势时必须报告 blocked 且不能去点', () => {
    const restore = navigatorDouble({ isActive: false });
    try {
        const input = inputDouble();
        const payloads = [];

        api.pickFile(input, (payload) => payloads.push(payload));

        assert.deepEqual(payloads, ['{"status":"blocked"}']);
        assert.equal(input.clicks, 0, '手势无效时 click() 只会被浏览器静默丢弃，不该去点');
        assert.equal(input.listeners.size, 0, '既然没点，就不该留下任何监听器');
    } finally {
        restore();
    }
});

// With activation the guard must be transparent: click, and wait for the browser.
test('有用户手势时照常点开并等回调', () => {
    const restore = navigatorDouble({ isActive: true });
    try {
        const input = inputDouble();
        const payloads = [];

        api.pickFile(input, (payload) => payloads.push(payload));

        assert.deepEqual(payloads, [], '还没等到用户操作，不该有任何回调');
        assert.equal(input.clicks, 1);
        assert.equal(typeof input.listeners.get('change'), 'function');
        assert.equal(typeof input.listeners.get('cancel'), 'function');
    } finally {
        restore();
    }
});

// A browser that does not implement navigator.userActivation must behave exactly as before:
// best-effort click. We only refuse when we have positive evidence the browser would refuse.
test('浏览器不实现 userActivation 时行为与从前一致（照点）', () => {
    const restore = navigatorDouble(undefined);
    try {
        const input = inputDouble();
        const payloads = [];

        api.pickFile(input, (payload) => payloads.push(payload));

        assert.deepEqual(payloads, []);
        assert.equal(input.clicks, 1);
    } finally {
        restore();
    }
});

// The wire literals. The C# side classifies these exact strings (PickStatus.Classify);
// a mismatch does not fail at build time and does not fail in any non-browser test — it
// only shows up in a real browser as "the result cannot be read".
test('交回的 status 字面量与 C# 侧一致', () => {
    // "canceled" — the user closed the picker that really did appear.
    const restore = navigatorDouble({ isActive: true });
    try {
        const input = inputDouble();
        const payloads = [];
        api.pickFile(input, (payload) => payloads.push(payload));
        input.fire('cancel');
        assert.deepEqual(payloads, ['{"status":"canceled"}']);
    } finally {
        restore();
    }

    // "blocked" — the picker never appeared at all. Must NOT be reported as "canceled":
    // that would tell the caller the user cancelled something they never saw.
    const restore2 = navigatorDouble({ isActive: false });
    try {
        const input = inputDouble();
        const payloads = [];
        api.pickFile(input, (payload) => payloads.push(payload));
        assert.deepEqual(payloads, ['{"status":"blocked"}']);
        assert.notEqual(payloads[0], '{"status":"canceled"}');
    } finally {
        restore2();
    }
});
