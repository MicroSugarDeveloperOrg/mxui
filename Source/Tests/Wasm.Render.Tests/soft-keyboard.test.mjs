import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

test('software input selection uses browser UTF-16 offsets', () => {
    const editor = { value: 'A😀B', selectionStart: 1, selectionEnd: 3,
        setSelectionRange(start, end) { this.selectionStart = start; this.selectionEnd = end; } };
    assert.deepEqual(api.getTextSelection(editor), [1, 3]);
    api.setTextSelection(editor, 3, 3);
    assert.deepEqual(api.getTextSelection(editor), [3, 3]);
});

test('native keyboard capability, focus, activation, rejection and submission stay distinct', () => {
    const old = Object.getOwnPropertyDescriptor(globalThis, 'navigator');
    const secure = globalThis.isSecureContext;
    let shown = 0, hidden = 0;
    const element = { isConnected: true, matches: () => true };
    globalThis.document = { activeElement: element };
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { userActivation: { hasBeenActive: false } } });
    globalThis.isSecureContext = true;
    try {
        assert.equal(api.softKeyboardCapabilities(), 0); assert.equal(api.setSoftKeyboardVisible(element, true), 0);
        navigator.virtualKeyboard = { show() { shown++; }, hide() { hidden++; } };
        assert.equal(api.softKeyboardCapabilities(), 7); assert.equal(api.setSoftKeyboardVisible(element, true), 2);
        navigator.userActivation.hasBeenActive = true;
        element.readOnly = true; assert.equal(api.setSoftKeyboardVisible(element, true), 2); element.readOnly = false;
        assert.equal(api.setSoftKeyboardVisible(element, true), 3); assert.equal(shown, 1);
        assert.equal(api.setSoftKeyboardVisible(element, false), 3); assert.equal(hidden, 1); assert.equal(document.activeElement, element);
        document.activeElement = {}; assert.equal(api.setSoftKeyboardVisible(element, true), 1);
        document.activeElement = element; navigator.virtualKeyboard.hide = () => { throw Error('denied'); };
        assert.equal(api.setSoftKeyboardVisible(element, false), 2);
    } finally { if (old) Object.defineProperty(globalThis, 'navigator', old); else delete globalThis.navigator; globalThis.isSecureContext = secure; }
});
