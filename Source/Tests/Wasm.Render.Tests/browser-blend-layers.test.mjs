import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve,sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'playwright');}catch{}

// Blend layers on the GPU renderers: a DestinationIn mask keeps half of a red square, layer opacity fades blue;
// CanvasKit also blends Multiply natively (WebGL2 reports separable modes unsupported on the C# side).
for(const backend of ['Mxui.Wasm.Render.WebGL2/gpu2d.js','Mxui.Wasm.Render.Skia/skia-gpu.js'])
test('Blend layers '+backend,{skip:!playwright,timeout:90000},async()=>{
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
   const s=api.begin(canvas,1,1,300,100,[]);
   api.fillRectangle(s,0,0,300,100,'#ffff00ff');
   api.pushBlendLayer(s,1,0,true,0,0,100,100,1e9);
   api.fillRectangle(s,0,0,100,100,'#ff0000ff');
   api.pushBlendLayer(s,1,5,true,0,0,100,100,1e9);api.fillRectangle(s,0,0,50,100,'#000000ff');api.popBlendLayer(s);
   api.popBlendLayer(s);
   api.pushBlendLayer(s,.5,0,true,100,0,100,100,1e9);api.fillRectangle(s,100,0,100,100,'#0000ffff');api.popBlendLayer(s);
   const skia=backend.includes('skia');
   if(skia){api.pushBlendLayer(s,1,22,true,200,0,100,100,1e9);api.fillRectangle(s,200,0,100,100,'#00ffffff');api.popBlendLayer(s);}
   api.end(s);
   const out=document.createElement('canvas');out.width=300;out.height=100;const ctx=out.getContext('2d');ctx.drawImage(canvas,0,0);
   const pix=(x,y)=>Array.from(ctx.getImageData(x,y,1,1).data);
   return {kept:pix(25,50),masked:pix(75,50),faded:pix(150,50),multiplied:skia?pix(250,50):null};
  },backend);
  assert.deepEqual(errors,[]);
  assert.ok(result.kept[0]>220&&result.kept[1]<40,`Mask keeps red: ${result.kept}`);
  assert.ok(result.masked[0]>220&&result.masked[1]>220&&result.masked[2]<40,`Masked-out half shows the yellow backdrop: ${result.masked}`);
  assert.ok(result.faded[2]>100&&result.faded[2]<160&&result.faded[0]>100,`Half-opacity blue over yellow: ${result.faded}`);
  if(result.multiplied)assert.ok(result.multiplied[0]<40&&result.multiplied[1]>220&&result.multiplied[2]<40,`Yellow x cyan = green: ${result.multiplied}`);
 }finally{await browser?.close();server.close();}
});
