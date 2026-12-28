// Explicit copied-frame transport. Worker GL handles never leave its context.
// One client per UI host, at most two recording/retained bitmap slots in total.
export function createMeshTransferMetrics() {
    return { workers:0,pending:0,bitmaps:0,bitmapBytes:0,transferredFrames:0,importedFrames:0,
        busyFrames:0,discardedFrames:0,restarts:0,failures:0,profiledRecordings:0,profiledImports:0,
        queueMilliseconds:0,renderMilliseconds:0,snapshotMilliseconds:0,recordRoundTripMilliseconds:0,
        clientWaitMilliseconds:0,importMilliseconds:0,profiling:false };
}
const diagnostics = createMeshTransferMetrics();
const metricKeys=Object.keys(diagnostics);
export function getTransferDiagnostics(metrics = diagnostics) {
    // .NET attaches proxy identity metadata to marshaled JS objects. Never spread
    // that metadata into a snapshot: its wrapper would alias the owned metrics.
    const snapshot={};for(const key of metricKeys)snapshot[key]=metrics[key];return snapshot;
}
export function setMeshTransferProfiling(metrics, enabled) { metrics.profiling = !!enabled; }
export function noteMeshTransferRestart(metrics) { metrics.restarts++; diagnostics.restarts++; }
function count(c,key,value=1) { diagnostics[key]+=value;c.metrics[key]+=value; }
export function getMeshWorkerStatus(c) {
    return {state:c.state,supported:c.supported,code:c.code,reason:c.error?.message || null,
        canRetry:(c.state==='Failed'||c.state==='Unavailable')&&c.canRetry};
}
export function whenMeshWorkerReady(c) { return c.ready; }
function notify(c) { c.onChanged?.(); }
const failureCodes=new Set(['Unavailable','Startup','ContextLost','Worker','Timeout','Protocol','Import']);
function error(code,message) { return Object.assign(Error(message),{code:failureCodes.has(code)?code:'Protocol'}); }
export function createMeshWorker(onChanged = null, metrics = createMeshTransferMetrics()) {
    const c = { worker:null,next:0,pending:new Map(),frames:new Set(),closed:false,error:null,metrics,
        state:'Starting',supported:-1,code:'None',canRetry:false,onChanged };
    c.ready = new Promise(resolve=>c.readyResolve=resolve);
    if (typeof Worker !== 'function' || typeof OffscreenCanvas !== 'function' || typeof createImageBitmap !== 'function') {
        c.canRetry=false;fail(c,error('Unavailable','Worker / OffscreenCanvas / ImageBitmap API unavailable'));return c;
    }
    c.canRetry=true;
    try { c.worker = new Worker(new URL('./triangle-worker.js', import.meta.url), { type:'module' }); }
    catch(e) { fail(c,error('Startup',String(e?.message || e)));return c; }
    count(c,'workers');
    c.worker.onmessage = ({ data: m }) => {
        if (m.type === 'closed') { finishShutdown(c); return; }
        if (c.closed) { if(m.bitmap){m.bitmap.close();count(c,'discardedFrames');}return; }
        if (m.type === 'ready') {
            if(m.version!==1){fail(c,error('Protocol','Worker triangle protocol version mismatch'));return;}
            clearTimeout(c.startupTimeout);c.state='Ready';c.supported=1;c.code='None';
            c.readyResolve(getMeshWorkerStatus(c));notify(c);return;
        }
        if (m.fatal) { m.bitmap?.close();fail(c,error(m.code || 'Worker',m.error));return; }
        const p = c.pending.get(m.request);
        if (!p) { if(m.bitmap){m.bitmap.close();count(c,'discardedFrames');}return; }
        if (m.error) { m.bitmap?.close();fail(c,error(m.code || 'Protocol',m.error));return; }
        if (!(m.bitmap instanceof ImageBitmap) || m.bitmap.width !== p.target.w || m.bitmap.height !== p.target.h) {
            m.bitmap?.close();fail(c,error('Protocol','Invalid worker bitmap dimensions'));return;
        }
        c.pending.delete(m.request);clearTimeout(p.timeout);count(c,'pending',-1);
        if (p.profile) {
            const total=performance.now()-p.began,t=m.timing;
            if (!t || ![t.queue,t.render,t.snapshot].every(v=>Number.isFinite(v)&&v>=0)) {
                p.reject(error('Protocol','Invalid worker timing'));m.bitmap.close();fail(c,error('Protocol','Invalid worker timing'));return;
            }
            count(c,'profiledRecordings');count(c,'recordRoundTripMilliseconds',total);
            count(c,'queueMilliseconds',t.queue);count(c,'renderMilliseconds',t.render);count(c,'snapshotMilliseconds',t.snapshot);
            count(c,'clientWaitMilliseconds',Math.max(0,total-t.queue-t.render-t.snapshot));
        }
        const f = { client: c, target: p.target, bitmap: m.bitmap, bytes: m.bitmap.width * m.bitmap.height * 4,
            diagnostics: m.diagnostics, released: false };
        c.frames.add(f);count(c,'bitmaps');count(c,'bitmapBytes',f.bytes);count(c,'transferredFrames');
        p.resolve(f);
    };
    c.worker.onerror = e => {e.preventDefault();if(c.closed)finishShutdown(c);else fail(c,error(c.state==='Starting'?'Startup':'Worker',e.message || 'Triangle worker failed'));};
    c.worker.onmessageerror = () => fail(c,error('Protocol','Triangle worker message decode failed'));
    c.startupTimeout=setTimeout(()=>fail(c,error('Timeout','Triangle worker startup timed out')),10000);
    try { c.worker.postMessage({type:'initialize'}); } catch(e) {fail(c,error('Startup',String(e?.message || e)));}
    return c;
}
function fail(c, e) {
    if(c.closed)return;
    c.error=e;c.code=e.code || 'Worker';c.state=c.code==='Unavailable'?'Unavailable':'Failed';
    if(c.state==='Unavailable')c.supported=0;
    count(c,'failures');disposeMeshWorker(c);
}
export function meshWorkerHasCapacity(c, recordBusy = false) {
    if (c.closed) throw c.error || Error('Triangle worker disposed');
    const available=c.pending.size+c.frames.size<2;
    if(!available&&recordBusy)count(c,'busyFrames');return available;
}
export function recordMeshWorker(c, target, packet, transparent) {
    if (!meshWorkerHasCapacity(c,true)) throw Error('Triangle worker capacity exceeded');
    if (!target || target.disposed || !Number.isInteger(target.w) || !Number.isInteger(target.h)
        || target.w <= 0 || target.h <= 0 || target.w > 2048 || target.h > 2048)
        throw RangeError('Worker triangle target must be 1..2048 pixels');
    const request = ++c.next;
    return new Promise((resolve, reject) => {
        const profile=c.metrics.profiling, began=profile?performance.now():0;
        const timeout = setTimeout(() => fail(c,error('Timeout','Triangle worker recording timed out')),30000);
        c.pending.set(request,{resolve,reject,target,timeout,profile,began});count(c,'pending');
        try {c.worker.postMessage({type:'render',request,width:target.w,height:target.h,packet,transparent,profile});}
        catch(e) {fail(c,error('Worker',String(e?.message || e)));}
    });
}
export function recordSceneWorker(c, target, bytes, transparent) {
    if (!meshWorkerHasCapacity(c,true)) throw Error('Triangle worker capacity exceeded');
    if (!target || target.disposed || !Number.isInteger(target.w) || !Number.isInteger(target.h)
        || target.w <= 0 || target.h <= 0 || target.w > 2048 || target.h > 2048)
        throw RangeError('Worker triangle target must be 1..2048 pixels');
    if (!(bytes instanceof Uint8Array) || bytes.byteLength < 128)
        throw RangeError('Worker Scene3D packet must be a valid binary Uint8Array');
    // Copy into an owned standalone buffer so Wasm linear memory is never detached or shared.
    const owned = bytes.slice();
    const request = ++c.next;
    return new Promise((resolve, reject) => {
        const profile=c.metrics.profiling, began=profile?performance.now():0;
        const timeout = setTimeout(() => fail(c,error('Timeout','Triangle worker recording timed out')),30000);
        c.pending.set(request,{resolve,reject,target,timeout,profile,began});count(c,'pending');
        try {c.worker.postMessage({type:'renderScene',request,width:target.w,height:target.h,packet:owned,transparent,profile},[owned.buffer]);}
        catch(e) {fail(c,error('Worker',String(e?.message || e)));}
    });
}
export function releaseMeshWorkerFrame(f, imported = false) {
    if (!f || f.released) return;
    f.released = true;
    if(f.client.frames.delete(f)){count(f.client,'bitmaps',-1);count(f.client,'bitmapBytes',-f.bytes);if(!imported)count(f.client,'discardedFrames');}
    f.bitmap.close();
}
export function consumeMeshWorkerFrame(c, f, target, upload) {
    if (!f || f.client !== c || f.target !== target || f.released || !c.frames.has(f))
        throw Error('Foreign or consumed worker bitmap');
    const profile=c.metrics.profiling,began=profile?performance.now():0;let imported=false;
    try {
        if (c.closed || target.disposed || target.gl.isContextLost()) throw Error('Stale worker bitmap target');
        upload(f.bitmap);imported=true;count(c,'importedFrames');
    } catch(e) {
        // Stale targets are caller-owned retirement, not a broken transport.
        if(!c.closed&&!target.disposed&&!target.gl.isContextLost())fail(c,error('Import',String(e?.message || e)));
        throw e;
    } finally {
        if(profile){count(c,'profiledImports');count(c,'importMilliseconds',performance.now()-began);}
        releaseMeshWorkerFrame(f,imported);
    }
}
export function disposeMeshWorker(c) {
    if (!c || c.closed) return;
    c.closed = true;
    clearTimeout(c.startupTimeout);if(!c.error)c.state='Disposed';
    c.readyResolve(getMeshWorkerStatus(c));
    for(const p of c.pending.values()){clearTimeout(p.timeout);count(c,'pending',-1);p.reject(c.error || Error('Triangle worker disposed'));}
    c.pending.clear();
    for (const f of [...c.frames]) releaseMeshWorkerFrame(f);
    // Termination retires the independent worker context. This is not a GPU fence
    // or a claim that the driver has synchronously freed all storage.
    if(c.worker){c.shutdownTimeout=setTimeout(()=>finishShutdown(c),5000);
        try{c.worker.postMessage({type:'shutdown'});}catch{finishShutdown(c);}}
    const callback=c.onChanged;c.onChanged=null;callback?.();
}
function finishShutdown(c) {
    if (c.terminated) return;
    c.terminated=true;clearTimeout(c.shutdownTimeout);c.worker.terminate();count(c,'workers',-1);
}

