import test from 'node:test';
import {triangleModuleUrl,workerModuleUrl,hdrModuleUrl} from './mesh-module.mjs';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
const url=new URL('../../Bridges/Mxui.Wasm.Render.Skia/wwwroot/skia-gpu.js',import.meta.url);
const original=await readFile(url,'utf8');
let serial=0;
async function fixture(options={}) {
    const calls=[],deleted=[],failure={};let count=1;
    let ticks=0, clockReads=0;
    const clock={now(){clockReads++;return ticks;}};
    globalThis.mxuiTestClock=clock;
    const native=kind=>({delete(){deleted.push(kind);if(Object.hasOwn(failure,kind))throw failure[kind];},
        releaseResourcesAndAbandonContext(){deleted.push('abandon');}});
    const c={restoreToCount(n){calls.push(['restoreToCount',n]);failure.onRestore?.();if(failure.restore)throw failure.restore;count=n;},
        clear(){},save(){if(failure.save)throw failure.save;count++;},restore(){count--;},scale(...p){calls.push(['scale',...p]);},
        translate(...p){calls.push(['translate',...p]);},getSaveCount(){return count;},concat(){},saveLayer(p,bounds){if(failure.saveLayer)throw failure.saveLayer;calls.push(['layer',bounds,p.imageFilter]);count++;},
        getDeviceClipBounds(){return failure.clipBounds??[0,0,canvas.width,canvas.height];},
        getTotalMatrix(){return failure.matrix??[1,0,0,0,1,0,0,0,1];},clipRect(){},drawRect(rect,paint){ticks++;calls.push(['rectangle',...rect,paint.color]);},
        drawLine(...args){calls.push(['line',...args]);if(failure.draw)throw failure.draw;},
        drawPath(path,paint){calls.push(['path',paint]);if(failure.draw)throw failure.draw;},
        drawImageRectOptions(image,source,destination,filter,mipmap,paint){ticks++;calls.push(['image',...destination]);
            if(paint)calls.push(['imagePaint',paint]);if(failure.draw)throw failure.draw;}};
    class Paint {
        constructor(){calls.push(['paint']);}
        setAlphaf(){}setAntiAlias(){}setColor(value){this.color=value;}setColorFilter(value){this.filter=value;}
        setStyle(value){this.style=value;}setStrokeWidth(value){this.width=value;}
        setStrokeCap(value){this.cap=value;}setStrokeJoin(value){this.join=value;}
        setPathEffect(value){this.effect=value;}setImageFilter(value){this.imageFilter=value;}
        delete(){deleted.push('paint');if(failure.paint)throw failure.paint;}
    }
    const kit={GetWebGLContext:()=>1,MakeWebGLContext:()=>native('context'),deleteContext(){deleted.push('webgl');},
        MakeOnScreenGLSurface:(gr,w,h,space)=>{calls.push(['rootSpace',space]);return {...native('surface'),getCanvas:()=>c,_resetContext(){calls.push(['resetGL']);},makeImageFromTexture(texture,info){calls.push(['textureImage',info]);return native('image');},makeImageFromTextureSource:()=>{ticks+=4;return native('image');},flush(){
            ticks+=3;
            if(failure.restoreAfterFlush)failure.restore=failure.restoreAfterFlush;
            if(failure.flush)throw failure.flush;
        }};},
        MakeImage:()=>native('image'),XYWHRect:(x,y,w,h)=>[x,y,x+w,y+h],Paint,
        Color:(...rgba)=>rgba,parseColorString:value=>value,ColorFilter:{MakeBlend:color=>({...native('filter'),color})},
        PaintStyle:{Stroke:1},StrokeCap:{Butt:0,Round:1,Square:2},StrokeJoin:{Miter:0,Round:1,Bevel:2},
        PathBuilder:class {setFillType(){}moveTo(){}lineTo(){}cubicTo(){}close(){}
            detach(){return native('path');}delete(){deleted.push('builder');}},
        FillType:{EvenOdd:1,Winding:0},PathEffect:{MakeDash:()=>native('dash')},
        ImageFilter:{MakeBlur:(...args)=>({...native('image-filter'),args}),MakeDropShadow:(...args)=>({...native('image-filter'),args})},TileMode:{Decal:3},BlendMode:{SrcIn:0},ClipOp:{Intersect:0},ColorSpace:{SRGB:1,DISPLAY_P3:2},ColorType:{RGBA_8888:1,RGBA_F16:2},
        AlphaType:{Unpremul:1},FilterMode:{Linear:1,Nearest:0},MipmapMode:{None:0}};
    const output={style:{},remove(){this.parentElement=null;},getContext:()=>({configure(c){this.c=c;},getConfiguration(){return this.c;},getCurrentTexture:()=>({}),unconfigure(){}})};
    globalThis.document={createElement:kind=>kind==='canvas'?output:{},head:{appendChild(script){queueMicrotask(()=>script.onload());}}};
    globalThis.CanvasKitInit=async()=>kit;
    globalThis.OffscreenCanvas=class extends EventTarget {constructor(w,h){super();this.width=w;this.height=h;calls.push(['mask',w,h]);}getContext(type){if(type==='webgl2')return gl;return {scale(){},setLineDash(){},strokeText(...args){calls.push(['strokeText',...args]);ticks+=2;},fillText(){ticks+=2;}};}};
    const measurement='data:text/javascript,'+encodeURIComponent(`export {notifyFirstFrame,glyphRasterScale,makeTextStroke,configureTextStroke,configureTextLayoutPaint,decodeColor,mayContainColorEmoji,writeTextLayoutMetrics,readDoublePacket} from ${JSON.stringify(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js',import.meta.url).href)}; export function createMeasuredTextLayout(){return {
        width:32,height:20,ascent:9,rasterHeight:19.2,font:'12px sans-serif',lines:[{text:'abc',direction:'ltr',left:0,top:0,width:30,height:20,baseline:13}]};}
        export function getTextGeometryJson(){throw new Error("not used in raster lifecycle double");} export function disposeTextLayout(layout){layout.disposed=true;}`);
    const source=original.replaceAll("'/Mxui.Wasm.Render/hdr-output.js'",JSON.stringify(hdrModuleUrl+'#'+serial)).replaceAll("'/Mxui.Wasm.Render/triangle-gpu.js'",JSON.stringify(triangleModuleUrl)).replaceAll("'/Mxui.Wasm.Render/triangle-worker-client.js'",JSON.stringify(workerModuleUrl)).replaceAll("'/Mxui.Wasm.Render/drawing.js'",JSON.stringify(measurement))
        .replaceAll('import.meta.url',JSON.stringify(url.href))
        .replaceAll('performance.now()', 'testClock.now()');
    const api=await import('data:text/javascript;base64,'+Buffer.from('const testClock=globalThis.mxuiTestClock;\n'+source+`\n// ${++serial}`).toString('base64'));
    await api.initialize();
    const canvas=new EventTarget();canvas.width=100;canvas.height=100;
    const gl={getExtension:()=>options.hdr?true:null,getParameter:()=> 'test GPU',RGBA16F:16,HALF_FLOAT:17,NO_ERROR:0,
        drawingBufferColorSpace:'srgb',unpackColorSpace:'srgb',drawingBufferStorage(format){this.drawingBufferFormat=format;},
        getError:()=>failure.upload?1:0,pixelStorei(){},createTexture:()=>({native:true}),bindTexture(){},texParameteri(){},
        texImage2D(...args){calls.push(['upload',args[2],args[7]]);},deleteTexture(){deleted.push('glTexture');},flush(){}};
    canvas.getContext=type=>type==='webgpu'?output.getContext():gl;
    if(options.hdr){
        Object.defineProperty(globalThis,'navigator',{configurable:true,value:{gpu:{async requestAdapter(){return {info:{isFallbackAdapter:false},async requestDevice(){return {
            lost:new Promise(()=>{}),pushErrorScope(){},async popErrorScope(){return null;},queue:{copyExternalImageToTexture(){calls.push(['present']);}}
        };}};}}}});
        globalThis.matchMedia=()=>({matches:true});globalThis.GPUTextureUsage={COPY_DST:2,RENDER_ATTACHMENT:16};
        canvas.style={opacity:'',cssText:''};canvas.parentElement={appendChild(value){value.parentElement=this;}};
        canvas.offsetWidth=100;canvas.offsetHeight=100;canvas.offsetLeft=0;canvas.offsetTop=0;
        await api.initializeHdr();api.configureHdr(canvas);
    }
    return {api,canvas,calls,deleted,failure,nativeStateCount:()=>count,
        advance:value=>ticks+=value, clockReads:()=>clockReads};
}

