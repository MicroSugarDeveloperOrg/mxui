import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve,sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'playwright');}catch{}


for(const backend of ['Mxui.Wasm.Render.WebGL2/gpu2d.js','Mxui.Wasm.Render.Skia/skia-gpu.js'])test('Worker snapshot mesh import '+backend,{skip:!playwright,timeout:90000},async()=>{
 const bridges=fileURLToPath(new URL('../../Bridges/',import.meta.url));const server=createServer(async(req,res)=>{try{const url=new URL(req.url,'http://localhost').pathname;if(url==='/'){res.end('<body>');return;}const [bridge,...parts]=url.slice(1).split('/');if(!['Mxui.Wasm.Render','Mxui.Wasm.Render.WebGL2','Mxui.Wasm.Render.Skia'].includes(bridge))throw Error();const root=resolve(bridges,bridge,'wwwroot'),p=resolve(root,...parts);if(!p.startsWith(root+sep))throw Error();res.setHeader('Content-Type',p.endsWith('.wasm')?'application/wasm':'text/javascript');res.end(await readFile(p));}catch{res.statusCode=404;res.end();}});await new Promise(r=>server.listen(0,'127.0.0.1',r));let browser;
 try{browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH||undefined});const page=await browser.newPage();await page.goto(`http://127.0.0.1:${server.address().port}/`);
 const result=await page.evaluate(async backend=>{const api=await import('/'+backend);if(api.initialize)await api.initialize();const canvas=document.createElement('canvas');canvas.width=128;canvas.height=128;document.body.append(canvas);const worker=api.createMeshWorker();const render=async(t,p,a)=>{const f=await api.recordMeshWorker(worker,t,p,a);try{api.importMeshWorkerFrame(worker,f,t);}finally{api.releaseMeshWorkerFrame(f);}};let s=api.begin(canvas,1,1,128,128,[]);const t=api.createMeshTarget(canvas,64,64);
 const v=[-.9,-.9,.5,0,0,1,1,1,1,1,0,0, .9,-.9,.5,0,0,1,1,1,1,1,1,0, 0,.9,.5,0,0,1,1,1,1,1,.5,1];const m=[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1],u=[...m,...m,1,1,1,1,0,0,1,1,1,0,0,0];const b={g:'1',x:'2',v,i:[0,1,2],u,w:1,h:1,t:btoa(String.fromCharCode(255,0,0,255))};await render(t,JSON.stringify([b]),true);
 api.fillRectangle(s,0,0,128,128,'#00ff00ff');api.save(s);api.clip(s,20,20,48,64);api.drawMesh(s,t,20,20,64,64);api.restore(s);api.fillRectangle(s,96,96,16,16,'#0000ffff');api.end(s);
 const out=document.createElement('canvas');out.width=128;out.height=128;const ctx=out.getContext('2d');ctx.drawImage(canvas,0,0);const pix=(x,y)=>Array.from(ctx.getImageData(x,y,1,1).data);const pixels=[pix(52,52),pix(76,52),pix(100,100),pix(32,70),pix(32,30)];api.disposeMeshTarget(t);
 const nu=[...u],fu=[...u];nu[14]=-.25;nu[32]=1;nu[33]=0;nu[34]=0;nu[35]=.5;nu[42]=1;fu[14]=.25;fu[32]=0;fu[33]=0;fu[34]=1;fu[35]=.5;fu[42]=1;
 s=api.begin(canvas,1,1,128,128,[]);const blendTarget=api.createMeshTarget(canvas,64,64);await render(blendTarget,JSON.stringify([{...b,x:'0',t:null,u:nu},{...b,x:'0',t:null,u:fu}]),true);api.fillRectangle(s,0,0,128,128,'#00ff00ff');api.drawMesh(s,blendTarget,20,20,64,64);api.end(s);ctx.clearRect(0,0,128,128);ctx.drawImage(canvas,0,0);const blended=pix(52,52);api.disposeMeshTarget(blendTarget);
 const scaled=[];for(const [size,dpi] of [[160,1.25],[128,2]]){canvas.width=size;canvas.height=size;canvas.style.display='none';canvas.style.display='';const logical=size/dpi;s=api.begin(canvas,dpi,dpi,logical,logical,[]);const target=api.createMeshTarget(canvas,64,64);await render(target,JSON.stringify([b]),true);api.fillRectangle(s,0,0,logical,logical,'#00ff00ff');api.drawMesh(s,target,0,0,logical,logical);api.end(s);ctx.clearRect(0,0,128,128);ctx.drawImage(canvas,0,0);scaled.push(pix(size/2,size/2));api.disposeMeshTarget(target);}
 s=api.begin(canvas,2,2,64,64,[]);const old=api.createMeshTarget(canvas,32,32);await render(old,JSON.stringify([b]),true);api.end(s);
 const gl=canvas.getContext('webgl2'),extension=gl.getExtension('WEBGL_lose_context');if(!extension)throw Error('Context loss test extension unavailable');
 const event=name=>new Promise((resolve,reject)=>{const timeout=setTimeout(()=>reject(Error('Missing '+name)),5000);canvas.addEventListener(name,()=>{clearTimeout(timeout);resolve();},{once:true});});
 const lost=event('webglcontextlost');extension.loseContext();await lost;await new Promise(resolve=>setTimeout(resolve,0));const restored=event('webglcontextrestored');extension.restoreContext();await restored;
 s=api.begin(canvas,2,2,64,64,[]);let rejected=false;try{api.drawMesh(s,old,0,0,64,64);}catch{rejected=true;}if(!rejected)throw Error('Old target survived context generation');api.disposeMeshTarget(old);
 const fresh=api.createMeshTarget(canvas,32,32);await render(fresh,JSON.stringify([b]),true);api.drawMesh(s,fresh,0,0,64,64);api.end(s);ctx.clearRect(0,0,128,128);ctx.drawImage(canvas,0,0);const recovery=pix(64,64);api.disposeMeshTarget(fresh);api.disposeCanvas(canvas);api.disposeMeshWorker(worker);await new Promise((resolve,reject)=>{const began=performance.now();const poll=()=>{if(api.getTransferDiagnostics().workers===0)return resolve();if(performance.now()-began>6000)return reject(Error('Worker shutdown timeout'));setTimeout(poll,10);};poll();});return {transfer:api.getTransferDiagnostics(),pixels,blended,scaled,recovery,d:api.getDiagnostics()};},backend);
 assert.ok(Math.abs(result.blended[0]-128)<=2&&Math.abs(result.blended[1]-64)<=2&&Math.abs(result.blended[2]-64)<=2&&result.blended[3]===255,JSON.stringify(result.blended));assert.deepEqual(result.pixels,[[255,0,0,255],[0,255,0,255],[0,0,255,255],[255,0,0,255],[0,255,0,255]]);assert.deepEqual(result.scaled,[[255,0,0,255],[255,0,0,255]]);assert.deepEqual(result.recovery,[255,0,0,255]);for(const k of ['workers','pending','bitmaps','bitmapBytes'])assert.equal(result.transfer[k],0,k);assert.ok(result.transfer.importedFrames>=6);assert.equal(result.d.activeDevices,0);assert.equal(result.d.activeTextures,0);
 }finally{await browser?.close();await new Promise(r=>server.close(r));}
});

