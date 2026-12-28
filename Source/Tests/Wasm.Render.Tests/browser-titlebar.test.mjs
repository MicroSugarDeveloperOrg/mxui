import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile, mkdir, writeFile} from 'node:fs/promises';
import {resolve, sep, extname, join} from 'node:path';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

// Uses the compiled application and real DOM/canvas input. No replacement window
// handler, JS title-bar simulation or production diagnostics API is involved.
for (const mode of ['software', 'gpu', 'skia-gpu']) {
    test(`managed ${mode} title bar survives startup, visibility, content changes and viewport resize`,
        {skip: !playwright || !process.env.MXUI_WASM_ASSET_MANIFEST, timeout: 120000}, async () => {
        const manifest = JSON.parse(await readFile(process.env.MXUI_WASM_ASSET_MANIFEST, 'utf8'));
        const server = createServer(async (req, res) => {
            try {
                let path = new URL(req.url, 'http://localhost').pathname;
                if (path === '/favicon.ico') { res.statusCode = 204; res.end(); return; }
                if (path === '/') path = '/index.html';
                let entry = manifest.Root;
                for (const part of path.slice(1).split('/')) entry = entry?.Children?.[part];
                if (!entry?.Asset) throw Error('Missing asset');
                const root = resolve(manifest.ContentRoots[entry.Asset.ContentRootIndex]);
                const file = resolve(root, entry.Asset.SubPath);
                if (!file.startsWith(root + sep)) throw Error('Outside asset root');
                res.setHeader('Content-Type', ({'.js':'text/javascript', '.json':'application/json', '.html':'text/html', '.wasm':'application/wasm'})[extname(file)] || 'application/octet-stream');
                res.setHeader('Cross-Origin-Opener-Policy', 'same-origin');
                res.setHeader('Cross-Origin-Embedder-Policy', 'require-corp');
                res.end(await readFile(file));
            } catch { res.statusCode = 404; res.end(); }
        });
        await new Promise(r => server.listen(0, '127.0.0.1', r));
        let browser;
        const errors = [], checkpoints = [];
        try {
            browser = await playwright.chromium.launch({headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined});
            const page = await browser.newPage({viewport: {width: 1265, height: 900}, deviceScaleFactor: 1.25});
            page.on('pageerror', e => errors.push(String(e)));
            page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
            await page.goto(`http://127.0.0.1:${server.address().port}/?mxuiDrawing=${mode}&mxuiPerformance=1`);
            await page.getByRole('button', {name: '窗口 / 统一标题栏', exact: true}).click({timeout: 90000});
            await page.waitForFunction(() => document.querySelector('button[aria-pressed]'));
            assert.equal(await page.locator('body > header').count(), 1, 'Application startup must retain the handler title host.');
            await page.evaluate(() => {
                window.testTitleBand = document.querySelector('body > header');
                window.testTitleBody = testTitleBand.previousElementSibling;
                window.testBodyCanvas = testTitleBody.querySelector('canvas');
            });
            const checkpoint = async (label, visible, overlay = false) => {
                await page.waitForFunction(([visible, overlay]) => {
                    const title = document.querySelector('body > header'), body = title?.previousElementSibling;
                    if (!title || !body) return false;
                    const t = title.getBoundingClientRect(), b = body.getBoundingClientRect();
                    const canvas = body.querySelector('canvas'), c = canvas?.getBoundingClientRect();
                    const inset = visible && !overlay ? t.height : 0;
                    return (visible ? t.height >= 44 : t.height === 0) && Math.abs(b.y - inset) < .1 &&
                        Math.abs(b.height - (document.documentElement.clientHeight - inset)) < .1 && Math.abs(b.width - document.documentElement.clientWidth) < .1 &&
                        c?.width > 0 && c.height > 0 && Math.abs(canvas.width - c.width * devicePixelRatio) < 2 && Math.abs(canvas.height - c.height * devicePixelRatio) < 2;
                }, [visible, overlay], {timeout: 10000}).catch(async error => {
                    console.log(mode, label, await page.evaluate(() => {
                        const c = testBodyCanvas, r = c.getBoundingClientRect();
                        return {dpr: devicePixelRatio, canvas: [c.width, c.height], bounds: r.toJSON(), style: c.getAttribute('style'), events: window.dprEvents};
                    }));
                    throw error;
                });
                const result = await page.evaluate(() => {
                    const title = document.querySelector('body > header'), body = title.previousElementSibling;
                    return {title: title.getBoundingClientRect().toJSON(), body: body.getBoundingClientRect().toJSON(),
                        retained: title === testTitleBand && body === testTitleBody && body.querySelector('canvas') === testBodyCanvas,
                        connected: testBodyCanvas?.isConnected, canvas: [testBodyCanvas.width, testBodyCanvas.height], viewport: [innerWidth, innerHeight], dpr: devicePixelRatio};
                });
                assert.ok(result.retained && result.connected, 'Visibility/resize must preserve the body canvas and title/body nodes.');
                checkpoints.push({label, ...result});
            };
            const clickDrawing = async locator => {
                const box = await locator.boundingBox(); assert.ok(box && box.width > 0 && box.height > 0);
                await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
            };
            const visibleSwitch = page.locator('button[aria-pressed]');
            const custom = page.getByRole('checkbox', {name: '主窗口使用自定义标题内容', exact: true});
            const overlay = page.getByRole('checkbox', {name: '主窗口正文延伸到标题栏下方', exact: true});
            await checkpoint('default', false);
            await clickDrawing(visibleSwitch); await checkpoint('hidden', false);
            await clickDrawing(visibleSwitch); await checkpoint('visible', true);
            await clickDrawing(custom); await checkpoint('custom', true);
            const headerButton = page.getByRole('button', {name: 'Mxui · 自定义应用标题栏 · 点击', exact: true});
            await headerButton.waitFor({state: 'visible'});
            await clickDrawing(headerButton);
            await clickDrawing(overlay); await checkpoint('overlay', true, true);
            await clickDrawing(overlay); await checkpoint('separate', true);
            for (let i = 0; i < 3; i++) {
                await clickDrawing(visibleSwitch); await checkpoint(`hidden-${i}`, false);
                await clickDrawing(visibleSwitch); await checkpoint(`restored-${i}`, true);
            }
            await clickDrawing(headerButton);
            await page.getByRole('button', {name: '数据录入 / Input 输入框', exact: true}).click();
            await page.mouse.move(900, 650);
            await page.mouse.wheel(0, 550);
            const editor = page.locator('textarea[aria-multiline=true]').first();
            await editor.waitFor({state: 'visible'});
            const originalText = await editor.inputValue();
            const editorBounds = await editor.boundingBox(); assert.ok(editorBounds);
            await page.mouse.click(editorBounds.x + 20, editorBounds.y + 20);
            await page.waitForFunction(() => document.activeElement?.getAttribute('aria-label') === 'Drawing text input');
            await page.keyboard.press('Control+End'); await page.keyboard.insertText(' · 标题栏输入验证');
            await page.waitForFunction(value => document.querySelector('textarea[aria-multiline=true]')?.value === value, originalText + ' · 标题栏输入验证');
            await page.getByRole('button', {name: '窗口 / 统一标题栏', exact: true}).click();
            await custom.waitFor({state: 'visible'});
            assert.equal(await custom.isChecked(), true, 'Window-scoped title options must survive page navigation.');
            await checkpoint('navigate-input-and-return', true);
            for (const size of [{width: 850, height: 950}, {width: 540, height: 950}, {width: 1265, height: 900}]) {
                await page.setViewportSize(size); await checkpoint(`resize-${size.width}`, true);
            }
            const cdp = await page.context().newCDPSession(page);
            await page.evaluate(() => {
                window.dprEvents = [];
                matchMedia(`(resolution: ${devicePixelRatio}dppx)`).addEventListener('change', () => dprEvents.push('resolution'));
                addEventListener('resize', () => dprEvents.push('resize'));
            });
            // Chromium's metrics-only DPR override does not dispatch resize or
            // resolution-change events when CSS dimensions are identical. Include
            // the viewport change produced by desktop browser zoom; do not inject
            // refresh callbacks or claim a synthetic DPR-only monitor transition.
            await cdp.send('Emulation.setDeviceMetricsOverride', {width: 1266, height: 900, deviceScaleFactor: 2, mobile: false});
            await checkpoint('dpr-200', true);
            await cdp.send('Emulation.clearDeviceMetricsOverride');
            await checkpoint('dpr-return', true);
            if (process.env.MXUI_WASM_TITLEBAR_RESULTS) {
                await mkdir(process.env.MXUI_WASM_TITLEBAR_RESULTS, {recursive: true});
                await page.screenshot({path: join(process.env.MXUI_WASM_TITLEBAR_RESULTS, `${mode}-custom.png`)});
            }
            await clickDrawing(visibleSwitch); await checkpoint('hidden-remove', false);
            await clickDrawing(custom); await checkpoint('removed-while-hidden', false);
            await clickDrawing(visibleSwitch); await checkpoint('native-label', true);
            await clickDrawing(page.getByRole('button', {name: '恢复主窗口默认标题栏', exact: true}));
            await checkpoint('default-restored', false);
            assert.deepEqual(errors, []);
            assert.equal(await page.locator('#error-display').textContent(), '');
            if (process.env.MXUI_WASM_TITLEBAR_RESULTS) {
                const dir = process.env.MXUI_WASM_TITLEBAR_RESULTS; await mkdir(dir, {recursive: true});
                await page.screenshot({path: join(dir, `${mode}-restored.png`)});
                await writeFile(join(dir, `${mode}.json`), JSON.stringify(checkpoints, null, 2));
            }
            console.log(`${mode}: ${checkpoints.length} native DOM checkpoints, retained canvas, viewport and DPR round trips`);
        } finally {
            await browser?.close(); await new Promise(r => server.close(r));
        }
    });
}
