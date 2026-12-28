import { drawingCanvas, attachHdr, resizeHdr, presentHdr, disposeHdr, requireHdrVideo } from '/Mxui.Wasm.Render/hdr-output.js';
export { initializeHdr, configureHdr } from '/Mxui.Wasm.Render/hdr-output.js';
export function publishHdr(canvas){const d=devices.get(canvas);if(d)presentHdr(d);}
import * as mesh from '/Mxui.Wasm.Render/triangle-gpu.js';
import * as workerMesh from '/Mxui.Wasm.Render/triangle-worker-client.js';
export { createMeshWorker, meshWorkerHasCapacity, recordMeshWorker, recordSceneWorker, releaseMeshWorkerFrame, disposeMeshWorker, getTransferDiagnostics,
 createMeshTransferMetrics, setMeshTransferProfiling, noteMeshTransferRestart, getMeshWorkerStatus, whenMeshWorkerReady } from '/Mxui.Wasm.Render/triangle-worker-client.js';
export { getTextGeometryJson } from '/Mxui.Wasm.Render/drawing.js';
import { notifyFirstFrame, makeTextStroke, configureTextStroke, configureTextLayoutPaint, decodeColor, mayContainColorEmoji, glyphRasterScale, readDoublePacket, createMeasuredTextLayout as measureLayout, writeTextLayoutMetrics as copyTextMetrics, disposeTextLayout as releaseLayout } from '/Mxui.Wasm.Render/drawing.js';

// Optional, pinned CanvasKit engine. Only the WebGL surface constructor is used;
// unsupported hardware is reported to the caller and never selects a CPU surface.
let kit, initialization;
let timingsEnabled = false;
// Opt-in fixed scalar accumulators. No per-command timer or retained records.
const timings = Object.fromEntries(['Packet.Decode', 'Commands.Dispatch', 'Glyph.Rasterize', 'Glyph.Upload', 'Native.Flush']
    .map(stage => [stage, {calls:0, totalMs:0}]));
export function configureTimings(enabled) { timingsEnabled = enabled === true; }
export function getTimings() {
    return {enabled:timingsEnabled, clock:'performance.now', gpuExecution:false,
        stages:Object.entries(timings).map(([stage, value]) => ({stage, ...value}))};
}
function recordTiming(stage, start, excluded=0) {
    const value=timings[stage];value.calls++;
    value.totalMs+=Math.max(0,performance.now()-start-excluded);
}
const devices = new WeakMap(), live = new Set(), budget = 64 * 1024 * 1024;
const stats = {activeDevices:0, activeSessions:0, textureBytes:0, activeTextures:0,
    activeTextLayouts:0, totalTextLayouts:0, totalFrames:0, textUploads:0, imageUploads:0,
    commandBatches:0, batchedCommands:0, contextLosses:0, activeCachedPaints:0, cachedPaintAllocations:0,
    nativePaintAllocations:0, strokePaintAllocations:0, gradientPaintAllocations:0,
    opacityPaintAllocations:0, cachedStrokePaintAllocations:0, paintCacheHits:0, paintCacheMisses:0};
function meshBytes(d) { return [...(d.meshTargets || [])].reduce((n,t)=>n+t.w*t.h*8,0); }
export function getDiagnostics() { return {...stats, backend:'Skia / CanvasKit WebGL2', fullFrameCpuUploads:0, activeMeshTargets:[...live].reduce((n,d)=>n+(d.meshTargets?.size || 0),0), meshTargetBytes:[...live].reduce((n,d)=>n+meshBytes(d),0),
    renderers:[...live].map(d => d.renderer)}; }
