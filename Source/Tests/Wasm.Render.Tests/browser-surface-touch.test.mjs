import test from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';

let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch { }

const html = '<!doctype html><meta name="viewport" content="width=device-width,initial-scale=1">' +
    '<style>body { margin: 0; height: 1500px; }</style>';

async function swipe(session, start, end) {
    const send = (type, x, y) => session.send('Input.dispatchTouchEvent', {
        type, touchPoints: type === 'touchEnd' ? [] : [{ x, y, id: 0 }]
    });
    await send('touchStart', ...start);
    for (let i = 1; i <= 12; i++) {
        const progress = i / 12;
        await send('touchMove', start[0] + (end[0] - start[0]) * progress,
            start[1] + (end[1] - start[1]) * progress);
    }
    await send('touchEnd');
}

test('drawing surfaces retain touch drags and DOM still delegates its native vertical scroll',
    { skip: !playwright, timeout: 30000 }, async t => {
        const bridges = new URL('../../Bridges/', import.meta.url);
        const server = createServer(async (request, response) => {
            const path = new URL(request.url, 'http://localhost').pathname;
            if (path === '/') return response.end(html);
            const module = /^\/(Mxui\.Wasm\.Render(?:\.Dom)?)\/([a-z-]+\.js)$/.exec(path);
            if (!module) { response.writeHead(404).end(); return; }
            try {
                const source = await readFile(new URL(`${module[1]}/wwwroot/${module[2]}`, bridges));
                response.writeHead(200, { 'Content-Type': 'text/javascript' }).end(source);
            } catch { response.writeHead(404).end(); }
        });
        await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
        let browser;
        try {
            browser = await playwright.chromium.launch({
                headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined
            });
            for (const mode of ['canvas', 'dom']) {
                await t.test(mode, async () => {
                    const context = await browser.newContext({
                        viewport: { width: 600, height: 440 }, hasTouch: true, isMobile: true
                    });
                    try {
                        const page = await context.newPage();
                        await page.goto(`http://127.0.0.1:${server.address().port}/`);
                        await page.evaluate(async mode => {
                            const render = await import('/Mxui.Wasm.Render/render.js');
                            const state = (mode === 'dom' ? render.createDom : render.create)(() => {}, () => {});
                            const surface = state.canvas;
                            document.body.append(surface);
                            render.setFrame(state, 30, 30, 500, 250);
                            window.received = [];
                            for (const type of ['pointerdown', 'pointermove', 'pointerup', 'pointercancel']) {
                                render.attachPointerListener(surface, type, () => window.received.push(type));
                            }
                            if (mode === 'dom') {
                                const dom = await import('/Mxui.Wasm.Render.Dom/dom.js');
                                const bridge = dom.attachRenderBridge(state);
                                window.scrollOffsets = [];
                                bridge.canScroll = () => true;
                                bridge.scroll = (_, offset) => { window.scrollOffsets.push(offset); return true; };
                                const frame = dom.begin(surface, 1, 1, 500, 250, []);
                                dom.beginNativeScroll(frame, 1, 160, 220, 900, 0, true);
                                dom.endNativeScroll(frame);
                                dom.end(frame);
                            }
                        }, mode);
                        const session = await context.newCDPSession(page);
                        await swipe(session, [270, 145], [450, 145]);
                        const drag = await page.evaluate(() => window.received.splice(0));
                        assert.equal(drag[0], 'pointerdown');
                        assert.equal(drag.at(-1), 'pointerup', `Drawing drag was interrupted: ${drag}`);
                        assert.ok(drag.filter(type => type === 'pointermove').length > 1);
                        assert.ok(!drag.includes('pointercancel'));
                        if (mode === 'dom') {
                            await swipe(session, [84, 225], [84, 87]);
                            await page.waitForFunction(() => window.scrollOffsets.some(offset => offset > 0));
                            const scroll = await page.evaluate(() => ({
                                received: window.received.splice(0),
                                top: document.querySelector('[data-mxui-dom-scroll]').scrollTop
                            }));
                            assert.ok(scroll.top > 0);
                            assert.deepEqual(scroll.received, ['pointerdown', 'pointercancel']);
                        }
                        await swipe(session, [570, 385], [570, 300]);
                        await page.waitForFunction(() => window.scrollY > 0);
                    } finally { await context.close(); }
                });
            }
        } finally {
            await browser?.close();
            await new Promise(resolve => server.close(resolve));
        }
    });
