import test from 'node:test';
import assert from 'node:assert/strict';
import {workerModuleUrl} from './mesh-module.mjs';
const api = await import(workerModuleUrl);

// Test only the transport boundary. Browser tests exercise real GL and ImageBitmap.
function fixture(t, ready=true) {
    const saved = new Map(), timers = new Map(); let next = 0;
    class Bitmap {
        constructor(w=16,h=16) { this.width=w;this.height=h;this.closes=0; }
        close() { this.closes++; }
    }
    class Worker {
        messages=[];terminated=0;
        postMessage(m) { if(this.failPost)throw Error('post failed');this.messages.push(m); }
        terminate() { this.terminated++; }
        reply(m) { this.onmessage({data:m}); }
    }
    const clock={time:0,reads:0,now(){this.reads++;return this.time;}};
    for(const [key,value] of Object.entries({Worker,ImageBitmap:Bitmap,OffscreenCanvas:class {},createImageBitmap(){},performance:clock,
        setTimeout(fn,ms){const id=++next;timers.set(id,{fn,ms});return id;},clearTimeout(id){timers.delete(id);}})) {
        saved.set(key,Object.getOwnPropertyDescriptor(globalThis,key));Object.defineProperty(globalThis,key,{value,writable:true,configurable:true});
    }
    t.after(()=>{for(const [k,d] of saved)d?Object.defineProperty(globalThis,k,d):delete globalThis[k];});
    const client=api.createMeshWorker(), worker=client.worker;
    if(ready)worker.reply({type:'ready',version:1});
    const target={w:16,h:16,disposed:false,gl:{isContextLost:()=>false}};
    const record=()=>api.recordMeshWorker(client,target,'[]',true);
    const reply=(bitmap=new Bitmap(),timing=null)=>{const m=worker.messages.filter(m=>m.type==='render').at(-1);worker.reply({request:m.request,bitmap,timing});return bitmap;};
    const close=()=>{api.disposeMeshWorker(client);worker.reply({type:'closed'});assert.equal(worker.terminated,1);
        for(const k of ['workers','pending','bitmaps','bitmapBytes'])assert.equal(api.getTransferDiagnostics()[k],0,k);};
    return {client,worker,target,record,reply,close,timers,Bitmap,clock};
}

test('retained snapshots occupy capacity and only their exact target can import once',async t=>{
    const f=fixture(t), p1=f.record(), b1=f.reply(), a=await p1;
    const p2=f.record(), b2=f.reply(), b=await p2;
    assert.equal(api.meshWorkerHasCapacity(f.client),false);assert.throws(f.record,/capacity/);
    assert.throws(()=>api.consumeMeshWorkerFrame(f.client,a,{...f.target},()=>{}),/Foreign/);
    assert.equal(b1.closes,0,'A rejected foreign import leaves the lease with its owner');
    let uploads=0;api.consumeMeshWorkerFrame(f.client,a,f.target,()=>uploads++);
    assert.equal(uploads,1);assert.equal(b1.closes,1);assert.equal(api.meshWorkerHasCapacity(f.client),true);
    assert.throws(()=>api.consumeMeshWorkerFrame(f.client,a,f.target,()=>{}),/consumed/);
    api.releaseMeshWorkerFrame(a);assert.equal(b1.closes,1);
    f.target.disposed=true;assert.throws(()=>api.consumeMeshWorkerFrame(f.client,b,f.target,()=>{}),/Stale/);
    assert.equal(b2.closes,1);f.close();
});

test('shutdown rejects pending work, closes retained and late bitmaps, and acknowledges once',async t=>{
    const f=fixture(t), held=f.record(), bitmap=f.reply(), frame=await held;
    const pending=f.record(), rejected=assert.rejects(pending,/disposed/);
    api.disposeMeshWorker(f.client);await rejected;
    assert.equal(bitmap.closes,1);api.releaseMeshWorkerFrame(frame);assert.equal(bitmap.closes,1);
    const late=new f.Bitmap();f.worker.reply({request:2,bitmap:late});assert.equal(late.closes,1);
    f.close();f.worker.reply({type:'closed'});assert.equal(f.worker.terminated,1);
});

test('upload failure releases a snapshot and exposes a classified failure',async t=>{
    const f=fixture(t), pending=f.record(), bitmap=f.reply(), frame=await pending;
    assert.throws(()=>api.consumeMeshWorkerFrame(f.client,frame,f.target,()=>{throw Error('upload');}),/upload/);
    assert.equal(api.getMeshWorkerStatus(f.client).code,'Import');
    assert.equal(bitmap.closes,1);f.close();
});