test('timings exclude nested glyph work, preserve cache reuse and do not read clocks by default',async()=>{
    const f=await fixture(),{api,canvas}=f;
    const packet=new Float64Array([4,5,0,0,10,10,0xff0000ff,9,4,0,0,0,0xff0000ff]);
    let s=api.begin(canvas,1,1,100,100,[]),layout=api.createTextLayout(s);
    api.executeCommands(s,packet,[layout]);api.end(s);
    assert.equal(f.clockReads(),0);assert.equal(api.getTimings().enabled,false);
    api.configureTimings(true);
    // New text content deliberately bypasses the warm glyph cache.
    layout.lines[0].text='xyz';
    s=api.begin(canvas,1,1,100,100,[]);
    api.executeCommands(s,{byteLength:packet.byteLength,copyTo(target){f.advance(5);target.set(new Uint8Array(packet.buffer));}},[layout]);api.end(s);
    const stages=Object.fromEntries(api.getTimings().stages.map(row=>[row.stage,row]));
    for(const [stage,duration] of [['Packet.Decode',5],['Commands.Dispatch',2],['Glyph.Rasterize',2],['Glyph.Upload',4],['Native.Flush',3]]) {
        assert.equal(stages[stage].calls,1);assert.equal(stages[stage].totalMs,duration);
    }
    s=api.begin(canvas,1,1,100,100,[]);api.executeCommands(s,packet,[layout]);api.end(s);
    assert.equal(api.getTimings().stages.find(row=>row.stage==='Glyph.Upload').calls,1);
    api.configureTimings(false);const reads=f.clockReads();
    api.end(api.begin(canvas,1,1,100,100,[]));assert.equal(f.clockReads(),reads);
    api.disposeTextLayout(layout);api.disposeCanvas(canvas);
});