export function initialize() {
    return initialization ??= (async () => {
        const root = new URL('./canvaskit/', import.meta.url);
        await new Promise((resolve,reject) => {
            const script=document.createElement('script'); script.src=new URL('canvaskit.js',root).href;
            script.onload=resolve; script.onerror=()=>reject(new Error('Cannot load the local CanvasKit engine.'));
            document.head.appendChild(script);
        });
        kit=await globalThis.CanvasKitInit({locateFile:name=>new URL(name,root).href});
    })();
}
function rect(x,y,w,h) { return kit.XYWHRect(x,y,w,h); }
function color(value) {
    if(typeof value==='number') return kit.Color(value&255,(value>>>8)&255,(value>>>16)&255,(value>>>24)/255);
    // Framework colors are #RRGGBBAA; CanvasKit's CSS parser accepts that form.
    return kit.parseColorString(value);
}
function device(canvas) {
    if(!kit) throw new Error('Initialize the optional Skia GPU bridge first.');
    const d={canvas, drawingCanvas:drawingCanvas(canvas), images:new Map(), runs:new Map(), paints:new Map(), paths:new Map(), bytes:0, lost:false};
    try {
        d.context=kit.GetWebGLContext(d.drawingCanvas,{majorVersion:2,alpha:true,premultipliedAlpha:true,
            antialias:true,stencil:true,depth:false,preserveDrawingBuffer:false,failIfMajorPerformanceCaveat:true});
        if(!d.context) throw new Error('Skia requires WebGL2. Select another backend explicitly.');
        d.gr=kit.MakeWebGLContext(d.context);
        if(!d.gr) throw new Error('Skia could not create its GPU context.');
        const gl=d.drawingCanvas.getContext('webgl2');d.gl=gl;attachHdr(d);const extension=gl.getExtension('WEBGL_debug_renderer_info');
        d.renderer=gl.getParameter(extension?.UNMASKED_RENDERER_WEBGL??gl.RENDERER);
        d.measure=new OffscreenCanvas(1,1).getContext('2d');
        if(!d.measure) throw new Error('Browser text shaping is unavailable.');
        d.lostHandler=e=>{
            e.preventDefault();d.lost=true;stats.contextLosses++;
            // Retire while WebGL is still lost: cleanup must never send old
            // native resource IDs to the new context after restoration.
            releaseNativeResources(d);
        };
        d.restoredHandler=()=>{disposeCanvas(canvas);};
        d.drawingCanvas.addEventListener('webglcontextlost',d.lostHandler);
        d.drawingCanvas.addEventListener('webglcontextrestored',d.restoredHandler);
        devices.set(canvas,d);live.add(d);stats.activeDevices++;return d;
    } catch(error) { cleanup([()=>disposeHdr(d),()=>d.gr?.delete(),()=>{if(d.context)kit.deleteContext(d.context);}],error,true); }
}
function release(d,entry) {
    entry.evicted=true;
    try { entry.image.delete(); }
    finally { d.bytes-=entry.bytes;stats.textureBytes-=entry.bytes;stats.activeTextures--; }
}
function cleanup(actions, first, failed=false) {
    for (const action of actions) try { action(); } catch (error) { if(!failed){failed=true;first=error;} }
    if (failed) throw first;
}
function clearResources(d) {
    const entries=[...d.images.values(),...d.runs.values()];d.images.clear();d.runs.clear();
    const paints=[...d.paints.values()];d.paints.clear();
    const paths=[...d.paths.values()];d.paths.clear();
    cleanup([...entries.map(entry=>()=>release(d,entry)),...paints.map(paint=>()=>releasePaint(paint)),...paths.map(native=>()=>native.delete())]);
}
function releasePaint(paint) {try{paint.delete();}finally{stats.activeCachedPaints--;}}
// Cumulative successful native allocations, not retained-resource ownership or
// GPU time. Fixed scalar counters help distinguish cache reuse from temporary
// stroke/gradient/layer work without per-command timing or diagnostic objects.
function newPaint(kind) {
    const paint=new kit.Paint();stats.nativePaintAllocations++;
    if(kind==='stroke')stats.strokePaintAllocations++;
    else if(kind==='cached-stroke')stats.cachedStrokePaintAllocations++;
    else if(kind==='gradient')stats.gradientPaintAllocations++;
    else if(kind==='opacity')stats.opacityPaintAllocations++;
    return paint;
}
function strokeSettings(p,width,cap,join) {
    p.setStyle(kit.PaintStyle.Stroke);p.setStrokeWidth(width);
    p.setStrokeCap([kit.StrokeCap.Butt,kit.StrokeCap.Round,kit.StrokeCap.Square][cap]);
    p.setStrokeJoin([kit.StrokeJoin.Miter,kit.StrokeJoin.Round,kit.StrokeJoin.Bevel][join]);
}
function inkPaint(s,kind,ink,width=0,cap=0,join=0) {
    const d=check(s),key=kind==='stroke'?`${kind}:${ink}:${width}:${cap}:${join}`:kind+':'+ink;
    let paint=d.paints.get(key);if(paint){stats.paintCacheHits++;return paint;}
    stats.paintCacheMisses++;paint=newPaint(kind==='stroke'?'cached-stroke':'cache');
    try {
        paint.setAntiAlias(true);
        if(kind==='text') {
            const filter=kit.ColorFilter.MakeBlend(color(ink),kit.BlendMode.SrcIn);
            if(!filter)throw new Error('Skia glyph color-filter allocation failed.');
            try{paint.setColorFilter(filter);}finally{filter.delete();}
        } else {
            paint.setColor(color(ink));
            if(kind==='stroke')strokeSettings(paint,width,cap,join);
        }
        if(d.paints.size>=256) {
            const oldest=d.paints.keys().next().value,entry=d.paints.get(oldest);
            d.paints.delete(oldest);releasePaint(entry);
        }
    }catch(error){cleanup([()=>paint.delete()],error,true);}
    d.paints.set(key,paint);stats.activeCachedPaints++;stats.cachedPaintAllocations++;return paint;
}
function releaseNativeResources(d) {
    const meshGl=d.gl;if(d.meshTargets){for(const t of d.meshTargets)mesh.releaseTriangleTarget(t,d.lost);d.meshTargets.clear();}if(meshGl)mesh.disposeTriangles(meshGl,d.lost);
    disposeHdr(d);
    const surface=d.surface,gr=d.gr,context=d.context;
    d.surface=null;d.gr=null;d.context=0;
    cleanup([
        ()=>releaseCachedLayersOf(d),
        ()=>{if(d.lost&&gr)gr.releaseResourcesAndAbandonContext();},
        ()=>clearResources(d),()=>surface?.delete(),()=>gr?.delete(),()=>{if(context)kit.deleteContext(context);}
    ]);
}
function cacheImage(d,map,key,image,width,height,pixelBytes=4) {
    if(!image) throw new Error('Skia image allocation failed.');
    const bytes=width*height*pixelBytes;
    if(bytes>resourceBudget(d)) {image.delete();throw new Error("Skia image exceeds this host's GPU resource budget.");}
    while(d.bytes+meshBytes(d)+(d.active?.layerBytes??0)+bytes>resourceBudget(d) || map.size>=256) {
        const owner=d.runs.size?d.runs:d.images;
        const first=owner.keys().next().value;
        if(first===undefined) break;
        const entry=owner.get(first);owner.delete(first);
        try { release(d,entry); } catch(error) { image.delete();throw error; }
    }
    if(d.bytes+meshBytes(d)+(d.active?.layerBytes??0)+bytes>resourceBudget(d)) {
        image.delete();throw new Error('Skia image and active layers exceed the 64 MiB resource budget.');
    }
    const entry={image,bytes,width,height};map.set(key,entry);d.bytes+=bytes;
    stats.textureBytes+=bytes;stats.activeTextures++;return entry;
}
function check(s) {
    if(s.ended || s.d.lost)throw new Error('Skia GPU session is unavailable.');return s.d;
}
export function begin(canvas,scaleX,scaleY,width,height,damage) {
    if(damage?.length)throw new Error('Skia GPU requires complete scene frames.');
    if (![scaleX,scaleY,width,height,canvas.width,canvas.height].every(v=>Number.isFinite(v)&&v>0))
        throw new Error('Skia GPU requires finite positive frame dimensions and scale.');
    const d=devices.get(canvas)??device(canvas);
    resizeHdr(d);
    if(d.active || d.lost)throw new Error('Skia GPU context is active or lost.');
    if(!d.surface || d.width!==canvas.width || d.height!==canvas.height) {
        const previous=d.surface;d.surface=null;
        cleanup([()=>clearResources(d),()=>previous?.delete()]);
        d.surface=kit.MakeOnScreenGLSurface(d.gr,canvas.width,canvas.height,d.hdr?kit.ColorSpace.DISPLAY_P3:kit.ColorSpace.SRGB);
        if(!d.surface)throw new Error('Skia GPU surface allocation failed.');
        d.width=canvas.width;d.height=canvas.height;
    }
    // Count one is the untouched identity state of the owned surface. Every
    // frame modifies its CTM only inside this saved scope.
    if(d.dpiX!==scaleX||d.dpiY!==scaleY) {
        for(const entry of d.runs.values())release(d,entry);d.runs.clear();d.dpiX=scaleX;d.dpiY=scaleY;
    }
    const c=d.surface.getCanvas();c.restoreToCount(1);c.clear(kit.TRANSPARENT);c.save();c.scale(scaleX,scaleY);
    const s={d,c,scaleX,scaleY,width,height,ended:false,states:[],clips:[],layers:[],layerBytes:0,depth:0};
    d.active=s;stats.activeSessions++;return s;
}
export function save(s) {check(s);const state={count:s.c.getSaveCount(),clips:s.clips.length};s.c.save();s.states.push(state);s.depth++;}
export function restore(s) {check(s);const state=s.states.at(-1);if(!state||s.layers.at(-1)?.count>=state.count)throw new Error('Unbalanced Skia state.');s.c.restore();s.states.pop();s.clips.length=state.clips;s.depth--;}
export function transform(s,a,b,c,d,e,f) {check(s);s.c.concat([a,c,e,b,d,f,0,0,1]);}
export function clip(s,x,y,w,h) {
    check(s);const m=s.c.getTotalMatrix();s.c.clipRect(rect(x,y,w,h),kit.ClipOp.Intersect,false);
    if(m[1]===0&&m[3]===0&&m[0]*x+m[2]<=0&&m[4]*y+m[5]<=0&&
       m[0]*(x+w)+m[2]>=s.d.width&&m[4]*(y+h)+m[5]>=s.d.height)return;
    s.clips.push({matrix:m,area:rect(x,y,w,h),radius:0});
}
function clipRoundedRectangle(s,x,y,w,h,radius) {
    check(s);const r=Math.min(Math.max(radius,0),w/2,h/2);
    if(r<=0){clip(s,x,y,w,h);return;}
    const area=rect(x,y,w,h),m=s.c.getTotalMatrix();
    s.c.clipRRect(kit.RRectXY(area,r,r),kit.ClipOp.Intersect,true);
    s.clips.push({matrix:m,area,radius:r});
}
function withPaint(s,ink,width,action,cap=0,join=0,mutable=false) {
    check(s);
    // Cache only immutable fill/glyph/solid stroke settings. The exact width,
    // cap and join are part of the stroke key; no style quantization is applied.
    // Dash/path-effect mutation always keeps a separate temporary owner.
    if(!mutable){action(width>0?inkPaint(s,'stroke',ink,width,cap,join):inkPaint(s,'fill',ink));return;}
    const p=newPaint('stroke');
    try {p.setAntiAlias(true);p.setColor(color(ink));
        if(width>0)strokeSettings(p,width,cap,join);
        action(p);
    }finally{p.delete();}
}
export function fillRectangle(s,x,y,w,h,ink) {withPaint(s,ink,0,p=>s.c.drawRect(rect(x,y,w,h),p));}
export function fillEllipse(s,x,y,w,h,ink) {withPaint(s,ink,0,p=>s.c.drawOval(rect(x,y,w,h),p));}
export function drawLine(s,x,y,ex,ey,ink,width) {withPaint(s,ink,width,p=>s.c.drawLine(x,y,ex,ey,p));}
export function fillRoundedRectangle(s,x,y,w,h,r,ink) {withPaint(s,ink,0,p=>s.c.drawRRect(kit.RRectXY(rect(x,y,w,h),r,r),p));}
export function strokeRoundedRectangle(s,x,y,w,h,r,width,ink) {withPaint(s,ink,width,p=>s.c.drawRRect(kit.RRectXY(rect(x,y,w,h),r,r),p));}
function path(data,evenOdd) {
    const b=new kit.PathBuilder();
    try {b.setFillType(evenOdd?kit.FillType.EvenOdd:kit.FillType.Winding);
        for(let i=0;i<data.length;i+=7) switch(data[i]) {
            case 0:b.moveTo(data[i+1],data[i+2]);break;
            case 1:b.lineTo(data[i+1],data[i+2]);break;
            case 2:b.cubicTo(data[i+1],data[i+2],data[i+3],data[i+4],data[i+5],data[i+6]);break;
            case 3:b.close();break;default:throw new Error('Unknown Skia path verb.');}
        return b.detach();
    }finally{b.delete();}
}
function cachedPath(s,data,evenOdd,pathId=0) {
    const d=check(s);
    if(!(pathId>0))return {native:path(data,evenOdd),owned:true};
    const key=pathId+'|'+(evenOdd?1:0);
    let native=d.paths.get(key);
    if(native)return {native,owned:false};
    native=path(data,evenOdd);
    if(d.paths.size>=512){const first=d.paths.keys().next().value;const evicted=d.paths.get(first);d.paths.delete(first);try{evicted.delete();}catch{}}
    d.paths.set(key,native);
    return {native,owned:false};
}
export function drawPath(s,data,ink,evenOdd,width,cap=0,join=0) {
    drawPathCached(s,0,data,ink,evenOdd,width,cap,join);
}
function drawPathCached(s,pathId,data,ink,evenOdd,width,cap=0,join=0) {
    const {native,owned}=cachedPath(s,data,evenOdd,pathId);try{withPaint(s,ink,width,p=>s.c.drawPath(native,p),cap,join);}finally{if(owned)native.delete();}
}
export function clipPath(s,data,evenOdd) {
    clipPathCached(s,0,data,evenOdd);
}
function clipPathCached(s,pathId,data,evenOdd) {
    check(s);const {native,owned}=cachedPath(s,data,evenOdd,pathId);try{s.c.clipPath(native,kit.ClipOp.Intersect,true);
        s.clips.push({matrix:s.c.getTotalMatrix(),data:pathId>0?null:Array.from(data),evenOdd,pathId});}finally{if(owned)native.delete();}
}
export function strokeDashedPath(s,data,ink,width,join,dashes,offset) {
    const native=path(data,false), effect=kit.PathEffect.MakeDash(dashes,offset);
    if(!effect){native.delete();throw new Error('Skia dash allocation failed.');}
    try{withPaint(s,ink,width,p=>{p.setPathEffect(effect);s.c.drawPath(native,p);},0,join,true);}finally{effect.delete();native.delete();}
}
export function executeCommandsWithText(s,view,layouts) {executeCommands(s,view,layouts);}
export function executeCommands(s,view,layouts) {
    check(s);
    const enabled=timingsEnabled, decodeStart=enabled?performance.now():0;
    let data;
    // Validate the whole packet before issuing native calls. This isolates the
    // copy/decoding phase and prevents a malformed suffix from partly painting.
    try {
        data=readDoublePacket(s,view);const lengths=[0,0,6,4,5,5,6,0,0,4,6,7];
        for(let cursor=0;cursor<data.length;) {
            const op=data[cursor++],n=data[cursor++];
            if(!Number.isInteger(op)||op<0||op>22||op===12||!Number.isInteger(n)||n<0||cursor+n>data.length)
                throw new Error('Invalid Skia command packet.');
            if(op===7?(n<1||(n-1)%7):op===8?(n<5||(n-5)%7):
               op===13?(n<2||(n-2)%7):op===14?(n<6||(n-6)%7):
               op===15||op===16?(n!==1):
               op===17?(n<12||(n-8)%2):op===18?(n<14||(n-10)%2):
               op===19?(n<15||!Number.isInteger(data[cursor+10])||data[cursor+10]<2||n-11-data[cursor+10]*2<0||(n-11-data[cursor+10]*2)%7):
               op===20?(n<17||!Number.isInteger(data[cursor+12])||data[cursor+12]<2||n-13-data[cursor+12]*2<0||(n-13-data[cursor+12]*2)%7):
               op===21?(n!==5):op===22?(n!==1):
               lengths[op]!==n)
                throw new Error('Invalid Skia command length.');
            if(op===9&&(!Number.isInteger(data[cursor])||!layouts?.[data[cursor]]))
                throw new Error('Invalid Skia text resource.');
            cursor+=n;
        }
    } finally {if(enabled)recordTiming('Packet.Decode',decodeStart);}
    stats.commandBatches++;
    const dispatchStart=enabled?performance.now():0;
    const glyphBefore=enabled?timings['Glyph.Rasterize'].totalMs+timings['Glyph.Upload'].totalMs:0;
    try {
    for(let cursor=0;cursor<data.length;) {
        const op=data[cursor++],n=data[cursor++];
        const p=data.subarray(cursor,cursor+n);cursor+=n;
        switch(op) {
            case 0:save(s);break;case 1:restore(s);break;case 2:transform(s,p[0],p[1],p[2],p[3],p[4],p[5]);break;case 3:clip(s,p[0],p[1],p[2],p[3]);break;
            case 4:fillRectangle(s,p[0],p[1],p[2],p[3],p[4]);break;case 5:fillEllipse(s,p[0],p[1],p[2],p[3],p[4]);break;case 6:drawLine(s,p[0],p[1],p[2],p[3],p[4],p[5]);break;
            case 7:clipPath(s,p.subarray(1),!!p[0]);break;case 8:drawPath(s,p.subarray(5),p[0],!!p[1],p[2],p[3],p[4]);break;
            case 9:if(!layouts?.[p[0]])throw new Error('Invalid Skia text resource.');drawTextLayout(s,layouts[p[0]],p[1],p[2],p[3]);break;
            case 10:fillRoundedRectangle(s,p[0],p[1],p[2],p[3],p[4],p[5]);break;case 11:strokeRoundedRectangle(s,p[0],p[1],p[2],p[3],p[4],p[5],p[6]);break;
            case 13:clipPathCached(s,p[0],p.subarray(2),!!p[1]);break;
            case 14:drawPathCached(s,p[0],p.subarray(6),p[1],!!p[2],p[3],p[4],p[5]);break;
            case 15:pushOpacity(s,p[0]);break;case 16:popOpacity(s,p[0]);break;
            case 17:fillLinearGradientRectangleNumeric(s,p[0],p[1],p[2],p[3],p[4],p[5],p[6],p[7],p,8,p.length);break;
            case 18:fillRadialGradientRectangleNumeric(s,p[0],p[1],p[2],p[3],p[4],p[5],p[6],p[7],p[8],p[9],p,10,p.length);break;
            case 19:{const end=11+p[10]*2;fillLinearGradientPathNumeric(s,p[0],p.subarray(end),!!p[1],p[2],p[3],p[4],p[5],p[6],p[7],p[8],p[9],p,11,end);break;}
            case 20:{const end=13+p[12]*2;fillRadialGradientPathNumeric(s,p[0],p.subarray(end),!!p[1],p[2],p[3],p[4],p[5],p[6],p[7],p[8],p[9],p[10],p[11],p,13,end);break;}
            case 21:clipRoundedRectangle(s,p[0],p[1],p[2],p[3],p[4]);break;
            case 22:replayCachedLayer(s,p[0]);break;
            default:throw new Error('Unknown Skia command.');}
        stats.batchedCommands++;
    }
    } finally {
        if(enabled)recordTiming('Commands.Dispatch',dispatchStart,
            timings['Glyph.Rasterize'].totalMs+timings['Glyph.Upload'].totalMs-glyphBefore);
    }
}
export function createImageToken() {return {};}
// makeImageFromTextureSource/updateTextureFromSource are GPU surface APIs.
// MakeImageFromCanvasImageSource intentionally is not used: it reads a CPU canvas.
export function drawExternalImage(s,image,sx,sy,sw,sh,x,y,dw,dh) {
    const d=check(s),source=image.source??image,token=image.token??image;
    const w=image.width??source.displayWidth??source.width,h=image.height??source.displayHeight??source.height;
    requireHdrVideo(d,image);
    if(d.hdr) return drawHdrVideo(s,image,source,token,w,h,sx,sy,sw,sh,x,y,dw,dh);
    let entry=d.images.get(token);
    if(entry&&(entry.width!==w||entry.height!==h)){entry.image.delete();d.images.delete(token);d.bytes-=entry.bytes;stats.activeTextures--;stats.textureBytes-=entry.bytes;entry=null;}
    if(!entry){d.surface.flush();const native=d.surface.makeImageFromTextureSource(source,{width:w,height:h,colorType:kit.ColorType.RGBA_8888,alphaType:kit.AlphaType.Unpremul,colorSpace:kit.ColorSpace.SRGB});
        if(!native)throw Error('CanvasKit GPU video import failed');entry=cacheImage(d,d.images,token,native,w,h);entry.width=w;entry.height=h;entry.version=image.version;
        (token.releases??=new Map()).set(d,()=>{const old=d.images.get(token);if(old===entry){old.image.delete();d.images.delete(token);d.bytes-=old.bytes;stats.activeTextures--;stats.textureBytes-=old.bytes;}});stats.imageUploads++;
    }else if(entry.version!==image.version){d.surface.flush();d.surface.updateTextureFromSource(entry.image,source,false);entry.version=image.version;stats.imageUploads++;}
    s.c.drawImageRectOptions(entry.image,rect(sx,sy,sw,sh),rect(x,y,dw,dh),kit.FilterMode.Linear,kit.MipmapMode.None);d.surface.flush();return true;
}
function drawHdrVideo(s,image,source,token,w,h,sx,sy,sw,sh,x,y,dw,dh) {
    const d=s.d,gl=d.gl;let entry=d.images.get(token);
    if(!entry||entry.version!==image.version||entry.width!==w||entry.height!==h) {
        d.surface.flush();const texture=gl.createTexture();let native;
        try {
            gl.bindTexture(gl.TEXTURE_2D,texture);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
            gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);
            gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
            gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,false);
            gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.BROWSER_DEFAULT_WEBGL);
            gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA16F,w,h,0,gl.RGBA,gl.HALF_FLOAT,source);
            if(gl.getError()!==gl.NO_ERROR)throw Error('The browser cannot import this video into FP16; no 8-bit downgrade is selected.');
            d.surface._resetContext();
            native=d.surface.makeImageFromTexture(texture,{width:w,height:h,colorType:kit.ColorType.RGBA_F16,
                alphaType:kit.AlphaType.Unpremul,colorSpace:kit.ColorSpace.DISPLAY_P3});
            if(!native)throw Error('CanvasKit rejected the FP16 video texture.');
        } catch(error) {gl.deleteTexture(texture);throw error;}
        finally {gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.NONE);}
        if(entry){d.images.delete(token);release(d,entry);}
        entry=cacheImage(d,d.images,token,native,w,h,8);entry.version=image.version;stats.imageUploads++;
        (token.releases??=new Map()).set(d,()=>{const old=d.images.get(token);if(old){d.images.delete(token);release(d,old);}});
    }
    s.c.drawImageRectOptions(entry.image,rect(sx,sy,sw,sh),rect(x,y,dw,dh),kit.FilterMode.Linear,kit.MipmapMode.None);
    d.surface.flush();return true;
}
function image(s,token,rgba,w,h) {
    const d=check(s);let entry=d.images.get(token);if(entry)return entry;
    const data=new Uint8Array(w*h*4);if(rgba.copyTo)rgba.copyTo(data);else data.set(rgba);
    const native=kit.MakeImage({width:w,height:h,colorType:kit.ColorType.RGBA_8888,
        alphaType:kit.AlphaType.Unpremul,colorSpace:kit.ColorSpace.SRGB},data,w*4);
    entry=cacheImage(d,d.images,token,native,w,h);stats.imageUploads++;return entry;
}
export function drawImage(s,token,rgba,w,h,sx,sy,sw,sh,x,y,dw,dh,smoothing) {
    const entry=image(s,token,rgba,w,h);
    // Image-brush mirror tiles encode reflection as a signed destination extent.
    // Skia rectangles require ordered edges, so express reflection in the CTM.
    s.c.save();
    try {s.c.translate(x,y);s.c.scale(Math.sign(dw),Math.sign(dh));
        s.c.drawImageRectOptions(entry.image,rect(sx,sy,sw,sh),rect(0,0,Math.abs(dw),Math.abs(dh)),
            smoothing?kit.FilterMode.Linear:kit.FilterMode.Nearest,kit.MipmapMode.None);
    }finally{s.c.restore();}
}
export function fillImageBrush(s,token,rgba,iw,ih,data,hasPath,evenOdd,x,y,w,h,tiles,smoothing) {
    // Retain the borrowed image while drawing all tiles; no allocation can evict it here.
    save(s);try {if(hasPath)clipPath(s,data,evenOdd);else clip(s,x,y,w,h);
        for(let i=0;i<tiles.length;i+=8)drawImage(s,token,rgba,iw,ih,...tiles.slice(i,i+8),smoothing);
    }finally{restore(s);}
}
export function createTextMeasurementContext(canvas) {
    return {d: devices.get(canvas) ?? device(canvas), ended: false};
}
export function createTextLayout(s,...args) {
    const d=check(s),layout=measureLayout({ctx:d.measure,ended:false},...args);stats.activeTextLayouts++;stats.totalTextLayouts++;return layout;
}
export function writeTextLayoutMetrics(layout,output){copyTextMetrics(layout,output);}
export function disposeTextLayout(layout) {if(!layout.disposed){releaseLayout(layout);stats.activeTextLayouts--;}}
// Fit native-pitch glyph bitmaps, retaining linear filtering for extra transforms.
function fitGlyphOrigin(s, matrix, x, y) {
    if (Math.abs(matrix[0]-s.scaleX)>s.scaleX*0.000001 || Math.abs(matrix[3]-s.scaleY)>s.scaleY*0.000001 || matrix[1]!==0 || matrix[2]!==0)
        return [x,y];
    return [(Math.floor(matrix[0]*x+matrix[4]+0.5)-matrix[4])/matrix[0],
        (Math.floor(matrix[3]*y+matrix[5]+0.5)-matrix[5])/matrix[3]];
}
export function strokeTextLayout(s,layout,x,y,ink,width,cap,join,miter,dashOffset,dashes){drawTextLayout(s,layout,x,y,ink,makeTextStroke(width,cap,join,miter,dashOffset,dashes));}
export function drawTextLayout(s,layout,x,y,ink,stroke=null) {
    const d=check(s);if(layout.disposed)throw new Error('Disposed Skia text layout.');
    const total=s.c.getTotalMatrix(),[scaleX,scaleY]=glyphRasterScale([total[0],total[3],total[1],total[4]],s.scaleX,s.scaleY);
    save(s);try {
        if(typeof ink==="string" && !/^#[0-9a-f]{8}$/i.test(ink)) ink=decodeColor(ink);
        // The CanvasKit clip and retained mask must share a device origin.
        [x,y]=fitGlyphOrigin(s,[total[0],total[3],total[1],total[4],total[2],total[5]],x,y);
        const halo=stroke?.pad??0;clip(s,x-halo,y-halo,layout.width+halo*2,layout.height+halo*2);
        for(const line of layout.lines) {
            const ascent=line.rasterAscent??layout.ascent,height=line.rasterHeight??layout.rasterHeight;
            const left=Math.max(Math.min(0,line.inkLeft??0)-halo,-line.left-halo),right=Math.min(Math.max(line.width,line.inkRight??line.width)+halo,layout.width-line.left+halo),tile=1024/scaleX-2*(3+halo);
            if(!(tile>0))throw new Error('Skia glyph scale exceeds the tile budget.');
            const strokeKey=stroke?.key??'';
            for(let start=left;start<right;start+=tile) {
                const stop=Math.min(right,start+tile),pad=3+halo,lineText=line.nativeText??line.text;
                if(line._cachedText!==lineText||line._cachedAscent!==ascent||line._cachedHeight!==height||line._cachedFont!==layout.font) {
                    line._cachedText=lineText;line._cachedAscent=ascent;line._cachedHeight=height;line._cachedFont=layout.font;
                    line._baseIdentity=`${layout.font}|${layout.fontStretch}|${layout.letterSpacing}|${layout.language}|${line.direction}|${line.kerning}|${lineText}|${ascent}|${height}`;
                    line._potentialColorEmoji=mayContainColorEmoji(lineText);
                }
                // Preserve the browser's native emoji pixels while keeping ordinary glyph masks ink-independent.
                const rasterInk=!stroke&&line._potentialColorEmoji?(typeof ink==='number'?decodeColor(ink):ink):null;
                const identity=rasterInk?`${line._baseIdentity}|color:${rasterInk}`
                    :strokeKey?`${line._baseIdentity}|${strokeKey}`:line._baseIdentity;
                const quick=line._lastRun;
                let run=quick&&quick.d===d&&!quick.evicted&&quick.identity===identity&&quick.scaleX===scaleX&&quick.scaleY===scaleY&&quick.start===start&&quick.stop===stop?quick:null;
                if(!run) {
                    // Keep the glyph tile independent of line-height leading.
                    const key=`${identity}|${scaleX}|${scaleY}|${start}|${stop}`;
                    run=d.runs.get(key);
                    if(!run) {
                        for(const [k,old]of d.runs)if(old.identity===identity&&(old.scaleX!==scaleX||old.scaleY!==scaleY)) {d.runs.delete(k);release(d,old);}
                        const w=Math.ceil((stop-start+pad*2)*scaleX),h=Math.ceil((height+pad*2)*scaleY);
                        if(w>1024||h>1024)throw new Error('Skia glyph tile exceeds 1024 physical pixels.');
                        const enabled=timingsEnabled, rasterStart=enabled?performance.now():0;
                        let mask;
                        try {
                            mask=new OffscreenCanvas(w,h);const c=mask.getContext('2d');
                            c.scale(scaleX,scaleY);const fontScale=configureTextLayoutPaint(c,layout,rasterInk??'white',stroke);c.direction=line.direction;c.fontKerning=line.kerning;if(stroke)c.strokeText(lineText,(pad-start)*fontScale,(pad+ascent)*fontScale);else c.fillText(lineText,(pad-start)*fontScale,(pad+ascent)*fontScale);
                        } finally {if(enabled)recordTiming('Glyph.Rasterize',rasterStart);}
                        const uploadStart=enabled?performance.now():0;
                        try {run=cacheImage(d,d.runs,key,d.surface.makeImageFromTextureSource(mask),w,h);Object.assign(run,{d,identity,scaleX,scaleY,start,stop,evicted:false});stats.textUploads++;}
                        finally {if(enabled)recordTiming('Glyph.Upload',uploadStart);}
                    }
                    line._lastRun=run;
                }
                const matrix=total;
                const [gx,gy]=fitGlyphOrigin(s,[matrix[0],matrix[3],matrix[1],matrix[4],matrix[2],matrix[5]],
                    x+line.left+start-pad,y+line.baseline-ascent-pad);
                const p=rasterInk?inkPaint(s,'fill','#ffffffff'):inkPaint(s,'text',ink);
                s.c.save();
                try {
                    // Keep outer sampling gutters without overlapping adjacent slices.
                    const leading=start===left?3:0,trailing=stop===right?3:0;
                    s.c.clipRect(rect(x+line.left+start-leading,y-halo,stop-start+leading+trailing,layout.height+halo*2),kit.ClipOp.Intersect,false);
                    // Preserve the rounded-up physical mask extent: never squash it
                    // into the requested logical region and resample the glyphs.
                    s.c.drawImageRectOptions(run.image,rect(0,0,run.width,run.height),
                        rect(gx,gy,run.width/scaleX,run.height/scaleY),
                        kit.FilterMode.Linear,kit.MipmapMode.None,p);
                }finally{s.c.restore();}
            }
        }
    }finally{restore(s);}
}
export function drawText(s,text,x,y,ink,family,size,bold,italic) {
    const layout=createTextLayout(s,text,family,size,bold,italic,Infinity,Infinity,0,0,0,0,0,0,null);
    try{drawTextLayout(s,layout,x,y,ink);}finally{disposeTextLayout(layout);}
}
function stops(data) {const entries=data.split(';').map(v=>v.split(','));return [entries.map(v=>color(v[1])),entries.map(v=>+v[0])];}
function stopsNumeric(data,start,end) {
    const count=(end-start)/2,colors=new Array(count),positions=new Array(count);
    for(let i=0,j=start;i<count;i++,j+=2){positions[i]=data[j];colors[i]=color(data[j+1]);}
    return [colors,positions];
}
function gradient(s,data,evenOdd,x,y,w,h,shader,pathId=0) {
    const p=newPaint('gradient');let native,owned=false;
    try {check(s);if(!shader)throw new Error('Skia gradient allocation failed.');p.setShader(shader);p.setAntiAlias(true);
        if(data||pathId>0){({native,owned}=cachedPath(s,data,evenOdd,pathId));s.c.drawPath(native,p);}else s.c.drawRect(rect(x,y,w,h),p);
    }finally{if(owned)native?.delete();p.delete();shader?.delete();}
}
export function fillLinearGradientRectangle(s,x,y,w,h,sx,sy,ex,ey,data) {
    const [colors,positions]=stops(data);gradient(s,null,false,x,y,w,h,kit.Shader.MakeLinearGradient([sx,sy],[ex,ey],colors,positions,kit.TileMode.Clamp));
}
function fillLinearGradientRectangleNumeric(s,x,y,w,h,sx,sy,ex,ey,data,start,end) {
    const [colors,positions]=stopsNumeric(data,start,end);gradient(s,null,false,x,y,w,h,kit.Shader.MakeLinearGradient([sx,sy],[ex,ey],colors,positions,kit.TileMode.Clamp));
}
export function fillLinearGradientPath(s,data,evenOdd,x,y,w,h,sx,sy,ex,ey,stopData) {
    const [colors,positions]=stops(stopData);gradient(s,data,evenOdd,x,y,w,h,kit.Shader.MakeLinearGradient([sx,sy],[ex,ey],colors,positions,kit.TileMode.Clamp));
}
function fillLinearGradientPathNumeric(s,pathId,data,evenOdd,x,y,w,h,sx,sy,ex,ey,stopData,start,end) {
    const [colors,positions]=stopsNumeric(stopData,start,end);gradient(s,data,evenOdd,x,y,w,h,kit.Shader.MakeLinearGradient([sx,sy],[ex,ey],colors,positions,kit.TileMode.Clamp),pathId);
}
function radialColors(cx,cy,ox,oy,rx,ry,colors,positions) {
    return kit.Shader.MakeTwoPointConicalGradient([(ox-cx)/rx,(oy-cy)/ry],0,[0,0],1,colors,positions,kit.TileMode.Clamp,[rx,0,cx,0,ry,cy,0,0,1]);
}
function radial(cx,cy,ox,oy,rx,ry,data) {const [colors,positions]=stops(data);return radialColors(cx,cy,ox,oy,rx,ry,colors,positions);}
export function fillRadialGradientRectangle(s,x,y,w,h,cx,cy,ox,oy,rx,ry,data) {gradient(s,null,false,x,y,w,h,radial(cx,cy,ox,oy,rx,ry,data));}
function fillRadialGradientRectangleNumeric(s,x,y,w,h,cx,cy,ox,oy,rx,ry,data,start,end) {const [colors,positions]=stopsNumeric(data,start,end);gradient(s,null,false,x,y,w,h,radialColors(cx,cy,ox,oy,rx,ry,colors,positions));}
export function fillRadialGradientPath(s,data,evenOdd,x,y,w,h,cx,cy,ox,oy,rx,ry,stopData) {gradient(s,data,evenOdd,x,y,w,h,radial(cx,cy,ox,oy,rx,ry,stopData));}
function fillRadialGradientPathNumeric(s,pathId,data,evenOdd,x,y,w,h,cx,cy,ox,oy,rx,ry,stopData,start,end) {const [colors,positions]=stopsNumeric(stopData,start,end);gradient(s,data,evenOdd,x,y,w,h,radialColors(cx,cy,ox,oy,rx,ry,colors,positions),pathId);}
// Native GPU image filters. Source bounds are local and must conservatively
// contain the subtree; output clipping never discards offscreen filter input.
function filterScale(m) {
    const [a,c,,b,d]=m,trace=a*a+b*b+c*c+d*d,det=a*d-b*c;
    return Math.sqrt((trace+Math.sqrt(Math.max(0,trace*trace-4*det*det)))/2);
}
function mappedRect(m,x,y,w,h) {
    const points=[[x,y],[x+w,y],[x,y+h],[x+w,y+h]].map(([x,y])=>[m[0]*x+m[1]*y+m[2],m[3]*x+m[4]*y+m[5]]);
    return [Math.min(...points.map(p=>p[0])),Math.min(...points.map(p=>p[1])),Math.max(...points.map(p=>p[0])),Math.max(...points.map(p=>p[1]))];
}
function setMatrix(c,m) {
    const v=c.getTotalMatrix(),det=v[0]*v[4]-v[1]*v[3];
    if(!Number.isFinite(det)||det===0)throw new Error('Invalid Skia filter transform.');
    c.concat([v[4]/det,-v[1]/det,(v[1]*v[5]-v[4]*v[2])/det,-v[3]/det,v[0]/det,(v[3]*v[2]-v[0]*v[5])/det,0,0,1]);
    c.concat(m);
}
function reapplySourceClips(s) {
    const matrix=s.c.getTotalMatrix();let first,failed=false;
    try {for(const entry of s.clips) {
        setMatrix(s.c,entry.matrix);
        if(entry.area){if(entry.radius>0)s.c.clipRRect(kit.RRectXY(entry.area,entry.radius,entry.radius),kit.ClipOp.Intersect,true);else s.c.clipRect(entry.area,kit.ClipOp.Intersect,false);}
        else {const {native,owned}=cachedPath(s,entry.data,entry.evenOdd,entry.pathId);try{s.c.clipPath(native,kit.ClipOp.Intersect,true);}finally{if(owned)native.delete();}}
    }}catch(error){first=error;failed=true;}
    cleanup([()=>{if(s.clips.length)setMatrix(s.c,matrix);}],first,failed);
}
function admitLayer(s,bytes,limit) {
    if(!Number.isSafeInteger(bytes)||bytes<0||!Number.isFinite(limit)||limit<=0||bytes>limit||
       s.layers.length>=16||s.layerBytes+bytes>resourceBudget(s.d))throw new Error('Skia effect layer budget exceeded.');
    while(s.d.bytes+meshBytes(s.d)+s.layerBytes+bytes>resourceBudget(s.d)) {
        const owner=s.d.runs.size?s.d.runs:s.d.images,first=owner.keys().next().value;
        if(first===undefined)throw new Error('Skia effect layer budget exceeded.');
        const entry=owner.get(first);owner.delete(first);release(s.d,entry);
    }
}
function pushNativeLayer(s,kind,bytes,limit,paint,bounds) {
    admitLayer(s,bytes,limit);
    const count=s.c.getSaveCount();
    try {
        s.c.saveLayer(paint,bounds);if(kind==='effect')reapplySourceClips(s);
        s.layers.push({kind,count,bytes,depth:s.depth,clips:s.clips.length});s.layerBytes+=bytes;
    }catch(error){cleanup([()=>s.c.restoreToCount(count)],error,true);}
}
export function pushGpuRasterEffect(s,kind,sigma,dx,dy,ink,bounded=false,x=0,y=0,w=0,h=0,limit=budget) {
    check(s);
    if(![sigma,dx,dy,x,y,w,h,limit].every(Number.isFinite)||sigma<0||w<0||h<0||![0,1].includes(kind))
        throw new Error('Invalid Skia raster effect.');
    const m=s.c.getTotalMatrix(),physicalSigma=sigma*filterScale(m);
    if(!Number.isFinite(physicalSigma)||physicalSigma>512)throw new Error('Skia blur supports at most 512 physical pixels of sigma.');
    let bytes;
    if(bounded) {
        const area=mappedRect(m,x,y,w,h),pad=Math.ceil(3*physicalSigma);
        const ox=kind===1?m[0]*dx+m[1]*dy:0,oy=kind===1?m[3]*dx+m[4]*dy:0;
        const left=Math.floor(area[0]-pad+Math.min(0,ox)),top=Math.floor(area[1]-pad+Math.min(0,oy));
        const right=Math.ceil(area[2]+pad+Math.max(0,ox)),bottom=Math.ceil(area[3]+pad+Math.max(0,oy));
        bytes=Math.max(0,right-left)*Math.max(0,bottom-top)*8;
    }else bytes=s.d.width*s.d.height*8;
    // Validate before constructing native handles or modifying canvas state.
    admitLayer(s,bytes,limit);
    const filter=kind===0?kit.ImageFilter.MakeBlur(sigma,sigma,kit.TileMode.Decal,null):
        kit.ImageFilter.MakeDropShadow(dx,dy,sigma,sigma,color(ink),null);
    if(!filter)throw new Error('Skia image-filter allocation failed.');
    let p,first,failed=false,pushed=false;
    try {p=newPaint('effect');p.setImageFilter(filter);pushNativeLayer(s,'effect',bytes,limit,p,bounded?rect(x,y,w,h):null);pushed=true;}
    catch(error){first=error;failed=true;}
    try{cleanup([()=>p?.delete(),()=>filter.delete()],first,failed);}
    catch(error){
        // A failed temporary release also fails the managed scope creation.
        // Retire its native layer so a later frame/state does not inherit it.
        if(pushed)cleanup([()=>popNativeLayer(s,'effect')],error,true);
        throw error;
    }
}
// Legacy CSS barrier retained for direct callers; managed Skia uses typed local values.
export function pushRasterEffect(s,filter,bounded=false,x=0,y=0,w=0,h=0,limit=budget) {
    const blur=/^blur\(([\d.e+-]+)px\)$/.exec(filter),shadow=/^drop-shadow\(([\d.e+-]+)px ([\d.e+-]+)px ([\d.e+-]+)px (#[\da-f]{8})\)$/i.exec(filter);
    if(!blur&&!shadow)throw new Error('Unsupported Skia raster effect.');
    pushGpuRasterEffect(s,blur?0:1,+(blur?.[1]??shadow[3])/Math.max(s.scaleX,s.scaleY),
        shadow?+shadow[1]/s.scaleX:0,shadow?+shadow[2]/s.scaleY:0,shadow?.[4]??'#00000000',bounded,x,y,w,h,limit);
}
function popNativeLayer(s,kind) {
    check(s);const entry=s.layers.at(-1);
    if(!entry||entry.kind!==kind||entry.depth!==s.depth)throw new Error('Skia layer scopes must close in order.');
    s.layers.pop();s.layerBytes-=entry.bytes;s.clips.length=entry.clips;s.c.restoreToCount(entry.count);
}
export function popRasterEffect(s) {popNativeLayer(s,'effect');}
export function pushOpacity(s,opacity) {
    check(s);const bounds=s.c.getDeviceClipBounds(),bytes=Math.max(0,bounds[2]-bounds[0])*Math.max(0,bounds[3]-bounds[1])*(s.d.hdr?8:4);
    const limit=resourceBudget(s.d);admitLayer(s,bytes,limit);
    const p=newPaint('opacity');let first,failed=false,pushed=false;
    try{p.setAlphaf(opacity);pushNativeLayer(s,'opacity',bytes,limit,p,null);pushed=true;}
    catch(error){first=error;failed=true;}
    try{cleanup([()=>p.delete()],first,failed);}
    catch(error){if(pushed)cleanup([()=>popNativeLayer(s,'opacity')],error,true);throw error;}
}
export function popOpacity(s,opacity) {popNativeLayer(s,'opacity');}
export function pushTextMask(s,x,y,w,h) {
    check(s);if(![x,y,w,h].every(Number.isFinite)||w<0||h<0)throw new Error('Invalid text paint bounds.');
    const area=mappedRect(s.c.getTotalMatrix(),x,y,w,h),pixels=Math.ceil(Math.max(0,area[2]-area[0]))*Math.ceil(Math.max(0,area[3]-area[1]));
    if(pixels>4*1024*1024)throw new Error('Text paint mask exceeds its 4-megapixel budget.');
    const paint=newPaint('text-mask');
    try{pushNativeLayer(s,'text-paint',pixels*8,resourceBudget(s.d),paint,rect(x,y,w,h));s.layers.at(-1).textBounds=[x,y,w,h];}
    finally{paint.delete();}
}
export function beginTextMask(s) {
    check(s);const entry=s.layers.at(-1);if(!entry||entry.kind!=='text-paint'||entry.depth!==s.depth)throw new Error('No text paint layer.');
    const paint=newPaint('text-alpha');
    try{paint.setBlendMode(kit.BlendMode.DstIn);pushNativeLayer(s,'text-alpha',entry.bytes,resourceBudget(s.d),paint,rect(...entry.textBounds));}
    finally{paint.delete();}
}
export function popTextMask(s){cleanup([()=>popNativeLayer(s,'text-alpha'),()=>popNativeLayer(s,'text-paint')]);}
export function end(s) {
    if(s.ended||s.ending)return;s.ending=true;
    // An aborted frame may still be recording: return to the surface canvas before unwinding.
    for(let i=s.layers.length-1;i>=0;i--){const e=s.layers[i];if(e.kind==='pixels'){s.c=e.parent;s.clips=e.outerClips;try{e.surface.delete();}catch{}}else if(e.kind==='cache'){s.c=e.parent;s.clips=e.outerClips;try{e.recorder.delete();}catch{}}}
    let first,failed=false;
    try{check(s);if(s.depth||s.layers.length)throw new Error('Unbalanced Skia GPU session.');s.c.restoreToCount(1);
        const enabled=timingsEnabled,start=enabled?performance.now():0;
        try{s.d.surface.flush();stats.totalFrames++;}finally{if(enabled)recordTiming('Native.Flush',start);}}
    catch(error){first=error;failed=true;}
    cleanup([()=>s.c.restoreToCount(1),()=>{
        s.ended=true;s.ending=false;s.d.active=null;s.layers=[];s.states=[];s.clips=[];s.commandScratch=null;s.layerBytes=0;stats.activeSessions--;
    }],first,failed);
    notifyFirstFrame(s.d.canvas);
}
export function disposeCanvas(canvas) {
    const d=devices.get(canvas);if(!d)return;
    if(d.active)throw new Error('Cannot dispose an active Skia GPU canvas.');
    // Detach ownership first. A native delete failure must not retain callbacks,
    // skip other resources or cause counters to be returned twice on retry.
    devices.delete(canvas);live.delete(d);stats.activeDevices--;
    cleanup([
        ()=>d.drawingCanvas.removeEventListener('webglcontextlost',d.lostHandler),
        ()=>d.drawingCanvas.removeEventListener('webglcontextrestored',d.restoredHandler),
        ()=>releaseNativeResources(d)
    ]);
}

export function createMeshTarget(canvas,w,h){const d=devices.get(canvas);if(!d?.surface)throw Error('Create mesh inside Skia drawing frame');d.surface.flush();const gl=d.gl;d.meshTargets??=new Set();if(meshBytes(d)+w*h*8>48*1024*1024 || d.bytes+(d.active?.layerBytes??0)+meshBytes(d)+w*h*8>budget)throw Error('Mesh target budget exceeded');const t=mesh.createTriangleTarget(gl,w,h);t.owner=d;d.meshTargets.add(t);d.surface._resetContext();return t;}
export function disposeMeshTarget(t){if(t.owner.meshTargets?.delete(t))mesh.releaseTriangleTarget(t,t.owner.lost);}
export function renderMesh(t,json,transparent){const d=t.owner;if(d.lost||!d.surface)throw Error('Stale CanvasKit mesh target');d.surface.flush();try{mesh.renderTriangles(t,json,transparent);}finally{d.surface._resetContext();}}
export function renderScene(t,bytes,transparent){const d=t.owner;if(d.lost||!d.surface)throw Error('Stale CanvasKit scene3D target');d.surface.flush();try{mesh.renderSceneBinary(t,bytes,transparent);}finally{d.surface._resetContext();}}
export function drawMesh(s,t,x,y,w,h){check(s);const d=s.d;if(t.owner!==d||t.disposed)throw Error('Foreign Skia mesh target');
 if(!t.image)t.image=d.surface.makeImageFromTexture(t.texture,{width:t.w,height:t.h,colorType:kit.ColorType.RGBA_8888,alphaType:kit.AlphaType.Premul,colorSpace:kit.ColorSpace.SRGB});if(!t.image)throw Error('CanvasKit mesh import failed');
 // Imported GL texture is bottom-left. Flip once in the local sampling transform.
 const count=s.c.getSaveCount();s.c.save();try{s.c.translate(x,y+h);s.c.scale(1,-1);s.c.drawImageRectOptions(t.image,rect(0,0,t.w,t.h),rect(0,0,w,h),kit.FilterMode.Linear,kit.MipmapMode.None);}finally{s.c.restoreToCount(count);}d.surface.flush();}

export function getMeshDiagnostics(canvas){return mesh.getTriangleDiagnostics(devices.get(canvas)?.gl??canvas.getContext('webgl2'));}
export function importMeshWorkerFrame(client,frame,target){
 const d=target.owner;if(!d.surface||d.lost||target.disposed||devices.get(d.canvas)!==d)throw Error('Stale CanvasKit worker mesh');
 d.surface.flush();try{workerMesh.consumeMeshWorkerFrame(client,frame,target,bitmap=>workerMesh.uploadMeshBitmap(target,bitmap));}
 finally{d.surface._resetContext();}
}

function resourceBudget(d){return d.hdr?256*1024*1024:budget;}
// 3D projection: CanvasKit applies the perspective matrix natively as a layer image filter (same as desktop Skia).
export function pushProjection(s,m,bounded=false,x=0,y=0,w=0,h=0,limit=budget) {
    check(s);
    if(m?.length!==9||![...m,x,y,w,h,limit].every(Number.isFinite)||w<0||h<0)throw new Error('Invalid Skia projection.');
    let bytes;
    if(bounded){const area=mappedRect(s.c.getTotalMatrix(),x,y,w,h);bytes=Math.max(0,Math.ceil(area[2])-Math.floor(area[0]))*Math.max(0,Math.ceil(area[3])-Math.floor(area[1]))*8;}
    else bytes=s.d.width*s.d.height*8;
    admitLayer(s,bytes,limit);
    const filter=kit.ImageFilter.MakeMatrixTransform([m[0],m[3],m[6],m[1],m[4],m[7],m[2],m[5],m[8]],{filter:kit.FilterMode.Linear,mipmap:kit.MipmapMode.None},null);
    if(!filter)throw new Error('Skia image-filter allocation failed.');
    let p,first,failed=false,pushed=false;
    try{p=newPaint('effect');p.setImageFilter(filter);pushNativeLayer(s,'effect',bytes,limit,p,bounded?rect(x,y,w,h):null);pushed=true;}
    catch(error){first=error;failed=true;}
    try{cleanup([()=>p?.delete(),()=>filter.delete()],first,failed);}
    catch(error){if(pushed)cleanup([()=>popNativeLayer(s,'effect')],error,true);throw error;}
}
export function popProjection(s) {popNativeLayer(s,'effect');}
// Blend layers (opacity mask, element / image blend modes): a SaveLayer whose paint carries the opacity and the blend
// mode; CanvasKit composites natively on restore. Modes are DrawingBlendMode ordinals.
const blendModes=['SrcOver','Src','Dst','DstOver','SrcIn','DstIn','SrcOut','DstOut','SrcATop','DstATop','Xor','Plus','Screen','Overlay',
    'Darken','Lighten','ColorDodge','ColorBurn','HardLight','SoftLight','Difference','Exclusion','Multiply','Hue','Saturation','Color','Luminosity'];
export function pushBlendLayer(s,opacity,mode,bounded=false,x=0,y=0,w=0,h=0,limit=budget) {
    check(s);
    if(![opacity,x,y,w,h,limit].every(Number.isFinite)||opacity<0||opacity>1||w<0||h<0||!(mode>=0&&mode<blendModes.length))throw new Error('Invalid Skia blend layer.');
    let bytes;
    if(bounded){const area=mappedRect(s.c.getTotalMatrix(),x,y,w,h);bytes=Math.max(0,Math.ceil(area[2])-Math.floor(area[0]))*Math.max(0,Math.ceil(area[3])-Math.floor(area[1]))*(s.d.hdr?8:4);}
    else{const b=s.c.getDeviceClipBounds();bytes=Math.max(0,b[2]-b[0])*Math.max(0,b[3]-b[1])*(s.d.hdr?8:4);}
    admitLayer(s,bytes,limit);
    let p,first,failed=false,pushed=false;
    try{p=newPaint('blend');p.setAlphaf(opacity);p.setBlendMode(kit.BlendMode[blendModes[mode]]);pushNativeLayer(s,'blend',bytes,limit,p,bounded?rect(x,y,w,h):null);pushed=true;}
    catch(error){first=error;failed=true;}
    try{cleanup([()=>p?.delete()],first,failed);}
    catch(error){if(pushed)cleanup([()=>popNativeLayer(s,'blend')],error,true);throw error;}
}
export function popBlendLayer(s) {popNativeLayer(s,'blend');}
// Retained subtree layers (CacheMode / BitmapCache): the subtree is recorded into an SkPicture under the current device
// scale and replayed (with that scale undone) while its content epoch is unchanged, also under a changed translation,
// opacity or projection. A device-scale change of more than 1% records again, so glyph rasters stay sharp. Pictures may
// reference images of their GPU context: they belong to that device and are released with its native resources. The
// source-clip list is set aside while recording (its entries belong to the parent canvas).
const cachedLayers=new Map();
function deviceScale(m){return [Math.hypot(m[0],m[3]),Math.hypot(m[1],m[4])];}
function drawPicture(s,e){s.c.save();try{s.c.scale(1/e.sx,1/e.sy);s.c.drawPicture(e.picture);}finally{s.c.restore();}}
function replayCachedLayer(s,id){const d=check(s),e=cachedLayers.get(id);if(!e||e.d!==d)throw new Error('Missing Skia cached layer.');drawPicture(s,e);}
export function tryDrawCachedLayer(s,id,epoch,slot){return tryDrawCachedLayerWithReason(s,id,epoch,slot)===0;}
// Shared diagnostic protocol: 0 replayed, 1 missing, 2 epoch, 3 slot, 4 raster scale, 5 host.
export function tryDrawCachedLayerWithReason(s,id,epoch,slot){
    const d=check(s),e=cachedLayers.get(id);
    if(!e)return 1;
    if(e.d!==d)return 5;
    if(e.epoch!==epoch)return 2;
    if(e.slot!==slot)return 3;
    const [sx,sy]=deviceScale(s.c.getTotalMatrix());
    if(Math.abs(sx-e.sx)>e.sx*.01||Math.abs(sy-e.sy)>e.sy*.01)return 4;
    drawPicture(s,e);return 0;
}
export function pushCachedLayer(s,id,epoch,slot,x,y,w,h,limit=budget){
    const d=check(s);
    if(![x,y,w,h,limit].every(Number.isFinite)||w<0||h<0)throw new RangeError('Invalid cached layer bounds.');
    let [sx,sy]=deviceScale(s.c.getTotalMatrix());if(!(sx>1e-6&&sy>1e-6&&Number.isFinite(sx)&&Number.isFinite(sy)))sx=sy=1;
    if(Math.max(1,Math.ceil(w*sx))*Math.max(1,Math.ceil(h*sy))*(d.hdr?8:4)>Math.min(limit,resourceBudget(d))||s.layers.length>=16)
        throw new Error('Skia cached layer budget exceeded.');
    const recorder=new kit.PictureRecorder();
    try{
        // The cull rectangle is in recorded (scaled) units: replay quick-rejects against it.
        const canvas=recorder.beginRecording(rect(x*sx,y*sy,w*sx,h*sy));canvas.scale(sx,sy);
        s.layers.push({kind:'cache',count:0,bytes:0,depth:s.depth,parent:s.c,outerClips:s.clips,recorder,id,epoch,slot,sx,sy});
        s.c=canvas;s.clips=[];
    }catch(error){cleanup([()=>recorder.delete()],error,true);}
}
function closeCachedLayer(s){
    const e=s.layers.pop();s.c=e.parent;s.clips=e.outerClips;
    try{return e.recorder.finishRecordingAsPicture();}finally{e.recorder.delete();}
}
export function popCachedLayer(s,retain=true){
    check(s);const e=s.layers.at(-1);
    if(!e||e.kind!=='cache'||e.depth!==s.depth)throw new Error('Skia layer scopes must close in order.');
    const picture=closeCachedLayer(s);
    if(!picture)throw new Error('Skia picture recording failed.');
    const entry={d:s.d,picture,epoch:e.epoch,slot:e.slot,sx:e.sx,sy:e.sy};
    try{drawPicture(s,entry);}catch(error){cleanup([()=>picture.delete()],error,true);}
    if(!retain){picture.delete();return;}
    const old=cachedLayers.get(e.id);cachedLayers.set(e.id,entry);
    if(old&&old.picture!==picture)old.picture.delete();
}
export function releaseCachedLayer(id){const e=cachedLayers.get(id);cachedLayers.delete(id);e?.picture.delete();}
function releaseCachedLayersOf(d){
    const owned=[];for(const [id,e] of cachedLayers)if(e.d===d){cachedLayers.delete(id);owned.push(e);}
    cleanup(owned.map(e=>()=>e.picture.delete()));
}
export function getCachedLayerCount(){return cachedLayers.size;}

export function pushPixelLayer(s,bounded,x,y,w,h,limit) {
    check(s);
    const m=s.c.getTotalMatrix();
    const b=bounded?mappedRect(m,x,y,w,h):[0,0,s.d.width,s.d.height];
    const left=Math.floor(b[0]), top=Math.floor(b[1]);
    const width=Math.max(1,Math.ceil(b[2])-left), height=Math.max(1,Math.ceil(b[3])-top);
    const bytes=width*height*16;
    admitLayer(s,bytes,limit);
    const info={width,height,colorType:kit.ColorType.RGBA_8888,alphaType:kit.AlphaType.Premul,colorSpace:kit.ColorSpace.SRGB};
    const surface=s.d.surface.makeSurface(info);
    if(!surface) throw new Error('Cannot allocate a Skia pixel layer.');
    try {
        const c=surface.getCanvas();
        c.clear(kit.TRANSPARENT); c.translate(-left,-top); c.concat(m);
        s.layers.push({kind:'pixels',depth:s.depth,parent:s.c,outerClips:s.clips,surface,info,left,top,bytes});
        s.c=c;s.clips=[];s.layerBytes+=bytes;
        return [width,height,Math.sqrt(Math.abs(m[0]*m[4]-m[1]*m[3])) || 1];
    } catch(error) { surface.delete();throw error; }
}
function pixelEntry(s) {
    check(s);
    const e=s.layers.at(-1);
    if(e?.kind!=='pixels'||e.depth!==s.depth) throw new Error('Unbalanced Skia pixel layer.');
    return e;
}
export function readPixelLayer(s,destination) {
    const e=pixelEntry(s);
    e.surface.flush();
    const bytes=s.c.readPixels(0,0,e.info);
    if(!bytes) throw new Error('Cannot read Skia pixel layer.');
    destination.set(bytes);
}
export function popPixelLayer(s,pixels) {
    const e=pixelEntry(s);
    s.layers.pop();s.c=e.parent;s.clips=e.outerClips;s.layerBytes-=e.bytes;
    e.surface.delete();
    if(!pixels.length) return;
    const bytes=new Uint8Array(e.info.width*e.info.height*4);
    if(pixels.copyTo) pixels.copyTo(bytes);else bytes.set(pixels);
    const image=kit.MakeImage(e.info,bytes,e.info.width*4);
    if(!image) throw new Error('Cannot upload Skia pixel layer.');
    s.c.save();
    try {
        setMatrix(s.c,[1,0,0,0,1,0,0,0,1]);
        s.c.drawImage(image,e.left,e.top);
    } finally { s.c.restore();image.delete(); }
}
