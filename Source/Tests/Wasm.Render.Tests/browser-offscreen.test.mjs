import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

test('private Canvas2D captures preserve DPI, alpha and the live WebGL context',
    {skip: !playwright, timeout: 60000}, async () => {
    const module = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url));
    const renderModule = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/render.js', import.meta.url));
    const server = createServer((req, res) => {
        if (req.url === '/drawing.js') { res.setHeader('Content-Type', 'text/javascript'); res.end(module); }
        else if (req.url === '/render.js') { res.setHeader('Content-Type', 'text/javascript'); res.end(renderModule); }
        else res.end('<body>');
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    let browser;
    try {
        browser = await playwright.chromium.launch({headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined});
        const page = await browser.newPage(); await page.goto(`http://127.0.0.1:${server.address().port}/`);
        const result = await page.evaluate(async () => {
            const api = await import('/drawing.js');
            const live = document.createElement('canvas'); live.width = live.height = 4; document.body.append(live);
            const gl = live.getContext('webgl2', {preserveDrawingBuffer: true});
            if (!gl) throw Error('WebGL2 unavailable');
            gl.clearColor(0, 0, 1, 1); gl.clear(gl.COLOR_BUFFER_BIT);
            const before = new Uint8Array(4); gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, before);
            const capture = () => {
                const canvas = api.createSnapshotCanvas(7, 7);
                try {
                    const session = api.begin(canvas, 2, 3, 7, 7, []);
                    api.executeCommands(session, new Float64Array([0,0,3,4,0,0,3.2,2.2,4,5,0,0,3.2,2.2,0x800000ff,1,0]));
                    api.end(session);
                    const output = new Uint8Array(7 * 7 * 4);
                    api.readSnapshotPixels(canvas, output);
                    return [...output];
                } finally { api.releaseSnapshotCanvas(canvas); }
            };
            const pixels = capture();
            for (let i = 0; i < 20; i++) capture();
            // Also verify detached DOM-canvas fallback without taking a context on the live canvas.
            const original = globalThis.OffscreenCanvas; let fallback;
            try { globalThis.OffscreenCanvas = undefined; fallback = capture(); }
            finally { globalThis.OffscreenCanvas = original; }
            const after = new Uint8Array(4); gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, after);
            const isolated = live.getContext('2d') === null && live.getContext('webgl2') === gl;
            gl.getExtension('WEBGL_lose_context')?.loseContext(); live.remove();
            return {before: [...before], after: [...after], pixels, fallback, isolated, diagnostics: api.getDiagnostics()};
        });
        assert.deepEqual(result.before, [0, 0, 255, 255]); assert.deepEqual(result.after, result.before);
        assert.equal(result.isolated, true);
        assert.deepEqual(result.pixels.slice(0, 4), [255, 0, 0, 128]);
        assert.ok(result.pixels.at(-1) < 128); assert.deepEqual(result.fallback, result.pixels);
        assert.equal(result.diagnostics.activeSessions, 0); assert.equal(result.diagnostics.activeStagingSurfaces, 0);
        const editor = await page.evaluate(async () => {
            const api = await import('/render.js'); const canvas = document.createElement('canvas'); document.body.append(canvas);
            const handle = api.attachTextInput(canvas, () => {}, () => {});
            const old = document.querySelector('textarea'); old.style.left = '17px'; old.value = 'private'; const css = old.style.cssText;
            api.setTextPassword(canvas, true); const secure = document.querySelector('input[type=password]');
            const copied = secure.style.cssText === css && secure.style.left === '17px' && !old.isConnected && old.value === '';
            api.setTextPassword(canvas, false); const regular = document.querySelector('textarea');
            const restored = regular.style.cssText === css; api.detachTextInput(handle); canvas.remove();
            return { copied, restored, released: !regular.isConnected && !secure.isConnected };
        });
        assert.deepEqual(editor, {copied: true, restored: true, released: true});
    } finally { await browser?.close(); await new Promise(resolve => server.close(resolve)); }
});