test('failed decode paints nothing and failed flush still measures and retires the session',async()=>{
    const {api,canvas,calls,failure}=await fixture();api.configureTimings(true);
    let s=api.begin(canvas,1,1,100,100,[]);
    assert.throws(()=>api.executeCommands(s,new Float64Array([4,5,0,0,1,1,0xff0000ff,9,4,0])),/packet/);
    assert.equal(calls.filter(call=>call[0]==='rectangle').length,0);
    assert.equal(api.getTimings().stages.find(row=>row.stage==='Packet.Decode').calls,1);
    assert.equal(api.getTimings().stages.find(row=>row.stage==='Commands.Dispatch').calls,0);
    failure.flush=new Error('native submit');assert.throws(()=>api.end(s),error=>error===failure.flush);
    assert.equal(api.getTimings().stages.find(row=>row.stage==='Native.Flush').totalMs,3);
    assert.equal(api.getDiagnostics().activeSessions,0);api.disposeCanvas(canvas);
});
test('mirror destinations use reflection without reversed Skia rectangle edges',async()=>{
    const {api,canvas,calls}=await fixture(),s=api.begin(canvas,1,1,100,100,[]);
    api.drawImage(s,api.createImageToken(),new Uint8Array(16),2,2,0,0,2,2,20,30,-10,12,false);
    assert.ok(calls.some(v=>JSON.stringify(v)==='["translate",20,30]'));
    assert.ok(calls.some(v=>JSON.stringify(v)==='["scale",-1,1]'));
    assert.ok(calls.some(v=>JSON.stringify(v)==='["image",0,0,10,12]'));
    api.end(s);api.disposeCanvas(canvas);assert.equal(api.getDiagnostics().textureBytes,0);
});
test('a failed restore still closes the frame, preserves the first error and permits retry',async()=>{
    const {api,canvas,failure}=await fixture(),s=api.begin(canvas,1,1,100,100,[]);
    failure.flush=new Error('submit');failure.restoreAfterFlush=new Error('restore');
    assert.throws(()=>api.end(s),error=>error===failure.flush);
    assert.equal(api.getDiagnostics().activeSessions,0);api.end(s);
    delete failure.restore;delete failure.restoreAfterFlush;delete failure.flush;
    api.end(api.begin(canvas,1,1,100,100,[]));api.disposeCanvas(canvas);
});
test('native deletion failure does not retain devices or skip subsequent resources',async()=>{
    const {api,canvas,failure,deleted}=await fixture(),s=api.begin(canvas,1,1,100,100,[]);
    api.drawImage(s,api.createImageToken(),new Uint8Array(4),1,1,0,0,1,1,0,0,1,1,false);api.end(s);
    failure.image=new Error('delete image');failure.surface=new Error('delete surface');
    assert.throws(()=>api.disposeCanvas(canvas),error=>error===failure.image);
    assert.ok(deleted.includes('surface'));assert.ok(deleted.includes('context'));assert.ok(deleted.includes('webgl'));
    const d=api.getDiagnostics();assert.equal(d.activeDevices,0);assert.equal(d.activeTextures,0);assert.equal(d.textureBytes,0);
    api.disposeCanvas(canvas);
});
test('loss blocks drawing and restoration creates a fresh owned GPU device',async()=>{
    const {api,canvas,deleted}=await fixture(),first=api.begin(canvas,1,1,100,100,[]);
    api.drawLine(first,0,0,2,2,0xff0000ff,1);api.end(first);
    assert.equal(api.getDiagnostics().activeCachedPaints,1);
    canvas.dispatchEvent(new Event('webglcontextlost',{cancelable:true}));
    assert.equal(api.getDiagnostics().activeCachedPaints,0);
    assert.throws(()=>api.begin(canvas,1,1,100,100,[]),/lost/);
    canvas.dispatchEvent(new Event('webglcontextrestored'));
    assert.ok(deleted.indexOf('abandon')<deleted.indexOf('surface'));
    assert.equal(api.getDiagnostics().activeDevices,0);
    const restored=api.begin(canvas,1,1,100,100,[]);api.drawLine(restored,0,0,2,2,0xff0000ff,1);api.end(restored);
    assert.equal(api.getDiagnostics().activeDevices,1);assert.equal(api.getDiagnostics().cachedStrokePaintAllocations,2);
    api.disposeCanvas(canvas);
});
test('opacity allocation budget fails before changing the native state',async()=>{
    const {api,canvas,calls}=await fixture();canvas.width=4097;canvas.height=4096;
    const s=api.begin(canvas,1,1,4096,4096,[]),before=calls.length;
    assert.throws(()=>api.pushOpacity(s,.5),/budget/);assert.equal(calls.length,before);
    api.end(s);api.disposeCanvas(canvas);
});
test('4K opacity uses native physical clips and balances nested reservations',async()=>{
    const f=await fixture(),{api,canvas,failure}=f;canvas.width=3840;canvas.height=2160;
    for(let frame=0;frame<4;frame++) {
        const s=api.begin(canvas,1.5,1.5,2560,1440,[]);
        failure.clipBounds=[4,6,304,156];
        api.pushOpacity(s,.5);api.pushOpacity(s,.5);
        assert.equal(s.layerBytes,300*150*4*2);
        api.popOpacity(s);api.popOpacity(s);assert.equal(s.layerBytes,0);
        delete failure.clipBounds;
        api.pushOpacity(s,.5);
        assert.equal(s.layerBytes,3840*2160*4);
        const count=f.nativeStateCount();
        api.pushOpacity(s,.5);assert.throws(()=>api.pushOpacity(s,.5),/budget/);
        assert.equal(f.nativeStateCount(),count+1);
        api.popOpacity(s);api.popOpacity(s);api.end(s);
    }
    assert.equal(api.getDiagnostics().activeSessions,0);api.disposeCanvas(canvas);
});
test('glyph uploads include live opacity reservations without leaking rejected images',async()=>{
    const {api,canvas,deleted}=await fixture();canvas.width=4096;canvas.height=4096;
    const s=api.begin(canvas,1,1,4096,4096,[]);api.pushOpacity(s,.5);
    assert.throws(()=>api.drawImage(s,api.createImageToken(),new Uint8Array(4),1,1,0,0,1,1,0,0,1,1,false),/active layers/);
    assert.equal(api.getDiagnostics().activeTextures,0);assert.ok(deleted.includes('image'));
    api.popOpacity(s);api.drawImage(s,api.createImageToken(),new Uint8Array(4),1,1,0,0,1,1,0,0,1,1,false);
    api.end(s);api.disposeCanvas(canvas);
});
test('malformed packets do not retain a live frame after cleanup' ,async()=>{
    const {api,canvas}=await fixture(),s=api.begin(canvas,1,1,100,100,[]);
    assert.throws(()=>api.executeCommands(s,new Float64Array([4,5,0])),/packet/);
    api.end(s);assert.equal(api.getDiagnostics().activeSessions,0);api.disposeCanvas(canvas);
});
test('falsy native failures survive cleanup and reentrant end returns counters only once',async()=>{
    const {api,canvas,failure,deleted}=await fixture(),s=api.begin(canvas,1,1,100,100,[]);
    api.drawImage(s,api.createImageToken(),new Uint8Array(4),1,1,0,0,1,1,0,0,1,1,false);
    failure.onRestore=()=>api.end(s);api.end(s);assert.equal(api.getDiagnostics().activeSessions,0);
    failure.image=0;
    assert.throws(()=>api.disposeCanvas(canvas),error=>error===0);
    assert.ok(deleted.includes('context'));assert.equal(api.getDiagnostics().activeDevices,0);
});
test('a failing glyph draw restores both clip scopes before later geometry draws',async()=>{
    const {api,canvas,failure,nativeStateCount}=await fixture(),s=api.begin(canvas,1,1,100,100,[]);
    const layout=api.createTextLayout(s);failure.draw=new Error('glyph draw');
    assert.throws(()=>api.drawTextLayout(s,layout,0,0,0xff0000ff),error=>error===failure.draw);
    assert.equal(nativeStateCount(),2);
    delete failure.draw;api.fillRectangle(s,0,0,5,5,0xff00ff00);
    api.disposeTextLayout(layout);api.end(s);api.disposeCanvas(canvas);
});
test('solid and glyph paints are reused with independent immutable settings across frames',async()=>{
    const {api,canvas,calls}=await fixture();
    for(let frame=0;frame<3;frame++) {
        const s=api.begin(canvas,1,1,100,100,[]),layout=api.createTextLayout(s);
        for(let i=0;i<100;i++) {api.fillRectangle(s,0,0,2,2,0xff0000ff);api.drawTextLayout(s,layout,0,0,0xff0000ff);}
        api.disposeTextLayout(layout);api.end(s);
    }
    assert.equal(api.getDiagnostics().activeCachedPaints,2);
    assert.equal(api.getDiagnostics().cachedPaintAllocations,2);
    assert.equal(api.getDiagnostics().nativePaintAllocations,calls.filter(v=>v[0]==='paint').length);
    assert.equal(api.getDiagnostics().paintCacheHits,598);
    assert.equal(api.getDiagnostics().paintCacheMisses,2);
    assert.equal(calls.filter(v=>v[0]==='rectangle').length,300);
    const glyphPaints=calls.filter(v=>v[0]==='imagePaint').map(v=>v[1]);
    assert.equal(glyphPaints.length,300);
    for(const paint of glyphPaints)assert.deepEqual(paint.filter?.color,[255,0,0,1],'Glyph masks must retain their SrcIn tint.');
    api.disposeCanvas(canvas);assert.equal(api.getDiagnostics().activeCachedPaints,0);
});

