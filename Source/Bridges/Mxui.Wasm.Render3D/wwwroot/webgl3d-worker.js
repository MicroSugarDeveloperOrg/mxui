import * as api from './webgl3d.js';
// Only this module selects/uses WebGL. No UI context, DOM object, native GL
// handle or ImageBitmap crosses the boundary. One ordered worker queue.
let canvas,device,epoch=0;
const targets=new Map(),pipelines=new Map();
function clear(){
    for(const t of targets.values())api.disposeTarget(t);targets.clear();
    for(const p of pipelines.values())api.disposePipeline(p);pipelines.clear();
    if(device)api.disposeDevice(device);device=null;
}
self.onmessage=({data:m})=>{
    try{
        if(m.type==='init'){
            canvas=m.canvas;
            canvas.addEventListener('webglcontextlost',e=>{e.preventDefault();clear();self.postMessage({type:'lost'});});
            canvas.addEventListener('webglcontextrestored',()=>self.postMessage({type:'restored'}));return;
        }
        if(m.type==='stop'){clear();self.postMessage({type:'stopped'});return;}
        if(m.type==='resize'){canvas.width=m.width;canvas.height=m.height;return;}
        if(m.type==='reset'){
            clear();epoch=m.epoch;device=api.createDevice(canvas);
            self.postMessage({type:'ready',epoch,renderer:device.renderer,hardware:device.hardware});return;
        }
        if(m.epoch!==epoch){
            if(m.type.startsWith('release')||m.type==='retire')return;
            throw Error('Stale worker device epoch');
        }
        if(m.type==='retire'){clear();return;}
        if(m.type==='target'){targets.set(m.id,api.createTarget(device,m.width,m.height));return;}
        if(m.type==='pipeline'){pipelines.set(m.id,api.createPipeline(device));return;}
        if(m.type==='releaseTarget'){api.disposeTarget(targets.get(m.id));targets.delete(m.id);return;}
        if(m.type==='releasePipeline'){api.disposePipeline(pipelines.get(m.id));pipelines.delete(m.id);return;}
        if(m.type==='draw'||m.type==='drawScene'){
            const p=pipelines.get(m.pipeline),t=targets.get(m.target);
            if(!p||!t)throw Error('Worker target/pipeline unavailable');
            if(m.type==='drawScene')api.drawScene(p,t,m.packet instanceof Uint8Array?m.packet:new Uint8Array(m.packet),m.transparent);
            else api.drawMeshes(p,t,m.packet,m.transparent);
            // Flush submits to the driver; acknowledgement is not GPU completion.
            device.gl.flush();
            self.postMessage({type:'drawn',epoch,request:m.request,diagnostics:api.getMeshDiagnostics(p)});return;
        }
        if(m.type==='present'){
            api.present(device,targets.get(m.target),m.x,m.y,m.width,m.height);
            device.gl.flush();self.postMessage({type:'presented',epoch});return;
        }
        if(m.type==='barrier'){
            const reply={type:'barrier',request:m.request,diagnostics:api.getDiagnostics()};
            // An OffscreenCanvas publishes to its placeholder on the worker's
            // rendering turn, independently of the window's animation clock.
            self.requestAnimationFrame(()=>self.postMessage(reply));
            return;
        }
        throw Error('Unknown worker command');
    }catch(error){self.postMessage({epoch:m.epoch,request:m.request,error:String(error?.stack||error)});}
};
