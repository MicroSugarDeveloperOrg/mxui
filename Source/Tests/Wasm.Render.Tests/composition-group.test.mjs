// Deterministic WAAPI/DOM doubles, not browser rasterization or .NET callback marshalling.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source=await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/render.js',import.meta.url),'utf8');
const api=await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);
const request=(extra={})=>[
    {name:'OffsetX',from:0,to:20,duration:100,delay:20,count:2,reverse:true,hold:true,easing:'linear',baseline:3,...extra},
    {name:'OffsetY',from:0,to:40,duration:100,delay:20,count:2,reverse:true,hold:true,easing:'linear',baseline:6,...extra},
    {name:'Opacity',from:1,to:.2,duration:30,delay:0,count:1,reverse:false,hold:false,easing:'linear',baseline:.8}
];
function fixture() {
    const natives=[],timeline={currentTime:1000}; let effects=0;
    class Element {
        get parentNode() { return this.parentElement; }
        style={}; children=[]; parentElement=null; isConnected=true; ownerDocument=null;
        setAttribute() {} appendChild(child) {
            if(this.failAppend) { const error=this.failAppend; this.failAppend=null; throw error; }
            if(child.parentElement) child.parentElement.children=child.parentElement.children.filter(item=>item!==child);
            child.parentElement=this; child.isConnected=true; this.children.push(child);
        }
        remove() { if(this.parentElement) this.parentElement.children=this.parentElement.children.filter(child=>child!==this); this.parentElement=null; this.isConnected=false; }
        replaceWith(next) { const parent=this.parentElement,index=parent.children.indexOf(this); this.remove(); next.parentElement=parent; next.isConnected=true; parent.children.splice(index,0,next); }
        animate() { throw new Error('Group must not use async Element.animate'); }
    }
    globalThis.document={timeline,createElement:()=>Object.assign(new Element(),{ownerDocument:document})};
    globalThis.requestAnimationFrame=()=>{ throw new Error('No RAF allowed'); };
    globalThis.KeyframeEffect=class {
        constructor(node,frames,options) { effects++; if(f.failEffect===effects) throw f.error; Object.assign(this,{node,frames,options}); }
    };
    globalThis.Animation=class {
        constructor(effect,time) { this.effect=effect; this.timeline=time; this.index=natives.length; natives.push(this); }
        onfinish=null; oncancel=null; canceled=0; _hold=null; _start=null;
        get currentTime() { return this._hold ?? (this._start===null?null:timeline.currentTime-this._start); }
        set currentTime(value) { this.fault('currentTime'); this._hold=value; }
        get startTime() { return this._start; }
        set startTime(value) { this.fault('startTime'); const previous=this.currentTime; this._start=value; this._hold=value===null?previous:null; }
        fault(property) { if(f.failProperty===property && f.failIndex===this.index) { f.failProperty=null; throw f.error; } }
        pause() { throw new Error('No asynchronous pause task allowed'); }
        play() { throw new Error('No asynchronous play task allowed'); }
        cancel() { this.canceled++; this._hold=this._start=null; if(f.failCancel===this.index) throw f.error; }
    };
    const root=new Element();
    const host={canvas:Object.assign(new Element(),{parentElement:root}),disposed:false,generation:1,width:100,height:100,available:true,visible:true};
    const layer=api.createIndependentLayer(host);
    const f={host,layer,natives,timeline,error:new Error('injected native failure'),failEffect:null,failProperty:null,failIndex:null,failCancel:null,
        start(rows=request(),paused=false,finished=()=>{}) { return api.startIndependentAnimationGroup(layer,JSON.stringify(rows),paused,finished); },
        time(value,events=false) { timeline.currentTime=value; if(events) for(const n of natives) n.onfinish?.(); },
        sample(native) {
            const {frames,options,node}=native.effect,time=native.currentTime;
            if(time===null) return node.style;
            if(time<options.delay) return frames[0];
            const end=options.delay+options.duration*options.iterations;
            if(time>=end) return options.fill==='backwards'?node.style:options.direction==='alternate'?frames[0]:frames[1];
            return {active:true,time};
        }
    };
    return f;
}
test('atomic group uses one document origin without pending play/pause or RAF',()=>{
    const f=fixture(),group=f.start();
    assert.equal(f.natives.length,3); assert.deepEqual(f.natives.map(n=>n.startTime),[1000,1000,1000]);
    assert.deepEqual(f.natives.map(n=>n.timeline),[f.timeline,f.timeline,f.timeline]);
    assert.equal(f.layer.nodes.Opacity.style.opacity,'0.8');
    f.time(1047); api.pauseIndependentAnimationGroup(group);
    assert.equal(group.position,47); assert.deepEqual(f.natives.map(n=>n.currentTime),[47,47,47]);
    f.time(1200); assert.deepEqual(f.natives.map(n=>n.currentTime),[47,47,47]);
    api.resumeIndependentAnimationGroup(group); assert.deepEqual(f.natives.map(n=>n.startTime),[1153,1153,1153]);
    f.time(1210); api.pauseIndependentAnimationGroup(group); assert.equal(group.position,57);
    api.disposeIndependentAnimationGroup(group,true); assert.equal(f.layer.group,null);
    assert.deepEqual(f.natives.map(n=>n.canceled),[1,1,1]); assert.ok(f.natives.every(n=>n.effect===null));
    assert.equal(f.layer.nodes.OffsetX.style.transform,'translateX(3px)'); assert.equal(f.layer.nodes.OffsetY.style.transform,'translateY(6px)');
});
test('initial paused zero never consumes time or briefly runs',()=>{
    const f=fixture(),group=f.start(request(),true);
    f.time(9000,true); assert.equal(group.notified,false); assert.equal(group.position,0);
    assert.deepEqual(f.natives.map(n=>n.startTime),[null,null,null]);
    assert.deepEqual(f.natives.map(n=>n.currentTime),[0,0,0]);
    api.resumeIndependentAnimationGroup(group); assert.deepEqual(f.natives.map(n=>n.startTime),[9000,9000,9000]);
    api.disposeIndependentLayer(f.layer);
});
test('even a changing timeline getter is read once for the complete resume origin',()=>{
    const f=fixture(); let reads=0;
    Object.defineProperty(f.timeline,'currentTime',{get:()=>1000+reads++});
    const group=f.start(); assert.deepEqual(f.natives.map(n=>n.startTime),[1001,1001,1001]);
    assert.equal(reads,3); // validation, one resume-origin sample, completion bookkeeping
    api.disposeIndependentLayer(f.layer); assert.equal(group.disposed,true);
});
test('forward-filled completed member retains its terminal value through whole-group controls',()=>{
    const f=fixture(),group=f.start(request({reverse:false})); f.time(1240);
    assert.deepEqual(f.sample(f.natives[0]),{transform:'translateX(20px)'});
    api.pauseIndependentAnimationGroup(group); api.resumeIndependentAnimationGroup(group);
    assert.deepEqual(f.sample(f.natives[0]),{transform:'translateX(20px)'});
    assert.equal(f.sample(f.natives[2]).opacity,'0.8');
    api.disposeIndependentAnimationGroup(group,true); assert.equal(f.layer.nodes.OffsetX.style.transform,'translateX(3px)');
});
test('backwards fill restores short no-fill baseline without delivery while held reverse waits for long group',()=>{
    const f=fixture(); let completed=0; const group=f.start(request(),false,()=>completed++);
    assert.equal(f.natives[2].effect.options.fill,'backwards'); assert.equal(f.natives[0].effect.options.fill,'both');
    f.time(1080); assert.equal(f.sample(f.natives[2]).opacity,'0.8'); assert.equal(completed,0);
    api.pauseIndependentAnimationGroup(group); api.resumeIndependentAnimationGroup(group);
    assert.equal(f.sample(f.natives[2]).opacity,'0.8');
    f.time(1500); assert.deepEqual(f.sample(f.natives[0]),{transform:'translateX(0px)'}); assert.equal(completed,0);
    f.natives[0].onfinish(); assert.equal(completed,1); f.natives[0].onfinish(); assert.equal(completed,1);
    api.pauseIndependentAnimationGroup(group); assert.equal(group.position,420); api.resumeIndependentAnimationGroup(group);
    assert.equal(completed,1); assert.equal(f.sample(f.natives[2]).opacity,'0.8');
    api.disposeIndependentAnimationGroup(group,true); assert.equal(f.layer.nodes.Opacity.style.opacity,'0.8');
});
test('pause at completion before notification can resume and deliver exactly once',()=>{
    const f=fixture(); let completed=0; const group=f.start(request(),false,()=>completed++);
    f.time(1500); api.pauseIndependentAnimationGroup(group); f.natives[0].onfinish(); assert.equal(completed,0);
    api.resumeIndependentAnimationGroup(group); assert.equal(completed,1); f.natives[0].onfinish(); assert.equal(completed,1);
    api.disposeIndependentLayer(f.layer);
});
test('canceled finish cannot complete replacement and all callback/DOM ownership is released',()=>{
    const f=fixture(); let stale=0,current=0; const old=f.start(request(),false,()=>stale++),finish=f.natives[0].onfinish;
    api.disposeIndependentAnimationGroup(old,true); api.disposeIndependentAnimationGroup(old,true);
    const group=f.start(request(),true,()=>current++); finish(); assert.equal(stale,0); assert.equal(current,0);
    assert.equal(group.paused,true); api.disposeIndependentLayer(f.layer);
    assert.equal(f.host.independentLayers.size,0); assert.equal(f.layer.container.isConnected,false);
    assert.ok(f.natives.every(n=>n.effect===null && n.onfinish===null));
});
test('group cannot steal scalar ownership, install twice or replace snapshot pixels',()=>{
    const f=fixture(); f.layer.animations.add({}); assert.throws(()=>f.start(),/idle/); assert.equal(f.natives.length,0);
    f.layer.animations.clear(); const group=f.start(); assert.throws(()=>f.start(),/idle/);
    const old=f.layer.canvas; assert.throws(()=>api.publishIndependentPixels(f.layer,{},0,0,1,1),/immutable/);
    assert.equal(f.layer.canvas,old); assert.equal(group.disposed,false); api.disposeIndependentLayer(f.layer);
});
test('explicit scalar assignment cancels every group axis and restores all baselines',()=>{
    const f=fixture(),group=f.start(); api.setIndependentValue(f.layer,'OffsetX',12);
    assert.equal(group.disposed,true); assert.equal(f.layer.nodes.OffsetX.style.transform,'translateX(12px)');
    assert.equal(f.layer.nodes.OffsetY.style.transform,'translateY(6px)'); assert.ok(f.natives.every(n=>n.canceled===1));
    api.disposeIndependentLayer(f.layer);
});
test('explicit scalar animation replaces the complete group and becomes the sole publisher',()=>{
    const f=fixture(),group=f.start(),scalar={cancelled:0,cancel(){this.cancelled++;}};
    f.layer.nodes.OffsetX.animate=()=>scalar;
    api.startIndependentAnimation(f.layer,'OffsetX',5,15,100,0,1,false,'linear',()=>{});
    assert.equal(group.disposed,true); assert.ok(f.natives.every(n=>n.canceled===1));
    assert.equal(f.layer.animations.size,1); assert.equal(f.layer.nodes.OffsetY.style.transform,'translateY(6px)');
    api.disposeIndependentLayer(f.layer); assert.equal(scalar.cancelled,1);
});
test('a throwing completion observer cannot deliver twice or change held native pixels',()=>{
    const f=fixture(); let count=0; const error=new Error('observer');
    const group=f.start(request({reverse:false}),false,()=>{ count++; throw error; });
    f.time(1300); assert.throws(()=>f.natives[0].onfinish(),e=>e===error);
    f.natives[0].onfinish(); assert.equal(count,1); assert.equal(group.finished,null);
    assert.deepEqual(f.sample(f.natives[0]),{transform:'translateX(20px)'});
    api.disposeIndependentLayer(f.layer);
});
for(const paused of [false,true]) test(`failed initial phase rolls back prior hidden styles (paused=${paused})`,()=>{
    const f=fixture(); api.setIndependentValue(f.layer,'Opacity',0); api.setIndependentValue(f.layer,'OffsetX',12);
    f.failProperty='currentTime'; f.failIndex=2;
    assert.throws(()=>f.start(request(),paused),e=>e===f.error);
    assert.equal(f.layer.nodes.Opacity.style.opacity,'0'); assert.equal(f.layer.nodes.OffsetX.style.transform,'translateX(12px)');
    assert.equal(f.layer.group,null); assert.ok(f.natives.every(n=>n.effect===null && n.canceled===1));
    api.disposeIndependentLayer(f.layer);
});
test('detached construction failure cancels already allocated clocks without touching model',()=>{
    const f=fixture(); api.setIndependentValue(f.layer,'Opacity',0); f.failEffect=2;
    assert.throws(()=>f.start(),e=>e===f.error); assert.equal(f.layer.nodes.Opacity.style.opacity,'0');
    assert.equal(f.natives.length,1); assert.equal(f.natives[0].canceled,1); assert.equal(f.natives[0].effect,null);
    api.disposeIndependentLayer(f.layer);
});
for(const operation of ['pause','resume']) test(`partial ${operation} failure retires complete layer`,()=>{
    const f=fixture(),group=f.start(request(),operation==='resume');
    f.time(1050); f.failProperty=operation==='pause'?'currentTime':'startTime'; f.failIndex=1;
    assert.throws(()=>operation==='pause'?api.pauseIndependentAnimationGroup(group):api.resumeIndependentAnimationGroup(group),e=>e===f.error);
    assert.equal(group.disposed,true); assert.equal(f.layer.disposed,true); assert.equal(f.layer.container.isConnected,false);
    assert.ok(f.natives.every(n=>n.effect===null && n.canceled===1));
});
test('failed cancellation still attempts every member, clears delegates and removes the layer',()=>{
    const f=fixture(),group=f.start(); f.failCancel=1;
    assert.throws(()=>api.disposeIndependentAnimationGroup(group,true),e=>e===f.error);
    assert.deepEqual(f.natives.map(n=>n.canceled),[1,1,1]); assert.ok(f.natives.every(n=>n.onfinish===null && n.effect===null));
    assert.equal(f.layer.disposed,true); assert.equal(f.layer.container.isConnected,false); assert.equal(f.host.independentLayers.size,0);
});
test('undefined cancellation failure is preserved and cannot skip final DOM retirement',()=>{
    const f=fixture(),group=f.start(); f.error=undefined; f.failCancel=1;
    let threw=false;
    try { api.disposeIndependentAnimationGroup(group,true); } catch(error) { threw=true; assert.equal(error,undefined); }
    assert.equal(threw,true); assert.equal(f.layer.disposed,true); assert.equal(f.layer.container.isConnected,false);
    assert.deepEqual(f.natives.map(n=>n.canceled),[1,1,1]);
});
test('inactive document timeline and malformed wire payload reject before publication',()=>{
    const f=fixture(); f.timeline.currentTime=null; assert.throws(()=>f.start(),/timeline/); assert.equal(f.natives.length,0);
    f.timeline.currentTime=1000;
    for(const rows of [[],[request()[0],request()[0]],[{...request()[0],duration:0}],[{...request()[0],easing:'invalid'}]])
        assert.throws(()=>f.start(rows),/Invalid/);
    assert.equal(f.natives.length,0); assert.equal(f.layer.group,null); api.disposeIndependentLayer(f.layer);
});
test('layer coordinates stay top-left logical CSS pixels regardless of host DPR and noninteger bounds',()=>{
    const f=fixture(),pixels=api.createIndependentPixels(f.layer,48,36);
    api.publishIndependentPixels(f.layer,pixels,2.25,3.5,32,24);
    const group=f.start(request(),true);
    assert.equal(f.layer.anchor.style.left,'2.25px'); assert.equal(f.layer.anchor.style.width,'32px');
    assert.equal(f.layer.nodes.OffsetX.style.transformOrigin,'0 0');
    assert.deepEqual(f.natives[0].effect.frames,[{transform:'translateX(0px)'},{transform:'translateX(20px)'}]);
    api.disposeIndependentLayer(f.layer); assert.equal(group.disposed,true);
});
test('a stale host generation retires every group member rather than resuming old DPI pixels',()=>{
    const f=fixture(),group=f.start(request(),false); f.host.generation++;
    assert.doesNotThrow(()=>f.natives[0].onfinish()); assert.equal(group.notified,false);
    assert.throws(()=>api.pauseIndependentAnimationGroup(group),/Stale/);
    assert.equal(group.disposed,true); assert.equal(f.layer.disposed,true); assert.equal(f.host.independentLayers.size,0);
    assert.ok(f.natives.every(n=>n.effect===null && n.onfinish===null));
});
test('native tree preserves WAAPI progress while reparenting ordering clipping and replacing pixels',()=>{
    const f=fixture(),a=f.layer,b=api.createIndependentLayer(f.host),c=api.createIndependentLayer(f.host);
    for(const layer of [a,b,c]) api.publishIndependentPixels(layer,api.createIndependentPixels(layer,16,16),2,3,16,16);
    const group=f.start(request(),true),times=f.natives.map(n=>n.currentTime),effects=f.natives.map(n=>n.effect);
    api.setIndependentTree(f.host,[a,c,b],[-1,0,0],[1,1,2,10,11, 0,0,0,0,0, 0,0,0,0,0]);
    assert.equal(a.leaf.style.clipPath,'inset(2px calc(100% - 11px) calc(100% - 13px) 1px)');
    assert.equal(c.container.parentElement,a.leaf); assert.equal(b.container.parentElement,a.leaf);
    assert.deepEqual(a.leaf.children.slice(-2),[c.container,b.container]);
    assert.equal(b.container.style.left,'0px'); assert.equal(b.container.style.overflow,'visible');
    const next=api.createIndependentPixels(a,16,16); api.replaceIndependentPixels(a,next);
    assert.equal(a.canvas,next); assert.deepEqual(f.natives.map(n=>n.currentTime),times); assert.deepEqual(f.natives.map(n=>n.effect),effects);
    assert.equal(group.paused,true); assert.ok(f.natives.every(n=>n.canceled===0));
    assert.throws(()=>api.setIndependentTree(f.host,[a,b,c],[-1,2,0],Array(15).fill(0)),/Invalid/);
    assert.equal(b.parent,a);
    api.disposeIndependentLayer(a); assert.equal(b.disposed,true); assert.equal(c.disposed,true); assert.equal(f.host.independentLayers.size,0);
});
test('a failed native tree move rolls back structure and preserves the old animation targets',()=>{
    const f=fixture(),a=f.layer,b=api.createIndependentLayer(f.host);
    const group=f.start(request(),false),starts=f.natives.map(n=>n.startTime);
    api.setIndependentTree(f.host,[a,b],[-1,0],Array(10).fill(0));
    b.leaf.failAppend=f.error;
    assert.throws(()=>api.setIndependentTree(f.host,[b,a],[-1,0],Array(10).fill(0)),error=>error===f.error);
    assert.equal(b.parent,a); assert.equal(b.container.parentElement,a.leaf); assert.equal(a.parent,null);
    assert.deepEqual(f.natives.map(n=>n.startTime),starts); assert.equal(group.disposed,false);
    api.disposeIndependentLayer(a);
});
test('density replacement changes only backing pixels and keeps logical bounds and paused clocks',()=>{
    const f=fixture(),pixels=api.createIndependentPixels(f.layer,16,16);
    api.publishIndependentPixels(f.layer,pixels,2,3,16,16); const group=f.start(request(),true),times=f.natives.map(n=>n.currentTime);
    const dense=api.createIndependentPixels(f.layer,32,48);
    assert.throws(()=>api.replaceIndependentPixels(f.layer,dense),/dimensions/);
    assert.equal(f.layer.canvas,pixels); api.replaceIndependentPixels(f.layer,dense,true);
    assert.equal(f.layer.canvas,dense); assert.equal(f.layer.anchor.style.width,'16px'); assert.equal(f.layer.anchor.style.left,'2px');
    assert.deepEqual(f.natives.map(n=>n.currentTime),times); assert.equal(group.paused,true); api.disposeIndependentLayer(f.layer);
});