test('allocation diagnostics distinguish mutable dash work from cached solid strokes even on draw failure',async()=>{
    const {api,canvas,calls,deleted,failure}=await fixture(),s=api.begin(canvas,1,1,100,100,[]);
    api.fillRectangle(s,0,0,2,2,0xff0000ff);api.fillRectangle(s,0,0,2,2,0xff0000ff);
    api.drawLine(s,0,0,2,2,0xff0000ff,1);api.drawLine(s,0,0,2,2,0xff0000ff,1);
    api.strokeDashedPath(s,[0,0,0,0,0,0,0],0xff0000ff,1,0,[2,2],0);
    failure.draw=new Error('stroke draw');
    assert.throws(()=>api.drawLine(s,0,0,2,2,0xff0000ff,1),error=>error===failure.draw);
    api.end(s);const d=api.getDiagnostics();
    assert.equal(d.nativePaintAllocations,calls.filter(v=>v[0]==='paint').length);
    assert.equal(d.nativePaintAllocations,3);assert.equal(d.strokePaintAllocations,1);
    assert.equal(d.cachedStrokePaintAllocations,1);
    assert.equal(d.activeCachedPaints,2);assert.equal(d.paintCacheHits,3);assert.equal(d.paintCacheMisses,2);
    assert.equal(deleted.filter(kind=>kind==='paint').length,1);
    api.disposeCanvas(canvas);assert.equal(api.getDiagnostics().activeCachedPaints,0);
    assert.equal(api.getDiagnostics().nativePaintAllocations,3,'Cumulative allocations are not active ownership.');
    assert.equal(deleted.filter(kind=>kind==='paint').length,3);
});

