import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { performance } from 'node:perf_hooks';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

function browserDouble(status = 'loaded', failAdd = false) {
    const savedDocument = globalThis.document, savedFontFace = globalThis.FontFace;
    const added = [], calls = [];
    globalThis.document = { fonts: { add(font) { if (failAdd) throw new Error('registration failed'); added.push(font); } } };
    globalThis.FontFace = class {
        constructor(alias, bytes, descriptors) {
            calls.push({ alias, bytes, descriptors }); this.status = status;
            this.loaded = status === 'error' ? Promise.reject(new Error('invalid font')) : Promise.resolve(this);
        }
    };
    return { added, calls, restore() { globalThis.document = savedDocument; globalThis.FontFace = savedFontFace; } };
}

function fontBytes(length = 20) {
    const bytes = new Uint8Array(length); bytes.set([0, 1, 0, 0]); return bytes;
}

test('copies the actual synchronous .NET MemoryView once into browser-owned font bytes', () => {
    const f = browserDouble();
    try {
        const bytes = fontBytes(); let copies = 0, active = true;
        const memory = { byteLength: bytes.byteLength,
            copyTo(target) { assert.equal(active, true); assert.ok(target instanceof Uint8Array); copies++; target.set(bytes); } };
        assert.equal(api.registerFont('mxui-test', memory, 600, true), true); active = false;
        assert.equal(copies, 1); assert.equal(f.added.length, 1);
        assert.deepEqual(f.calls[0].descriptors, { weight: '600', style: 'italic' });
        const accepted = new Uint8Array(f.calls[0].bytes.buffer ?? f.calls[0].bytes,
            f.calls[0].bytes.byteOffset ?? 0, f.calls[0].bytes.byteLength);
        assert.deepEqual([...accepted], [...bytes]); bytes.fill(0);
        assert.equal(accepted[1], 1, 'No borrowed Wasm memory may escape into FontFace.');
    } finally { f.restore(); }
});

test('preserves a legacy typed-array subrange without including surrounding bytes', () => {
    const f = browserDouble();
    try {
        const source = new Uint8Array(40).fill(99), bytes = source.subarray(5, 25); bytes.set(fontBytes());
        assert.equal(api.registerFont('legacy', bytes, false, false), true);
        const value = f.calls[0].bytes;
        assert.ok(ArrayBuffer.isView(value)); assert.equal(value.byteLength, 20);
        assert.equal(value[0], 0); assert.equal(value[1], 1);
        assert.deepEqual(f.calls[0].descriptors, { weight: '400', style: 'normal' });
    } finally { f.restore(); }
});

test('does not publish pending, invalid or failed font registrations', () => {
    for (const status of ['loading', 'unloaded', 'error']) {
        const f = browserDouble(status);
        try { assert.equal(api.registerFont('pending', fontBytes(), 400, false), false); assert.equal(f.added.length, 0); }
        finally { f.restore(); }
    }
    const f = browserDouble('loaded', true);
    try { assert.equal(api.registerFont('failed', fontBytes(), 400, false), false); }
    finally { f.restore(); }
});

test('rejects invalid or oversized memory before allocating or invoking the browser parser', () => {
    const f = browserDouble();
    try {
        for (const byteLength of [0, 11, -1, NaN, Infinity, 12.5, 32 * 1024 * 1024 + 1]) {
            let copied = false;
            assert.equal(api.registerFont('invalid', { byteLength, copyTo() { copied = true; } }, 400, false), false);
            assert.equal(copied, false);
        }
        assert.equal(f.calls.length, 0);
        assert.equal(api.registerFont('expired', { byteLength: 20, copyTo() { throw new Error('disposed'); } }, 400, false), false);
        assert.equal(f.calls.length, 0);
    } finally { f.restore(); }
});

test('unavailable browser font APIs do not read a borrowed memory view', () => {
    const f = browserDouble();
    try {
        globalThis.FontFace = undefined;
        const expired = { get byteLength() { throw new Error('must not read'); } };
        assert.equal(api.registerFont('missing', expired, 400, false), false);
    } finally { f.restore(); }
});

test('large CJK face upload uses bounded bulk copies', () => {
    const f = browserDouble();
    try {
        const bytes = fontBytes(8_532_824); let copies = 0;
        const memory = { byteLength: bytes.byteLength, copyTo(target) { copies++; target.set(bytes); } };
        const start = performance.now();
        for (let index = 0; index < 9; index++) {
            assert.equal(api.registerFont(`face-${index}`, memory, 400, false), true);
            // The parser double does not retain buffers during this copy-only budget check.
            f.calls.length = 0; f.added.length = 0;
        }
        const elapsed = performance.now() - start;
        assert.equal(copies, 9); assert.ok(elapsed < 1500, `Nine 8.5 MB bulk copies took ${elapsed.toFixed(1)} ms.`);
        console.log(`Font upload JS copy-only: nine 8,532,824-byte faces, ${elapsed.toFixed(1)} ms; native parsing is excluded.`);
    } finally { f.restore(); }
});
