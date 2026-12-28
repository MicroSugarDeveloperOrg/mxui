import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
let playwright;
try { playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

for (const mode of ['webgl2','skia-gpu']) test('Managed copied Worker 3D / '+mode,
 {skip:!process.env.MXUI_NATIVE3D_SAMPLE_URL,timeout:90000},async()=>{
 assert.ok(playwright,'Configure Playwright before running a configured sample');
 const browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
 try {
  const page=await browser.newPage({viewport:{width:1000,height:850},deviceScaleFactor:1.25}),errors=[];
  page.on('pageerror',e=>errors.push(String(e)));
  await page.route('**/triangle-worker.js',async route=>{
   const response=await route.fetch();
   await route.fulfill({response,body:(await response.text())+`
    { const original=self.onmessage;let held=false;const messages=[];
      self.onmessage=e=>{
       if(e.data.type==='testHold'){held=true;return;}
       if(e.data.type==='testRelease'){held=false;for(const m of messages.splice(0))original(m);return;}
       if(held&&e.data.type==='render'){messages.push(e);return;}
       original(e);
      };
    }`});
  });
  await page.addInitScript(()=>{const Native=Worker;globalThis.Worker=class extends Native{
   constructor(url,options){super(url,options);if(String(url).includes('triangle-worker.js'))globalThis.testWorker=this;}
  };});
  const url=new URL(process.env.MXUI_NATIVE3D_SAMPLE_URL);
  url.searchParams.set('mxuiDrawing',mode);url.searchParams.set('background3d','worker');
  await page.goto(url.href);
  await page.evaluate(async mode=>{
   window.gpu=await import(mode==='webgl2'?'/Mxui.Wasm.Render.WebGL2/gpu2d.js':'/Mxui.Wasm.Render.Skia/skia-gpu.js');
   window.domHost=await import('/Mxui.Wasm.Render/render.js');
  },mode);
  const active=()=>page.waitForFunction(()=>{const d=gpu.getTransferDiagnostics();return d.workers===1&&d.pending===0&&d.bitmaps===0&&d.importedFrames>0;});
  const count=()=>page.evaluate(()=>gpu.getTransferDiagnostics().importedFrames);
  const changed=before=>page.waitForFunction(n=>gpu.getTransferDiagnostics().importedFrames>n,before);
  const check=async()=>{assert.deepEqual(errors,[]);assert.ok(!(await page.locator('body').innerText()).includes('GPU error:'));};
  await active();const initial=await page.locator('canvas').screenshot();
  for(const name of ['轨道相机 / 转动视角','正交 / 透视','纹理网格 / 两个模型 / 方向光','透明材质 / alpha 孔洞拾取']) {
   const before=await count();await page.getByRole('button',{name,exact:true}).click();await changed(before);await active();await check();
  }
  assert.ok(!initial.equals(await page.locator('canvas').screenshot()),'Mesh edits must affect pixels');
  // UI loop must keep resizing while both immutable recordings are held in the worker.
  await page.evaluate(()=>testWorker.postMessage({type:'testHold'}));
  await page.getByRole('button',{name:'轨道相机 / 转动视角',exact:true}).evaluate(b=>b.click());
  await page.waitForFunction(()=>gpu.getTransferDiagnostics().pending===1);
  await page.locator('canvas').evaluate(c=>c.style.width='501px');
  await page.waitForFunction(()=>gpu.getTransferDiagnostics().pending===2);
  for(let i=0;i<5;i++) {
   await page.locator('canvas').evaluate((c,i)=>{c.style.width=(502+i)+'px';c.style.height=(241+i)+'px';},i);
   await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
   const d=await page.evaluate(()=>gpu.getTransferDiagnostics());assert.equal(d.workers,1);assert.equal(d.pending,2);await check();
  }
  const before=await count();await page.evaluate(()=>testWorker.postMessage({type:'testRelease'}));await changed(before);await active();await check();
  await page.locator('canvas').evaluate(c=>c.style.visibility='hidden');
  await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
  const hidden=await count();await new Promise(r=>setTimeout(r,100));assert.equal(await count(),hidden);
  await page.locator('canvas').evaluate(c=>c.style.visibility='');await active();await check();
  for(let i=0;i<2;i++) {
   await page.getByRole('button',{name:'脱离 / 重新挂载',exact:true}).click();
   await page.waitForFunction(()=>gpu.getTransferDiagnostics().workers===0);
   assert.equal(await page.locator('canvas').count(),0);
   await page.getByRole('button',{name:'脱离 / 重新挂载',exact:true}).click();await active();await check();
  }
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:false})));
  await page.waitForFunction(()=>gpu.getTransferDiagnostics().workers===0&&domHost.getDiagnostics().activeHosts===0);
  const final=await page.evaluate(()=>gpu.getTransferDiagnostics());
  for(const k of ['workers','pending','bitmaps','bitmapBytes'])assert.equal(final[k],0,k);
  assert.deepEqual(errors,[]);
 } finally {await browser.close();}
});

for (const mode of ['webgl2','skia-gpu']) test('Managed foreground triangles stay independent / '+mode,
 {skip:!process.env.MXUI_NATIVE3D_SAMPLE_URL,timeout:90000},async()=>{
 assert.ok(playwright,'Configure Playwright before running a configured sample');
 const browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
 try {
  const page=await browser.newPage({viewport:{width:1000,height:850}}),errors=[];
  page.on('pageerror',e=>errors.push(String(e)));
  const url=new URL(process.env.MXUI_NATIVE3D_SAMPLE_URL);
  url.searchParams.set('mxuiDrawing',mode);url.searchParams.delete('background3d');
  await page.goto(url.href);
  await page.evaluate(async mode=>{window.gpu=await import(mode==='webgl2'?'/Mxui.Wasm.Render.WebGL2/gpu2d.js':'/Mxui.Wasm.Render.Skia/skia-gpu.js');},mode);
  await page.waitForFunction(()=>{const c=document.querySelector('canvas');return c&&gpu.getMeshDiagnostics(c).geometryUploads>0;});
  const initial=await page.locator('canvas').screenshot();
  await page.getByRole('button',{name:'轨道相机 / 转动视角',exact:true}).click();
  await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
  assert.ok(!initial.equals(await page.locator('canvas').screenshot()));
  assert.ok(!(await page.locator('body').innerText()).includes('GPU error:'));
  assert.equal(await page.evaluate(()=>gpu.getTransferDiagnostics().workers),0,'Foreground never creates a Worker');
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:false})));
  await page.waitForFunction(()=>gpu.getDiagnostics().activeDevices===0);
  assert.deepEqual(errors,[]);
 } finally {await browser.close();}
});