test('solid stroke cache distinguishes exact width cap join and ink without dash contamination',async()=>{
    const {api,canvas,calls}=await fixture(),s=api.begin(canvas,1,1,100,100,[]),data=[0,0,0,0,0,0,0];
    const styles=[[1,0,0,0xff0000ff],[1.125,0,0,0xff0000ff],[1,1,0,0xff0000ff],
        [1,0,1,0xff0000ff],[1,0,0,0xff00ff00]];
    for(const [width,cap,join,ink] of styles)api.drawPath(s,data,ink,false,width,cap,join);
    api.strokeDashedPath(s,data,0xff0000ff,1,0,[2,2],0);
    api.drawPath(s,data,0xff0000ff,false,1,0,0);
    const paints=calls.filter(c=>c[0]==='path').map(c=>c[1]);
    for(let i=0;i<5;i++) {
        assert.equal(paints[i].width,styles[i][0]);assert.equal(paints[i].cap,styles[i][1]);
        assert.equal(paints[i].join,styles[i][2]);assert.equal(paints[i].effect,undefined);
        if(i)assert.notEqual(paints[i],paints[0]);
    }
    assert.notEqual(paints[5],paints[0]);assert.ok(paints[5].effect);
    assert.equal(paints[6],paints[0]);assert.equal(paints[6].effect,undefined);
    api.end(s);assert.equal(api.getDiagnostics().cachedStrokePaintAllocations,5);
    api.disposeCanvas(canvas);assert.equal(api.getDiagnostics().activeCachedPaints,0);
});
test('cached native paints have a bounded admission count and resize retires ownership',async()=>{
    const {api,canvas}=await fixture(),s=api.begin(canvas,1,1,100,100,[]);
    for(let i=0;i<300;i++) {
        if(i%2)api.drawLine(s,0,0,2,2,0xff000000+i,1);
        else api.fillRectangle(s,0,0,2,2,0xff000000+i);
    }
    assert.equal(api.getDiagnostics().activeCachedPaints,256);api.end(s);
    canvas.width=200;api.end(api.begin(canvas,1,1,200,100,[]));
    assert.equal(api.getDiagnostics().activeCachedPaints,0);api.disposeCanvas(canvas);
});