test('invalid replies fail the protocol and retire their bitmap',async t=>{
    const f=fixture(t), malformed=f.record(), rejected=assert.rejects(malformed,/dimensions/);
    const invalid=f.reply(new f.Bitmap(1,1));await rejected;assert.equal(invalid.closes,1);
    assert.equal(api.getMeshWorkerStatus(f.client).code,'Protocol');f.close();
});

test('deadline fails all pending work and shutdown has a bounded termination fallback',async t=>{
    const f=fixture(t), p=f.record(), rejected=assert.rejects(p,/timed out/);
    [...f.timers.values()].find(x=>x.ms===30000).fn();await rejected;
    assert.throws(()=>api.meshWorkerHasCapacity(f.client),/timed out/);
    [...f.timers.values()].find(x=>x.ms===5000).fn();f.close();
});

test('invalid bounds and failed post do not leak slots or deadlines',async t=>{
    const f=fixture(t);f.target.w=2049;assert.throws(f.record,/1..2048/);assert.equal(f.timers.size,0);
    f.target.w=16;f.worker.failPost=true;await assert.rejects(f.record(),/post failed/);
    assert.equal(f.timers.size,0);assert.equal(api.getTransferDiagnostics().pending,0);f.close();
});

test('probe starts unknown, resolves real readiness, and idle failures notify without recording',async t=>{
    const f=fixture(t,false),states=[];f.client.onChanged=()=>states.push(api.getMeshWorkerStatus(f.client).state);
    assert.equal(api.getMeshWorkerStatus(f.client).supported,-1);
    const ready=api.whenMeshWorkerReady(f.client);f.worker.reply({type:'ready',version:1});
    assert.equal((await ready).supported,1);assert.equal(api.getMeshWorkerStatus(f.client).canRetry,false);
    f.worker.reply({fatal:true,code:'ContextLost',error:'lost'});
    assert.deepEqual(states,['Ready','Failed']);assert.equal(api.getMeshWorkerStatus(f.client).canRetry,true);
    assert.equal(f.client.metrics.failures,1);f.close();
});

test('startup timeout resolves a failed probe with a retryable reason',async t=>{
    const f=fixture(t,false),ready=api.whenMeshWorkerReady(f.client);
    [...f.timers.values()].find(x=>x.ms===10000).fn();
    const state=await ready;assert.equal(state.state,'Failed');assert.equal(state.code,'Timeout');assert.equal(state.canRetry,true);f.close();
});

test('missing browser APIs resolve unavailable without spawning or throwing',async t=>{
    const f=fixture(t);f.close();globalThis.Worker=undefined;
    const client=api.createMeshWorker(),s=await api.whenMeshWorkerReady(client);
    assert.equal(s.state,'Unavailable');assert.equal(s.supported,0);assert.equal(s.canRetry,false);
    assert.equal(api.getTransferDiagnostics().workers,0);
});

test('timings separate worker stages from client wait/import and disabled frames never read a clock',async t=>{
    const f=fixture(t),p=f.record(),bitmap=f.reply(),frame=await p;
    api.consumeMeshWorkerFrame(f.client,frame,f.target,()=>{});assert.equal(f.clock.reads,0);
    api.setMeshTransferProfiling(f.client.metrics,true);
    f.clock.time=5;const next=f.record();f.clock.time=15;f.reply(undefined,{queue:1,render:2,snapshot:3});
    const profiled=await next;api.consumeMeshWorkerFrame(f.client,profiled,f.target,()=>{f.clock.time+=4;});
    const d=api.getTransferDiagnostics(f.client.metrics);
    assert.equal(d.profiledRecordings,1);assert.equal(d.profiledImports,1);
    assert.deepEqual([d.queueMilliseconds,d.renderMilliseconds,d.snapshotMilliseconds,d.recordRoundTripMilliseconds,d.clientWaitMilliseconds,d.importMilliseconds],[1,2,3,10,4,4]);
    assert.equal(bitmap.closes,1);f.close();
});

test('restart metrics persist across clients and old snapshots cannot enter the new client',async t=>{
    const f=fixture(t),p=f.record();f.reply();const frame=await p,metrics=f.client.metrics;
    f.close();api.noteMeshTransferRestart(metrics);
    const next=api.createMeshWorker(null,metrics);next.worker.reply({type:'ready',version:1});
    assert.throws(()=>api.consumeMeshWorkerFrame(next,frame,f.target,()=>{}),/Foreign/);
    assert.equal(metrics.restarts,1);assert.equal(metrics.discardedFrames,1);
    api.disposeMeshWorker(next);next.worker.reply({type:'closed'});assert.equal(metrics.workers,0);
});

