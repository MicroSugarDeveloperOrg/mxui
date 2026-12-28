// Deterministic doubles for the browser message-box primitives: validates the two
// wrappers in the main Wasm bridge JS (Bridges/Mxui.Wasm/wwwroot/mxui.js).
//
// Regression target: the C# side reaches these by *name*
// (`[JSImport("showAlert", "mxui")]` / `[JSImport("showConfirm", "mxui")]`).
// A typo on either side does not fail at build time and does not fail in any
// non-browser test — it fails at runtime, in a browser, when the user first opens a
// message box. These tests pin the exported names and their delegation.
//
// They deliberately do NOT test "what the dialog looks like": the browser draws it.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

// The two names must match the [JSImport] attributes on DomApiInterop.ShowAlert / ShowConfirm.
test('showAlert and showConfirm are exported under the names C# imports', () => {
    assert.equal(typeof api.showAlert, 'function');
    assert.equal(typeof api.showConfirm, 'function');
});

// Replace globalThis.window with a recording double and hand back what was asked of it.
function windowDouble({ confirmResult = false } = {}) {
    const calls = { alert: [], confirm: [] };
    globalThis.window = {
        alert(message) { calls.alert.push(message); },
        confirm(message) { calls.confirm.push(message); return confirmResult; },
    };
    return calls;
}

test('showAlert delegates to window.alert and returns nothing', () => {
    const calls = windowDouble();

    const returned = api.showAlert('保存失败');

    assert.deepEqual(calls.alert, ['保存失败']);
    // alert has no return value, and the wrapper must not invent one: the C# side
    // declares it `void`, and a made-up value there would be pure noise.
    assert.equal(returned, undefined);
});

test('showConfirm delegates to window.confirm and passes the answer through', () => {
    const ok = windowDouble({ confirmResult: true });
    assert.equal(api.showConfirm('继续吗？'), true);
    assert.deepEqual(ok.confirm, ['继续吗？']);

    const canceled = windowDouble({ confirmResult: false });
    assert.equal(api.showConfirm('继续吗？'), false);
    assert.deepEqual(canceled.confirm, ['继续吗？']);
});

// The message must reach the browser unchanged — including a multi-line body
// (C# composes Message + Detail with a blank line between them, see MessageBoxText).
test('multi-line bodies are passed through untouched', () => {
    const calls = windowDouble({ confirmResult: false });

    api.showConfirm('正文\n\n次级文本');

    assert.deepEqual(calls.confirm, ['正文\n\n次级文本']);
});

// An empty body is a legitimate call (the contract allows Message = null, and C#
// normalizes that to ""), not something the wrapper may skip or rewrite.
test('an empty body still reaches the browser', () => {
    const calls = windowDouble();

    api.showAlert('');

    assert.deepEqual(calls.alert, ['']);
});
