import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve,sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'playwright');}catch{}
test('Worker owns real WebGL pixels, bounded recording, resize, loss/recovery and shutdown', {skip:!playwright,timeout:60000},async()=>{
 const bridges=fileURLToPath(new URL('../../Bridges/',import.meta.url));
 const server=createServer(async(req,res)=>{try{
  const url=new URL(req.url,'http://localhost').pathname;
  if(url==='/'){res.end('<body>');return;}
  if(url==='/test/worker-fixture.js'){res.setHeader('Content-Type','text/javascript');res.end(await readFile(new URL('./worker-webgl3d-fault-fixture.js',import.meta.url)));return;}
  const [bridge,...parts]=url.slice(1).split('/');if(!['Mxui.Wasm.Render','Mxui.Wasm.Render3D'].includes(bridge))throw Error();
  const root=resolve(bridges,bridge,'wwwroot'),path=resolve(root,...parts);if(!path.startsWith(root+sep))throw Error();
  res.setHeader('Content-Type','text/javascript');res.end(await readFile(path));
 }catch{res.statusCode=404;res.end();}});
 await new Promise(r=>server.listen(0,'127.0.0.1',r));let browser;
 try{
  browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH||undefined});
  const page=await browser.newPage(),errors=[];page.on('pageerror',e=>errors.push(String(e)));
  await page.goto(`http://127.0.0.1:${server.address().port}/`);
  const result=await page.evaluate(async()=>{
   const NativeWorker=Worker;globalThis.Worker=class extends NativeWorker{constructor(url,options){super(new URL('/test/worker-fixture.js',location.href),options);globalThis.testWorker??=this;}};
   const api=await import('/Mxui.Wasm.Render3D/webgl3d-worker-client.js');
   const dom=await import('/Mxui.Wasm.Render/render.js');
   const state=dom.create(()=>{},()=>{}),canvas=state.canvas;document.body.append(canvas);dom.setFrame(state,0,0,64,64);
   const d=api.createDevice(canvas),t=api.createTarget(d,64,64),p=api.createPipeline(d);
   let workerExclusive=false;try{canvas.getContext('webgl2');}catch(e){workerExclusive=e.name==='InvalidStateError';}
   const identity=[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1];
   const batch={v:[-.9,-.9,.5,0,0,1,1,1,1,1,0,0,.9,-.9,.5,0,0,1,1,1,1,1,1,0,0,.9,.5,0,0,1,1,1,1,1,.5,1],
    i:[0,1,2],u:[...identity,...identity,1,1,1,1,0,0,1,1,1,0,0,0],g:'1',x:'2',w:1,h:1,t:btoa(String.fromCharCode(255,0,0,255))};
   // Sampling is confined to the test. Production transfers neither pixels nor bitmaps.
   const copy=document.createElement('canvas');copy.width=copy.height=64;const ctx=copy.getContext('2d');
   const settle=()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)));
   const draw=async(target,batches)=>{const metrics=await api.drawMeshesAsync(p,target,JSON.stringify(batches),true);api.present(d,target,0,0,state.pixelWidth,state.pixelHeight);await api.flush(d);await settle();ctx.clearRect(0,0,64,64);ctx.drawImage(canvas,0,0,64,64);return{pixel:Array.from(ctx.getImageData(32,32,1,1).data),metrics};};
   const first=await draw(t,[batch]);let last;
   for(let i=0;i<12;i++){dom.setFrame(state,0,0,72+i*3,64+i*2);last=await draw(t,[batch]);}
   const empty=await draw(t,[]),restored=await draw(t,[batch]);
   const q1=api.drawMeshesAsync(p,t,JSON.stringify([batch]),true),q2=api.drawMeshesAsync(p,t,JSON.stringify([batch]),true);
   let busy=false;try{await api.drawMeshesAsync(p,t,'[]',true);}catch(e){busy=/capacity/.test(String(e));}
   await Promise.all([q1,q2]);
   const other=document.createElement('canvas');other.width=other.height=64;document.body.append(other);
   const foreign=api.createDevice(other);let foreignRejected=false;try{api.present(foreign,t,0,0,64,64);}catch(e){foreignRejected=/Foreign/.test(String(e));}
   api.disposeDevice(foreign);api.shutdown(other);
   api.disposeTarget(t);api.disposePipeline(p);api.disposeDevice(d);
   const d2=api.createDevice(canvas),t2=api.createTarget(d2,64,64),p2=api.createPipeline(d2);
   let staleRejected=false;try{api.present(d,t2,0,0,64,64);}catch{staleRejected=true;}
   await api.drawMeshesAsync(p2,t2,JSON.stringify([batch]),true);await api.flush(d2);
   window.workerApi=api;window.workerState=state;window.workerDevice=d2;window.workerTarget=t2;window.workerCanvas=canvas;
   // Real loss occurs in the worker's WebGL context, then crosses as DOM state events.
   testWorker.postMessage({type:'testLose'});
   return{first,last,empty,restored,busy,foreignRejected,staleRejected,workerExclusive};
  });
  assert.deepEqual(result.first.pixel,[255,0,0,255]);assert.deepEqual(result.last.pixel,result.first.pixel);
  assert.deepEqual(result.empty.pixel,[0,0,0,0]);assert.deepEqual(result.restored.pixel,result.first.pixel);
  for(const k of ['busy','foreignRejected','staleRejected','workerExclusive'])assert.equal(result[k],true,k);
  assert.equal(result.last.metrics.geometryUploads,1);assert.equal(result.last.metrics.textureUploads,1);
  await page.waitForFunction(()=>workerState.lost);
  await page.evaluate(()=>testWorker.postMessage({type:'testRestore'}));await page.waitForFunction(()=>!workerState.lost);
  const native=await page.evaluate(async()=>{
   const api=workerApi;api.disposeTarget(workerTarget);api.disposeDevice(workerDevice);const d=api.createDevice(workerCanvas),t=api.createTarget(d,32,32),p=api.createPipeline(d);
   await api.drawMeshesAsync(p,t,'[]',true);api.present(d,t,0,0,32,32);const native=await api.flush(d);
   api.disposeTarget(t);api.disposePipeline(p);api.disposeDevice(d);api.shutdown(workerCanvas);
   const dom=await import('/Mxui.Wasm.Render/render.js');dom.dispose(workerState);return native;
  });
  assert.equal(native.devices,1);assert.equal(native.targets,1);assert.equal(native.pipelines,1);
  await page.waitForFunction(()=>workerApi.getDiagnostics().workers===0);
  const final=await page.evaluate(()=>workerApi.getDiagnostics());
  for(const k of ['workers','devices','targets','pipelines','allocatedBytes','pendingDraws'])assert.equal(final[k],0,k);
  assert.deepEqual(errors,[]);
 }finally{await browser?.close();await new Promise(r=>server.close(r));}
});
