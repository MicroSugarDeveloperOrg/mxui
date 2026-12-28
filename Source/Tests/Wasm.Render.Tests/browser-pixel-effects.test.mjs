import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve, sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

for (const backend of ["Canvas","WebGL2","Skia"])
test(`${backend} pixel effects shift premultiplied pixels with and without bounds`,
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
            const gpu=await import(backend==='Canvas'?'/Mxui.Wasm.Render/drawing.js':
                backend==='Skia'?'/Mxui.Wasm.Render.Skia/skia-gpu.js':'/Mxui.Wasm.Render.WebGL2/gpu2d.js');
            if(backend==='Skia') await gpu.initialize();
            const canvas=document.createElement('canvas');canvas.width=canvas.height=16;document.body.append(canvas);
            const gl=backend==='Canvas'?null:canvas.getContext('webgl2');
            const results=[];
            // JS side of PixelEffectPixelContract. Use the same Shift callback and compare straight RGBA.
            for(const scale of [1,2]) for(const bounded of [false,true]) {
                const s=gpu.begin(canvas,1,1,16,16,[]);
                gpu.transform(s,scale,0,0,scale,0,0);
                const rect=[7/scale-3,4/scale,6/scale+6,8/scale];
                gpu.save(s);
                if(bounded) gpu.clip(s,...rect);
                const [w,h,dpi]=gpu.pushPixelLayer(s,bounded,...rect,16<<20);
                const fill=(x,y,w,h,ink)=>{
                    gpu.save(s);gpu.clip(s,x/scale,y/scale,w/scale,h/scale);
                    gpu.fillRectangle(s,0,0,16,16,ink);gpu.restore(s);
                };
                fill(7,4,6,8,'#c8006480');fill(9,6,2,4,'#c82864ff');
                const src=new Uint8Array(w*h*4),dst=new Uint8Array(src.length);
                gpu.readPixelLayer(s,src);
                for(let y=0;y<h;y++) for(let x=0;x+3*dpi<w;x++) {
                    const i=4*(y*w+x),j=i+12*dpi;
                    dst[i]=src[j]>>1;dst[i+1]=src[j+2];dst[i+2]=src[j+1];dst[i+3]=src[j+3];
                }
                gpu.popPixelLayer(s,dst);gpu.restore(s);gpu.end(s);
                const rgba=gl?new Uint8Array(1024):canvas.getContext('2d').getImageData(0,0,16,16).data;
                if(gl) gl.readPixels(0,0,16,16,gl.RGBA,gl.UNSIGNED_BYTE,rgba);
                let delta=0;
                for(let y=0;y<16;y++) for(let x=0;x<16;x++) {
                    const u=x+3*scale,i=((gl?15-y:y)*16+x)*4,a=rgba[i+3];
                    const expected=u>=9&&u<11&&y>=6&&y<10?[100,100,40,255]:
                        u>=7&&u<13&&y>=4&&y<12?[100,100,0,128]:[0,0,0,0];
                    for(let c=0;c<4;c++) {
                        const value=gl&&a&&c!==3?Math.round(255*rgba[i+c]/a):rgba[i+c];
                        delta=Math.max(delta,Math.abs(value-expected[c]));
                    }
                }
                results.push({scale,bounded,dpi,delta});
            }
            return results;
        },backend);
        for(const row of result) {
            assert.equal(row.dpi,row.scale);
            assert.ok(row.delta<=3,JSON.stringify(result));
        }
    } finally { await browser?.close(); await new Promise(resolve=>server.close(resolve)); }
});
