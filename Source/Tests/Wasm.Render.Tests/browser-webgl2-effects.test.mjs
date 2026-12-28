import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve, sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

for (const backend of ['WebGL2', 'Skia'])
test(`${backend} effect cards preserve background, border, content and nested clips after text uploads`,
    {skip: !playwright, timeout: 60000}, async () => {
    const bridges = fileURLToPath(new URL('../../Bridges/', import.meta.url));
    const server = createServer(async (request, response) => {
        try {
            const path = new URL(request.url, 'http://localhost').pathname;
            if (path === '/') { response.end('<!doctype html><body>'); return; }
            const [bridge, ...parts] = path.slice(1).split('/');
            if (!['Mxui.Wasm.Render', 'Mxui.Wasm.Render.WebGL2', 'Mxui.Wasm.Render.Skia'].includes(bridge)) throw Error();
            const root = resolve(bridges, bridge, 'wwwroot'), file = resolve(root, ...parts);
            if (!file.startsWith(root + sep)) throw Error();
            response.setHeader('Content-Type', file.endsWith('.wasm') ? 'application/wasm' : 'text/javascript'); response.end(await readFile(file));
        } catch { response.statusCode = 404; response.end(); }
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    let browser;
    try {
        browser = await playwright.chromium.launch({headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined});
        const page = await browser.newPage();
        await page.goto(`http://127.0.0.1:${server.address().port}/`);
        const result = await page.evaluate(async backend => {
            const gpu = await import(backend === 'Skia' ? '/Mxui.Wasm.Render.Skia/skia-gpu.js' : '/Mxui.Wasm.Render.WebGL2/gpu2d.js');
            if (backend === 'Skia') await gpu.initialize();
            const canvas = document.createElement('canvas'); canvas.width = 960; canvas.height = 640; document.body.append(canvas);
            const gl = canvas.getContext('webgl2');
            const rectangle = (x,y,w,h) => new Float64Array([0,x,y,0,0,0,0,1,x+w,y,0,0,0,0,1,x+w,y+h,0,0,0,0,1,x,y+h,0,0,0,0,3,0,0,0,0,0,0]);
            const pixel = (x,y) => { const p = new Uint8Array(4); gl.readPixels(x,639-y,1,1,gl.RGBA,gl.UNSIGNED_BYTE,p); return [...p]; };
            const frames = [];
            for (const dpi of [1, 2, 1]) {
                const s = gpu.begin(canvas,dpi,dpi,960/dpi,640/dpi,[]);
                gpu.drawText(s,'Effect comparisons',8,4,'#ffffffff','sans-serif',16,false,false);
                gpu.save(s); gpu.clipPath(s,rectangle(0,0,450,300),false);
                for (const [index, filter] of ['none','drop-shadow(0px 2px 2px #00000080)','blur(2px)'].entries()) {
                    gpu.save(s); gpu.transform(s,1,0,0,1,10+index*145,55);
                    if (filter !== 'none') gpu.pushRasterEffect(s,filter,true,0,0,130,100,1024*1024);
                    gpu.fillRoundedRectangle(s,0,0,130,100,10,'#334455ff');
                    gpu.strokeRoundedRectangle(s,0,0,130,100,10,2,'#ff0000ff');
                    gpu.save(s); gpu.transform(s,1,0,0,1,12,10); gpu.clip(s,0,0,105,16);
                    gpu.drawText(s,'Card '+index,0,0,'#ffffffff','sans-serif',14,false,false); gpu.restore(s);
                    gpu.save(s); gpu.transform(s,1,0,0,1,12,60); gpu.clip(s,0,0,100,26);
                    gpu.fillRoundedRectangle(s,0,0,100,26,4,'#1677ffff'); gpu.restore(s);
                    if (filter !== 'none') gpu.popRasterEffect(s);
                    gpu.restore(s);
                }
                gpu.save(s); gpu.transform(s,1,0,0,1,20,180); gpu.pushOpacity(s,.5);
                gpu.fillRectangle(s,0,0,100,50,'#ff0000ff');
                gpu.save(s); gpu.clip(s,0,0,12,12); gpu.fillRectangle(s,0,0,12,12,'#00ff00ff'); gpu.restore(s);
                gpu.popOpacity(s,.5); gpu.restore(s);
                gpu.restore(s);
                for (let index = 0; index < 40; index++) {
                    gpu.save(s); gpu.clipPath(s,rectangle(20,250,10,10),false);
                    gpu.fillRectangle(s,20,250,10,10,'#00ff00ff'); gpu.restore(s);
                }
                gpu.end(s);
                frames.push({dpi, opacity:pixel(70*dpi,205*dpi), cards:[0,1,2].map(i=>({background:pixel((35+i*145)*dpi,100*dpi),button:pixel((35+i*145)*dpi,128*dpi)})), error:gl.getError()});
            }
            gpu.disposeCanvas(canvas);
            return {frames, diagnostics:gpu.getDiagnostics()};
        }, backend);
        for (const frame of result.frames) {
            assert.equal(frame.error,0,JSON.stringify(frame));
            assert.deepEqual(frame.opacity,[128,0,0,128],JSON.stringify(frame));
            for (const card of frame.cards) {
                assert.deepEqual(card.background,[51,68,85,255],JSON.stringify(frame));
                assert.ok(card.button[2]>240 && card.button[3]>240,JSON.stringify(frame));
            }
        }
        assert.equal(result.diagnostics.activeTextures,0);
        assert.equal(result.diagnostics.activeDevices,0);
        assert.equal(result.diagnostics.activeSessions,0);
    } finally { await browser?.close(); await new Promise(resolve=>server.close(resolve)); }
});