test('content batch keeps old pixels on invalid participant and publishes all densities without restarting WAAPI',()=>{
    const f=fixture(),a=f.layer,b=api.createIndependentLayer(f.host);
    for(const layer of [a,b]) api.publishIndependentPixels(layer,api.createIndependentPixels(layer,16,16),2,3,16,16);
    const group=f.start(request(),true),times=f.natives.map(n=>n.currentTime),effects=f.natives.map(n=>n.effect);
    const old=[a.canvas,b.canvas],next=[api.createIndependentPixels(a,32,32),api.createIndependentPixels(b,24,24)];
    assert.throws(()=>api.replaceIndependentPixelsBatch([a,a],next),/Invalid/);
    assert.deepEqual([a.canvas,b.canvas],old);
    const replace=old[1].replaceWith;
    old[1].replaceWith=()=>{ throw f.error; };
    assert.throws(()=>api.replaceIndependentPixelsBatch([a,b],next),error=>error===f.error);
    assert.deepEqual([a.canvas,b.canvas],old); assert.equal(old[0].parentNode,a.leaf);
    old[1].replaceWith=replace;
    api.replaceIndependentPixelsBatch([a,b],next);
    assert.deepEqual([a.canvas,b.canvas],next); assert.deepEqual(next.map(c=>c.width),[32,24]);
    assert.equal(api.getIndependentPixels(a),next[0]);
    assert.deepEqual(f.natives.map(n=>n.currentTime),times); assert.deepEqual(f.natives.map(n=>n.effect),effects);
    assert.equal(group.paused,true); assert.ok(f.natives.every(n=>n.canceled===0));
    api.disposeIndependentLayer(a); api.disposeIndependentLayer(b);
});