test('diagnostic snapshots exclude marshaled proxy identity metadata',()=>{
    const metrics=api.createMeshTransferMetrics(),identity=Symbol('managed proxy');
    metrics[identity]=123;metrics.unexpectedProxyProperty=123;
    const snapshot=api.getTransferDiagnostics(metrics);
    assert.notEqual(snapshot,metrics);assert.equal(snapshot[identity],undefined);
    assert.equal(snapshot.unexpectedProxyProperty,undefined);assert.equal(snapshot.workers,0);
});

test('worker constructor rejection is a classified non-throwing probe',async t=>{
    const f=fixture(t);f.close();globalThis.Worker=class{constructor(){throw Error('CSP blocked');}};
    const client=api.createMeshWorker(),state=await api.whenMeshWorkerReady(client);
    assert.equal(state.state,'Failed');assert.equal(state.code,'Startup');assert.equal(state.canRetry,true);
    assert.equal(api.getTransferDiagnostics().workers,0);
});

test('unknown native error codes remain a valid protocol failure state',async t=>{
    const f=fixture(t);f.worker.reply({fatal:true,code:18,error:'DOM exception'});
    assert.equal(api.getMeshWorkerStatus(f.client).code,'Protocol');f.close();
});

test('1000 failed epochs release held and pending slots, ignore stale replies and retire once',async t=>{
    const f=fixture(t);f.close();const metrics=api.createMeshTransferMetrics();let notices=0;
    for(let epoch=0;epoch<1000;epoch++){
        const client=api.createMeshWorker(()=>notices++,metrics),worker=client.worker;
        worker.reply({type:'ready',version:1});
        const first=api.recordMeshWorker(client,f.target,'[]',true),held=new f.Bitmap();
        worker.reply({request:1,bitmap:held});const frame=await first;
        const pending=api.recordMeshWorker(client,f.target,'[]',true),rejected=assert.rejects(pending,/lost/);
        assert.equal(api.meshWorkerHasCapacity(client),false);
        worker.reply({fatal:true,code:'ContextLost',error:'lost'});await rejected;
        assert.equal(held.closes,1);api.releaseMeshWorkerFrame(frame);assert.equal(held.closes,1);
        const late=new f.Bitmap();worker.reply({request:2,bitmap:late});assert.equal(late.closes,1);
        worker.reply({type:'ready',version:1});assert.equal(api.getMeshWorkerStatus(client).state,'Failed');
        api.disposeMeshWorker(client);worker.reply({type:'closed'});worker.reply({type:'closed'});
        assert.equal(worker.terminated,1);assert.equal(f.timers.size,0);
        for(const key of ['workers','pending','bitmaps','bitmapBytes'])assert.equal(metrics[key],0,key);
    }
    assert.equal(notices,2000);assert.equal(metrics.failures,1000);assert.equal(metrics.discardedFrames,2000);
    for(const key of ['workers','pending','bitmaps','bitmapBytes'])assert.equal(api.getTransferDiagnostics()[key],0,key);
});

test('recordSceneWorker copies binary packet, transfers owned buffer, and rejects invalid buffers',async t=>{
    const f=fixture(t);
    const transfers=[];
    const origPost=f.worker.postMessage.bind(f.worker);
    f.worker.postMessage=(m,tr)=>{transfers.push(tr||[]);origPost(m);};
    assert.throws(()=>api.recordSceneWorker(f.client,f.target,new Uint8Array(16),true),/binary Uint8Array/);
    assert.throws(()=>api.recordSceneWorker(f.client,f.target,'not-bytes',true),/binary Uint8Array/);
    const src=new Uint8Array(160);src[0]=0x4d;src[1]=0x58;src[2]=0x33;src[3]=0x44;
    const pending=api.recordSceneWorker(f.client,f.target,src,true);
    const sent=f.worker.messages.find(m=>m.type==='renderScene');
    assert.ok(sent,'renderScene message posted');
    assert.equal(sent.packet.byteLength,160);
    assert.notEqual(sent.packet.buffer,src.buffer,'caller buffer must not be detached/shared');
    assert.equal(transfers.at(-1)[0],sent.packet.buffer,'owned copy buffer transferred');
    const bmp=new f.Bitmap();
    f.worker.reply({request:sent.request,bitmap:bmp,diagnostics:{geometryUploads:1,textureUploads:1,uploadedBytes:160,cacheHits:0,evictions:0,residentBytes:160,residentResources:2,lastDecodeMs:0.1,lastUploadMs:0.2,lastEncodeMs:0.3}});
    const frame=await pending;
    let uploaded=0;
    api.consumeMeshWorkerFrame(f.client,frame,f.target,()=>uploaded++);
    assert.equal(uploaded,1);assert.equal(bmp.closes,1);f.close();
});
