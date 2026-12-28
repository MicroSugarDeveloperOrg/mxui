import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve,sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'playwright');}catch{}

// Retained CacheMode layers on the GPU renderers: recorded once, replayed (without painting) under a moved transform with
// the right orientation; epoch and device-scale changes miss (scale changes record again, sharp); release frees the layer.
for(const backend of ['Mxui.Wasm.Render.WebGL2/gpu2d.js','Mxui.Wasm.Render.Skia/skia-gpu.js'])
test('Cached layers '+backend,{skip:!playwright,timeout:90000},async()=>{
 const bridges=fileURLToPath(new URL('../../Bridges/',import.meta.url));
 const server=createServer(async(req,res)=>{
  try{
   const path=new URL(req.url,'http://localhost').pathname;
   if(path==='/'){res.end('<!doctype html><body>');return;}
   const [bridge,...parts]=path.slice(1).split('/');
   if(!['Mxui.Wasm.Render','Mxui.Wasm.Render.Skia','Mxui.Wasm.Render.WebGL2'].includes(bridge))throw new Error();
   const root=resolve(bridges,bridge,'wwwroot'),file=resolve(root,...parts);
   if(!file.startsWith(root+sep))throw new Error();
   res.setHeader('Content-Type',file.endsWith('.wasm')?'application/wasm':'text/javascript');res.end(await readFile(file));
  }catch{res.statusCode=404;res.end();}
 });
 await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));let browser;
 try{
  browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH||undefined});
  const page=await browser.newPage();const errors=[];page.on('pageerror',e=>errors.push(String(e)));
  await page.goto(`http://127.0.0.1:${server.address().port}/`);
  const result=await page.evaluate(async backend=>{
   const api=await import('/'+backend);if(api.initialize)await api.initialize();
   const canvas=document.createElement('canvas');canvas.width=300;canvas.height=100;document.body.append(canvas);
   const textures=()=>api.getDiagnostics().activeTextures;
   let painted=0;
   const frame=(scale,x,epoch)=>{
    const s=api.begin(canvas,scale,scale,300/scale,100/scale,[]);let reason;
    try{
     api.save(s);api.transform(s,1,0,0,1,x,10);
     reason=api.tryDrawCachedLayerWithReason(s,7,epoch,0);
     if(reason!==0){
      api.pushCachedLayer(s,7,epoch,0,0,0,40,30,1e9);
      // Nested state and clip inside the recording; top half red, bottom half blue.
      api.save(s);api.clip(s,0,0,40,30);api.fillRectangle(s,0,0,40,15,'#ff0000ff');api.restore(s);
      api.fillRectangle(s,0,15,40,15,'#0000ffff');painted++;
      api.popCachedLayer(s,true);
     }
     api.restore(s);
    }finally{api.end(s);}
    const out=document.createElement('canvas');out.width=300;out.height=100;const ctx=out.getContext('2d');ctx.drawImage(canvas,0,0);
    const pix=(px,py)=>Array.from(ctx.getImageData(px,py,1,1).data);
    return {reason,pix};
   };
   api.end(api.begin(canvas,1,1,300,100,[])); // Device resources (for example the white texture) exist after the first frame.
   const baseline=textures();
   const first=frame(1,10,1);
   const recorded={top:first.pix(30,15),bottom:first.pix(30,32)};
   const second=frame(1,100,1);
   const moved={reason:second.reason,top:second.pix(120,15),bottom:second.pix(120,32),old:second.pix(30,15),edge:second.pix(141,25)};
   const stale=frame(1,100,2).reason;
   const rescaled=frame(2,10,2);
   const scaled={reason:rescaled.reason,top:rescaled.pix(2*30,2*15),bottom:rescaled.pix(2*30,2*32)};
   const replayedAtScale=frame(2,10,2).reason;
   const retained=api.getCachedLayerCount();
   api.releaseCachedLayer(7);
   return {recorded,moved,stale,scaled,replayedAtScale,painted,retained,released:api.getCachedLayerCount(),leak:textures()-baseline};
  },backend);
  assert.deepEqual(errors,[]);
  const red=p=>p[0]>220&&p[1]<40&&p[2]<40&&p[3]>220,blue=p=>p[2]>220&&p[0]<40&&p[1]<40&&p[3]>220;
  assert.ok(red(result.recorded.top)&&blue(result.recorded.bottom),`Recorded frame draws the layer: ${JSON.stringify(result.recorded)}`);
  assert.equal(result.moved.reason,0,'The second frame replays.');
  assert.ok(red(result.moved.top)&&blue(result.moved.bottom),`Replayed upright at the new position: ${JSON.stringify(result.moved)}`);
  assert.ok(result.moved.old[3]<20&&result.moved.edge[3]<20,`Nothing outside the replayed layer: ${JSON.stringify(result.moved)}`);
  assert.equal(result.stale,2,'A new content epoch misses.');
  assert.equal(result.scaled.reason,4,'A device-scale change misses as raster scale.');
  assert.ok(red(result.scaled.top)&&blue(result.scaled.bottom),`Recorded again at scale 2: ${JSON.stringify(result.scaled)}`);
  assert.equal(result.replayedAtScale,0,'The re-recorded layer replays at its scale.');
  assert.equal(result.painted,3,'Only recording frames paint the subtree.');
  assert.equal(result.retained,1);assert.equal(result.released,0);
  assert.equal(result.leak,0,'Releasing the layer returns its texture.');
 }finally{await browser?.close();server.close();}
});
