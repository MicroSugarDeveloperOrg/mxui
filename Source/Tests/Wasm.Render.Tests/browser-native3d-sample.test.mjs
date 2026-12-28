import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}
// Run against a built .NET sample served by its dev server; this exercises managed
// Viewport3D/renderer lifecycle as well as the native JavaScript GL implementation.
test('Managed native 3D sample resizes, restores and releases GPU/DOM resources',
 {skip: !process.env.MXUI_NATIVE3D_SAMPLE_URL, timeout: 90000}, async () => {
 assert.ok(playwright, 'Configure MXUI_PLAYWRIGHT_PATH or install Playwright before testing a configured sample URL.');
 const {chromium} = playwright;
 const browser = await chromium.launch({headless:true, executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
 try {
  const page = await browser.newPage({viewport:{width:1000,height:850}}), errors=[];
  page.on('pageerror', e => errors.push(String(e)));
  await page.goto(process.env.MXUI_NATIVE3D_SAMPLE_URL);
  await page.evaluate(async()=>{window.lifecycleGpu=await import('/Mxui.Wasm.Render3D/webgl3d.js');window.lifecycleHost=await import('/Mxui.Wasm.Render/render.js');});
  await page.waitForFunction(() => window.lifecycleGpu.getDiagnostics().presents>0);
  const gpu = () => page.evaluate(async () => (await import('/Mxui.Wasm.Render3D/webgl3d.js')).getDiagnostics());
  const host = () => page.evaluate(async () => (await import('/Mxui.Wasm.Render/render.js')).getDiagnostics());
  const active = async () => {
   await page.waitForFunction(() => {const d=window.lifecycleGpu.getDiagnostics(); return d.devices===1&&d.targets===2&&d.pipelines===1;});
   assert.ok(!(await page.locator('body').innerText()).includes('GPU error:'));
  };
  const baseline=await host();
  for(let i=0;i<12;i++) {
   const before=await gpu();
   await page.setViewportSize({width:i%2?360:1000,height:i%3?760:850});
   await page.locator('canvas').evaluate((c,i)=>{c.style.width=(i%2?360:840)+'px';c.style.height=(i%3?240:484)+'px';},i);
   try {await page.waitForFunction(n => window.lifecycleGpu.getDiagnostics().presents>n,before.presents,{timeout:5000});}catch(e){console.log('RESIZE FAILED',await gpu(),await page.locator('canvas').evaluate(c=>({width:c.width,height:c.height,rect:c.getBoundingClientRect().toJSON()})),await page.locator('body').innerText());throw e;}
   await active();
  }
  console.log('PASS 12 quick native canvas resizes',await gpu());
  await page.locator('canvas').evaluate(c=>c.style.visibility='hidden');
  await page.waitForFunction(()=>window.lifecycleGpu.getDiagnostics().devices===0);
  let d=await gpu(); for(const key of ['devices','targets','pipelines','allocatedBytes'])assert.equal(d[key],0);
  await page.locator('canvas').evaluate(c=>c.style.visibility=''); await active();
  console.log('PASS canvas hide/show',await gpu());
  const beforeLoss=await gpu();
  await page.locator('canvas').evaluate(c=>{window.restore3DExtension=c.getContext('webgl2').getExtension('WEBGL_lose_context');if(!window.restore3DExtension)throw Error('No lose-context extension'); window.restore3DExtension.loseContext();});
  await page.waitForFunction(()=>window.lifecycleGpu.getDiagnostics().devices===0);
  await page.evaluate(()=>window.restore3DExtension.restoreContext()); await active();
  await page.waitForFunction(n=>window.lifecycleGpu.getDiagnostics().presents>n,beforeLoss.presents);
  console.log('PASS real WebGL context loss/recovery',await gpu());
  for(let i=0;i<4;i++) {
   await page.getByRole('button',{name:'脱离 / 重新挂载',exact:true}).click();
   await page.waitForFunction(()=>window.lifecycleGpu.getDiagnostics().devices===0);
   assert.equal(await page.locator('canvas').count(),0);
   d=await gpu();for(const key of ['devices','targets','pipelines','allocatedBytes'])assert.equal(d[key],0);
   const detached=await host();
   assert.equal(detached.pendingFrames,0);
   // The removed view stays owned by the sample for remount: its DOM observer/listener
   // counts must remain bounded, while its GPU targets/device must be released.
   for(const key of ['activeHosts','activeObservers','activeEventListeners','activeInputListeners'])assert.equal(detached[key],baseline[key],key);
   await page.getByRole('button',{name:'脱离 / 重新挂载',exact:true}).click(); await active();
   const remounted=await host();for(const key of ['activeHosts','activeObservers','activeEventListeners','activeInputListeners'])assert.equal(remounted[key],baseline[key],key);
  }
  console.log('PASS four detach/remount cycles without GPU/DOM resource growth');
  if (process.env.MXUI_NATIVE3D_SCREENSHOT) await page.screenshot({path:process.env.MXUI_NATIVE3D_SCREENSHOT});
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true})));
  await active(); // Verify the persisted-pagehide callback; this does not simulate actual BFCache navigation.
  await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:false})));
  await page.waitForFunction(()=>window.lifecycleHost.getDiagnostics().activeHosts===0);
  d=await gpu();for(const key of ['devices','targets','pipelines','allocatedBytes'])assert.equal(d[key],0,key);
  const stopped=await host();for(const key of ['activeHosts','activeObservers','activeEventListeners','pendingFrames','activeInputListeners','activeTextInputs','activeTextInputHandles'])assert.equal(stopped[key],0,key);
  assert.deepEqual(errors,[]); console.log('PASS final release',await gpu(),await host());
 } finally {await browser.close();}
});