test('magnification replaces obsolete masks, reuses raster buckets and dpi clears cached ownership',async()=>{
    const f=await fixture(),{api,canvas}=f;let layout;
    function draw(x,y) {
        f.failure.matrix=[x,0,0,0,y,0,0,0,1];
        const s=api.begin(canvas,1,1,100,100,[]);layout??=api.createTextLayout(s);
        api.drawTextLayout(s,layout,0,0,'#ffffffff');api.end(s);
    }
    draw(2,3);
    assert.deepEqual(f.calls.filter(c=>c[0]==='mask'&&c[1]>1).at(-1),['mask',72,76]);
    draw(2,3);assert.equal(api.getDiagnostics().textUploads,1);
    draw(2.01,3.01);draw(2.02,3.02);assert.equal(api.getDiagnostics().textUploads,2);
    assert.equal(api.getDiagnostics().activeTextures,1);
    draw(1,1);assert.equal(api.getDiagnostics().textUploads,3);
    assert.equal(api.getDiagnostics().activeTextures,1);
    assert.equal(f.deleted.filter(c=>c==='image').length,2);
    const dpi=api.begin(canvas,1.5,1.5,100/1.5,100/1.5,[]);
    assert.equal(api.getDiagnostics().activeTextures,0);api.end(dpi);
    api.disposeTextLayout(layout);api.disposeCanvas(canvas);
    assert.equal(api.getDiagnostics().textureBytes,0);
});

