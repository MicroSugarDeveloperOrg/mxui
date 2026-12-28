import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

function browserDouble(failClick = false) {
    const savedDocument = globalThis.document;
    const savedCreate = URL.createObjectURL;
    const savedRevoke = URL.revokeObjectURL;
    const savedTimeout = globalThis.setTimeout;
    const blobs = [], anchors = [], revoked = [], timers = [];
    const body = {
        appendChild(anchor) { anchors.push(anchor); anchor.parentNode = body; },
        removeChild(anchor) { anchor.parentNode = null; },
    };
    globalThis.document = {
        body,
        createElement() { return { click() { if (failClick) throw new Error('blocked'); this.clicked = true; } }; },
    };
    URL.createObjectURL = blob => { blobs.push(blob); return `blob:${blobs.length}`; };
    URL.revokeObjectURL = url => revoked.push(url);
    globalThis.setTimeout = callback => { timers.push(callback); return 1; };
    return {
        blobs, anchors, revoked,
        restore() {
            timers.forEach(callback => callback());
            globalThis.document = savedDocument;
            URL.createObjectURL = savedCreate;
            URL.revokeObjectURL = savedRevoke;
            globalThis.setTimeout = savedTimeout;
        },
    };
}

test('selection/begin/append are lazy; commit downloads exact UTF-8/binary bytes once', async () => {
    const browser = browserDouble();
    try {
        const id = api.beginDownload('例子.bin', 'application/octet-stream');
        const chunk = new Uint8Array([1, 2, 3, 4]);
        api.appendDownload(id, chunk, 3);
        chunk.fill(9);
        api.appendDownload(id, [128, 255], 2);
        assert.equal(browser.blobs.length, 0);
        assert.equal(api.commitDownload(id), true);
        assert.deepEqual([...new Uint8Array(await browser.blobs[0].arrayBuffer())], [1, 2, 3, 128, 255]);
        assert.equal(browser.blobs[0].type, 'application/octet-stream');
        assert.equal(browser.anchors[0].download, '例子.bin');
        assert.equal(browser.anchors[0].parentNode, null);
        assert.equal(api.commitDownload(id), false);
        api.abortDownload(id);
    } finally { browser.restore(); }
    assert.deepEqual(browser.revoked, ['blob:1']);
});

test('abort releases state without any empty download; targets remain independent', () => {
    const browser = browserDouble();
    try {
        const first = api.beginDownload('a', '');
        const second = api.beginDownload('b', '');
        api.appendDownload(first, [1], 1);
        api.abortDownload(first);
        assert.equal(api.commitDownload(first), false);
        assert.throws(() => api.appendDownload(first, [2], 1));
        assert.equal(api.commitDownload(second), true); // Explicit empty-content commit is legal.
        assert.equal(browser.blobs[0].size, 0);
        assert.equal(browser.anchors[0].download, 'b');
        assert.equal(browser.blobs.length, 1);
    } finally { browser.restore(); }
});

test('click failure reports false and releases anchor, object URL and pending state', () => {
    const browser = browserDouble(true);
    try {
        const id = api.beginDownload('a', '');
        api.appendDownload(id, [1], 1);
        assert.equal(api.commitDownload(id), false);
        assert.equal(browser.anchors[0].parentNode, null);
        assert.equal(api.commitDownload(id), false);
    } finally { browser.restore(); }
    assert.deepEqual(browser.revoked, ['blob:1']);
});

test('invalid chunk lengths are rejected before commit', () => {
    const id = api.beginDownload('a', '');
    try {
        for (const count of [-1, 2, 0.5, NaN]) assert.throws(() => api.appendDownload(id, [1], count));
    } finally { api.abortDownload(id); }
});

test('Wasm Handler defers download to its PickedFile writer', async () => {
    const handler = await readFile(new URL('../../Bridges/Mxui.Wasm/Handlers/FileDialogHandler.cs', import.meta.url), 'utf8');
    const method = handler.slice(handler.indexOf('private static FileDialogResult? SaveByDownload'),
        handler.indexOf('private async Task<FileDialogResult?> PickAsync'));
    assert.ok(method.includes('DownloadContentWriter.SaveAsync'));
    assert.ok(method.includes('DomApiInterop.BeginDownload'));
    assert.ok(!method.includes('DomApiInterop.TriggerDownload'));
});