// Presentation is explicitly enabled; decorative WAAPI tests above still forbid RAF.
function presentationFixture() {
    const f = fixture(), frames = new Map(); let next = 0;
    globalThis.requestAnimationFrame = callback => { const id = ++next; frames.set(id, callback); return id; };
    globalThis.cancelAnimationFrame = id => frames.delete(id);
    globalThis.getComputedStyle = node => ({transform:node.sampleTransform ?? "none"});
    globalThis.DOMMatrixReadOnly = class Matrix {
        constructor(value) {
            this.is2D = !value?.startsWith("matrix3d");
            const v = value?.startsWith("matrix(") ? value.slice(7,-1).split(',').map(Number) : [1,0,0,1,0,0];
            [this.a,this.b,this.c,this.d,this.e,this.f] = v;
        }
        multiply(n) {
            return new Matrix(`matrix(${this.a*n.a+this.c*n.b},${this.b*n.a+this.d*n.b},${this.a*n.c+this.c*n.d},${this.b*n.c+this.d*n.d},${this.a*n.e+this.c*n.f+this.e},${this.b*n.e+this.d*n.f+this.f})`);
        }
    };
    f.tick = () => { const copy = [...frames.values()]; frames.clear(); for (const callback of copy) callback(f.timeline.currentTime); };
    f.pending = () => frames.size;
    f.pixels = () => api.createIndependentPixels(f.layer,20,10);
    api.publishIndependentPixels(f.layer,f.pixels(),2,3,20,10);
    return f;
}
test('presentation binds resolved browser matrix to the frame image version and waits for RAF',()=>{
    const f=presentationFixture();
    assert.equal(api.getIndependentContentVersion(f.layer),1);
    f.layer.nodes.OffsetX.sampleTransform='matrix(1,0,0,1,12,4)';
    assert.deepEqual(api.getIndependentPresentation(f.layer),[]); f.tick();
    let shown=api.getIndependentPresentation(f.layer);
    assert.deepEqual(shown.slice(2),[1,0,0,1,14,7,1]); assert.equal(f.pending(),0);
    api.replaceIndependentPixels(f.layer,f.pixels());
    assert.equal(api.getIndependentContentVersion(f.layer),2);
    assert.equal(api.getIndependentPresentation(f.layer)[8],1);
    f.tick(); assert.equal(api.getIndependentPresentation(f.layer)[8],2);
    api.disposeIndependentLayer(f.layer);
    assert.throws(()=>api.getIndependentPresentation(f.layer),/Stale/);
});
test('native content rollback recovers the original image version',()=>{
    const f=presentationFixture(),old=api.getIndependentPixels(f.layer);
    api.replaceIndependentPixels(f.layer,f.pixels()); assert.equal(api.getIndependentContentVersion(f.layer),2);
    api.replaceIndependentPixels(f.layer,old); assert.equal(api.getIndependentContentVersion(f.layer),1);
    api.disposeIndependentLayer(f.layer);
});
test('presentation observers do not restart paused animation or keep an idle RAF loop',()=>{
    const f=presentationFixture(); let calls=0;
    const token=api.observeIndependentPresentation(f.host,()=>{ calls++; api.getIndependentPresentation(f.layer); });
    const group=f.start(); f.tick(); assert.equal(calls,1); assert.equal(f.pending(),1);
    api.pauseIndependentAnimationGroup(group); f.tick(); assert.equal(f.pending(),0);
    const previous=calls; api.disposeIndependentPresentationObserver(token); f.tick(); assert.equal(calls,previous);
    api.disposeIndependentLayer(f.layer);
});
test('invalid native geometry fails explicitly instead of returning a model prediction',()=>{
    const f=presentationFixture(); api.getIndependentPresentation(f.layer);
    f.layer.nodes.ScaleX.sampleTransform='matrix3d(1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1)'; f.tick();
    assert.throws(()=>api.getIndependentPresentation(f.layer),/perspective/);
    api.disposeIndependentLayer(f.layer);
});