test('bounded native filters charge transformed extents and restore failed allocations',async()=>{
 const f=await fixture(),{api,canvas,calls,failure}=f;canvas.width=3840;canvas.height=2160;
 const s=api.begin(canvas,1,1,3840,2160,[]);
 api.pushGpuRasterEffect(s,0,2,0,0,'#00000000',true,40,40,30,30,14112);
 assert.equal(s.layerBytes,14112);assert.equal(calls.at(-1)[0],'layer');
 api.pushOpacity(s,.5);assert.throws(()=>api.popRasterEffect(s),/order/);api.popOpacity(s);api.popRasterEffect(s);
 assert.equal(s.layerBytes,0);
 failure.matrix=[2,0,100,0,3,100,0,0,1];
 assert.throws(()=>api.pushGpuRasterEffect(s,0,2,0,0,'#00000000',true,0,0,10,10,29567),/budget/);
 api.pushGpuRasterEffect(s,0,2,0,0,'#00000000',true,0,0,10,10,29568);api.popRasterEffect(s);
 failure.matrix=[1,0,0,0,1,0,0,0,1];
 api.pushGpuRasterEffect(s,1,0,12,0,'#0000ffff',true,-10,90,8,15,2400);assert.equal(s.layerBytes,2400);api.popRasterEffect(s);
 failure.saveLayer=new Error('layer allocation');
 assert.throws(()=>api.pushGpuRasterEffect(s,0,1,0,0,'#00000000',true,0,0,10,10,4096),error=>error===failure.saveLayer);
 assert.equal(s.layerBytes,0);assert.equal(f.nativeStateCount(),2);
 delete failure.saveLayer;api.end(s);api.disposeCanvas(canvas);
 assert.equal(api.getDiagnostics().activeSessions,0);
 assert.equal(f.deleted.filter(k=>k==='image-filter').length,4);
});

test('filter scope cleanup restores nested clips and unbalanced end retires reservations',async()=>{
 const f=await fixture(),{api,canvas}=f,s=api.begin(canvas,1,1,100,100,[]);
 api.clip(s,10,10,40,40);api.pushGpuRasterEffect(s,0,1,0,0,'#00000000',true,0,0,20,20,10000);
 api.save(s);api.clip(s,12,12,5,5);assert.throws(()=>api.popRasterEffect(s),/order/);api.restore(s);api.popRasterEffect(s);
 assert.equal(s.clips.length,1);assert.equal(s.layerBytes,0);
 api.pushGpuRasterEffect(s,0,1,0,0,'#00000000',true,0,0,20,20,10000);
 assert.throws(()=>api.end(s),/Unbalanced/);assert.equal(s.layerBytes,0);
 api.end(api.begin(canvas,1,1,100,100,[]));api.disposeCanvas(canvas);
});


test('failed filter cleanup preserves the first error and rolls back newly pushed scopes',async()=>{
 const f=await fixture(),{api,canvas,failure,deleted}=f,s=api.begin(canvas,1,1,100,100,[]);
 const push=()=>api.pushGpuRasterEffect(s,0,1,0,0,'#00000000',true,0,0,20,20,10000);
 failure.saveLayer=new Error('layer allocation');failure.paint=new Error('paint release');
 failure['image-filter']=new Error('filter release');
 assert.throws(push,error=>error===failure.saveLayer);
 assert.equal(deleted.filter(k=>k==='paint').length,1);assert.equal(deleted.filter(k=>k==='image-filter').length,1);
 assert.equal(s.layerBytes,0);assert.equal(s.layers.length,0);assert.equal(f.nativeStateCount(),2);
 delete failure.saveLayer;
 assert.throws(push,error=>error===failure.paint);
 assert.equal(deleted.filter(k=>k==='image-filter').length,2);
 assert.equal(s.layerBytes,0);assert.equal(s.layers.length,0);assert.equal(f.nativeStateCount(),2);
 assert.throws(()=>api.pushOpacity(s,.5),error=>error===failure.paint);
 assert.equal(s.layerBytes,0);assert.equal(s.layers.length,0);assert.equal(f.nativeStateCount(),2);
 delete failure.paint;delete failure['image-filter'];
 failure.save=new Error('save allocation');assert.throws(()=>api.save(s),error=>error===failure.save);
 assert.equal(s.depth,0);assert.equal(s.states.length,0);delete failure.save;
 push();api.popRasterEffect(s);api.save(s);api.clip(s,0,0,10,10);
 assert.throws(()=>api.end(s),/Unbalanced/);
 assert.equal(s.clips.length,0);assert.equal(s.states.length,0);
 api.end(api.begin(canvas,1,1,100,100,[]));api.disposeCanvas(canvas);
 assert.equal(api.getDiagnostics().activeSessions,0);
});

