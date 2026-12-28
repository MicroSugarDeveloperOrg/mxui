// Deterministic DOM doubles: validates the viewport-rect channel added for
// IScreenCoordinateMapper's Wasm landing (Bridges/Mxui.Wasm/wwwroot/mxui.js).
//
// Regression target: the mapper must subtract the **viewport** rect, because the polled
// pointer coordinates are MouseEvent.clientX/clientY — also viewport space. The sibling
// getAnchorRect() deliberately adds scrollX/scrollY (document space, which popup
// positioning needs). Picking the wrong one is a silent error: the window root is
// overflow:hidden so the scroll delta is usually 0, and the bug only appears once the
// page is scrolled by something outside the app.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

// mxui.js reads scrollX/scrollY off `window`; getBoundingClientRect is stubbed per element.
function stubWindow({ scrollX = 0, scrollY = 0 } = {}) {
    globalThis.window = { scrollX, scrollY };
}

function stubElement(rect) {
    return { getBoundingClientRect: () => rect };
}

const RECT = { left: 12, top: 34, width: 200, height: 100 };

test('getViewportRect returns the bare bounding rect (viewport space)', () => {
    stubWindow();
    assert.deepEqual(api.getViewportRect(stubElement(RECT)), [12, 34, 200, 100]);
});

test('getViewportRect ignores scroll, unlike getAnchorRect', () => {
    stubWindow({ scrollX: 50, scrollY: 70 });
    const el = stubElement(RECT);

    assert.deepEqual(api.getViewportRect(el), [12, 34, 200, 100],
        'viewport rect must NOT add the scroll offset');
    assert.deepEqual(api.getAnchorRect(el), [62, 104, 200, 100],
        'anchor rect must still add it (popup positioning depends on document space)');
});

test('getViewportRect returns an empty array when there is no element', () => {
    stubWindow();
    assert.deepEqual(api.getViewportRect(null), []);
    assert.deepEqual(api.getViewportRect(undefined), []);
    assert.deepEqual(api.getViewportRect({}), [], 'a non-element has no getBoundingClientRect');
});

test('getViewportRect keeps a legitimate (0,0) origin distinguishable from failure', () => {
    stubWindow();
    assert.deepEqual(api.getViewportRect(stubElement({ left: 0, top: 0, width: 800, height: 600 })),
        [0, 0, 800, 600],
        'an origin of (0,0) is a valid answer, not a failure signal');
});
