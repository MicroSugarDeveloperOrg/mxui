import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve, sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try {playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'playwright');} catch {}

for(const backend of ['Canvas2D','WebGL2','Skia'])
test(`${backend} retained glyph masks preserve gradient, transform, clipping and resources`,{skip:!playwright,timeout:60000},async()=>{
    const bridges=fileURLToPath(new URL('../../Bridges/',import.meta.url));
    const server=createServer(async(request,response)=>{
        try {
            const path=new URL(request.url,'http://localhost').pathname;
            if(path==='/'){response.end('<!doctype html><body>');return;}
            const [bridge,...parts]=path.slice(1).split('/');
            if(!['Mxui.Wasm.Render','Mxui.Wasm.Render.WebGL2','Mxui.Wasm.Render.Skia'].includes(bridge))throw Error();
            const root=resolve(bridges,bridge,'wwwroot'),file=resolve(root,...parts);
            if(!file.startsWith(root+sep))throw Error();
            response.setHeader('Content-Type',file.endsWith('.wasm')?'application/wasm':'text/javascript');response.end(await readFile(file));
        } catch {response.statusCode=404;response.end();}
    });
    await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));let browser;
    try {
        browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH||undefined});
        const page=await browser.newPage();await page.goto(`http://127.0.0.1:${server.address().port}/`);
        const result=await page.evaluate(async backend=>{
            const api=await import(backend==='Canvas2D'?'/Mxui.Wasm.Render/drawing.js':backend==='WebGL2'?'/Mxui.Wasm.Render.WebGL2/gpu2d.js':'/Mxui.Wasm.Render.Skia/skia-gpu.js');
            if(backend==='Skia')await api.initialize();
            const canvas=document.createElement('canvas');canvas.width=640;canvas.height=240;document.body.append(canvas);
            const gl=backend==='Canvas2D'?null:canvas.getContext('webgl2');const frames=[];
            for(const dpi of [1,2,1]) {
                const s=api.begin(canvas,dpi,dpi,640/dpi,240/dpi,[]);
                const layout=api.createTextLayout(s,'MMMMMMMMMMMMMMMMMMMM','Arial',28,false,false,240,64,0,0,0,0,0,0,null);
                api.save(s);api.transform(s,1,0,0,1,30,20);api.clip(s,0,0,220,64);
                api.pushTextMask(s,0,0,240,64);
                api.fillLinearGradientRectangle(s,0,0,240,64,0,0,240,0,'0,#ff0000ff;1,#0000ffff');
                api.beginTextMask(s);api.drawTextLayout(s,layout,0,0,'#ffffffff');api.popTextMask(s);
                api.restore(s);api.fillRectangle(s,280,90,10,10,'#00ff00ff');
                api.disposeTextLayout(layout);api.end(s);
                let data;
                if(gl){data=new Uint8Array(640*240*4);gl.readPixels(0,0,640,240,gl.RGBA,gl.UNSIGNED_BYTE,data);}
                else data=canvas.getContext('2d').getImageData(0,0,640,240).data;
                const pixel=(x,y)=>{const offset=((gl?239-y:y)*640+x)*4;return data.slice(offset,offset+4);};
                let red=0,blue=0,leaks=0;
                for(let y=20*dpi;y<84*dpi;y++)for(let x=30*dpi;x<270*dpi;x++) {
                    const p=pixel(x,y),local=x/dpi-30;
                    if(local<70&&p[0]>p[2]+40&&p[3]>100)red++;
                    if(local>170&&local<215&&p[2]>p[0]+40&&p[3]>100)blue++;
                    if((local>=221||y/dpi>70)&&p[3]>1)leaks++;
                }
                frames.push({dpi,red,blue,leaks,after:[...pixel(285*dpi,95*dpi)],error:gl?.getError()??0});
            }
            // A parent path clip already carries coverage. A text mask must not
            // multiply that parent alpha twice at fractional clip edges.
            const clipped=[];
            for(const masked of [false,true]) {
                const s=api.begin(canvas,1,1,640,240,[]);
                const layout=api.createTextLayout(s,'MMMMMMMMMMMM','Arial',36,false,false,240,64,0,0,0,0,0,0,null);
                api.save(s);api.transform(s,1,0,0,1,30.35,20.2);
                api.clipPath(s,new Float64Array([0,0,0,0,0,0,0,1,230,0,0,0,0,0,1,0,60,0,0,0,0,3,0,0,0,0,0,0]),false);
                if(masked){api.pushTextMask(s,0,0,240,64);api.fillRectangle(s,0,0,240,64,'#ffffffff');api.beginTextMask(s);}
                api.drawTextLayout(s,layout,0,0,'#ffffffff');
                if(masked)api.popTextMask(s);
                api.restore(s);api.disposeTextLayout(layout);api.end(s);
                const data=new Uint8Array(640*240*4);
                if(gl)gl.readPixels(0,0,640,240,gl.RGBA,gl.UNSIGNED_BYTE,data);
                else data.set(canvas.getContext('2d').getImageData(0,0,640,240).data);
                clipped.push(data);
            }
            let clipAlphaError=0;
            for(let i=3;i<clipped[0].length;i+=4)clipAlphaError=Math.max(clipAlphaError,Math.abs(clipped[0][i]-clipped[1][i]));
            api.disposeCanvas?.(canvas);return {frames,clipAlphaError,diagnostics:api.getDiagnostics()};
        },backend);
        for(const frame of result.frames){
            assert.ok(frame.red>40&&frame.blue>40,JSON.stringify(frame));assert.equal(frame.leaks,0,JSON.stringify(frame));
            assert.deepEqual(frame.after,[0,255,0,255]);assert.equal(frame.error,0);
        }
        // Canvas2D rasterizes the glyph/path intersection together for native
        // text, but separately for an offscreen mask; partial edge coverage can
        // differ by one AA sample. GPU paths reuse their retained glyph image.
        assert.ok(result.clipAlphaError<=(backend==='Canvas2D'?32:3),`Parent clip alpha changed by ${result.clipAlphaError}`);
        for(const key of ['activeSessions','activeTextLayouts','activeStagingSurfaces','activeTextures','activeDevices'])
            if(key in result.diagnostics)assert.equal(result.diagnostics[key],0,`${key}: ${JSON.stringify(result.diagnostics)}`);
    } finally {await browser?.close();await new Promise(resolve=>server.close(resolve));}
});