test('stroke masks retain shaping and cache ownership separately from fills and other styles',async()=>{
    const {api,canvas,calls}=await fixture();const s=api.begin(canvas,2,2,50,50,[]),layout=api.createTextLayout(s);
    const before=api.getDiagnostics().textUploads;
    api.drawTextLayout(s,layout,8,8,'#ffffffff');
    api.strokeTextLayout(s,layout,8,8,'#ff0000ff',2,0,0,4,0,[]);
    api.strokeTextLayout(s,layout,8,8,'#0000ffff',2,0,0,4,0,[]);
    api.strokeTextLayout(s,layout,8,8,'#ff0000ff',4,0,0,4,0,[]);
    assert.equal(api.getDiagnostics().textUploads-before,3);
    assert.equal(calls.filter(v=>v[0]==='strokeText').length,2);
    assert.ok(calls.filter(v=>v[0]==='strokeText').every(v=>v[1]==='abc'));
    api.end(s);api.disposeTextLayout(layout);api.disposeCanvas(canvas);
});


test('HDR CanvasKit root and immutable video image retain F16 P3 and bypass its 8-bit uploader',async()=>{
    const f=await fixture({hdr:true}),s=f.api.begin(f.canvas,1,1,100,100,[]),token={};
    const image={source:{format:'I420P12',displayWidth:20,displayHeight:10},width:20,height:10,hdr:true,bitDepth:12,token,version:1};
    f.api.drawExternalImage(s,image,0,0,20,10,0,0,100,100);f.api.drawExternalImage(s,image,0,0,20,10,0,0,100,100);
    assert.equal(f.calls.filter(x=>x[0]==='upload').length,1);assert.ok(f.calls.some(x=>x[0]==='upload'&&x[1]===16&&x[2]===17));
    assert.ok(f.calls.some(x=>x[0]==='rootSpace'&&x[1]===2));const info=f.calls.find(x=>x[0]==='textureImage')[1];
    assert.equal(info.colorType,2);assert.equal(info.colorSpace,2);f.api.end(s);f.api.publishHdr(f.canvas);
    assert.ok(f.calls.some(x=>x[0]==='present'));f.api.disposeCanvas(f.canvas);assert.equal(f.canvas.style.opacity,'');
});
test('rejected HDR video upload deletes the native texture and leaves a closable frame',async()=>{
    const f=await fixture({hdr:true}),s=f.api.begin(f.canvas,1,1,100,100,[]);f.failure.upload=true;
    assert.throws(()=>f.api.drawExternalImage(s,{source:{format:'I420P10'},width:20,height:10,hdr:true,bitDepth:10},0,0,20,10,0,0,100,100),/no 8-bit downgrade/);
    assert.ok(f.deleted.includes('glTexture'));f.api.end(s);f.api.disposeCanvas(f.canvas);assert.equal(f.api.getDiagnostics().activeDevices,0);
});

test('line-height leading moves glyph placement without rebuilding the raster cache', async () => {
    const { api, canvas, calls } = await fixture();
    const s = api.begin(canvas, 1, 1, 200, 160, []), layout = api.createTextLayout(s);
    try {
        const before = api.getDiagnostics().textUploads;
        api.drawTextLayout(s, layout, 10, 5, '#ffffffff');
        assert.equal(api.getDiagnostics().textUploads, before + 1);
        assert.deepEqual(calls.filter(c => c[0] === 'image').at(-1).slice(1,3), [7,6]);
        layout.height = layout.lines[0].height = 96; layout.lines[0].baseline = 51;
        api.drawTextLayout(s, layout, 10, 5, '#ffffffff');
        assert.equal(api.getDiagnostics().textUploads, before + 1, 'Leading must not change the glyph mask.');
        assert.deepEqual(calls.filter(c => c[0] === 'image').at(-1).slice(1,3), [7,44]);
        assert.equal(calls.filter(c => c[0] === 'mask').at(-1)[2], 26, 'Tall line boxes must not grow the glyph mask.');
    } finally { api.disposeTextLayout(layout); api.end(s); api.disposeCanvas(canvas); }
});
