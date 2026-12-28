import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {readFile} from 'node:fs/promises';
let playwright;try{playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'playwright');}catch{}
test('Managed Worker native3D sample changes scenes, resizes and retires every owner', {skip:!process.env.MXUI_NATIVE3D_SAMPLE_URL,timeout:90000},async()=>{
 assert.ok(playwright,'Configure Playwright for browser validation');
 const browser=await playwright.chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH||undefined});
 try{
  const page=await browser.newPage({viewport:{width:1000,height:850}}),errors=[];page.on('pageerror',e=>errors.push(String(e)));
  const fixture=(await readFile(new URL('./worker-webgl3d-fault-fixture.js',import.meta.url),'utf8')).replace("import '/Mxui.Wasm.Render3D/webgl3d-worker.js';",'');
  await page.route('**/webgl3d-worker.js',async route=>{const response=await route.fetch();await route.fulfill({response,body:(await response.text())+'\n{'+fixture+'\n}'});});
  await page.addInitScript(()=>{const NativeWorker=Worker;globalThis.Worker=class extends NativeWorker{constructor(url,options){super(url,options);if(String(url).includes('webgl3d-worker.js'))globalThis.testWorker=this;}};});
  const url=new URL(process.env.MXUI_NATIVE3D_SAMPLE_URL);url.searchParams.set('background3d','worker');await page.goto(url.href);
  await page.evaluate(async()=>{window.workerGpu=await import('/Mxui.Wasm.Render3D/webgl3d-worker-client.js');window.domHost=await import('/Mxui.Wasm.Render/render.js');});
  const active=()=>page.waitForFunction(()=>{const d=workerGpu.getDiagnostics();return d.workers===1&&d.devices===1&&d.targets===2&&d.pipelines===1&&d.presents>0;});
  await active();const initial=await page.locator('canvas').screenshot();
  const checkError=async()=>assert.ok(!(await page.locator('body').innerText()).includes('GPU error:'));
  for(const name of ['轨道相机 / 转动视角','正交 / 透视','纹理网格 / 两个模型 / 方向光','透明材质 / alpha 孔洞拾取','清空 / 恢复内容','清空 / 恢复内容']){
   const before=await page.evaluate(()=>workerGpu.getDiagnostics().presents);await page.getByRole('button',{name,exact:true}).click();
   await page.waitForFunction(n=>workerGpu.getDiagnostics().presents>n,before);await checkError();
  }
  assert.ok(!initial.equals(await page.locator('canvas').screenshot()),'Scene edits must affect pixels');
  for(let i=0;i<12;i++){
   const before=await page.evaluate(()=>workerGpu.getDiagnostics().presents);
   await page.setViewportSize({width:i%2?360:1000,height:i%3?760:850});
   await page.locator('canvas').evaluate((c,i)=>{c.style.width=(i%2?330:840)+'px';c.style.height=(i%3?240:400)+'px';},i);
   await page.waitForFunction(n=>workerGpu.getDiagnostics().presents>n,before);await active();await checkError();
  }
  // Hold real worker command execution while the managed producer replaces
  // targets. Old replies must not publish; UI resizing must never wait for them.
  await page.evaluate(()=>testWorker.postMessage({type:'testHold'}));
  await page.getByRole('button',{name:'轨道相机 / 转动视角',exact:true}).evaluate(el=>el.click());
  await page.waitForFunction(()=>workerGpu.getDiagnostics().pendingDraws===1);
  await page.locator('canvas').evaluate(c=>c.style.width='401px');
  await page.waitForFunction(()=>workerGpu.getDiagnostics().pendingDraws===2);
  for(let i=0;i<5;i++){
   await page.locator('canvas').evaluate((c,i)=>{c.style.width=(402+i)+'px';c.style.height=(240+i)+'px';},i);
   await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
   await checkError();
   const d=await page.evaluate(()=>workerGpu.getDiagnostics());assert.ok(d.pendingDraws<=2);assert.ok(d.targets<=3);
  }
  await page.evaluate(()=>testWorker.postMessage({type:'testRelease'}));await active();
  await page.waitForFunction(()=>workerGpu.getDiagnostics().pendingDraws===0);await checkError();
  console.log('PASS managed resize with two deliberately blocked worker recordings');
  await page.locator('canvas').evaluate(c=>c.style.visibility='hidden');await page.waitForFunction(()=>workerGpu.getDiagnostics().devices===0);
  await page.waitForFunction(()=>{const d=workerGpu.getDiagnostics();return d.targets===0&&d.pipelines===0&&d.pendingDraws===0;});
  await page.locator('canvas').evaluate(c=>c.style.visibility='');await active();
  const baseline=await page.evaluate(()=>domHost.getDiagnostics());
  for(let i=0;i<4;i++){
   await page.getByRole('button',{name:'脱离 / 重新挂载',exact:true}).click();await page.waitForFunction(()=>workerGpu.getDiagnostics().targets===0);
   assert.equal(await page.locator('canvas').count(),0);
   await page.getByRole('button',{name:'脱离 / 重新挂载',exact:true}).click();await active();
   const current=await page.evaluate(()=>domHost.getDiagnostics());for(const k of ['activeHosts','activeObservers','activeEventListeners','activeInputListeners'])assert.equal(current[k],baseline[k],k);
  }
  if(process.env.MXUI_WORKER3D_SCREENSHOT)await page.screenshot({path:process.env.MXUI_WORKER3D_SCREENSHOT});
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:false})));
  await page.waitForFunction(()=>workerGpu.getDiagnostics().workers===0&&domHost.getDiagnostics().activeHosts===0);
  const final=await page.evaluate(()=>workerGpu.getDiagnostics());for(const k of ['workers','devices','targets','pipelines','allocatedBytes','pendingDraws'])assert.equal(final[k],0,k);
  assert.deepEqual(errors,[]);console.log('PASS managed Worker scenes, 12 resizes, hide/show, 4 remounts and shutdown',final);
 }finally{await browser.close();}
});
