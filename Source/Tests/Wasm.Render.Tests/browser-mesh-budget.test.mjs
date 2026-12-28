import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve,sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright');}catch{}
for(const backend of ['Mxui.Wasm.Render.WebGL2/gpu2d.js','Mxui.Wasm.Render.Skia/skia-gpu.js'])
test('Triangle pool and subsequent 2D uploads share bounded admission / '+backend,{skip:!playwright,timeout:90000},async()=>{
 const bridges=fileURLToPath(new URL('../../Bridges/',import.meta.url));
 const server=createServer(async(req,res)=>{
  try{
   const url=new URL(req.url,'http://localhost').pathname;if(url==='/'){res.end('<body>');return;}
   const [bridge,...parts]=url.slice(1).split('/');
   if(!['Mxui.Wasm.Render','Mxui.Wasm.Render.WebGL2','Mxui.Wasm.Render.Skia'].includes(bridge))throw Error();
   const root=resolve(bridges,bridge,'wwwroot'),p=resolve(root,...parts);if(!p.startsWith(root+sep))throw Error();
   res.setHeader('Content-Type',p.endsWith('.wasm')?'application/wasm':'text/javascript');res.end(await readFile(p));
  }catch{res.statusCode=404;res.end();}
 });
 await new Promise(r=>server.listen(0,'127.0.0.1',r));let browser;
 try{
  browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
  const page=await browser.newPage();await page.goto(`http://127.0.0.1:${server.address().port}/`);
  const result=await page.evaluate(async backend=>{
   const api=await import('/'+backend);if(api.initialize)await api.initialize();
   const canvas=document.createElement('canvas');canvas.width=128;canvas.height=128;document.body.append(canvas);
   let s=api.begin(canvas,1,1,128,128,[]);
   const large=api.createMeshTarget(canvas,2000,2000);let poolRejected=false;
   try{api.createMeshTarget(canvas,2000,2000);}catch(e){poolRejected=/budget/.test(String(e));}
   api.disposeMeshTarget(large);
   const a=api.createMeshTarget(canvas,1773,1773),b=api.createMeshTarget(canvas,1773,1773);
   const pooled=api.getDiagnostics();let imageRejected=false;
   const image=api.createImageToken(),pixels=new Uint8Array(2300*2300*4);
   try{api.drawImage(s,image,pixels,2300,2300,0,0,2300,2300,0,0,128,128,true);}catch(e){imageRejected=/budget/.test(String(e));}
   const rejected=api.getDiagnostics();api.disposeMeshTarget(a);api.disposeMeshTarget(b);
   // A rejected allocation cannot poison the existing frame or future frames.
   api.fillRectangle(s,0,0,128,128,'#00ff00ff');api.end(s);
   s=api.begin(canvas,1,1,128,128,[]);
   api.drawImage(s,api.createImageToken(),new Uint8Array([255,0,0,255]),1,1,0,0,1,1,0,0,128,128,false);api.end(s);
   const read=document.createElement('canvas');read.width=128;read.height=128;
   const ctx=read.getContext('2d');ctx.drawImage(canvas,0,0);const pixel=Array.from(ctx.getImageData(64,64,1,1).data);
   api.disposeCanvas(canvas);return {poolRejected,imageRejected,pooled,rejected,pixel,final:api.getDiagnostics()};
  },backend);
  assert.ok(result.poolRejected);assert.ok(result.imageRejected);
  assert.equal(result.pooled.activeMeshTargets,2);assert.ok(result.pooled.meshTargetBytes<=48*1024*1024);
  assert.equal(result.rejected.textureBytes,result.pooled.textureBytes,'Rejected upload must not retain storage');
  assert.deepEqual(result.pixel,[255,0,0,255]);
  for(const key of ['activeDevices','activeTextures','textureBytes','activeMeshTargets','meshTargetBytes'])assert.equal(result.final[key],0,key);
 }finally{await browser?.close();await new Promise(r=>server.close(r));}
});