export function uploadMeshBitmap(target, bitmap) {
    const gl = target.gl;
    const active = gl.getParameter(gl.ACTIVE_TEXTURE);
    gl.activeTexture(gl.TEXTURE0);
    const texture = gl.getParameter(gl.TEXTURE_BINDING_2D), unpack = gl.getParameter(gl.PIXEL_UNPACK_BUFFER_BINDING);
    const fields = [gl.UNPACK_ALIGNMENT, gl.UNPACK_ROW_LENGTH, gl.UNPACK_SKIP_ROWS, gl.UNPACK_SKIP_PIXELS];
    const values = fields.map(f => gl.getParameter(f));
    try {
        gl.bindBuffer(gl.PIXEL_UNPACK_BUFFER, null);
        gl.bindTexture(gl.TEXTURE_2D, target.texture);
        fields.forEach((f, i) => gl.pixelStorei(f, i === 0 ? 1 : 0));
        // ImageBitmap ignores UNPACK_FLIP_Y/PREMULTIPLY. The worker explicitly
        // creates a flipped, premultiplied snapshot to match BottomLeft RGBA8.
        gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, gl.RGBA, gl.UNSIGNED_BYTE, bitmap);
        const error = gl.getError(); if (error !== gl.NO_ERROR) throw Error('Worker bitmap upload error ' + error);
    } finally {
        fields.forEach((f, i) => gl.pixelStorei(f, values[i]));
        gl.bindTexture(gl.TEXTURE_2D, texture); gl.bindBuffer(gl.PIXEL_UNPACK_BUFFER, unpack); gl.activeTexture(active);
    }
}
