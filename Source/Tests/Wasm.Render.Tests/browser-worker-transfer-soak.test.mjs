import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
let playwright;
try { playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

// Fixed-duration lifecycle stress, not a scrolling or GPU throughput benchmark.
const seconds=Number(process.env.MXUI_WORKER_SOAK_SECONDS || 120);
assert.ok(Number.isFinite(seconds)&&seconds>=30&&seconds<=3600,'Soak duration must be 30..3600 seconds');
for(const mode of ['webgl2','skia-gpu']) test('Managed copied Worker lifecycle soak / '+mode,
 {skip:!process.env.MXUI_NATIVE3D_SAMPLE_URL,timeout:(seconds+90)*1000},async()=>{
 assert.ok(playwright,'Configure Playwright for the managed sample');
 const browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
 try {
  const page=await browser.newPage({viewport:{width:1000,height:850},deviceScaleFactor:1.5}),errors=[];
  page.on('pageerror',e=>errors.push(String(e.stack || e)));
  await page.route('**/triangle-worker.js',async route=>{
   const response=await route.fetch();
   await route.fulfill({response,body:(await response.text())+`
    {const original=self.onmessage;let held=false,ignoreShutdown=false;const messages=[];
     self.onmessage=e=>{
      if(e.data.type==='testHold'){held=true;return;}
      if(e.data.type==='testRelease'){held=false;for(const m of messages.splice(0))original(m);return;}
      if(e.data.type==='testLose'){gl.getExtension('WEBGL_lose_context').loseContext();return;}
      if(e.data.type==='testCrash'){throw Error('Deliberate soak Worker crash');}
      if(e.data.type==='testIgnoreShutdown'){ignoreShutdown=true;return;}
      if(ignoreShutdown&&e.data.type==='shutdown')return;
      if(held&&e.data.type==='render'){messages.push(e);return;}
      original(e);
     };
    }`});
  });
  await page.addInitScript(()=>{
   globalThis.testUnhandled=[];window.addEventListener('unhandledrejection',e=>testUnhandled.push(String(e.reason?.stack || e.reason)));
   const Native=Worker;globalThis.Worker=class extends Native{
   constructor(url,options){super(url,options);if(String(url).includes('triangle-worker.js'))globalThis.testWorker=this;}
  };});
  const url=new URL(process.env.MXUI_NATIVE3D_SAMPLE_URL);
  url.searchParams.set('mxuiDrawing',mode);url.searchParams.set('background3d','worker');
  await page.goto(url.href);
  await page.evaluate(async mode=>{
   window.gpu=await import(mode==='webgl2'?'/Mxui.Wasm.Render.WebGL2/gpu2d.js':'/Mxui.Wasm.Render.Skia/skia-gpu.js');
   window.domHost=await import('/Mxui.Wasm.Render/render.js');
  },mode);
  const metrics=()=>page.evaluate(()=>gpu.getTransferDiagnostics());
  const idle=()=>page.waitForFunction(()=>{const d=gpu.getTransferDiagnostics();return d.workers===1&&d.pending===0&&d.bitmaps===0&&d.importedFrames>0;});
  const retired=()=>page.waitForFunction(()=>gpu.getTransferDiagnostics().workers===0);
  const click=name=>page.getByRole('button',{name,exact:true}).click();
  const changed=n=>page.waitForFunction(n=>gpu.getTransferDiagnostics().importedFrames>n,n);
  const checked=async()=>{
   await idle();assert.deepEqual(await page.evaluate(()=>testUnhandled),[]);assert.deepEqual(errors,[]);
   const feedback=await page.locator('body').innerText();assert.ok(!feedback.includes('GPU error:'),feedback);
   const d=await metrics(),ui=await page.evaluate(()=>gpu.getDiagnostics());
   assert.equal(d.bitmapBytes,0);assert.equal(ui.activeDevices,1);assert.equal(ui.activeSessions,0);
   assert.ok(ui.textureBytes>=0&&ui.textureBytes<=64*1024*1024,'UI texture admission budget');
   assert.equal(ui.activeMeshTargets,2);assert.ok(ui.meshTargetBytes<=48*1024*1024,'Triangle output headroom');
   assert.ok(ui.textureBytes+ui.meshTargetBytes<=64*1024*1024,'Combined host admission budget');
   assert.ok(d.discardedFrames>=0&&d.failures>=0);
  };
  const empty=async(terminal=false)=>{
   await retired();await page.waitForFunction(()=>document.querySelectorAll('canvas').length===0);
   if(terminal)await page.waitForFunction(()=>gpu.getDiagnostics().activeDevices===0);
   const d=await metrics(),ui=await page.evaluate(()=>gpu.getDiagnostics());
   for(const key of ['workers','pending','bitmaps','bitmapBytes'])assert.equal(d[key],0,key);
   if(terminal){
    for(const key of ['activeDevices','activeSessions','activeTextures','textureBytes','activeTextLayouts','activeMeshTargets','meshTargetBytes'])assert.equal(ui[key],0,key);
   }else{
    // Detach retains the remountable UI host/context; terminal Dispose releases it.
    assert.equal(ui.activeDevices,1);assert.equal(ui.activeSessions,0);
    assert.ok(ui.textureBytes>=0&&ui.textureBytes<=64*1024*1024);
   }
   assert.equal(await page.locator('canvas').count(),0);
  };
  await checked();const began=Date.now();let cycles=0,recoveries=0,remounts=0,blocked=0;
  const peak={workers:0,pending:0,bitmaps:0,bitmapBytes:0,textureBytes:0,meshTargetBytes:0};
  while(Date.now()-began<seconds*1000 || cycles<60){
   const frameStyle=await page.locator('canvas').evaluate(c=>({width:c.style.width,height:c.style.height}));
   const before=(await metrics()).importedFrames;
   await click(cycles%2?'正交 / 透视':'轨道相机 / 转动视角');await changed(before);await idle();
   // Keep the UI owner responsive while its two recording slots are occupied.
   if(cycles%8===0){
    blocked++;await page.evaluate(()=>testWorker.postMessage({type:'testHold'}));
    await page.getByRole('button',{name:'轨道相机 / 转动视角',exact:true}).evaluate(b=>b.click());
    await page.waitForFunction(()=>gpu.getTransferDiagnostics().pending===1);
    await page.locator('canvas').evaluate(c=>c.style.width='501px');
    await page.waitForFunction(()=>gpu.getTransferDiagnostics().pending===2);
    for(let i=0;i<3;i++){
     await page.locator('canvas').evaluate((c,i)=>{c.style.width=(502+i)+'px';c.style.height=(241+i)+'px';},i);
     await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
     const d=await metrics();assert.equal(d.pending,2);assert.equal(d.workers,1);peak.pending=2;
    }
    await page.evaluate(()=>testWorker.postMessage({type:'testRelease'}));await idle();
    await page.locator('canvas').evaluate((c,style)=>{c.style.width=style.width;c.style.height=style.height;},frameStyle);
   }
   await page.setViewportSize({width:800+(cycles%4)*70,height:700+(cycles%3)*30});
   // The host's observer, not just a no-op DOM toggle, must process visibility.
   // Preserve explicit layout dimensions. Removing them makes intrinsic canvas
   // backing-store size feed its own ResizeObserver through DPR, an invalid host.
   await page.locator('canvas').evaluate(c=>c.style.visibility='hidden');
   await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
   // Already submitted recordings may finish while hidden. Their bounded leases
   // are consumed/discarded in the next visible owner frame, not from a timer.
   await page.waitForFunction(()=>{const d=gpu.getTransferDiagnostics();return d.workers===1&&d.pending===0&&d.bitmaps<=2;});
   const retained=await metrics();assert.ok(retained.bitmapBytes<=2*2048*2048*4);
   peak.bitmaps=Math.max(peak.bitmaps,retained.bitmaps);peak.bitmapBytes=Math.max(peak.bitmapBytes,retained.bitmapBytes);
   const hidden=(await metrics()).importedFrames;await page.waitForTimeout(60);
   assert.equal((await metrics()).importedFrames,hidden,'Hidden host must stop recording');
   await page.locator('canvas').evaluate(c=>c.style.visibility='');await checked();
   if(cycles%12===0){
    recoveries++;const code=recoveries%2?'ContextLost':'Worker';
    await page.evaluate(code=>testWorker.postMessage({type:code==='Worker'?'testCrash':'testLose'}),code);
    await page.waitForFunction(code=>document.body.innerText.includes('failure='+code),code);await retired();
    const n=(await metrics()).importedFrames;await click('重试设备恢复');await changed(n);await checked();
   }
   if(cycles%10===0){
    remounts++;await click('脱离 / 重新挂载');await empty();
    await click('脱离 / 重新挂载');await checked();
   }
   const d=await metrics(),ui=await page.evaluate(()=>gpu.getDiagnostics());
   for(const key of ['workers','pending','bitmaps','bitmapBytes'])peak[key]=Math.max(peak[key],d[key]);
   peak.textureBytes=Math.max(peak.textureBytes,ui.textureBytes);
   peak.meshTargetBytes=Math.max(peak.meshTargetBytes,ui.meshTargetBytes);
   cycles++;if(cycles%20===0)console.log(mode,{cycles,recoveries,remounts,blocked,elapsedSeconds:(Date.now()-began)/1000,peak});
   await page.waitForTimeout(250);
  }
  assert.ok(recoveries>=5&&remounts>=6&&blocked>=8);
  // Actual five-second production retirement deadline, with two unresolved frames.
  await page.evaluate(()=>{testWorker.postMessage({type:'testIgnoreShutdown'});testWorker.postMessage({type:'testHold'});});
  await page.getByRole('button',{name:'轨道相机 / 转动视角',exact:true}).evaluate(b=>b.click());
  await page.waitForFunction(()=>gpu.getTransferDiagnostics().pending===1);
  await page.locator('canvas').evaluate(c=>c.style.width='501px');
  await page.waitForFunction(()=>gpu.getTransferDiagnostics().pending===2);
  const closing=Date.now();await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:false})));
  await page.waitForFunction(()=>{const d=gpu.getTransferDiagnostics();return d.pending===0&&d.bitmaps===0&&d.bitmapBytes===0;});
  assert.equal((await metrics()).workers,1,'Non-acknowledging worker remains tracked until terminate');
  await empty(true);assert.ok(Date.now()-closing>=4500,'Real retirement deadline must run');
  assert.equal(await page.evaluate(()=>domHost.getDiagnostics().activeHosts),0);assert.deepEqual(errors,[]);
  const diagnostic=await page.evaluate(()=>{
   document.getElementById('error')?.remove();
   window.dispatchEvent(new ErrorEvent('error',{message:'soak diagnostic first'}));
   window.dispatchEvent(new ErrorEvent('error',{message:'soak diagnostic second'}));
   return {panels:document.querySelectorAll('#error').length,text:document.getElementById('error')?.textContent};
  });
  assert.deepEqual(diagnostic,{panels:1,text:'soak diagnostic second'});assert.deepEqual(errors,[]);
  console.log('PASS soak',mode,{cycles,recoveries,remounts,blocked,elapsedSeconds:(Date.now()-began)/1000,peak,final:await metrics()});
 }finally{await browser.close();}
});
