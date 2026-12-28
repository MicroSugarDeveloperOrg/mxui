import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve,sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'playwright');}catch{}

test('CanvasKit GPU bounded filters preserve pixels clips transforms and resource recovery',
 {skip:!playwright,timeout:90000},async()=>{
 const bridges=fileURLToPath(new URL('../../Bridges/',import.meta.url));
 const server=createServer(async(req,res)=>{
  try{
   const path=new URL(req.url,'http://localhost').pathname;
   if(path==='/'){res.end('<!doctype html><body>');return;}
   const [bridge,...parts]=path.slice(1).split('/');
   if(!['Mxui.Wasm.Render','Mxui.Wasm.Render.Skia'].includes(bridge))throw new Error();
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
  const result=await page.evaluate(async()=>{
   const api=await import('/Mxui.Wasm.Render.Skia/skia-gpu.js');await api.initialize();
   const canvas=document.createElement('canvas');canvas.width=3840;canvas.height=2160;document.body.append(canvas);
   const capture=document.createElement('canvas');capture.width=256;capture.height=256;const read=capture.getContext('2d');
   const pixel=(x,y)=>Array.from(read.getImageData(x,y,1,1).data);
   function frame(paint){const s=api.begin(canvas,1,1,3840,2160,[]);paint(s);api.end(s);read.clearRect(0,0,256,256);read.drawImage(canvas,0,0);}
   frame(s=>{
    api.clip(s,0,0,3840,2160);
    api.pushGpuRasterEffect(s,0,2,0,0,'#00000000',true,40,40,30,30,14112);
    api.fillRectangle(s,40,40,30,30,'#ff0000ff');api.popRasterEffect(s);
    api.pushGpuRasterEffect(s,1,0,12,0,'#0000ffff',true,-10,90,8,15,2400);
    api.fillRectangle(s,-10,90,8,15,'#ff0000ff');api.popRasterEffect(s);
   });
   const first={center:pixel(55,55),spread:pixel(38,55),shadow:pixel(5,97),outside:pixel(15,55)};
   frame(s=>{
    const data=[0,4,0,0,0,0,0,1,3840,0,0,0,0,0,1,3840,2160,0,0,0,0,1,4,2160,0,0,0,0,3,0,0,0,0,0,0];
    api.clipPath(s,data,false);
    api.pushGpuRasterEffect(s,1,0,12,0,'#0000ffff',true,-10,90,8,15,2400);
    api.fillRectangle(s,-10,90,8,15,'#ff0000ff');api.popRasterEffect(s);
   });const sourceClip= pixel(5,97);
   frame(s=>{
    api.save(s);api.transform(s,2,0,0,3,100,100);
    let rejected=false;try{api.pushGpuRasterEffect(s,0,2,0,0,'#00000000',true,0,0,10,10,29567);}catch{rejected=true;}
    if(!rejected)throw new Error('Transformed budget must include physical padding.');
    api.pushGpuRasterEffect(s,0,2,0,0,'#00000000',true,0,0,10,10,29568);
    api.fillRectangle(s,0,0,10,10,'#00ff00ff');api.popRasterEffect(s);api.restore(s);
   });const transformed={center:pixel(110,115),spread:pixel(98,115)};
   frame(s=>{
    api.clip(s,0,0,128,128);api.pushOpacity(s,.5);
    api.pushGpuRasterEffect(s,0,1,0,0,'#00000000',true,30,30,40,20,9568);
    api.pushGpuRasterEffect(s,1,0,20,0,'#0000ffff',true,30,30,20,20,6400);
    api.fillRectangle(s,30,30,20,20,'#ff0000ff');api.popRasterEffect(s);api.popRasterEffect(s);api.popOpacity(s);
   });const nested={center:pixel(40,40),shadow:pixel(60,40)};
   // Failed/unbalanced frame closes ownership and does not poison the next page.
   let s=api.begin(canvas,1,1,3840,2160,[]);api.pushGpuRasterEffect(s,0,1,0,0,'#00000000',true,0,0,20,20,5408);
   let unbalanced=false;try{api.end(s);}catch{unbalanced=true;}if(!unbalanced)throw new Error('Expected unbalanced rejection.');
   frame(s=>api.fillRectangle(s,20,20,10,10,'#00ff00ff'));const recovered=pixel(25,25);
   api.disposeCanvas(canvas);canvas.remove();const diagnostics=api.getDiagnostics();
   return {first,sourceClip,transformed,nested,recovered,diagnostics};
  });
  assert.deepEqual(errors,[]);assert.deepEqual(result.first.center,[255,0,0,255]);
  assert.ok(result.first.spread[3]>20);assert.deepEqual(result.first.shadow,[0,0,255,255]);
  assert.equal(result.first.outside[3],0);assert.equal(result.sourceClip[3],0);
  assert.ok(result.transformed.center[1]>245&&result.transformed.center[3]>150);assert.ok(result.transformed.spread[3]>10);
  assert.ok(result.nested.center[0]>245&&Math.abs(result.nested.center[3]-128)<=2);
  assert.ok(result.nested.shadow[2]>245&&Math.abs(result.nested.shadow[3]-128)<=2);
  assert.deepEqual(result.recovered,[0,255,0,255]);assert.equal(result.diagnostics.activeDevices,0);assert.equal(result.diagnostics.activeSessions,0);
  assert.equal(result.diagnostics.activeTextures,0);assert.equal(result.diagnostics.textureBytes,0);
 }finally{await browser?.close();await new Promise(resolve=>server.close(resolve));}
});
