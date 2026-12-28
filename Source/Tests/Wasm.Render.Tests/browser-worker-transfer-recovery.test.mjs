import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
let playwright;
try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright');}catch{}

for(const mode of ['webgl2','skia-gpu'])test('Managed Worker probe/retry/profiling / '+mode,
 {skip:!process.env.MXUI_NATIVE3D_SAMPLE_URL,timeout:90000},async()=>{
 assert.ok(playwright,'Configure Playwright for the configured managed URL');
 const browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
 try{
  const page=await browser.newPage({viewport:{width:1000,height:850}}),errors=[];
  page.on('pageerror',e=>errors.push(String(e)));let rejectNextStartup=false;
  await page.route('**/triangle-worker.js',async route=>{
   const response=await route.fetch(),rejectStartup=rejectNextStartup;rejectNextStartup=false;
   await route.fulfill({response,body:(await response.text())+`
    {const original=self.onmessage;let hold=false;const rejectStartup=${rejectStartup};
     self.onmessage=e=>{
      if(e.data.type==='testLose'){gl.getExtension('WEBGL_lose_context').loseContext();return;}
      if(e.data.type==='testCrash'){throw Error('Deliberate Worker crash');}
      if(e.data.type==='testHold'){hold=true;return;}
      if(rejectStartup&&e.data.type==='initialize'){self.postMessage({fatal:true,code:'Unavailable',error:'Deliberate worker-side capability rejection'});return;}
      if((hold||rejectStartup)&&e.data.type==='render')return;
      original(e);
     };
    }`});
  });
  await page.addInitScript(()=>{
   const Native=Worker;globalThis.Worker=class extends Native{
    constructor(url,options){super(url,options);if(String(url).includes('triangle-worker.js'))globalThis.testWorker=this;}
   };
   const nativeTimeout=setTimeout;globalThis.setTimeout=(fn,ms,...args)=>nativeTimeout(fn,
    globalThis.testRecordingTimeout&&ms===30000?100:ms,...args);
  });
  const url=new URL(process.env.MXUI_NATIVE3D_SAMPLE_URL);
  url.searchParams.set('mxuiDrawing',mode);url.searchParams.set('background3d','worker');
  await page.goto(url.href);
  await page.evaluate(async mode=>{window.gpu=await import(mode==='webgl2'?'/Mxui.Wasm.Render.WebGL2/gpu2d.js':'/Mxui.Wasm.Render.Skia/skia-gpu.js');},mode);
  const active=()=>page.waitForFunction(()=>{const d=gpu.getTransferDiagnostics();return d.workers===1&&d.pending===0&&d.bitmaps===0&&d.importedFrames>0;});
  const metrics=()=>page.evaluate(()=>gpu.getTransferDiagnostics());
  const click=name=>page.getByRole('button',{name,exact:true}).click();
  const failed=code=>page.waitForFunction(code=>{const text=document.body.innerText;return text.includes('GPU error:')&&text.includes('failure='+code);},code);
  const recover=async()=>{
   const before=(await metrics()).importedFrames;await click('重试设备恢复');
   await page.waitForFunction(n=>gpu.getTransferDiagnostics().importedFrames>n,before);await active();
   await click('查询 Worker 能力');await page.waitForFunction(()=>document.body.innerText.includes('Worker state=Ready; supported=True'));
   assert.ok(!(await page.locator('body').innerText()).includes('GPU error:'));
  };
  await active();assert.equal((await metrics()).profiledRecordings,0);assert.equal((await metrics()).profiledImports,0);
  await click('查询 Worker 能力');await page.waitForFunction(()=>document.body.innerText.includes('Worker state=Ready; supported=True'));
  await click('切换传输耗时诊断');const before=(await metrics()).importedFrames;
  await click('轨道相机 / 转动视角');await page.waitForFunction(n=>gpu.getTransferDiagnostics().importedFrames>n,before);await active();
  const profiled=await metrics();assert.ok(profiled.profiledRecordings>0&&profiled.profiledImports>0);
  for(const key of ['queueMilliseconds','renderMilliseconds','snapshotMilliseconds','recordRoundTripMilliseconds','clientWaitMilliseconds','importMilliseconds'])assert.ok(Number.isFinite(profiled[key])&&profiled[key]>=0,key);
  assert.ok(profiled.snapshotMilliseconds>0);
  await click('拾取中心 + 显示诊断');await page.waitForFunction(()=>document.body.innerText.includes('transfer imported=')&&document.body.innerText.includes('snapshot='));
  // Lose a real idle worker GL context, then change the current scene while faulted.
  await page.evaluate(()=>testWorker.postMessage({type:'testLose'}));await failed('ContextLost');
  await page.waitForFunction(()=>gpu.getTransferDiagnostics().workers===0);
  await click('轨道相机 / 转动视角');await recover();
  assert.equal((await metrics()).restarts,1);
  await page.evaluate(()=>testWorker.postMessage({type:'testCrash'}));await failed('Worker');await recover();
  assert.equal((await metrics()).restarts,2);
  // A retry can fail its actual worker capability probe, and another explicit retry succeeds.
  await page.evaluate(()=>testWorker.postMessage({type:'testLose'}));await failed('ContextLost');
  rejectNextStartup=true;await click('重试设备恢复');await failed('Unavailable');
  await click('查询 Worker 能力');await page.waitForFunction(()=>document.body.innerText.includes('Worker state=Unavailable; supported=False; retry=True'));
  await recover();assert.equal((await metrics()).restarts,4);
  // Accelerate only the main-thread recording deadline while the test-only worker is held.
  await page.evaluate(()=>{testRecordingTimeout=true;testWorker.postMessage({type:'testHold'});});
  await click('轨道相机 / 转动视角');await failed('Timeout');
  await page.evaluate(()=>testRecordingTimeout=false);await recover();
  assert.equal((await metrics()).restarts,5);assert.equal((await metrics()).failures,5);
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:false})));
  await page.waitForFunction(()=>gpu.getTransferDiagnostics().workers===0);
  const final=await metrics();for(const key of ['workers','pending','bitmaps','bitmapBytes'])assert.equal(final[key],0,key);
  assert.deepEqual(errors,[]);
 }finally{await browser.close();}
});
