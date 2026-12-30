import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve, sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

const gradients = {
    three: [0, .5, 1], inner: [.25, .4, .75], hard: [0, .2, .5, .5, .5, 1], eight: [0, .1, .2, .3, .6, .7, .9, 1],
    sixtyFour: Array.from({length: 64}, (_, i) => i / 63)
};
const color = i => [i % 2 * 255, i * 70 % 256, i * 110 % 256, 255 - i % 3 * 60];
const premultiplied = i => { const [r, g, b, a] = color(i); return [r * a / 255, g * a / 255, b * a / 255, a]; };
function expected(offsets, t) {
    const end = offsets.findIndex((offset, i) => i > 0 && t < offset);
    if (end < 0) return premultiplied(offsets.length - 1);
    const from = premultiplied(end - 1), to = premultiplied(end);
    const amount = Math.max(0, Math.min(1, (t - offsets[end - 1]) / (offsets[end] - offsets[end - 1])));
    return from.map((value, channel) => value + (to[channel] - value) * amount);
}

async function withPage(run) {
    const bridges = fileURLToPath(new URL('../../Bridges/', import.meta.url));
    const server = createServer(async (request, response) => {
        try {
            const path = new URL(request.url, 'http://localhost').pathname;
            if (path === '/') { response.end('<!doctype html><body>'); return; }
            const [bridge, ...parts] = path.slice(1).split('/');
            if (!['Mxui.Wasm.Render', 'Mxui.Wasm.Render.WebGL2'].includes(bridge)) throw Error();
            const root = resolve(bridges, bridge, 'wwwroot'), file = resolve(root, ...parts);
            if (!file.startsWith(root + sep)) throw Error();
            response.setHeader('Content-Type', 'text/javascript'); response.end(await readFile(file));
        } catch { response.statusCode = 404; response.end(); }
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    let browser;
    try {
        browser = await playwright.chromium.launch({headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined});
        const page = await browser.newPage();
        await page.goto(`http://127.0.0.1:${server.address().port}/`);
        await run(page);
    } finally { await browser?.close(); server.close(); }
}

test('WebGL2 gradients have the color of every segment, between shapes of the other program', {skip: !playwright, timeout: 60000}, () => withPage(async page => {
    const encoded = Object.fromEntries(Object.entries(gradients).map(([name, offsets]) => [name,
        offsets.map((offset, i) => `${offset},#${color(i).map(value => value.toString(16).padStart(2, '0')).join('')}`).join(';')]));
    const rows = await page.evaluate(async encoded => {
        const gpu = await import('/Mxui.Wasm.Render.WebGL2/gpu2d.js'), result = {};
        for (const [name, stops] of Object.entries(encoded)) {
            const canvas = document.createElement('canvas'); canvas.width = 128; canvas.height = 32; document.body.append(canvas);
            const gl = canvas.getContext('webgl2'), s = gpu.begin(canvas, 1, 1, 128, 32, []);
            gpu.fillRectangle(s, 0, 0, 128, 8, '#ff0000ff');
            gpu.fillLinearGradientRectangle(s, 0, 8, 128, 16, 0, 16, 128, 16, stops);
            gpu.fillRectangle(s, 0, 24, 128, 8, '#0000ffff');
            gpu.end(s);
            const read = y => { const p = new Uint8Array(128 * 4); gl.readPixels(0, 31 - y, 128, 1, gl.RGBA, gl.UNSIGNED_BYTE, p); return [...p]; };
            result[name] = {above: read(4).slice(0, 4), row: read(16), below: read(28).slice(0, 4), error: gl.getError()};
        }
        return result;
    }, encoded);
    for (const [name, {above, row, below, error}] of Object.entries(rows)) {
        assert.equal(error, 0); assert.deepEqual(above, [255, 0, 0, 255]); assert.deepEqual(below, [0, 0, 255, 255]);
        for (let x = 0; x < 128; x++) expected(gradients[name], (x + .5) / 128).forEach((value, channel) =>
            assert.ok(Math.abs(value - row[x * 4 + channel]) <= 1.5, `${name} x ${x} channel ${channel}: ${row.slice(x * 4, x * 4 + 4)}, expected ${value}`));
    }
}));

test('WebGL2 color matrix, color table and blur are separate programs with their own values', {skip: !playwright, timeout: 60000}, () => withPage(async page => {
    const result = await page.evaluate(async () => {
        const gpu = await import('/Mxui.Wasm.Render.WebGL2/gpu2d.js');
        const canvas = document.createElement('canvas'); canvas.width = 96; canvas.height = 32; document.body.append(canvas);
        const gl = canvas.getContext('webgl2'), s = gpu.begin(canvas, 1, 1, 96, 32, []);
        // Rows are r, g, b, a and the offset: red becomes green, blue gets a quarter more.
        const matrix = [0,1,0,0, 1,0,0,0, 0,0,1,0, 0,0,0,1, 0,0,.25,0];
        // Two table entries share a value. This table inverts the colors and keeps alpha.
        const table = Array.from({length: 512}, (_, i) => { const c = i % 4, n = (i >> 2) * 2, f = c === 3 ? x => x : x => 255 - x; return f(n) + 256 * f(n + 1); });
        gpu.pushColorFilter(s, matrix, false, true, 0, 0, 32, 32, 1 << 24); gpu.fillRectangle(s, 4, 4, 24, 24, '#ff0040ff'); gpu.popRasterEffect(s);
        gpu.pushColorFilter(s, table, false, true, 32, 0, 32, 32, 1 << 24); gpu.fillRectangle(s, 36, 4, 24, 24, '#ff0040ff'); gpu.popRasterEffect(s);
        gpu.pushRasterEffect(s, 'blur(2px)', true, 68, 4, 24, 24); gpu.fillRectangle(s, 68, 4, 24, 24, '#ff0040ff'); gpu.popRasterEffect(s);
        gpu.pushColorFilter(s, matrix, false, true, 0, 0, 32, 32, 1 << 24); gpu.fillRectangle(s, 12, 12, 8, 8, '#000000ff'); gpu.popRasterEffect(s);
        gpu.end(s);
        const pixel = (x, y) => { const p = new Uint8Array(4); gl.readPixels(x, 31 - y, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, p); return [...p]; };
        return {matrix: pixel(6, 6), table: pixel(48, 16), blur: pixel(80, 16), edge: pixel(68, 16), again: pixel(16, 16), error: gl.getError()};
    });
    const near = (actual, expected) => actual.forEach((value, i) => assert.ok(Math.abs(value - expected[i]) <= 1, `${JSON.stringify(result)}, expected ${expected}`));
    assert.equal(result.error, 0);
    near(result.matrix, [0, 255, 128, 255]); near(result.table, [0, 255, 191, 255]); near(result.blur, [255, 0, 64, 255]); near(result.again, [0, 0, 64, 255]);
    assert.ok(result.edge[3] > 100 && result.edge[3] < 200, JSON.stringify(result));
}));

test('WebGL2 shader layers reuse linked programs, keep premultiplied inputs and recover after disposal',
    {skip: !playwright, timeout: 60000}, () => withPage(async page => {
    const result = await page.evaluate(async () => {
        const gpu = await import('/Mxui.Wasm.Render.WebGL2/gpu2d.js');
        const canvas = document.createElement('canvas');
        canvas.width = canvas.height = 48;
        const gl = canvas.getContext('webgl2'), token = {};
        const source = `#version 300 es
precision highp float;
uniform sampler2D mxImage0, mxImage1;
uniform vec4 mxData[8];
out vec4 color;
void main() { color=mix(texture(mxImage0,vec2(.5)),texture(mxImage1,vec2(.5)),mxData[7].x); }`;
        let warnings = 0;
        const warn = console.warn;
        console.warn = message => { if (message.startsWith('GLSLES300 Broken:')) warnings++; else warn(message); };
        async function render(fragment, value) {
            for (let frame = 0; frame < 120; frame++) {
                const s = gpu.begin(canvas, 1.5, 1.5, 32, 32, []);
                const status = gpu.prepareShader(s, 'Broken', fragment);
                if (status > 0) {
                    gpu.pushShader(s, true, 0, 0, 32, 32, 1 << 20);
                    const data = new Float32Array(32);
                    data[28] = value;
                    gpu.setShaderData(s, data);
                    gpu.setShaderImage(s, token, new Uint8Array([0, 255, 0, 128]), 1, 1);
                }
                gpu.fillRoundedRectangle(s, 0, 0, 32, 32, 6, '#ff0000ff');
                if (status > 0) gpu.popRasterEffect(s);
                gpu.end(s);
                const pixel = new Uint8Array(4);
                gl.readPixels(24, 24, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel);
                if (status !== 0) return [...pixel];
                if (pixel.join() !== '255,0,0,255') throw Error('Pending shader lost its source.');
                await new Promise(requestAnimationFrame);
            }
            throw Error('Shader still pending.');
        }
        try {
            const first = await render(source, 1), second = await render(source, 0);
            const bad = await render('invalid', 1), again = await render('invalid', 1);
            gpu.disposeCanvas(canvas);
            return {first, second, bad, again, warnings, restored: await render(source, 1), error: gl.getError()};
        } finally { console.warn = warn; gpu.disposeCanvas(canvas); }
    });
    const red = [255, 0, 0, 255], green = [0, 128, 0, 128];
    assert.deepEqual(result, {first: green, second: red, bad: red, again: red, warnings: 1, restored: green, error: 0});
}));
