import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
const source=await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/hdr-output.js',import.meta.url),'utf8');
let serial=0;
async function fixture(options={}) {
 const calls=[], failures={};
 const api=await import('data:text/javascript;base64,'+Buffer.from(source+`\n// ${++serial}`).toString('base64'));
 const gpu={lost:new Promise(()=>{}),pushErrorScope(){calls.push('push');},async popErrorScope(){calls.push('pop');return failures.validation??null;},
  queue:{copyExternalImageToTexture(...args){calls.push(['copy',...args]);if(failures.copy)throw failures.copy;}}};
 Object.defineProperty(globalThis,'navigator',{configurable:true,value:{gpu:{async requestAdapter(){return {info:options.unknown?{}:{isFallbackAdapter:options.fallback??false},async requestDevice(){return gpu;}};}}}});
 globalThis.matchMedia=()=>({matches:!options.sdr});globalThis.GPUTextureUsage={COPY_DST:2,RENDER_ATTACHMENT:16};
 const context={configure(value){calls.push(['configure',value]);this.value=value;},getConfiguration(){return options.badConfig?{}:this.value;},
  unconfigure(){calls.push('unconfigure');},getCurrentTexture(){return {hdr:true};}};
 globalThis.document={createElement(){throw Error('HDR publication must not add a DOM overlay.');}};
 const parent={appendChild(value){value.parentElement=this;}};
 const canvas={parentElement:parent,width:120,height:80,offsetWidth:240,offsetHeight:160,offsetLeft:10,offsetTop:20,style:{opacity:'.75',cssText:'display:block'}};
 const gl={RGBA16F:1,NO_ERROR:0,drawingBufferColorSpace:'srgb',unpackColorSpace:'srgb',getExtension:()=>true,
  drawingBufferStorage(format,w,h){calls.push(['storage',format,w,h]);this.drawingBufferFormat=format;},getError:()=>0,pixelStorei(){},flush(){calls.push('flush');}};
 canvas.getContext=()=>context;const drawingCanvas={width:120,height:80};
 await api.initializeHdr();return {api,d:{canvas,gl,drawingCanvas},canvas,gl,context,calls,failures};
}
test('SDR hosts never attach or request a second graphics context',async()=>{
 const f=await fixture();f.api.attachHdr(f.d);assert.equal(f.d.hdr,undefined);assert.equal(f.calls.length,0);
});
test('explicit HDR publishes the actual FP16 canvas by GPU copy and preserves input target',async()=>{
 const f=await fixture();f.api.configureHdr(f.canvas);f.api.attachHdr(f.d);f.api.presentHdr(f.d);
 const config=f.calls.find(x=>x[0]==='configure')[1];assert.equal(config.format,'rgba16float');assert.equal(config.toneMapping.mode,'extended');
 assert.equal(f.canvas.style.opacity,'.75');assert.equal(f.canvas.style.cssText,'display:block');
 const copy=f.calls.find(x=>x[0]==='copy');assert.equal(copy[1].source,f.d.drawingCanvas);assert.notEqual(copy[1].source,f.canvas);assert.equal(copy[2].colorSpace,'display-p3');
 f.canvas.width=160;const parent={appendChild(value){value.parentElement=this;}};f.canvas.parentElement=parent;f.api.resizeHdr(f.d);
 assert.equal(f.d.drawingCanvas.width,160);assert.equal(f.canvas.parentElement,parent);
 f.canvas.style.opacity='0';f.api.resizeHdr(f.d);
 f.api.disposeHdr(f.d);assert.equal(f.canvas.style.opacity,'0');assert.equal(f.d.hdr,null);
 assert.equal(f.calls.filter(x=>x==='push').length,f.calls.filter(x=>x==='pop').length);
});
test('SDR display and rejected configuration fail explicitly with creation rollback',async()=>{
 const f=await fixture({sdr:true});f.api.configureHdr(f.canvas);assert.throws(()=>f.api.attachHdr(f.d),/HDR dynamic range/);
 const g=await fixture({badConfig:true});g.api.configureHdr(g.canvas);assert.throws(()=>g.api.attachHdr(g.d),/retain extended/);
 assert.equal(g.canvas.style.opacity,'.75');assert.equal(g.d.hdr,null);assert.ok(g.calls.includes('unconfigure'));
 assert.equal(g.calls.filter(x=>x==='push').length,g.calls.filter(x=>x==='pop').length);
});
test('copy failure balances scopes and validation failures stop subsequent publication',async()=>{
 const f=await fixture();f.api.configureHdr(f.canvas);f.api.attachHdr(f.d);await Promise.resolve();
 f.failures.copy=Error('copy rejected');assert.throws(()=>f.api.presentHdr(f.d),/copy rejected/);
 assert.equal(f.calls.filter(x=>x==='push').length,f.calls.filter(x=>x==='pop').length);
 delete f.failures.copy;f.failures.validation={message:'lost precision'};f.api.presentHdr(f.d);await Promise.resolve();
 assert.throws(()=>f.api.presentHdr(f.d),/lost precision/);f.api.disposeHdr(f.d);
});
test('video precision follows the actual WebCodecs format, never guesses opaque frames',async()=>{
 const f=await fixture();assert.throws(()=>f.api.requireHdrVideo(f.d,{hdr:true}),/explicit high-precision/);
 assert.throws(()=>f.api.requireHdrVideo(f.d,{hdr:false,bitDepth:12,source:{format:'I420P12'}}),/explicit high-precision/);f.d.hdr={};
 for(const format of ['I420P10','I422P10','I444P10','I420P12','I422P12','I444P12'])
  assert.doesNotThrow(()=>f.api.requireHdrVideo(f.d,{hdr:true,bitDepth:Number(format.slice(-2)),source:{format}}));
 for(const format of ['P010','I420',null])assert.throws(()=>f.api.requireHdrVideo(f.d,{hdr:true,bitDepth:10,source:{format}}),/precision/);
 assert.throws(()=>f.api.requireHdrVideo(f.d,{hdr:true,bitDepth:8,source:{format:'I420P10'}}),/precision/);
});
test('SDR theme conversion retains neutral white and extended values without clamping',async()=>{
 const f=await fixture();const white=f.api.srgbToP3([1,1,1]);for(const x of white)assert.ok(Math.abs(x-1)<.001);
 const extended=f.api.srgbToP3([2,2,2]);assert.ok(extended.every(x=>x>1.99));assert.ok(f.api.srgbToP3([-1,-1,-1]).every(x=>x<-.99));
});


test('explicit HDR refuses a fallback adapter before requesting its device',async()=>{
 await assert.rejects(()=>fixture({fallback:true}),/hardware WebGPU/);
 await assert.rejects(()=>fixture({unknown:true}),/hardware WebGPU/);
});
