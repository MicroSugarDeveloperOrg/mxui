import test from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';

let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch { }

test('Canvas2D raster submission preserves premultiplication, stride and separated damage at fractional DPI',
    { skip: !playwright, timeout: 30000 }, async () => {
        const module = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url));
        const server = createServer((request, response) => {
            if (request.url === '/drawing.js') {
                response.setHeader('Content-Type', 'text/javascript');
                return response.end(module);
            }
            response.end('<!doctype html><body>');
        });
        await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
        let browser;
        try {
            browser = await playwright.chromium.launch({
                headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined
            });
            const page = await browser.newPage({ deviceScaleFactor: 1.25 });
            await page.goto(`http://127.0.0.1:${server.address().port}/`);
            const result = await page.evaluate(async () => {
                const drawing = await import('/drawing.js');
                const canvas = document.createElement('canvas');
                canvas.width = 12;
                canvas.height = 5;
                document.body.append(canvas);
                const ctx = canvas.getContext('2d');
                ctx.fillStyle = '#00ff00';
                ctx.fillRect(0, 0, canvas.width, canvas.height);
                const stride = 52;
                const rgba = new Uint8Array(4 * stride + 48);
                rgba.fill(211);
                for (let y = 0; y < canvas.height; y++) {
                    for (let x = 0; x < canvas.width; x++) {
                        const color = x === 7 ? [0, 0, 64 + y * 16, 128] : [128, 0, 0, 128];
                        rgba.set(color, y * stride + x * 4);
                    }
                }
                const view = { byteLength: rgba.length, copyTo: destination => destination.set(rgba) };
                const session = drawing.begin(canvas, 1.25, 1.25, 8, 4,
                    [0, 0, 2.4, 4, 4.8, 0, 4.8, 4]);
                drawing.drawRasterFrame(session, view, 12, 5, stride);
                rgba.fill(0);
                drawing.end(session);
                const pixel = (x, y) => Array.from(ctx.getImageData(x, y, 1, 1).data);
                return [pixel(1, 2), pixel(4, 2), pixel(7, 2), pixel(7, 4), pixel(11, 2)];
            });
            assert.deepEqual(result[0], [255, 0, 0, 128]);
            assert.deepEqual(result[1], [0, 255, 0, 255], 'the gap between damage regions stays green');
            assert.ok(result[2][2] >= 190 && result[2][2] <= 192);
            assert.deepEqual([result[2][0], result[2][1], result[2][3]], [0, 0, 128]);
            assert.deepEqual(result[3], [0, 0, 255, 128], 'the padded final row stays aligned');
            assert.deepEqual(result[4], [0, 0, 0, 0], 'the logical viewport clips the raster submission');
        } finally {
            await browser?.close();
            await new Promise(resolve => server.close(resolve));
        }
    });