test('detached native input never keeps returning ghost geometry',()=>{
    const f=presentationFixture(); api.getIndependentPresentation(f.layer); f.tick();
    f.layer.container.remove(); api.replaceIndependentPixels(f.layer,f.pixels()); f.tick();
    assert.throws(()=>api.getIndependentPresentation(f.layer),/detached/);
    api.disposeIndependentLayer(f.layer);
});

test('late independent group retains reverse leg and pause across the handoff',()=>{
    const f=fixture();
    const group=api.startIndependentAnimationGroup(f.layer,JSON.stringify(request()),true,()=>{},170);
    f.time(1400);
    assert.deepEqual(f.natives.map(n=>n.currentTime),[170,170,170]);
    api.resumeIndependentAnimationGroup(group);
    f.time(1410);
    assert.deepEqual(f.natives.map(n=>n.currentTime),[180,180,180]);
});

test('initial startTime failure restores hidden root without retiring the tree',()=>{
    const f=fixture();
    api.setIndependentValue(f.layer,'Opacity',0);
    f.failProperty='startTime'; f.failIndex=1;
    assert.throws(()=>f.start(),f.error);
    assert.equal(f.layer.disposed,false);
    assert.equal(f.layer.group,null);
    assert.equal(Number(f.layer.nodes.Opacity.style.opacity),0);
    assert.ok(f.natives.every(n=>n.canceled===1));
    const retry=f.start();
    assert.ok(retry.members.every(m=>m.native.startTime===f.timeline.currentTime));
});

test('nested inertia observes the parent transform and keeps requesting frames',()=>{
    const f=presentationFixture(),child=api.createIndependentLayer(f.host);
    api.publishIndependentPixels(child,api.createIndependentPixels(child,10,10),1,4,10,10);
    api.setIndependentTree(f.host,[f.layer,child],[-1,0],Array(10).fill(0));
    f.layer.nodes.ScaleY.sampleTransform='matrix(1,0,0,2,0,0)';
    child.nodes.OffsetY.sampleTransform='matrix(1,0,0,1,0,-5)';
    api.observeIndependentPresentation(f.host,()=>{});
    api.startIndependentAnimationGroup(child,JSON.stringify(request()),false,()=>{});
    f.tick();
    assert.deepEqual(api.getIndependentPresentation(child).slice(2),[1,0,0,2,3,1,1]);
    assert.equal(f.pending(),1);
});
