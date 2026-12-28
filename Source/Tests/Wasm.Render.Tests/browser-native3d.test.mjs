import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve, sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

test('Native WebGL3D renders nullable texture packets, clears and releases targets',
    {skip: !playwright, timeout: 60000}, async () => {
    const bridges = fileURLToPath(new URL('../../Bridges/', import.meta.url));
    const server = createServer(async (req, res) => {
        try {
            const url = new URL(req.url, 'http://localhost').pathname;
            if (url === '/') { res.end('<body>'); return; }
            const [bridge, ...parts] = url.slice(1).split('/');
            if (!['Mxui.Wasm.Render', 'Mxui.Wasm.Render3D'].includes(bridge)) throw Error();
            const root = resolve(bridges, bridge, 'wwwroot'), path = resolve(root, ...parts);
            if (!path.startsWith(root + sep)) throw Error();
            res.setHeader('Content-Type', 'text/javascript');
            res.end(await readFile(path));
        } catch { res.statusCode = 404; res.end(); }
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    let browser;
    try {
        browser = await playwright.chromium.launch({headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined});
        const page = await browser.newPage();
        await page.goto(`http://127.0.0.1:${server.address().port}/`);
        const result = await page.evaluate(async () => {
            const api = await import('/Mxui.Wasm.Render3D/webgl3d.js');
            const canvas = document.createElement('canvas');
            canvas.width = canvas.height = 64;
            document.body.append(canvas);
            const device = api.createDevice(canvas), target = api.createTarget(device, 64, 64), pipeline = api.createPipeline(device);
            const identity = [1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1];
            const batch = {
                v: [-.9,-.9,.5, 0,0,1, 1,1,1,1, 0,0,
                     .9,-.9,.5, 0,0,1, 1,1,1,1, 1,0,
                     0,.9,.5, 0,0,1, 1,1,1,1, .5,1],
                i: [0,1,2], u: [...identity, ...identity, 1,1,1,1, 0,0,1,1, 1,0,0,0],
                w: 1, h: 1, t: null // Exact shape emitted by GpuTrianglePacket for the default cube.
            };
            const copy = document.createElement('canvas');
            copy.width = copy.height = 64;
            const ctx = copy.getContext('2d'); // Readback is confined to the test.
            const sample = (packet, x = 32, y = 32) => {
                api.drawMeshes(pipeline, target, JSON.stringify(packet), true);
                api.present(device, target, 0, 0, canvas.width, canvas.height);
                ctx.clearRect(0, 0, 64, 64);
                ctx.drawImage(canvas, 0, 0, 64, 64);
                return Array.from(ctx.getImageData(x, y, 1, 1).data);
            };
            try {
                const plain = sample([batch]), corner = sample([batch], 0, 0);
                const textured = sample([{...batch, t: btoa(String.fromCharCode(255,0,0,255))}]);
                const empty = sample([]), restored = sample([batch]);
                canvas.width = canvas.height = 128;
                const resized = sample([batch]);
                let malformedRejected = false;
                try { sample([{...batch, w: 2}]); } catch (e) { malformedRejected = e instanceof RangeError; }
                const nearU=[...batch.u],farU=[...batch.u];
                nearU[14]=-.25;nearU[32]=1;nearU[33]=0;nearU[34]=0;nearU[35]=.5;nearU[42]=1;
                farU[14]=.25;farU[32]=0;farU[33]=0;farU[34]=1;farU[35]=.5;farU[42]=1;
                const blended=sample([{...batch,u:nearU},{...batch,u:farU}]);
                const baseline = api.getMeshDiagnostics(pipeline);
                const resident = {...batch,g:'100',x:'101',t:btoa(String.fromCharCode(255,0,0,255))};
                sample([resident]);
                for(let i=0;i<8;i++){
                    const u=[...resident.u];u[12]=i*.005;sample([{...resident,u}]);
                }
                const warm = api.getMeshDiagnostics(pipeline);
                const green = {...resident,x:'102',t:btoa(String.fromCharCode(0,255,0,255))};
                const greenPixel = sample([green]);const imageChanged=api.getMeshDiagnostics(pipeline);
                const edited = {...green,g:'103',v:green.v.map((x,i)=>i%12===0?x+3:x)};
                const removedPixel = sample([edited]);const geometryChanged=api.getMeshDiagnostics(pipeline);
                let identityRejected=false,sceneIdentityRejected=false;
                try{sample([{...resident,v:edited.v}]);}catch(e){identityRejected=e instanceof RangeError;}
                try{sample([{...resident,g:'999'}, {...edited,g:'999'}]);}catch(e){sceneIdentityRejected=e instanceof RangeError;}
                // Trigger the independent 1024-entry limit and then reload an evicted mesh.
                for(let i=0;i<1030;i++)sample([{...resident,g:String(1000+i)}]);
                const bounded=api.getMeshDiagnostics(pipeline);const reloaded=sample([resident]);
                return {plain, corner, textured, empty, restored, resized, malformedRejected,
                    blended,baseline,warm,greenPixel,imageChanged,removedPixel,geometryChanged,identityRejected,sceneIdentityRejected,bounded,reloaded};
            } finally {
                api.disposeTarget(target); api.disposePipeline(pipeline); api.disposeDevice(device);
                window.native3DDiagnostics = api.getDiagnostics();
            }
        });
        assert.deepEqual(result.plain, [255,255,255,255]);
        assert.deepEqual(result.corner, [0,0,0,0]);
        assert.deepEqual(result.textured, [255,0,0,255]);
        assert.deepEqual(result.empty, [0,0,0,0]);
        assert.deepEqual(result.restored, result.plain);
        assert.deepEqual(result.resized, result.plain);
        assert.equal(result.malformedRejected, true);
        assert.ok(Math.abs(result.blended[0]-170)<=2&&result.blended[1]===0&&Math.abs(result.blended[2]-85)<=2&&Math.abs(result.blended[3]-191)<=1,JSON.stringify(result.blended));
        assert.equal(result.warm.geometryUploads,result.baseline.geometryUploads+1);
        assert.equal(result.warm.textureUploads,result.baseline.textureUploads+1);
        assert.ok(result.warm.cacheHits>=16);assert.equal(result.warm.lastUploadMs,0);
        assert.equal(result.imageChanged.geometryUploads,result.warm.geometryUploads);
        assert.equal(result.imageChanged.textureUploads,result.warm.textureUploads+1);
        assert.deepEqual(result.greenPixel,[0,255,0,255]);assert.deepEqual(result.removedPixel,[0,0,0,0]);
        assert.equal(result.geometryChanged.geometryUploads,result.warm.geometryUploads+1);
        assert.equal(result.geometryChanged.textureUploads,result.imageChanged.textureUploads);
        assert.equal(result.identityRejected,true);assert.equal(result.sceneIdentityRejected,true);
        assert.ok(result.bounded.evictions>0);assert.ok(result.bounded.residentResources<=1026);
        assert.ok(result.bounded.residentBytes<=64*1024*1024);assert.deepEqual(result.reloaded,[255,0,0,255]);
        const diagnostics = await page.evaluate(() => window.native3DDiagnostics);
        for (const key of ['devices', 'targets', 'pipelines', 'allocatedBytes']) assert.equal(diagnostics[key], 0);
    } finally {
        await browser?.close();
        await new Promise(resolve => server.close(resolve));
    }
});
