import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

// This test requires an actual built .NET sample; the companion browser test needs only JS.
test('managed gallery exports through Span<byte> interop and paints the decoded preview',
    {skip: !playwright || !process.env.MXUI_OFFSCREEN_SAMPLE_URL, timeout: 60000}, async () => {
    const browser = await playwright.chromium.launch({headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined});
    try {
        const page = await browser.newPage({viewport: {width: 1600, height: 2200}}); const errors = [];
        page.on('pageerror', error => errors.push(error.message));
        await page.addInitScript(() => {
            globalThis.snapshotTestText = [];
            for (const proto of [CanvasRenderingContext2D.prototype, globalThis.OffscreenCanvasRenderingContext2D?.prototype].filter(Boolean)) {
                const original = proto.fillText;
                proto.fillText = function(text, ...args) { snapshotTestText.push(String(text)); return original.call(this, text, ...args); };
            }
        });
        await page.goto(process.env.MXUI_OFFSCREEN_SAMPLE_URL);
        await page.getByRole('button', {name: '图形 / 色板与图片导出', exact: true}).click();
        await page.getByRole('button', {name: '离屏绘制控件（可选后端）', exact: true}).evaluate(button => button.click());
        await page.waitForFunction(() => snapshotTestText.some(text => text.includes('480 × 160 RGBA32')));
        assert.deepEqual(errors, []);
    } finally { await browser.close(); }
});
