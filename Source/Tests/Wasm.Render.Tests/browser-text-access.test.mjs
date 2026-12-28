import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';

// Serve the published Wasm.NativeEditing.Tests wwwroot on a loopback port.
// Use a fresh application per mode so that host registrations cannot leak.
const url = process.env.MXUI_WASM_TEXT_URL;
const modules = {
    canvas: '/Mxui.Wasm.Render/drawing.js',
    webgl2: '/Mxui.Wasm.Render.WebGL2/gpu2d.js',
    skia: '/Mxui.Wasm.Render.Skia/skia-gpu.js',
    dom: '/Mxui.Wasm.Render.Dom/dom.js'
};

for (const [mode, modulePath] of Object.entries(modules)) {
    test(`mounted text layout access: ${mode}`, {skip: !url, timeout: 60000}, async () => {
        const {chromium} = createRequire(import.meta.url)(
            process.env.MXUI_PLAYWRIGHT_PATH || './browser-tools/node_modules/playwright');
        const browser = await chromium.launch({
            executablePath: process.env.MXUI_CHROMIUM_PATH || undefined,
            headless: process.env.MXUI_WASM_HEADED !== '1',
            args: JSON.parse(process.env.MXUI_WASM_CHROMIUM_ARGS || '[]')
        });
        try {
            const page = await browser.newPage();
            const target = new URL(url);
            target.searchParams.set('text', mode);
            const errors = [];
            let loaded = false;
            page.on('response', response => {
                if (new URL(response.url()).pathname === modulePath && response.ok()) loaded = true;
            });
            page.on('pageerror', error => errors.push(String(error)));
            page.on('console', message => {
                if (message.type() === 'error') errors.push(message.text());
            });
            const [result] = await Promise.all([
                page.waitForEvent('console', message => /MXUI_TEXT_(PASS|FAIL)/.test(message.text())),
                page.goto(target.href)
            ]);
            assert.deepEqual(errors, []);
            assert.match(result.text(), /MXUI_TEXT_PASS/);
            assert.ok(loaded, modulePath);
        } finally {
            await browser.close();
        }
    });
}
