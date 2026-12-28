import { setExternalBackingStore } from '/Mxui.Wasm.Render/render.js';
// Each DOM canvas transfers exactly once. One worker owns its context, targets,
// caches and presentation queue. Main-thread objects below are RPC identities,
// never WebGL handles and never importable by another canvas or CanvasKit.
const connections = new WeakMap();
const counts = {workers:0, devices:0, targets:0, pipelines:0, allocatedBytes:0, pendingDraws:0, draws:0, presents:0};
export function getDiagnostics(){ return {...counts}; }
function check(d){
    if(!d || d.disposed || d.connection.closed || d.connection.current!==d) throw Error('Worker WebGL device disposed/stale');
    if(d.connection.error) throw Error('Worker WebGL failed: '+d.connection.error);
    if(d.connection.lost) throw Error('Worker WebGL context lost');
}
function checkTarget(d,t){check(d);if(!t || t.disposed || t.device!==d)throw Error('Foreign/stale worker WebGL target');}
function rejectPending(c,error){for(const p of c.pending.values())p.reject(error);c.pending.clear();}
function send(c,type,data={},transfer=[]){
    if(c.closed) throw Error('Worker closed');
    c.worker.postMessage({type,epoch:c.current?.epoch,...data},transfer);
}
function request(c,type,data={},transfer=[]){
    const request=++c.nextRequest;
    return new Promise((resolve,reject)=>{c.pending.set(request,{resolve,reject});try{send(c,type,{...data,request},transfer);}catch(e){c.pending.delete(request);reject(e);}});
}
function close(c){
    if(c.closed)return;c.closed=true;clearTimeout(c.closeTimer);c.worker.terminate();counts.workers--;
    rejectPending(c,Error('Worker closed'));setExternalBackingStore(c.canvas,null);
}
function connect(canvas){
    let c=connections.get(canvas);if(c){if(c.closed)throw Error('Transferred canvas cannot create a new worker');return c;}
    if(typeof Worker!=='function'||typeof canvas.transferControlToOffscreen!=='function')throw Error('Worker/OffscreenCanvas unavailable; select foreground WebGL explicitly');
    const worker=new Worker(new URL('./webgl3d-worker.js',import.meta.url),{type:'module',name:'Mxui native 3D'});
    c={canvas,worker,current:null,epoch:0,nextId:0,nextRequest:0,pending:new Map(),closed:false,error:null,lost:false,outstanding:0,width:canvas.width,height:canvas.height};
    worker.onmessage=({data:m})=>{
        if(c.closed)return;
        if(m.type==='stopped'){close(c);return;}
        if(m.type==='lost'){
            c.lost=true;rejectPending(c,Error('Worker WebGL context lost'));
            canvas.dispatchEvent(new Event('webglcontextlost',{cancelable:true}));return;
        }
        if(m.type==='restored'){
            c.lost=false;c.error=null;canvas.dispatchEvent(new Event('webglcontextrestored'));return;
        }
        if(m.type==='ready'&&m.epoch===c.current?.epoch){c.current.renderer=m.renderer;c.current.hardware=m.hardware;}
        if(m.error){
            // A rejected stale request does not poison a newly attached device.
            if(m.epoch===c.current?.epoch)c.error=m.error;
            const p=c.pending.get(m.request);if(p){c.pending.delete(m.request);p.reject(Error(m.error));}
            else if(m.epoch===c.current?.epoch)rejectPending(c,Error(m.error));return;
        }
        if(m.type==='drawn')counts.draws++;
        if(m.type==='presented')counts.presents++;
        const p=c.pending.get(m.request);if(p){c.pending.delete(m.request);p.resolve(m.diagnostics||{});}
    };
    worker.onerror=e=>{e.preventDefault();c.error=e.message||'Worker startup failed';rejectPending(c,Error(c.error));};
    worker.onmessageerror=()=>{c.error='Worker message decoding failed';rejectPending(c,Error(c.error));};
    // A transferred HTML canvas cannot accept width/height assignments. Its
    // DOM host retains layout and input; only this worker changes backing size.
    setExternalBackingStore(canvas,(width,height)=>{
        if(c.closed)return;if(width===c.width&&height===c.height)return;
        c.width=width;c.height=height;send(c,'resize',{width,height});
    });
    try{
        const offscreen=canvas.transferControlToOffscreen();
        connections.set(canvas,c);counts.workers++;
        worker.postMessage({type:'init',canvas:offscreen},[offscreen]);return c;
    }catch(e){if(connections.get(canvas)===c)close(c);else{worker.terminate();setExternalBackingStore(canvas,null);}throw e;}
}
export function createDevice(canvas){
    const c=connect(canvas);if(c.current&&!c.current.disposed)throw Error('Only one owner may use the worker device');
    if(c.error)throw Error(c.error);if(c.lost)throw Error('Worker WebGL context lost');
    const d={connection:c,epoch:++c.epoch,disposed:false,renderer:'Worker WebGL2 (initializing)',hardware:'unknown',targets:new Set(),pipelines:new Set(),bytes:0};
    c.current=d;counts.devices++;send(c,'reset');return d;
}
export function isLost(d){return !d||d.disposed||d.connection.closed||d.connection.lost;}
export function createTarget(d,width,height){
    check(d);const bytes=width*height*8;
    if(!Number.isInteger(width)||!Number.isInteger(height)||width<=0||height<=0||width>4096||height>4096||d.targets.size>=3||d.bytes+bytes>64*1024*1024)throw RangeError('Worker WebGL output budget exceeded');
    const t={device:d,id:++d.connection.nextId,width,height,bytes,disposed:false};
    send(d.connection,'target',{id:t.id,width,height});d.targets.add(t);d.bytes+=bytes;counts.targets++;counts.allocatedBytes+=bytes;return t;
}
export function disposeTarget(t){
    if(!t||t.disposed)return;t.disposed=true;const d=t.device;
    if(d.targets.delete(t)){d.bytes-=t.bytes;counts.targets--;counts.allocatedBytes-=t.bytes;}
    if(!d.connection.closed)send(d.connection,'releaseTarget',{id:t.id,epoch:d.epoch});
}
export function createPipeline(d){
    check(d);const p={device:d,id:++d.connection.nextId,disposed:false};
    send(d.connection,'pipeline',{id:p.id});d.pipelines.add(p);counts.pipelines++;return p;
}
export function disposePipeline(p){
    if(!p||p.disposed)return;p.disposed=true;const d=p.device;
    if(d.pipelines.delete(p))counts.pipelines--;
    if(!d.connection.closed)send(d.connection,'releasePipeline',{id:p.id,epoch:d.epoch});
}
export async function drawMeshesAsync(p,t,packet,transparent){
    checkTarget(p.device,t);if(p.disposed)throw Error('Worker pipeline disposed');
    const c=p.device.connection;if(c.outstanding>=2)throw Error('Worker recording capacity exceeded');
    c.outstanding++;counts.pendingDraws++;
    try{return await request(c,'draw',{pipeline:p.id,target:t.id,packet,transparent});}
    finally{c.outstanding--;counts.pendingDraws--;}
}
export async function drawSceneAsync(p,t,bytes,transparent){
    checkTarget(p.device,t);if(p.disposed)throw Error('Worker pipeline disposed');
    if(!(bytes instanceof Uint8Array)||bytes.byteLength<128)throw RangeError('Worker Scene3D packet must be a valid binary Uint8Array');
    const c=p.device.connection;if(c.outstanding>=2)throw Error('Worker recording capacity exceeded');
    const owned=bytes.slice();
    c.outstanding++;counts.pendingDraws++;
    try{return await request(c,'drawScene',{pipeline:p.id,target:t.id,packet:owned,transparent},[owned.buffer]);}
    finally{c.outstanding--;counts.pendingDraws--;}
}
export function present(d,t,x,y,width,height){
    checkTarget(d,t);
    if(![x,y,width,height].every(Number.isInteger)||width<=0||height<=0)throw RangeError('Invalid worker presentation bounds');
    send(d.connection,'present',{target:t.id,x,y,width,height});
}
export function disposeDevice(d){
    if(!d||d.disposed)return;
    for(const p of [...d.pipelines])disposePipeline(p);
    // Deferred target leases survive logical retirement; release messages carry
    // their old epoch and can never delete the next generation's objects.
    d.disposed=true;counts.devices--;
    if(!d.connection.closed)send(d.connection,'retire',{epoch:d.epoch});
}
export function shutdown(canvas){
    const c=connections.get(canvas);if(!c||c.closed||c.closing)return;
    c.closing=true;send(c,'stop');
    // Normal shutdown acknowledges native cleanup before terminating. If a
    // worker is already dead, termination still retires its owned context.
    c.closeTimer=setTimeout(()=>close(c),5000);
}
// Barrier is for lifecycle/API tests only, never a GPU completion fence.
export function flush(device){check(device);return request(device.connection,'barrier');}
