import { drawingCanvas, attachHdr, resizeHdr, presentHdr, disposeHdr, requireHdrVideo, srgbToP3 } from '/Mxui.Wasm.Render/hdr-output.js';
export { initializeHdr, configureHdr } from '/Mxui.Wasm.Render/hdr-output.js';
export function publishHdr(canvas){const d=devices.get(canvas);if(d)presentHdr(d);}
import * as mesh from '/Mxui.Wasm.Render/triangle-gpu.js';
import * as workerMesh from '/Mxui.Wasm.Render/triangle-worker-client.js';
export { createMeshWorker, meshWorkerHasCapacity, recordMeshWorker, recordSceneWorker, releaseMeshWorkerFrame, disposeMeshWorker, getTransferDiagnostics,
 createMeshTransferMetrics, setMeshTransferProfiling, noteMeshTransferRestart, getMeshWorkerStatus, whenMeshWorkerReady } from '/Mxui.Wasm.Render/triangle-worker-client.js';
export { getTextGeometryJson } from '/Mxui.Wasm.Render/drawing.js';
import { notifyFirstFrame, makeTextStroke, configureTextStroke, configureTextLayoutPaint, decodeColor, mayContainColorEmoji, glyphRasterScale, readDoublePacket, createMeasuredTextLayout as measureLayout, writeTextLayoutMetrics as copyTextMetrics, disposeTextLayout as releaseLayout } from '/Mxui.Wasm.Render/drawing.js';
import { multiply, point, bounds, intersect, flatten, fanTriangles } from './gpu2d-geometry.js';

// Explicit WebGL2 only. Canvas2D is used for native browser shaping/rasterizing
// individual text runs, never for a frame, shape, control or effect layer.
const devices=new WeakMap(), live=new Set();
const stats={activeDevices:0,activeSessions:0,activeTextures:0,textureBytes:0,totalFrames:0,
    drawCalls:0,vertices:0,textUploads:0,imageUploads:0,commandBatches:0,batchedCommands:0,contextLosses:0,activeTextLayouts:0,totalTextLayouts:0};
function meshBytes(d) { return [...(d.meshTargets || [])].reduce((n,t)=>n+t.w*t.h*8,0); }
export function getDiagnostics(){return {...stats,backend:'WebGL2',fullFrameCpuUploads:0, activeMeshTargets:[...live].reduce((n,d)=>n+(d.meshTargets?.size || 0),0), meshTargetBytes:[...live].reduce((n,d)=>n+meshBytes(d),0),renderers:[...live].map(d=>d.renderer)};}
const stride=24, maxVertices=8190, maxTextureBytes=64*1024*1024;
const textureBudget=d=>d.hdr?256*1024*1024:maxTextureBytes;
const identity=[1,0,0,1,0,0];
const corners=[0,1,2,2,1,3],colorCache=new Map();
const vertex=`#version 300 es
precision highp float;
layout(location=0) in vec2 position; layout(location=1) in vec2 local;
layout(location=2) in vec4 shape; layout(location=3) in vec4 color;
layout(location=4) in vec2 uv; layout(location=5) in vec4 clip; layout(location=6) in float mode;
layout(location=7) in vec4 rclip; layout(location=8) in float clipRadius;
uniform vec2 resolution, origin; out vec2 p,world,tex; flat out vec4 size,ink,clipping,rclipping; flat out float clipR; flat out int kind,texSlot;
void main(){gl_Position=vec4((position-origin)/resolution*vec2(2.,-2.)+vec2(-1.,1.),0.,1.);
int encodedMode=int(mode);p=local;world=position;size=shape;ink=color;tex=uv;clipping=clip;rclipping=rclip;clipR=clipRadius;kind=encodedMode&15;texSlot=encodedMode>>4;}`;
// Shapes, images and text use one program, gradients another. A Maleoon 910 needs 60 times as long for every pixel of a
// program that contains the stop arrays and the old search loop, even where the loop does not run. See GlShaders.cs.
const fragmentStart=`#version 300 es
precision highp float;
in vec2 p,world,tex; flat in vec4 size,ink,clipping,rclipping; flat in float clipR; flat in int kind,texSlot; out vec4 outputColor;
uniform sampler2D mask; uniform bool hdrOutput; uniform bool hasMask; uniform vec4 maskBounds;
vec3 p3(vec3 x){vec3 a=abs(x);vec3 v=mix(x/12.92,sign(x)*pow((a+.055)/1.055,vec3(2.4)),step(vec3(.04045),a));
v=mat3(.82259287,.03319951,.01708535,.17753395,.9667835,.07239572,0.,0.,.91030148)*v;
a=abs(v);return mix(12.92*v,sign(v)*(1.055*pow(a,vec3(1./2.4))-.055),step(vec3(.0031308),a));}
`;
const fragmentClip=`void main(){
if(world.x<clipping.x||world.y<clipping.y||world.x>=clipping.z||world.y>=clipping.w)discard;
float coverage=1.;
if(clipR>0.){vec2 cq=abs(world-rclipping.xy)-rclipping.zw;
 float cd=length(max(cq,0.))+min(max(cq.x,cq.y),0.)-clipR;
 coverage=clamp(.5-cd/max(fwidth(cd),.00001),0.,1.);if(coverage<=0.)discard;}
`;
const fragmentMask=`
if(hasMask){vec2 q=(world-maskBounds.xy)/maskBounds.zw;
if(any(lessThan(q,vec2(0.)))||any(greaterThanEqual(q,vec2(1.))))discard;coverage*=texture(mask,vec2(q.x,1.-q.y)).a;}
`;
const fragment=fragmentStart+`uniform sampler2D images[8];
vec4 sampleImage(int slot,vec2 q){if(slot==0)return texture(images[0],q);if(slot==1)return texture(images[1],q);if(slot==2)return texture(images[2],q);
if(slot==3)return texture(images[3],q);if(slot==4)return texture(images[4],q);if(slot==5)return texture(images[5],q);
if(slot==6)return texture(images[6],q);return texture(images[7],q);}
`+fragmentClip+`vec4 c=vec4(ink.rgb*ink.a,ink.a);
if(kind==0||kind==1||kind==4){float d;
 if(kind==1){vec2 radii=max(size.xy*.5,vec2(.00001));d=(length((p-radii)/radii)-1.)*min(radii.x,radii.y);}
 else{vec2 q=abs(p-size.xy*.5)-(size.xy*.5-size.z);d=length(max(q,0.))+min(max(q.x,q.y),0.)-size.z;}
 if(kind==4)d=abs(d)-size.w*.5;
 coverage*=clamp(.5-d/max(fwidth(d),.00001),0.,1.);
}else if(kind==2||kind==6||kind==7||kind==8){vec4 sampleColor=sampleImage(texSlot,tex);c=((kind==6||kind==8)?sampleColor:vec4(sampleColor.rgb*sampleColor.a,sampleColor.a))*c;}
`+fragmentMask+`if(hdrOutput&&kind!=7&&kind!=8&&c.a>0.)c.rgb=p3(c.rgb/c.a)*c.a;
outputColor=c*coverage;}`;
// The loop visits every stop and neither leaves early nor carries a color: the same GPU drew more than two stops
// differently when it did.
const gradientFragment=fragmentStart+`uniform int gradientKind,stopCount; uniform vec4 axis; uniform vec4 radial;
uniform vec4 stops[64]; uniform float offsets[64];
vec4 gradient(float t){int end=stopCount;for(int i=stopCount-1;i>0;i--)if(t<offsets[i])end=i;
if(end==stopCount)return stops[stopCount-1];float start=offsets[end-1],span=offsets[end]-start;
return mix(stops[end-1],stops[end],span>0.?clamp((t-start)/span,0.,1.):1.);}
`+fragmentClip+`float t;
 if(gradientKind==1){vec2 v=axis.zw-axis.xy;t=dot(p-axis.xy,v)/max(dot(v,v),.00001);}
 else{vec2 v=(p-axis.xy)/radial.xy;vec2 o=(axis.zw-axis.xy)/radial.xy;vec2 ray=v-o;
 float a=dot(ray,ray),b=dot(o,ray),cc=dot(o,o)-1.;
 if(a<.00000001)t=0.;else{float k=(-b+sqrt(max(b*b-a*cc,0.)))/a;t=1./max(k,.00001);}}
vec4 c=gradient(clamp(t,0.,1.));
`+fragmentMask+`if(hdrOutput&&c.a>0.)c.rgb=p3(c.rgb/c.a)*c.a;
outputColor=c*coverage;}`;
const stencilVertex=`#version 300 es
layout(location=0) in vec2 p;uniform vec2 resolution,origin;void main(){gl_Position=vec4((p-origin)/resolution*vec2(2.,-2.)+vec2(-1.,1.),0.,1.);}`;
const stencilFragment=`#version 300 es
precision highp float;out vec4 c;void main(){c=vec4(1.);}`;
function program(gl,vs,fs,defer=false){
    const shaders=[];let result;
    try{for(const [type,source] of [[gl.VERTEX_SHADER,vs],[gl.FRAGMENT_SHADER,fs]]){
        const shader=gl.createShader(type);shaders.push(shader);gl.shaderSource(shader,source);gl.compileShader(shader);
        if(!defer&&!gl.getShaderParameter(shader,gl.COMPILE_STATUS))throw new Error(gl.getShaderInfoLog(shader));}
        result=gl.createProgram();for(const shader of shaders)gl.attachShader(result,shader);gl.linkProgram(result);
        if(!defer&&!gl.getProgramParameter(result,gl.LINK_STATUS))throw new Error(gl.getProgramInfoLog(result));return result;
    }catch(error){if(result)gl.deleteProgram(result);throw error;}finally{for(const shader of shaders)gl.deleteShader(shader);}
}
function locations(gl,program,names){return Object.fromEntries(names.map(name=>[name,gl.getUniformLocation(program,name)]));}
function makeDevice(canvas){
    const renderCanvas=drawingCanvas(canvas),gl=renderCanvas.getContext('webgl2',{alpha:true,premultipliedAlpha:true,antialias:true,stencil:true,depth:false,preserveDrawingBuffer:false,failIfMajorPerformanceCaveat:true});
    if(!gl)throw new Error('WebGL2 without a major performance caveat is unavailable. Select Canvas2D explicitly; there is no implicit backend fallback.');
    const d={canvas,drawingCanvas:renderCanvas,gl,disposed:false,lost:false,resources:new Set(),atlases:[],runs:new Map(),images:new Map(),clock:0,bytes:0,
        vertices:new Float32Array(maxVertices*stride),count:0,texture:null,mask:null,gradient:false,filters:{},paths:new Map(),pathById:new Map(),pathPoints:0,
        boundTextures:[],maxTextureSlots:1,targetPool:[],poolBytes:0,
        stopOffsets:new Float32Array(64),stopColors:new Float32Array(256),axisVec:new Float32Array(4),radialVec:new Float32Array(4)};
    try{
        attachHdr(d);
        const rendererInfo=gl.getExtension('WEBGL_debug_renderer_info');d.renderer=gl.getParameter(rendererInfo?.UNMASKED_RENDERER_WEBGL??gl.RENDERER);
        d.maxTextureSlots=Math.max(1,Math.min(8,gl.getParameter(gl.MAX_TEXTURE_IMAGE_UNITS)-1));
        d.program=program(gl,vertex,fragment);d.gradientProgram=program(gl,vertex,gradientFragment);d.stencilProgram=program(gl,stencilVertex,stencilFragment);
        d.uniform=locations(gl,d.program,['resolution','origin','images[0]','mask','hdrOutput','hasMask','maskBounds']);
        d.gradientUniform=locations(gl,d.gradientProgram,['resolution','origin','mask','hdrOutput','hasMask','maskBounds','gradientKind','stopCount','axis','radial','stops[0]','offsets[0]']);
        gl.useProgram(d.program);gl.uniform1iv(d.uniform['images[0]'],new Int32Array([0,1,2,3,4,5,6,7]));gl.uniform1i(d.uniform.mask,8);
        d.stencilUniform=locations(gl,d.stencilProgram,['resolution','origin']);
        d.vao=gl.createVertexArray();d.buffer=gl.createBuffer();gl.bindVertexArray(d.vao);gl.bindBuffer(gl.ARRAY_BUFFER,d.buffer);
        let offset=0;for(const [index,count] of [2,2,4,4,2,4,1,4,1].entries()){
            gl.enableVertexAttribArray(index);gl.vertexAttribPointer(index,count,gl.FLOAT,false,stride*4,offset*4);offset+=count;}
        d.stencilVao=gl.createVertexArray();d.stencilBuffer=gl.createBuffer();gl.bindVertexArray(d.stencilVao);gl.bindBuffer(gl.ARRAY_BUFFER,d.stencilBuffer);
        gl.enableVertexAttribArray(0);gl.vertexAttribPointer(0,2,gl.FLOAT,false,8,0);gl.bindVertexArray(null);
        d.white=texture(d,1,1,new Uint8Array([255,255,255,255]));
        const measure=typeof OffscreenCanvas==='function'?new OffscreenCanvas(1,1):document.createElement('canvas');
        d.measure=measure.getContext('2d');if(!d.measure)throw new Error('Browser text shaping is unavailable.');
        d.onLost=e=>{e.preventDefault();d.lost=true;stats.contextLosses++;};
        // Old context-generation handles are invalid after restoration. Release
        // ownership/counters without issuing deletes against the new context.
        d.onRestored=()=>{disposeDevice(d,true);devices.delete(canvas);};
        renderCanvas.addEventListener('webglcontextlost',d.onLost);renderCanvas.addEventListener('webglcontextrestored',d.onRestored);
        devices.set(canvas,d);live.add(d);stats.activeDevices++;return d;
    }catch(error){disposeDevice(d);throw error;}
}
function check(s){if(s.ended)throw new Error('GPU drawing session has ended.');if(s.d.lost||s.d.gl.isContextLost())throw new Error('WebGL2 context lost.');return s.d;}
function drainTargetPool(d,needed=Infinity){
    while(d.targetPool.length&&(needed===Infinity||d.bytes+meshBytes(d)+needed>textureBudget(d))){
        const item=d.targetPool.shift();d.poolBytes-=item.texture.bytes;destroyTarget(d,item);
    }
}
// Map order tracks images. Atlas packing stays in creation order (at most four pages).
function touchImage(d,token,t){
    t.stamp=++d.clock;
    d.images.delete(token);
    d.images.set(token,t);
    return t;
}
// releaseTexture submits a batch that still uses the texture, so one drawn in this frame can go as well.
function evictTexture(d,kind){
    let page;
    if(kind!=='image')for(const candidate of d.atlases)
        if(!page||candidate.stamp<page.stamp)page=candidate;
    const key=d.images.keys().next().value;
    const image=kind==='atlas'?null:d.images.get(key);
    if(image&&(!page||image.stamp<page.stamp)){
        d.images.delete(key);
        if(image.external)key.releases?.delete(d);
        releaseTexture(d,image);
    }else if(page){
        d.atlases.splice(d.atlases.indexOf(page),1);
        for(const [k,r] of d.runs)if(r.page===page){r.evicted=true;d.runs.delete(k);}
        releaseTexture(d,page.texture);
    }else return false;
    d.texture=null;
    return true;
}
function texture(d,w,h,pixels=null,high=false){
    const gl=d.gl,bytes=w*h*(high?8:4);
    if(w>0&&h>0&&d.bytes+meshBytes(d)+bytes>textureBudget(d)&&d.targetPool.length)drainTargetPool(d,bytes);
    while(d.bytes+meshBytes(d)+bytes>textureBudget(d)&&evictTexture(d));
    if(w<=0||h<=0||w>gl.getParameter(gl.MAX_TEXTURE_SIZE)||h>gl.getParameter(gl.MAX_TEXTURE_SIZE)||d.bytes+meshBytes(d)+bytes>textureBudget(d))
        throw new Error('GPU texture dimension/memory budget exceeded.');
    const handle=gl.createTexture();if(!handle)throw new Error('GPU texture allocation failed.');
    try{gl.bindTexture(gl.TEXTURE_2D,handle);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
        gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,false);
        gl.texImage2D(gl.TEXTURE_2D,0,high?gl.RGBA16F:gl.RGBA,w,h,0,gl.RGBA,high?gl.HALF_FLOAT:gl.UNSIGNED_BYTE,pixels);
        const error=gl.getError();if(error!==gl.NO_ERROR)throw new Error('GPU texture allocation failed (WebGL error '+error+').');
    }catch(error){gl.deleteTexture(handle);throw error;}
    const result={handle,w,h,bytes,hdr:high,smoothing:true};d.resources.add(result);d.bytes+=bytes;stats.activeTextures++;stats.textureBytes+=bytes;return result;
}
function releaseTexture(d,t){if(!t||!d.resources.delete(t))return;
    if(d.boundTextures?.length&&d.boundTextures.includes(t)&&d.active&&!d.active.ended&&!d.lost&&!d.abandoned)flush(d.active);
    if(!d.abandoned)d.gl.deleteTexture(t.handle);d.bytes-=t.bytes;stats.textureBytes-=t.bytes;stats.activeTextures--;}
function target(d,rect,poolable=true){
    const w=rect[2]-rect[0],h=rect[3]-rect[1],high=!!d.hdr;
    if(poolable&&d.targetPool.length){
        for(let i=d.targetPool.length-1;i>=0;i--){
            const item=d.targetPool[i];
            if(item.texture.w===w&&item.texture.h===h&&item.texture.hdr===high){
                d.targetPool.splice(i,1);d.poolBytes-=item.texture.bytes;item.rect=rect;return item;
            }
        }
    }
    const gl=d.gl,t=texture(d,w,h,null,high);let framebuffer,stencil;
    try{framebuffer=gl.createFramebuffer();gl.bindFramebuffer(gl.FRAMEBUFFER,framebuffer);gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,t.handle,0);
        stencil=gl.createRenderbuffer();gl.bindRenderbuffer(gl.RENDERBUFFER,stencil);gl.renderbufferStorage(gl.RENDERBUFFER,gl.STENCIL_INDEX8,w,h);
        gl.framebufferRenderbuffer(gl.FRAMEBUFFER,gl.STENCIL_ATTACHMENT,gl.RENDERBUFFER,stencil);
        if(gl.checkFramebufferStatus(gl.FRAMEBUFFER)!==gl.FRAMEBUFFER_COMPLETE)throw new Error('Incomplete GPU effect/mask framebuffer.');
        return {texture:t,framebuffer,stencil,rect,poolable};
    }catch(error){if(stencil)gl.deleteRenderbuffer(stencil);if(framebuffer)gl.deleteFramebuffer(framebuffer);releaseTexture(d,t);throw error;}
}
function destroyTarget(d,t){if(!t)return;if(!d.abandoned){d.gl.deleteRenderbuffer(t.stencil);d.gl.deleteFramebuffer(t.framebuffer);}releaseTexture(d,t.texture);}
function releaseTarget(d,t){
    if(!t)return;
    if(t.poolable&&!d.abandoned&&!d.disposed&&!d.lost&&d.targetPool.length<16&&d.poolBytes+t.texture.bytes<=16*1024*1024){
        d.targetPool.push(t);d.poolBytes+=t.texture.bytes;return;
    }
    destroyTarget(d,t);
}
function bind(s){const d=s.d,gl=d.gl,t=s.target;gl.bindFramebuffer(gl.FRAMEBUFFER,t?.framebuffer??null);const rect=t?.rect??[0,0,s.width,s.height];
    gl.viewport(0,0,rect[2]-rect[0],rect[3]-rect[1]);return rect;}
export function begin(canvas,scaleX,scaleY,width,height,damage){
    if(damage?.length)throw new Error('WebGL2 requires full frames; select UseGpu2DRender().');
    const d=devices.get(canvas)??makeDevice(canvas);if(d.disposed||d.lost||d.gl.isContextLost())throw new Error('WebGL2 context is unavailable.');
    resizeHdr(d);
    if(d.active)throw new Error('GPU sessions cannot be nested.');
    if(d.dpiX!==scaleX||d.dpiY!==scaleY) {
        for(const run of d.runs.values())run.evicted=true;
        for(const page of d.atlases)releaseTexture(d,page.texture);d.atlases=[];d.runs.clear();
        d.dpiX=scaleX;d.dpiY=scaleY;
    }
    const s={d,canvas,width:canvas.width,height:canvas.height,scaleX,scaleY,ended:false,depth:0,
        state:{matrix:[scaleX,0,0,scaleY,0,0],clip:[0,0,width*scaleX,height*scaleY],mask:null,rclip:null},states:[],layers:[],targets:[],target:null};
    d.active=s;d.count=0;d.texture=null;d.boundTextures.length=0;d.mask=null;bind(s);const gl=d.gl;gl.disable(gl.SCISSOR_TEST);gl.disable(gl.STENCIL_TEST);gl.disable(gl.DEPTH_TEST);gl.disable(gl.CULL_FACE);
    gl.colorMask(true,true,true,true);gl.stencilMask(255);gl.clearColor(0,0,0,0);gl.clearStencil(0);gl.clear(gl.COLOR_BUFFER_BIT|gl.STENCIL_BUFFER_BIT);
    gl.enable(gl.BLEND);gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);stats.activeSessions++;stats.totalFrames++;return s;
}
function flush(s){
    const d=check(s);if(!d.count)return;const gl=d.gl,rect=bind(s),u=d.gradient?d.gradientUniform:d.uniform;gl.useProgram(d.gradient?d.gradientProgram:d.program);gl.bindVertexArray(d.vao);gl.bindBuffer(gl.ARRAY_BUFFER,d.buffer);
    gl.bufferData(gl.ARRAY_BUFFER,d.vertices.subarray(0,d.count*stride),gl.STREAM_DRAW);
    gl.uniform2f(u.resolution,rect[2]-rect[0],rect[3]-rect[1]);gl.uniform2f(u.origin,rect[0],rect[1]);
    const slots=d.boundTextures.length;
    if(slots){for(let i=0;i<slots;i++){gl.activeTexture(gl.TEXTURE0+i);gl.bindTexture(gl.TEXTURE_2D,d.boundTextures[i].handle);}}
    else{gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,d.white.handle);}
    gl.activeTexture(gl.TEXTURE8);gl.bindTexture(gl.TEXTURE_2D,(d.mask?.texture??d.white).handle);gl.uniform1i(u.mask,8);
    gl.uniform1i(u.hdrOutput,d.hdr?1:0);gl.uniform1i(u.hasMask,d.mask?1:0);if(d.mask){const r=d.mask.rect;gl.uniform4f(u.maskBounds,r[0],r[1],r[2]-r[0],r[3]-r[1]);}
    gl.drawArrays(gl.TRIANGLES,0,d.count);stats.drawCalls++;stats.vertices+=d.count;d.count=0;d.boundTextures.length=0;gl.activeTexture(gl.TEXTURE0);
}
function rgba(color){let value=colorCache.get(color);if(value)return value;
    if(typeof color==='number'){const v=color>>>0;value=[(v&255)/255,((v>>>8)&255)/255,((v>>>16)&255)/255,(v>>>24)/255];}
    else{if(!/^#[0-9a-f]{8}$/i.test(color))throw new Error('Invalid GPU color.');value=[1,3,5,7].map(i=>parseInt(color.slice(i,i+2),16)/255);}
    if(colorCache.size>=256)colorCache.delete(colorCache.keys().next().value);colorCache.set(color,value);return value;}
function quad(s,x,y,w,h,color,kind=0,radius=0,stroke=0,tex=null,uv=[0,0,1,1],matrix=s.state.matrix,clip=s.state.clip){
    const d=check(s);if(w<=0||h<=0||clip[2]<=clip[0]||clip[3]<=clip[1])return;
    if(d.mask!==s.state.mask){flush(s);d.mask=s.state.mask;}
    if(d.gradient!==(kind===3)){flush(s);d.gradient=kind===3;}
    let texSlot=0;
    if(tex){
        texSlot=d.boundTextures.indexOf(tex);
        if(texSlot<0){
            if(d.boundTextures.length>=d.maxTextureSlots)flush(s);
            texSlot=d.boundTextures.length;
            d.boundTextures.push(tex);
        }
    }
    if(d.count+6>maxVertices)flush(s);
    if(tex&&texSlot>=d.boundTextures.length){texSlot=0;d.boundTextures.push(tex);}
    if(d.hdr&&tex?.hdr){if(kind===2)kind=7;else if(kind===6)kind=8;}
    const encodedMode=kind+(texSlot<<4);
    const c=rgba(color),pad=kind===4?stroke/2+1/Math.max(s.scaleX,s.scaleY):0;
    // Write into the retained vertex buffer; no per-vertex arrays/spreads on the
    // DataGrid hot path. Color changes share the same draw call and multi-texture slots.
    const a=d.vertices,rc=s.state.rclip,rcx=rc?rc.cx:0,rcy=rc?rc.cy:0,rix=rc?rc.ix:-1,riy=rc?rc.iy:0,rcr=rc?rc.r:0;
    for(const corner of corners){const vx=corner&1?w+pad:-pad,vy=corner&2?h+pad:-pad;
        const px=x+vx,py=y+vy;let i=d.count++*stride;
        a[i++]=matrix[0]*px+matrix[2]*py+matrix[4];a[i++]=matrix[1]*px+matrix[3]*py+matrix[5];
        a[i++]=kind===3?px:vx;a[i++]=kind===3?py:vy;
        a[i++]=w;a[i++]=h;a[i++]=radius;a[i++]=stroke;
        a[i++]=c[0];a[i++]=c[1];a[i++]=c[2];a[i++]=c[3];
        a[i++]=corner&1?uv[2]:uv[0];a[i++]=corner&2?uv[3]:uv[1];
        a[i++]=clip[0];a[i++]=clip[1];a[i++]=clip[2];a[i++]=clip[3];a[i++]=encodedMode;
        a[i++]=rcx;a[i++]=rcy;a[i++]=rix;a[i++]=riy;a[i++]=rcr;}
}
function retireMask(s,mask){if(mask&&--mask.refs===0){if(s.d.mask===mask){flush(s);s.d.mask=null;}mask.released=true;releaseTarget(s.d,mask);}}
export function save(s){check(s);if(s.state.mask)s.state.mask.refs++;s.states.push({...s.state,matrix:s.state.matrix.slice(),clip:s.state.clip.slice()});s.depth++;}
export function restore(s){check(s);if(!s.depth)throw new Error('No saved GPU state.');const prevMask=s.state.mask;s.state=s.states.pop();s.depth--;retireMask(s,prevMask===s.state.mask?null:prevMask);}
export function transform(s,...m){check(s);if(!m.every(Number.isFinite))throw new RangeError('Invalid transform.');s.state.matrix=multiply(s.state.matrix,m);}
export function clip(s,x,y,w,h){check(s);const m=s.state.matrix;
    if(m[1]===0&&m[2]===0){const nc=intersect(s.state.clip,bounds(m,x,y,w,h));s.state.clip=nc;const rc=s.state.rclip;
        if(rc&&((nc[0]>=rc.cx-rc.ix&&nc[2]<=rc.cx+rc.ix)||(nc[1]>=rc.cy-rc.iy&&nc[3]<=rc.cy+rc.iy)))s.state.rclip=null;}
    else clipPath(s,new Float64Array([0,x,y,0,0,0,0,1,x+w,y,0,0,0,0,1,x+w,y+h,0,0,0,0,1,x,y+h,0,0,0,0,3,0,0,0,0,0,0]),false);}
function roundedRectPath(x,y,w,h,r){
    const right=x+w,bottom=y+h,c=r*0.44771525016920655;
    return new Float64Array([
        0,x+r,y,0,0,0,0, 1,right-r,y,0,0,0,0, 2,right-c,y,right,y+c,right,y+r,
        1,right,bottom-r,0,0,0,0, 2,right,bottom-c,right-c,bottom,right-r,bottom,
        1,x+r,bottom,0,0,0,0, 2,x+c,bottom,x,bottom-c,x,bottom-r,
        1,x,y+r,0,0,0,0, 2,x,y+c,x+c,y,x+r,y, 3,0,0,0,0,0,0]);
}
function rclipInside(b,pr,old){
    if(b[0]<old.x0||b[1]<old.y0||b[2]>old.x1||b[3]>old.y1)return false;
    if((b[0]>=old.cx-old.ix&&b[2]<=old.cx+old.ix)||(b[1]>=old.cy-old.iy&&b[3]<=old.cy+old.iy))return true;
    const or=old.r,tl=Math.hypot(Math.max(0,(old.x0+or)-(b[0]+pr)),Math.max(0,(old.y0+or)-(b[1]+pr)))+pr;
    if(tl>or+0.01)return false;
    const tr=Math.hypot(Math.max(0,(b[2]-pr)-(old.x1-or)),Math.max(0,(old.y0+or)-(b[1]+pr)))+pr;
    if(tr>or+0.01)return false;
    const br=Math.hypot(Math.max(0,(b[2]-pr)-(old.x1-or)),Math.max(0,(b[3]-pr)-(old.y1-or)))+pr;
    if(br>or+0.01)return false;
    const bl=Math.hypot(Math.max(0,(old.x0+or)-(b[0]+pr)),Math.max(0,(b[3]-pr)-(old.y1-or)))+pr;
    return bl<=or+0.01;
}
function clipRoundedRectangle(s,x,y,w,h,radius){
    check(s);const r=Math.min(Math.max(radius,0),w/2,h/2);
    if(r<=0||w<=0||h<=0){clip(s,x,y,w,h);return;}
    const m=s.state.matrix,sx=Math.abs(m[0]),sy=Math.abs(m[3]);
    if(m[1]===0&&m[2]===0&&Math.abs(sx-sy)<=sx*1e-5){
        const b=bounds(m,x,y,w,h),pr=r*sx,nc=intersect(s.state.clip,b),old=s.state.rclip;
        if(nc[2]<=nc[0]||nc[3]<=nc[1]){s.state.clip=[0,0,0,0];s.state.rclip=null;return;}
        if(!old||rclipInside(b,pr,old)){
            s.state.clip=nc;
            s.state.rclip={cx:(b[0]+b[2])*0.5,cy:(b[1]+b[3])*0.5,ix:(b[2]-b[0])*0.5-pr,iy:(b[3]-b[1])*0.5-pr,r:pr,x0:b[0],y0:b[1],x1:b[2],y1:b[3]};
            return;
        }
    }
    clipPath(s,roundedRectPath(x,y,w,h,r),false);
}
export function fillRectangle(s,x,y,w,h,color){quad(s,x,y,w,h,color);}
export function fillEllipse(s,x,y,w,h,color){quad(s,x,y,w,h,color,1);}
export function drawLine(s,x1,y1,x2,y2,color,width){const dx=x2-x1,dy=y2-y1,length=Math.hypot(dx,dy);if(!length)return;
    const m=multiply(s.state.matrix,[dx/length,dy/length,-dy/length,dx/length,x1,y1]);quad(s,0,-width/2,length,width,color,0,0,0,null,[0,0,1,1],m);}
export function fillRoundedRectangle(s,x,y,w,h,r,color){quad(s,x,y,w,h,color,0,Math.min(Math.max(r,0),w/2,h/2));}
export function strokeRoundedRectangle(s,x,y,w,h,r,width,color){quad(s,x,y,w,h,color,4,Math.min(Math.max(r,0),w/2,h/2),width);}
export function executeCommandsWithText(s,view,layouts){executeCommands(s,view,layouts);}
export function executeCommands(s,view,layouts){
    check(s);const data=readDoublePacket(s,view),lengths=[0,0,6,4,5,5,6];stats.commandBatches++;
    for(let cursor=0;cursor<data.length;){const op=data[cursor++],length=data[cursor++];
        if(!Number.isInteger(op)||!Number.isInteger(length)||length<0||cursor+length>data.length)throw new Error('Invalid GPU command packet.');
        const p=data.subarray(cursor,cursor+length);cursor+=length;
        if(op<=6?lengths[op]!==length:
           op===7?(length<1||(length-1)%7):op===8?(length<5||(length-5)%7):
           op===9?length!==4:op===10?length!==6:op===11?length!==7:
           op===13?(length<2||(length-2)%7):op===14?(length<6||(length-6)%7):
           op===15||op===16?length!==1:
           op===17?(length<12||(length-8)%2):op===18?(length<14||(length-10)%2):
           op===19?(length<15||!Number.isInteger(p[10])||p[10]<2||length-11-p[10]*2<0||(length-11-p[10]*2)%7):
           op===20?(length<17||!Number.isInteger(p[12])||p[12]<2||length-13-p[12]*2<0||(length-13-p[12]*2)%7):
           op===21?length!==5:op===22?length!==1:true)
            throw new Error('Invalid GPU command length.');
        switch(op){case 0:save(s);break;case 1:restore(s);break;case 2:transform(s,p[0],p[1],p[2],p[3],p[4],p[5]);break;case 3:clip(s,p[0],p[1],p[2],p[3]);break;
            case 4:fillRectangle(s,p[0],p[1],p[2],p[3],p[4]);break;case 5:fillEllipse(s,p[0],p[1],p[2],p[3],p[4]);break;case 6:drawLine(s,p[0],p[1],p[2],p[3],p[4],p[5]);break;
            case 7:clipPath(s,p.subarray(1),!!p[0]);break;case 8:drawPath(s,p.subarray(5),p[0],!!p[1],p[2],p[3],p[4]);break;
            case 9:if(!Number.isInteger(p[0])||!layouts?.[p[0]])throw new Error('Invalid GPU text resource.');drawTextLayout(s,layouts[p[0]],p[1],p[2],p[3]);break;
            case 10:fillRoundedRectangle(s,p[0],p[1],p[2],p[3],p[4],p[5]);break;case 11:strokeRoundedRectangle(s,p[0],p[1],p[2],p[3],p[4],p[5],p[6]);break;
            case 13:clipPathCached(s,p[0],p.subarray(2),!!p[1]);break;case 14:drawPathCached(s,p[0],p.subarray(6),p[1],!!p[2],p[3],p[4],p[5]);break;
            case 15:pushOpacity(s);break;case 16:popOpacity(s,p[0]);break;
            case 17:fillLinearGradientRectangleNumeric(s,p[0],p[1],p[2],p[3],p[4],p[5],p[6],p[7],p,8,p.length);break;
            case 18:fillRadialGradientRectangleNumeric(s,p[0],p[1],p[2],p[3],p[4],p[5],p[6],p[7],p[8],p[9],p,10,p.length);break;
            case 19:{const end=11+p[10]*2;fillLinearGradientPathNumeric(s,p[0],p.subarray(end),!!p[1],p[2],p[3],p[4],p[5],p[6],p[7],p[8],p[9],p,11,end);break;}
            case 20:{const end=13+p[12]*2;fillRadialGradientPathNumeric(s,p[0],p.subarray(end),!!p[1],p[2],p[3],p[4],p[5],p[6],p[7],p[8],p[9],p[10],p[11],p,13,end);break;}
            case 21:clipRoundedRectangle(s,p[0],p[1],p[2],p[3],p[4]);break;
            case 22:replayCachedLayer(s,p[0]);break;
            default:throw new Error('Unknown GPU command.');}stats.batchedCommands++;
    }
}
function pathGeometry(s,data,pathId=0){const d=check(s),m=s.state.matrix;
    const scale=Math.max(Math.hypot(m[0],m[1]),Math.hypot(m[2],m[3]),.001),tolerance=.125/scale;
    if(pathId>0){
        const quick=d.pathById.get(pathId);
        if(quick&&quick.tolerance===tolerance)return quick.figures;
    }
    const key=pathId>0?(tolerance+'|#'+pathId):(tolerance+'|'+Array.from(data).join(','));
    let f=d.paths.get(key);
    if(f){d.paths.delete(key);d.paths.set(key,f);
        if(pathId>0){if(d.pathById.size>=512)d.pathById.delete(d.pathById.keys().next().value);d.pathById.set(pathId,{tolerance,figures:f.figures});}
        return f.figures;}
    f=flatten(data,tolerance);const count=f.reduce((sum,figure)=>sum+figure.length,0);
    if(data.length<=4096*7&&count<=16384){
        while(d.paths.size>=256||d.pathPoints+count>131072){const first=d.paths.keys().next().value;d.pathPoints-=d.paths.get(first).count;d.paths.delete(first);}
        d.paths.set(key,{figures:f,count});d.pathPoints+=count;
        if(pathId>0){if(d.pathById.size>=512)d.pathById.delete(d.pathById.keys().next().value);d.pathById.set(pathId,{tolerance,figures:f});}
    }return f;
}
function stencilPath(s,data,evenOdd,paint,pathId=0){
    flush(s);const d=check(s),gl=d.gl,triangles=fanTriangles(pathGeometry(s,data,pathId),s.state.matrix);if(!triangles.length)return;
    const rect=bind(s);gl.disable(gl.BLEND);gl.enable(gl.STENCIL_TEST);gl.stencilMask(255);gl.clearStencil(0);gl.clear(gl.STENCIL_BUFFER_BIT);gl.colorMask(false,false,false,false);
    try{gl.useProgram(d.stencilProgram);gl.bindVertexArray(d.stencilVao);gl.bindBuffer(gl.ARRAY_BUFFER,d.stencilBuffer);gl.bufferData(gl.ARRAY_BUFFER,triangles,gl.STREAM_DRAW);
        gl.uniform2f(d.stencilUniform.resolution,rect[2]-rect[0],rect[3]-rect[1]);gl.uniform2f(d.stencilUniform.origin,rect[0],rect[1]);
        gl.stencilFunc(gl.ALWAYS,0,255);
        if(evenOdd)gl.stencilOp(gl.KEEP,gl.KEEP,gl.INVERT);
        else{gl.stencilOpSeparate(gl.FRONT,gl.KEEP,gl.KEEP,gl.INCR_WRAP);gl.stencilOpSeparate(gl.BACK,gl.KEEP,gl.KEEP,gl.DECR_WRAP);}
        gl.drawArrays(gl.TRIANGLES,0,triangles.length/2);stats.drawCalls++;stats.vertices+=triangles.length/2;
        gl.colorMask(true,true,true,true);gl.enable(gl.BLEND);gl.stencilMask(0);gl.stencilFunc(gl.NOTEQUAL,0,evenOdd?1:255);gl.stencilOp(gl.KEEP,gl.KEEP,gl.KEEP);paint();flush(s);
    }finally{gl.colorMask(true,true,true,true);gl.stencilMask(255);gl.disable(gl.STENCIL_TEST);gl.enable(gl.BLEND);}
}
export function drawPath(s,data,color,evenOdd,width){
    drawPathCached(s,0,data,color,evenOdd,width);
}
function drawPathCached(s,pathId,data,color,evenOdd,width){
    if(width)throw new Error('GPU strokes must use the shared stroke-outline contract (width='+width+').');
    let minX=Infinity,minY=Infinity,maxX=-Infinity,maxY=-Infinity;
    for(const f of pathGeometry(s,data,pathId))for(const v of f){
        const vx=v[0],vy=v[1];if(vx<minX)minX=vx;if(vy<minY)minY=vy;if(vx>maxX)maxX=vx;if(vy>maxY)maxY=vy;
    }
    if(minX===Infinity)return;
    stencilPath(s,data,evenOdd,()=>quad(s,minX,minY,maxX-minX,maxY-minY,color,5),pathId);
}
export function strokeDashedPath(){throw new Error('GPU dashed strokes must use the shared stroke-outline contract.');}
export function clipPath(s,data,evenOdd){
    clipPathCached(s,0,data,evenOdd);
}
function clipPathCached(s,pathId,data,evenOdd){
    flush(s);const oldTarget=s.target,oldState=s.state;
    // A small rounded control must not reserve a whole-window mask. Use the
    // same transformed geometry as stencilPath, including the inherited clip.
    const m=oldState.matrix,m0=m[0],m1=m[1],m2=m[2],m3=m[3],m4=m[4],m5=m[5];
    let ax=Infinity,ay=Infinity,bx=-Infinity,by=-Infinity;
    for(const figure of pathGeometry(s,data,pathId))for(const vertex of figure){
        const px=m0*vertex[0]+m2*vertex[1]+m4,py=m1*vertex[0]+m3*vertex[1]+m5;
        if(px<ax)ax=px;if(py<ay)ay=py;if(px>bx)bx=px;if(py>by)by=py;
    }
    const b=intersect(intersect([0,0,s.width,s.height],oldState.clip),[ax,ay,bx,by]);
    if(b[2]<=b[0]||b[3]<=b[1]){s.state={...oldState,clip:[0,0,0,0],rclip:null};return;}
    const rect=[Math.floor(b[0]),Math.floor(b[1]),Math.ceil(b[2]),Math.ceil(b[3])];
    const t=target(s.d,rect);t.refs=1;t.released=false;s.targets.push(t);s.target=t;bind(s);const gl=s.d.gl;gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT|gl.STENCIL_BUFFER_BIT);
    try{drawPathCached(s,pathId,data,'#ffffffff',evenOdd,0);flush(s);}
    finally{s.target=oldTarget;s.state=oldState;bind(s);}
    const prevMask=oldState.mask;
    s.state={...oldState,mask:t,rclip:null};s.d.mask=null;
    retireMask(s,prevMask);
}
function uploadGradientUniforms(s,kind,ax0,ax1,ax2,ax3,r0,r1,count,offsets,colors){
    const gl=s.d.gl,u=s.d.gradientUniform;gl.useProgram(s.d.gradientProgram);gl.uniform1i(u.gradientKind,kind);gl.uniform1i(u.stopCount,count);
    const axis=s.d.axisVec,radial=s.d.radialVec;
    axis[0]=ax0;axis[1]=ax1;axis[2]=ax2;axis[3]=ax3;radial[0]=r0;radial[1]=r1;radial[2]=0;radial[3]=0;
    gl.uniform4fv(u.axis,axis);gl.uniform4fv(u.radial,radial);
    gl.uniform1fv(u['offsets[0]'],offsets,0,count);
    gl.uniform4fv(u['stops[0]'],colors,0,count*4);
}
function setGradient(s,kind,axis,radial,encoded){
    flush(s);const rows=encoded.split(';'),count=rows.length;
    if(count<2||count>64)throw new Error('GPU gradients support 2..64 stops.');
    const offsets=s.d.stopOffsets,colors=s.d.stopColors;
    for(let i=0;i<count;i++){const row=rows[i],p=row.indexOf(','),c=rgba(row.slice(p+1)),j=i*4;
        offsets[i]=+row.slice(0,p);colors[j]=c[0]*c[3];colors[j+1]=c[1]*c[3];colors[j+2]=c[2]*c[3];colors[j+3]=c[3];}
    uploadGradientUniforms(s,kind,axis[0],axis[1],axis[2],axis[3],radial[0],radial[1],count,offsets,colors);
}
function setGradientNumeric(s,kind,ax0,ax1,ax2,ax3,r0,r1,data,start,end){
    flush(s);const count=(end-start)/2;
    if(count<2||count>64)throw new Error('GPU gradients support 2..64 stops.');
    const offsets=s.d.stopOffsets,colors=s.d.stopColors;
    for(let i=0,k=start;i<count;i++,k+=2){const c=rgba(data[k+1]),j=i*4;
        offsets[i]=data[k];colors[j]=c[0]*c[3];colors[j+1]=c[1]*c[3];colors[j+2]=c[2]*c[3];colors[j+3]=c[3];}
    uploadGradientUniforms(s,kind,ax0,ax1,ax2,ax3,r0,r1,count,offsets,colors);
}
export function fillLinearGradientRectangle(s,x,y,w,h,sx,sy,ex,ey,stops){setGradient(s,1,[sx,sy,ex,ey],[0,0,0,0],stops);quad(s,x,y,w,h,'#ffffffff',3);flush(s);}
function fillLinearGradientRectangleNumeric(s,x,y,w,h,sx,sy,ex,ey,data,start,end){setGradientNumeric(s,1,sx,sy,ex,ey,0,0,data,start,end);quad(s,x,y,w,h,'#ffffffff',3);flush(s);}
export function fillLinearGradientPath(s,data,evenOdd,x,y,w,h,sx,sy,ex,ey,stops){setGradient(s,1,[sx,sy,ex,ey],[0,0,0,0],stops);stencilPath(s,data,evenOdd,()=>quad(s,x,y,w,h,'#ffffffff',3));}
function fillLinearGradientPathNumeric(s,pathId,data,evenOdd,x,y,w,h,sx,sy,ex,ey,stopsData,start,end){setGradientNumeric(s,1,sx,sy,ex,ey,0,0,stopsData,start,end);stencilPath(s,data,evenOdd,()=>quad(s,x,y,w,h,'#ffffffff',3),pathId);}
export function fillRadialGradientRectangle(s,x,y,w,h,cx,cy,ox,oy,rx,ry,stops){setGradient(s,2,[cx,cy,ox,oy],[rx,ry,0,0],stops);quad(s,x,y,w,h,'#ffffffff',3);flush(s);}
function fillRadialGradientRectangleNumeric(s,x,y,w,h,cx,cy,ox,oy,rx,ry,data,start,end){setGradientNumeric(s,2,cx,cy,ox,oy,rx,ry,data,start,end);quad(s,x,y,w,h,'#ffffffff',3);flush(s);}
export function fillRadialGradientPath(s,data,evenOdd,x,y,w,h,cx,cy,ox,oy,rx,ry,stops){setGradient(s,2,[cx,cy,ox,oy],[rx,ry,0,0],stops);stencilPath(s,data,evenOdd,()=>quad(s,x,y,w,h,'#ffffffff',3));}
function fillRadialGradientPathNumeric(s,pathId,data,evenOdd,x,y,w,h,cx,cy,ox,oy,rx,ry,stopsData,start,end){setGradientNumeric(s,2,cx,cy,ox,oy,rx,ry,stopsData,start,end);stencilPath(s,data,evenOdd,()=>quad(s,x,y,w,h,'#ffffffff',3),pathId);}
export function createImageToken(){return {};}
function setFilter(s,t,smoothing){const desired=!!smoothing;if(t.smoothing===desired)return;flush(s);const gl=s.d.gl,mode=desired?gl.LINEAR:gl.NEAREST;
    gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,t.handle);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,mode);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,mode);t.smoothing=desired;}
// Browser VideoFrame -> current GL texture. No getImageData/readPixels/CPU canvas staging.
export function drawExternalImage(s,image,sx,sy,sw,sh,x,y,dw,dh){
    const d=check(s),gl=d.gl,source=image.source??image,token=image.token??image;
    const w=image.width??source.displayWidth??source.width,h=image.height??source.displayHeight??source.height;
    requireHdrVideo(d,image);flush(s);let t=d.images.get(token);
    if(t&&(t.w!==w||t.h!==h)){releaseTexture(d,t);d.images.delete(token);t=null;}
    if(!t){if(d.images.size>=128)evictTexture(d,'image');
        t=texture(d,w,h,null,!!d.hdr);t.external=true;
        (token.releases??=new Map()).set(d,()=>{const old=d.images.get(token);if(old?.external){releaseTexture(d,old);d.images.delete(token);d.texture=null;}});}
    touchImage(d,token,t);
    if(t.version!==image.version){gl.bindTexture(gl.TEXTURE_2D,t.handle);gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,false);
        gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.BROWSER_DEFAULT_WEBGL);
        try{gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,gl.RGBA,d.hdr?gl.HALF_FLOAT:gl.UNSIGNED_BYTE,source);}
        finally{if(d.hdr)gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.NONE);}
        const error=gl.getError();if(error!==gl.NO_ERROR)throw Error('Video GPU upload failed: '+error);t.version=image.version;stats.imageUploads++;}
    d.texture=null;quad(s,x,y,dw,dh,'#ffffffff',2,0,0,t,[sx/w,sy/h,(sx+sw)/w,(sy+sh)/h]);flush(s);return true;
}
function imageTexture(s,token,rgba,w,h){const d=check(s);let t=d.images.get(token);if(t)return touchImage(d,token,t);
    if(!token.pixels){const data=packetBytes(rgba);if(data.length!==w*h*4)throw new Error('Invalid GPU image upload.');token.pixels=new Uint8Array(data);token.w=w;token.h=h;}
    if(token.w!==w||token.h!==h)throw new Error('GPU image token dimensions changed.');
    flush(s);if(d.images.size>=128)evictTexture(d,'image');
    t=texture(d,w,h,token.pixels);touchImage(d,token,t);d.texture=null;stats.imageUploads++;return t;}
function packetBytes(view){if(ArrayBuffer.isView(view))return view;const data=new Uint8Array(view.byteLength);view.copyTo(data);return data;}
export function drawImage(s,token,rgba,w,h,sx,sy,sw,sh,x,y,dw,dh,smoothing){const t=imageTexture(s,token,rgba,w,h);
    setFilter(s,t,smoothing);quad(s,x,y,dw,dh,'#ffffffff',2,0,0,t,[sx/w,sy/h,(sx+sw)/w,(sy+sh)/h]);}
export function fillImageBrush(s,token,rgba,iw,ih,path,hasPath,evenOdd,x,y,w,h,tiles,smoothing){save(s);
    try{clip(s,x,y,w,h);if(hasPath)clipPath(s,path,evenOdd);const t=imageTexture(s,token,rgba,iw,ih);setFilter(s,t,smoothing);
        for(let i=0;i<tiles.length;i+=10){
            const sx=tiles[i],sy=tiles[i+1],sw=tiles[i+2],sh=tiles[i+3],dx=tiles[i+4],dy=tiles[i+5],dw=tiles[i+6],dh=tiles[i+7],fx=tiles[i+8],fy=tiles[i+9];
            let u0=sx/iw,v0=sy/ih,u1=(sx+sw)/iw,v1=(sy+sh)/ih;if(fx)[u0,u1]=[u1,u0];if(fy)[v0,v1]=[v1,v0];
            quad(s,dx,dy,dw,dh,'#ffffffff',2,0,0,t,[u0,v0,u1,v1]);}
    }finally{restore(s);}}
export function createTextMeasurementContext(canvas) {
    return {d: devices.get(canvas) ?? makeDevice(canvas), ended: false};
}
export function createTextLayout(s,...args){const d=check(s),layout=measureLayout({ctx:d.measure,ended:false},...args);stats.activeTextLayouts++;stats.totalTextLayouts++;return layout;}
export function writeTextLayoutMetrics(layout,output){copyTextMetrics(layout,output);}
export function disposeTextLayout(layout){if(!layout.disposed){releaseLayout(layout);stats.activeTextLayouts--;}}
// Rasterize at the font ascent; line-height leading belongs to placement, not the atlas.
function textRun(s,layout,line,left,right,scaleX,scaleY,color,stroke){
    const d=check(s),ascent=line.rasterAscent??layout.ascent,height=line.rasterHeight??layout.rasterHeight,lineText=line.nativeText??line.text;
    if(line._cachedText!==lineText||line._cachedAscent!==ascent||line._cachedHeight!==height||line._cachedFont!==layout.font){
        line._cachedText=lineText;line._cachedAscent=ascent;line._cachedHeight=height;line._cachedFont=layout.font;
        line._baseIdentity=`${layout.font}|${layout.fontStretch}|${layout.letterSpacing}|${layout.language}|${line.direction}|${line.kerning}|${lineText}|${ascent}|${height}`;
        line._potentialColorEmoji=mayContainColorEmoji(lineText);
    }
    // Keep native RGB for emoji and apply drawing opacity to the entire tile.
    // Ordinary shaped text can keep using one white atlas slot across colors.
    const rasterInk=!stroke&&line._potentialColorEmoji
        ? (typeof color==='number'?decodeColor(color):color).slice(0,7) : null;
    const strokeKey=stroke?.key??'';
    const identity=rasterInk?`${line._baseIdentity}|color:${rasterInk}`
        :strokeKey?`${line._baseIdentity}|${strokeKey}`:line._baseIdentity;
    const quick=line._lastRun;
    if(quick&&quick.d===d&&!quick.evicted&&quick.identity===identity&&quick.scaleX===scaleX&&quick.scaleY===scaleY&&quick.left===left&&quick.right===right)
        {quick.page.stamp=++d.clock;return quick;}
    const key=`${identity}|${scaleX}|${scaleY}|${left}|${right}`;
    let run=d.runs.get(key);if(run){run.page.stamp=++d.clock;line._lastRun=run;return run;}
    for(const existing of d.runs.values())if(existing.identity===identity&&(existing.scaleX!==scaleX||existing.scaleY!==scaleY)) {
        flush(s);
        for(const [k,r]of d.runs)if(r.identity===identity&&(r.scaleX!==scaleX||r.scaleY!==scaleY)){r.evicted=true;d.runs.delete(k);}
        for(const page of [...d.atlases])if(![...d.runs.values()].some(r=>r.page===page)) {
            d.atlases.splice(d.atlases.indexOf(page),1);releaseTexture(d,page.texture);d.texture=null;
        }
        break;
    }
    const pad=3+(stroke?.pad??0);
    const w=Math.max(1,Math.ceil((right-left+pad*2)*scaleX)),h=Math.max(1,Math.ceil((height+pad*2)*scaleY));
    if(w>1024||h>1024)throw new Error('GPU text run exceeds the 1024px atlas slot. Constrain or wrap the text.');
    let page=d.atlases.at(-1);
    if(page&&page.x+w>1024){page.x=0;page.y+=page.row;page.row=0;}
    if(!page||page.y+h>1024){flush(s);
        if(d.atlases.length>=4)evictTexture(d,'atlas');
        page={texture:texture(d,1024,1024),x:0,y:0,row:0};d.atlases.push(page);d.texture=null;}
    let canvas=d.textCanvas,ctx=d.textCtx;
    if(!canvas){canvas=d.textCanvas=typeof OffscreenCanvas==='function'?new OffscreenCanvas(w,h):Object.assign(document.createElement('canvas'),{width:w,height:h});ctx=d.textCtx=canvas.getContext('2d');}
    else if(canvas.width!==w||canvas.height!==h){canvas.width=w;canvas.height=h;}
    else{ctx.setTransform(1,0,0,1,0,0);ctx.clearRect(0,0,w,h);}
    ctx.scale(scaleX,scaleY);const fontScale=configureTextLayoutPaint(ctx,layout,rasterInk??'#fff',stroke);ctx.direction=line.direction;ctx.fontKerning=line.kerning;if(stroke)ctx.strokeText(lineText,(pad-left)*fontScale,(pad+ascent)*fontScale);else ctx.fillText(lineText,(pad-left)*fontScale,(pad+ascent)*fontScale);
    flush(s);const gl=d.gl;gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,page.texture.handle);gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,false);
    gl.texSubImage2D(gl.TEXTURE_2D,0,page.x,page.y,gl.RGBA,gl.UNSIGNED_BYTE,canvas);
    page.stamp=++d.clock;
    run={d,identity,scaleX,scaleY,left,right,page,x:page.x,y:page.y,w,h,pad,hasNativeInk:rasterInk!==null,evicted:false};page.x+=w;page.row=Math.max(page.row,h);d.runs.set(key,run);line._lastRun=run;d.texture=null;stats.textUploads++;return run;
}
// Fit native-pitch glyph bitmaps, retaining linear filtering for extra transforms.
function fitGlyphOrigin(s, matrix, x, y) {
    if (Math.abs(matrix[0]-s.scaleX)>s.scaleX*0.000001 || Math.abs(matrix[3]-s.scaleY)>s.scaleY*0.000001 || matrix[1]!==0 || matrix[2]!==0)
        return [x,y];
    return [(Math.floor(matrix[0]*x+matrix[4]+0.5)-matrix[4])/matrix[0],
        (Math.floor(matrix[3]*y+matrix[5]+0.5)-matrix[5])/matrix[3]];
}
export function strokeTextLayout(s,layout,x,y,color,width,cap,join,miter,dashOffset,dashes){drawTextLayout(s,layout,x,y,color,makeTextStroke(width,cap,join,miter,dashOffset,dashes));}
export function drawTextLayout(s,layout,x,y,color,stroke=null){
    check(s);if(layout.disposed)throw new Error('Text layout has been disposed.');
    const [scaleX,scaleY]=glyphRasterScale(s.state.matrix,s.scaleX,s.scaleY);
    let opacityOnly;
    if(typeof color==="string" && !/^#[0-9a-f]{8}$/i.test(color)) color=decodeColor(color);
    // Align the layout box before deriving tile bounds. The atlas quad already
    // fits the parent translation, including the local origin of a mask layer.
    const m=s.state.matrix;
    if (!m[1] && !m[2] && m[0]===s.scaleX && m[3]===s.scaleY) {
        x=Math.round(x*s.scaleX)/s.scaleX;
        y=Math.round(y*s.scaleY)/s.scaleY;
    }
    const halo=stroke?.pad??0; for(const line of layout.lines){const ascent=line.rasterAscent??layout.ascent,height=line.rasterHeight??layout.rasterHeight;const left=Math.max(Math.min(0,line.inkLeft??0)-halo,-line.left-halo),right=Math.min(Math.max(line.width,line.inkRight??line.width)+halo,layout.width-line.left+halo);if(right<=left)continue;
      // Rasterize slices of the same shaped line; never reshape individual slices.
      const tileWidth=1024/scaleX-2*(3+halo);
      if(!(tileWidth>0))throw new Error('GPU text scale exceeds the atlas budget.');
      for(let start=left;start<right;start+=tileWidth){const stop=Math.min(right,start+tileWidth);
        const visible=intersect(bounds(s.state.matrix,x+line.left+start-3-halo,y+line.baseline-ascent-3-halo,stop-start+6+halo*2,height+6+halo*2),s.state.clip);
        if(visible[2]<=visible[0]||visible[3]<=visible[1])continue;
        const run=textRun(s,layout,line,start,stop,scaleX,scaleY,color,stroke);
        const [x0,y0]=fitGlyphOrigin(s,s.state.matrix,x+line.left+start-run.pad,y+line.baseline-ascent-run.pad);
        const bw=run.w/scaleX,bh=run.h/scaleY;
        // Keep the outer bitmap/filter gutter; internal slices must not overlap.
        const x1=Math.max(x-halo,x0,x+line.left+start-(start===left?3:0)),y1=Math.max(y-halo,y0),x2=Math.min(x+layout.width+halo,x0+bw,x+line.left+stop+(stop===right?3:0)),y2=Math.min(y+layout.height+halo,y0+bh);if(x2<=x1||y2<=y1)continue;
        const uv=[(run.x+(x1-x0)*scaleX)/1024,(run.y+(y1-y0)*scaleY)/1024,(run.x+(x2-x0)*scaleX)/1024,(run.y+(y2-y0)*scaleY)/1024];
        const tint=run.hasNativeInk
            ? (opacityOnly??=(typeof color==='number'?(color|0x00ffffff)>>>0:'#ffffff'+color.slice(7)))
            : color;
        quad(s,x1,y1,x2-x1,y2-y1,tint,2,0,0,run.page.texture,uv);
      }
    }
}
export function drawText(s,text,x,y,color,family,size,bold,italic){const layout=createTextLayout(s,text,family,size,bold,italic,Number.POSITIVE_INFINITY,Number.POSITIVE_INFINITY,0,0,0,0,0,0,null);
    try{drawTextLayout(s,layout,x,y,color);}finally{disposeTextLayout(layout);}}
// GPU layers use texture framebuffers; no browser bitmap/frame readback.
function pushLayer(s,kind,filter,rect,budget){
    check(s);flush(s);const w=Math.max(1,rect[2]-rect[0]),h=Math.max(1,rect[3]-rect[1]);
    if(w*h*(kind==='opacity'||kind==='blend'?4:16)*(s.d.hdr?2:1)>budget)throw new Error('GPU effect layer budget exceeded.');
    if(s.layers.length>=16)throw new Error('GPU effect nesting budget exceeded.');
    const t=target(s.d,[rect[0],rect[1],rect[0]+w,rect[1]+h]);
    // save/transform/clip mutate the current state before restore replaces it.
    // The layer's composite must use its entry state, never a child's text clip.
    if(s.state.mask)s.state.mask.refs++;
    s.layers.push({kind,filter,target:t,parent:s.target,state:{...s.state,matrix:s.state.matrix.slice(),clip:s.state.clip.slice()},depth:s.depth,budget});s.target=t;
    const gl=s.d.gl;bind(s);gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT|gl.STENCIL_BUFFER_BIT);s.d.mask=null;
}
export function pushOpacity(s){const b=intersect(s.state.clip,s.target?.rect??[0,0,s.width,s.height]);
    pushLayer(s,'opacity',null,[Math.floor(b[0]),Math.floor(b[1]),Math.max(Math.floor(b[0])+1,Math.ceil(b[2])),Math.max(Math.floor(b[1])+1,Math.ceil(b[3]))],textureBudget(s.d));}
function topLayer(s,kind){check(s);const entry=s.layers.at(-1);if(!entry||entry.kind!==kind||entry.depth!==s.depth)throw new Error('GPU layer scopes must close in order.');return entry;}
export function pushTextMask(s,x,y,w,h){
    check(s);if(![x,y,w,h].every(Number.isFinite)||w<0||h<0)throw new Error('Invalid text paint bounds.');
    const b=intersect(intersect(bounds(s.state.matrix,x,y,w,h),s.state.clip),s.target?.rect??[0,0,s.width,s.height]);
    const r=[Math.floor(b[0]),Math.floor(b[1]),Math.max(Math.floor(b[0])+1,Math.ceil(b[2])),Math.max(Math.floor(b[1])+1,Math.ceil(b[3]))];
    if((r[2]-r[0])*(r[3]-r[1])>4*1024*1024)throw new Error('Text paint mask exceeds its 4-megapixel budget.');
    pushLayer(s,'text-paint',null,r,textureBudget(s.d));
}
export function beginTextMask(s){
    const paint=topLayer(s,'text-paint');pushLayer(s,'text-alpha',null,paint.target.rect,textureBudget(s.d));
    // Parent coverage already affected the paint target. The glyph alpha must
    // not apply it again when the two targets are multiplied on composition.
    const prevMask=s.state.mask;s.state={...s.state,mask:null};s.d.mask=null;retireMask(s,prevMask);
}
export function popTextMask(s){
    const alpha=topLayer(s,'text-alpha');flush(s);s.layers.pop();const alphaPrev=s.state.mask;
    const paint=topLayer(s,'text-paint');s.layers.pop();s.target=paint.parent;s.state={...paint.state,mask:alpha.target};s.d.mask=null;bind(s);
    try{composite(s,paint.target);}
    finally{s.state=paint.state;s.d.mask=null;releaseTarget(s.d,alpha.target);releaseTarget(s.d,paint.target);s.d.texture=null;retireMask(s,alphaPrev);retireMask(s,alpha.state.mask);}
}
function composite(s,t,color='#ffffffff',dx=0,dy=0){const r=t.rect;quad(s,r[0]+dx,r[1]+dy,r[2]-r[0],r[3]-r[1],color,6,0,0,t.texture,[0,1,1,0],identity);flush(s);}
export function popOpacity(s,opacity){const entry=topLayer(s,'opacity');flush(s);s.layers.pop();const prevMask=s.state.mask;s.target=entry.parent;s.state=entry.state;s.d.mask=null;retireMask(s,prevMask);bind(s);
    try{composite(s,entry.target,'#ffffff'+Math.round(opacity*255).toString(16).padStart(2,'0'));}finally{releaseTarget(s.d,entry.target);s.d.texture=null;}}
export function pushColorFilter(s,values,linear,bounded,x,y,w,h,budget){
    if(values.length!==20&&values.length!==512)throw new Error('Invalid color filter data.');
    const b=bounded?bounds(s.state.matrix,x,y,w,h):[0,0,s.width,s.height];
    const rect=[Math.floor(b[0]),Math.floor(b[1]),Math.ceil(b[2]),Math.ceil(b[3])];
    pushLayer(s,'effect',{sigma:0,values:new Float32Array(values),linear},rect,budget);
}
export function pushRasterEffect(s,filter,bounded=false,x=0,y=0,w=0,h=0,budget=Number.MAX_SAFE_INTEGER){
    const blur=/^blur\(([\d.e+-]+)px\)$/.exec(filter),shadow=/^drop-shadow\(([\d.e+-]+)px ([\d.e+-]+)px ([\d.e+-]+)px (#[\da-f]{8})\)$/i.exec(filter);
    if(!blur&&!shadow)throw new Error('Unsupported GPU effect filter.');
    const effect=blur?{sigma:+blur[1]}:{dx:+shadow[1],dy:+shadow[2],sigma:+shadow[3],color:shadow[4]};
    if(!Number.isFinite(effect.sigma)||effect.sigma<0||effect.sigma>512)throw new Error('GPU blur sigma budget exceeded.');
    const b=bounded?bounds(s.state.matrix,x,y,w,h):[0,0,s.width,s.height];
    const pad=Math.ceil(effect.sigma*3),rect=[Math.floor(b[0]-pad+Math.min(0,effect.dx??0)),Math.floor(b[1]-pad+Math.min(0,effect.dy??0)),Math.ceil(b[2]+pad+Math.max(0,effect.dx??0)),Math.ceil(b[3]+pad+Math.max(0,effect.dy??0))];
    pushLayer(s,'effect',effect,rect,budget);
}
const filterVertex=`#version 300 es
layout(location=0) in vec2 p;out vec2 uv;void main(){gl_Position=vec4(p,0.,1.);uv=p*.5+.5;}`;
// Blur, color matrix and color table are separate programs for the same reason as the gradients.
const blurFragment=`#version 300 es
precision highp float;in vec2 uv;out vec4 color;uniform sampler2D image;uniform vec2 stepSize,offset;uniform float sigma;uniform vec4 tint;uniform bool shadow;
void main(){vec4 result=vec4(0.);float total=0.;int radius=int(ceil(sigma*3.));for(int i=-96;i<=96;i++){
if(abs(i)>radius)continue;float weight=sigma==0.?1.:exp(-float(i*i)/(2.*sigma*sigma));vec2 q=uv-offset+stepSize*float(i);
vec4 sampleColor=any(lessThan(q,vec2(0.)))||any(greaterThan(q,vec2(1.)))?vec4(0.):texture(image,q);result+=sampleColor*weight;total+=weight;}
result/=max(total,.00001);color=shadow?vec4(tint.rgb*tint.a,tint.a)*result.a:result;}`;
const colorFilterStart=`#version 300 es
precision highp float;in vec2 uv;out vec4 color;uniform sampler2D image;uniform int conversion;
vec3 decodeFilter(vec3 c){return mix(c/12.92,pow((c+.055)/1.055,vec3(2.4)),greaterThan(c,vec3(.04045)));}
vec3 encodeFilter(vec3 c){return mix(12.92*c,1.055*pow(c,vec3(1./2.4))-.055,greaterThan(c,vec3(.0031308)));}
`;
const colorFilterMain=`
void main(){vec4 p=texture(image,uv);
    vec4 c=vec4(p.a>0.?clamp(p.rgb/p.a,0.,1.):vec3(0.),p.a);
    if(conversion==1)c.rgb=decodeFilter(c.rgb);
    if(conversion==-1)c.rgb=encodeFilter(c.rgb);
    c=apply(c);
    if(conversion==1)c.rgb=encodeFilter(c.rgb);
    if(conversion==-1)c.rgb=decodeFilter(c.rgb);
    color=vec4(c.rgb*c.a,c.a);
}`;
const filterFragments={blur:blurFragment,
matrix:colorFilterStart+`uniform vec4 rows[5];
vec4 apply(vec4 c){return clamp(vec4(dot(rows[0],c),dot(rows[1],c),dot(rows[2],c),dot(rows[3],c))+rows[4],0.,1.);}`+colorFilterMain,
table:colorFilterStart+`uniform vec4 lut[128];
float channel(float c,int index){
    int i=int(floor(c*255.+.5));
    float pair=lut[i/2][index];
    return (i%2==0?mod(pair,256.):floor(pair/256.))/255.;
}
vec4 apply(vec4 c){return vec4(channel(c.r,0),channel(c.g,1),channel(c.b,2),channel(c.a,3));}`+colorFilterMain};
const filterNames={blur:['image','stepSize','offset','sigma','tint','shadow'],matrix:['image','conversion','rows[0]'],table:['image','conversion','lut[0]']};
function filterProgram(d,kind){
    const gl=d.gl;let item=d.filters[kind];
    if(!item){const handle=program(gl,filterVertex,filterFragments[kind]);item=d.filters[kind]={handle,uniform:locations(gl,handle,filterNames[kind])};}
    ensureFilterVertices(d);
    return item;
}
function ensureFilterVertices(d){
    const gl=d.gl;
    if(!d.filterVao){d.filterVao=gl.createVertexArray();d.filterBuffer=gl.createBuffer();gl.bindVertexArray(d.filterVao);gl.bindBuffer(gl.ARRAY_BUFFER,d.filterBuffer);
        gl.bufferData(gl.ARRAY_BUFFER,new Float32Array([-1,-1,1,-1,-1,1,-1,1,1,-1,1,1]),gl.STATIC_DRAW);gl.enableVertexAttribArray(0);gl.vertexAttribPointer(0,2,gl.FLOAT,false,8,0);}
}
// Programs belong to the current device. Poll only at the next paint, without
// querying shader status (a blocking driver call) while the link is pending.
export function prepareShader(s,name,source){
    const d=check(s),gl=d.gl,m=s.state.matrix;
    if(m[0]*m[3]===m[1]*m[2])return -1;
    const cache=d.shaderPrograms??=new Map(),key=source||name;
    let item=cache.get(key);
    if(item===null)return -1;
    try{
        if(!item){
            if(!source)throw Error('No compatible GLSLES300 source');
            if(d.parallelCompile===undefined)d.parallelCompile=gl.getExtension('KHR_parallel_shader_compile');
            const fragment=d.hdr?source.replace('\n','\n#define MX_LINEAR_TARGET 1\n'):source;
            item={handle:program(gl,filterVertex,fragment,!!d.parallelCompile)};
            cache.set(key,item);
        }
        if(!item.uniform){
            if(d.parallelCompile&&!gl.getProgramParameter(item.handle,d.parallelCompile.COMPLETION_STATUS_KHR)){
                for(const layer of s.layers)if(layer.kind==='cache')layer.pendingShader=true;
                return 0;
            }
            if(!gl.getProgramParameter(item.handle,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(item.handle));
            item.uniform=locations(gl,item.handle,['mxData[0]','mxImage0','mxImage1','mxImage2','mxImage3']);
        }
        s.nextShader=item;
        return 1;
    }catch(error){
        if(item)gl.deleteProgram(item.handle);
        cache.set(key,null);
        console.warn('GLSLES300 '+name+': '+error.message);
        return -1;
    }
}
export function pushShader(s,bounded,x,y,w,h,budget){
    const m=s.state.matrix,viewport=s.target?.rect??[0,0,s.width,s.height];
    const b=bounded?intersect(viewport,bounds(m,x,y,w,h)):viewport;
    const rect=[Math.floor(b[0]),Math.floor(b[1]),Math.ceil(b[2]),Math.ceil(b[3])];
    pushLayer(s,'effect',{shader:s.nextShader,images:[]},rect,budget);
    s.nextShader=null;
    return [...m,rect[0],rect[1],s.target.texture.h];
}
export function setShaderData(s,values){
    topLayer(s,'effect').filter.data=new Float32Array(values);
}
const premultipliedInputs=new WeakMap();
export function setShaderImage(s,token,pixels,w,h){
    let input=premultipliedInputs.get(token);
    if(!input){
        token.pixels??=new Uint8Array(packetBytes(pixels));
        token.w=w;token.h=h;
        const rgba=token.pixels.slice();
        for(let i=0;i<rgba.length;i+=4)
            for(let k=i;k<i+3;k++)rgba[k]=Math.round(rgba[k]*rgba[i+3]/255);
        input={pixels:rgba,w,h};premultipliedInputs.set(token,input);
    }
    topLayer(s,'effect').filter.images.push(input);
}
function shaderPass(s,source,destination,filter){
    const d=s.d,gl=d.gl,{handle,uniform:u}=filter.shader;
    const inputs=new Map();
    try{
        // Pin these images while uploading the remaining samplers.
        for(const image of filter.images)if(!inputs.has(image)){
            inputs.set(image,imageTexture(s,image,null,image.w,image.h));
            d.images.delete(image);
        }
        ensureFilterVertices(d);
        gl.bindFramebuffer(gl.FRAMEBUFFER,destination.framebuffer);
        gl.viewport(0,0,destination.texture.w,destination.texture.h);
        gl.disable(gl.BLEND);gl.useProgram(handle);gl.bindVertexArray(d.filterVao);
        gl.uniform4fv(u['mxData[0]'],filter.data);
        for(let i=0;i<=filter.images.length;i++){
            gl.activeTexture(gl.TEXTURE0+i);
            gl.bindTexture(gl.TEXTURE_2D,i?inputs.get(filter.images[i-1]).handle:source.texture.handle);
            gl.uniform1i(u['mxImage'+i],i);
        }
        gl.drawArrays(gl.TRIANGLES,0,6);stats.drawCalls++;
    }finally{
        for(const [image,t] of inputs)touchImage(d,image,t);
        gl.activeTexture(gl.TEXTURE0);gl.enable(gl.BLEND);
    }
}
function filterPass(s,source,destination,sigma,horizontal,shadow=null,filter=null){
    const d=s.d,gl=d.gl,matrix=filter?.values.length===20,{handle,uniform:u}=filterProgram(d,filter?(matrix?'matrix':'table'):'blur');
    gl.bindFramebuffer(gl.FRAMEBUFFER,destination.framebuffer);gl.viewport(0,0,destination.texture.w,destination.texture.h);gl.disable(gl.BLEND);gl.useProgram(handle);gl.bindVertexArray(d.filterVao);
    gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,source.texture.handle);gl.uniform1i(u.image,0);
    if(filter){
        gl.uniform1i(u.conversion,(matrix&&filter.linear?1:0)-(d.hdr?1:0));
        gl.uniform4fv(u[matrix?'rows[0]':'lut[0]'],filter.values);
    }else{
        gl.uniform1f(u.sigma,sigma);gl.uniform2f(u.stepSize,horizontal?1/source.texture.w:0,horizontal?0:1/source.texture.h);
        gl.uniform1i(u.shadow,shadow?1:0);gl.uniform2f(u.offset,(shadow?.dx??0)/source.texture.w,-(shadow?.dy??0)/source.texture.h);
        const tint=shadow?rgba(shadow.color):[1,1,1,1];
        gl.uniform4fv(u.tint,new Float32Array(d.hdr&&shadow?[...srgbToP3(tint.slice(0,3)),tint[3]]:tint));
    }
    gl.drawArrays(gl.TRIANGLES,0,6);stats.drawCalls++;gl.enable(gl.BLEND);
}
export function popRasterEffect(s){const entry=topLayer(s,'effect');flush(s);s.layers.pop();const d=s.d,effect=entry.filter,prevMask=s.state.mask;let first,second,maskRetired=false;
    try{second=target(d,entry.target.rect);
        if(effect.shader)shaderPass(s,entry.target,second,effect);
        else if(effect.values)filterPass(s,entry.target,second,0,false,null,effect);
        else {first=target(d,entry.target.rect);const passes=Math.max(1,Math.ceil(effect.sigma*effect.sigma/1024)),sigma=effect.sigma/Math.sqrt(passes);let source=entry.target;
        for(let i=0;i<passes;i++){filterPass(s,source,first,sigma,true);filterPass(s,first,second,sigma,false,i===passes-1&&effect.color?effect:null);source=second;}}
        s.target=entry.parent;s.state=entry.state;d.mask=null;maskRetired=true;retireMask(s,prevMask);bind(s);composite(s,second);if(effect.color)composite(s,entry.target);
    }finally{s.target=entry.parent;s.state=entry.state;d.mask=null;if(!maskRetired)retireMask(s,prevMask);bind(s);releaseTarget(d,first);releaseTarget(d,second);releaseTarget(d,entry.target);d.texture=null;}}
export function end(s){if(s.ended)return;let error;
    try{flush(s);}catch(e){error=e;}finally{
        for(const layer of s.layers)releaseTarget(s.d,layer.target);
        for(const t of s.targets)if(!t.released)releaseTarget(s.d,t);
        s.layers=[];s.targets=[];s.states=[];s.commandScratch=null;s.ended=true;s.d.active=null;s.d.count=0;s.d.boundTextures.length=0;s.d.texture=null;s.d.mask=null;stats.activeSessions--;
    }if(error)throw error;notifyFirstFrame(s.d.canvas);}
function disposeDevice(d,abandoned=false){
    if(d.disposed)return;
    disposeHdr(d);
    if(d.meshTargets){for(const t of d.meshTargets)mesh.releaseTriangleTarget(t,d.lost||abandoned);d.meshTargets.clear();}mesh.disposeTriangles(d.gl,d.lost||abandoned);d.disposed=true;d.abandoned=abandoned;const gl=d.gl;
    if(d.active){try{end(d.active);}catch{}}
    drainTargetPool(d);
    releaseCachedLayersOf(d);
    for(const t of [...d.resources])releaseTexture(d,t);d.images.clear();d.runs.clear();d.paths.clear();d.pathById.clear();d.atlases=[];
    if(!abandoned){
      for(const name of ['program','gradientProgram','stencilProgram','projectionProgram'])if(d[name])gl.deleteProgram(d[name]);
      if(d.shaderPrograms)for(const item of d.shaderPrograms.values())if(item)gl.deleteProgram(item.handle);
      for(const item of Object.values(d.filters))gl.deleteProgram(item.handle);
      for(const name of ['buffer','stencilBuffer','filterBuffer','projectionBuffer'])if(d[name])gl.deleteBuffer(d[name]);
      for(const name of ['vao','stencilVao','filterVao','projectionVao'])if(d[name])gl.deleteVertexArray(d[name]);
    }
    d.drawingCanvas.removeEventListener('webglcontextlost',d.onLost);d.drawingCanvas.removeEventListener('webglcontextrestored',d.onRestored);
    if(live.delete(d))stats.activeDevices--;}
export function disposeCanvas(canvas){const d=devices.get(canvas);if(d){disposeDevice(d);devices.delete(canvas);}}

export function createMeshTarget(canvas,w,h){const d=devices.get(canvas);if(!d||!d.active)throw Error('Create mesh inside GPU drawing frame');flush(d.active);d.meshTargets??=new Set();const bytes=w*h*8;if(d.bytes+meshBytes(d)+bytes>textureBudget(d)&&d.targetPool.length)drainTargetPool(d,bytes);if(meshBytes(d)+bytes>48*1024*1024 || d.bytes+meshBytes(d)+bytes>textureBudget(d))throw Error('Mesh target budget exceeded');const t=mesh.createTriangleTarget(d.gl,w,h);t.owner=d;d.meshTargets.add(t);return t;}
export function disposeMeshTarget(t){if(t.owner.meshTargets?.delete(t))mesh.releaseTriangleTarget(t,t.owner.abandoned||t.owner.lost);}
export function renderMesh(t,json,transparent){if(!t.owner.active||t.owner.disposed)throw Error('Render meshes inside GPU frame');flush(t.owner.active);mesh.renderTriangles(t,json,transparent);}
export function renderScene(t,bytes,transparent){if(!t.owner.active||t.owner.disposed)throw Error('Render scene3D inside GPU frame');flush(t.owner.active);mesh.renderSceneBinary(t,bytes,transparent);}
export function drawMesh(s,t,x,y,w,h){check(s);if(t.owner!==s.d||t.disposed)throw Error('Foreign GPU mesh target');flush(s);quad(s,x,y,w,h,'#ffffffff',6,0,0,{handle:t.texture,w:t.w,h:t.h},[0,1,1,0]);flush(s);}

export function getMeshDiagnostics(canvas){return mesh.getTriangleDiagnostics(devices.get(canvas)?.gl??canvas.getContext('webgl2'));}
export function importMeshWorkerFrame(client,frame,target){
 const d=target.owner;if(!d.active||d.disposed||d.lost||target.disposed)throw Error('Import worker mesh inside current GPU frame');
 flush(d.active);workerMesh.consumeMeshWorkerFrame(client,frame,target,bitmap=>workerMesh.uploadMeshBitmap(target,bitmap));
}
// 3D projection (Rotate3DTransform): the subtree is captured in a layer, then a pass maps each destination pixel back
// through the inverse device homography (perspective-exact) into a temporary target that composites like any layer.
const projectionVertex=`#version 300 es
layout(location=0) in vec2 p;uniform vec2 resolution,origin;out vec2 world;void main(){world=p;gl_Position=vec4((p-origin)/resolution*vec2(2.,-2.)+vec2(-1.,1.),0.,1.);}`;
const projectionFragment=`#version 300 es
precision highp float;in vec2 world;out vec4 color;uniform sampler2D image;uniform mat3 inverse;uniform vec3 forwardW;uniform vec4 source;
void main(){vec3 q=inverse*vec3(world,1.);if(abs(q.z)<1e-12)discard;vec2 sp=q.xy/q.z;if(dot(forwardW,vec3(sp,1.))<=1e-7)discard;
vec2 uv=vec2((sp.x-source.x)/source.z,1.-(sp.y-source.y)/source.w);if(any(lessThan(uv,vec2(0.)))||any(greaterThan(uv,vec2(1.))))discard;color=texture(image,uv);}`;
function mul3(a,b){const r=new Array(9);for(let i=0;i<3;i++)for(let j=0;j<3;j++)r[i*3+j]=a[i*3]*b[j]+a[i*3+1]*b[3+j]+a[i*3+2]*b[6+j];return r;}
function invert3(m){const [a,b,c,d,e,f,g,h,i]=m,A=e*i-f*h,B=-(d*i-f*g),C=d*h-e*g,det=a*A+b*B+c*C;if(!det||!Number.isFinite(det))return null;
    return [A/det,-(b*i-c*h)/det,(b*f-c*e)/det,B/det,(a*i-c*g)/det,-(a*f-c*d)/det,C/det,-(a*h-b*g)/det,(a*e-b*d)/det];}
// Device homography D = CTM · H · CTM⁻¹ (column-vector, row-major arrays); m is the row-vector M11..M33.
function deviceProjection(ctm,m){const C=[ctm[0],ctm[2],ctm[4],ctm[1],ctm[3],ctm[5],0,0,1],H=[m[0],m[3],m[6],m[1],m[4],m[7],m[2],m[5],m[8]];
    const Ci=invert3(C),Hi=invert3(H);return Ci&&Hi?{D:mul3(mul3(C,H),Ci),Di:mul3(mul3(C,Hi),Ci)}:null;}
export function pushProjection(s,m,bounded=false,x=0,y=0,w=0,h=0,budget=Number.MAX_SAFE_INTEGER){
    check(s);if(m?.length!==9||![...m,x,y,w,h].every(Number.isFinite)||w<0||h<0)throw new Error('Invalid GPU projection.');
    const b=bounded?bounds(s.state.matrix,x,y,w,h):(s.target?.rect??[0,0,s.width,s.height]);
    const rect=[Math.floor(b[0]),Math.floor(b[1]),Math.max(Math.floor(b[0])+1,Math.ceil(b[2])),Math.max(Math.floor(b[1])+1,Math.ceil(b[3]))];
    pushLayer(s,'projection',{matrix:Array.from(m),ctm:s.state.matrix.slice()},rect,budget);
    // Ancestor clips apply to the projected output (at composite), not to the captured source.
    s.state.clip=rect.slice();
}
export function popProjection(s){const entry=topLayer(s,'projection');flush(s);s.layers.pop();const d=s.d,gl=d.gl,prevMask=s.state.mask;let temp=null;
    try{s.target=entry.parent;s.state=entry.state;d.mask=null;retireMask(s,prevMask);const pr=bind(s),p=deviceProjection(entry.filter.ctm,entry.filter.matrix);if(!p)return;
        const t=entry.target.rect,map=(x,y)=>{const w=p.D[6]*x+p.D[7]*y+p.D[8];return w>1e-7?[(p.D[0]*x+p.D[1]*y+p.D[2])/w,(p.D[3]*x+p.D[4]*y+p.D[5])/w]:null;};
        const corners=[map(t[0],t[1]),map(t[2],t[1]),map(t[0],t[3]),map(t[2],t[3])];
        let r=corners.every(Boolean)?[Math.min(...corners.map(q=>q[0])),Math.min(...corners.map(q=>q[1])),Math.max(...corners.map(q=>q[0])),Math.max(...corners.map(q=>q[1]))]:pr.slice();
        r=intersect(intersect(r,entry.state.clip),pr);r=[Math.floor(r[0]),Math.floor(r[1]),Math.ceil(r[2]),Math.ceil(r[3])];if(r[2]<=r[0]||r[3]<=r[1])return;
        temp=target(d,r);gl.bindFramebuffer(gl.FRAMEBUFFER,temp.framebuffer);gl.viewport(0,0,r[2]-r[0],r[3]-r[1]);gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT);
        if(!d.projectionProgram){d.projectionProgram=program(gl,projectionVertex,projectionFragment);d.projectionUniform=locations(gl,d.projectionProgram,['resolution','origin','image','inverse','forwardW','source']);
            d.projectionVao=gl.createVertexArray();d.projectionBuffer=gl.createBuffer();gl.bindVertexArray(d.projectionVao);gl.bindBuffer(gl.ARRAY_BUFFER,d.projectionBuffer);gl.enableVertexAttribArray(0);gl.vertexAttribPointer(0,2,gl.FLOAT,false,8,0);}
        gl.disable(gl.BLEND);gl.useProgram(d.projectionProgram);gl.bindVertexArray(d.projectionVao);gl.bindBuffer(gl.ARRAY_BUFFER,d.projectionBuffer);
        gl.bufferData(gl.ARRAY_BUFFER,new Float32Array([r[0],r[1],r[2],r[1],r[0],r[3],r[0],r[3],r[2],r[1],r[2],r[3]]),gl.STREAM_DRAW);
        const u=d.projectionUniform;gl.uniform2f(u.resolution,r[2]-r[0],r[3]-r[1]);gl.uniform2f(u.origin,r[0],r[1]);
        gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,entry.target.texture.handle);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);gl.uniform1i(u.image,0);
        gl.uniformMatrix3fv(u.inverse,true,new Float32Array(p.Di));gl.uniform3f(u.forwardW,p.D[6],p.D[7],p.D[8]);gl.uniform4f(u.source,t[0],t[1],t[2]-t[0],t[3]-t[1]);
        gl.drawArrays(gl.TRIANGLES,0,6);stats.drawCalls++;gl.enable(gl.BLEND);
        bind(s);composite(s,temp);
    }finally{gl.enable(gl.BLEND);s.target=entry.parent;s.state=entry.state;d.mask=null;bind(s);releaseTarget(d,temp);releaseTarget(d,entry.target);d.texture=null;}}
// Blend layers (opacity mask, element / image blend modes): the subtree renders into a layer texture that is composited
// with the Porter-Duff mode's premultiplied blend factors (masks use DestinationIn). Separable / HSL modes need the
// destination in a shader and are not provided yet (the C# session reports them unsupported). Modes are
// DrawingBlendMode ordinals; Destination (2) keeps what is drawn.
const blendFactors=gl=>[[gl.ONE,gl.ONE_MINUS_SRC_ALPHA],[gl.ONE,gl.ZERO],null,[gl.ONE_MINUS_DST_ALPHA,gl.ONE],[gl.DST_ALPHA,gl.ZERO],[gl.ZERO,gl.SRC_ALPHA],
    [gl.ONE_MINUS_DST_ALPHA,gl.ZERO],[gl.ZERO,gl.ONE_MINUS_SRC_ALPHA],[gl.DST_ALPHA,gl.ONE_MINUS_SRC_ALPHA],[gl.ONE_MINUS_DST_ALPHA,gl.SRC_ALPHA],
    [gl.ONE_MINUS_DST_ALPHA,gl.ONE_MINUS_SRC_ALPHA],[gl.ONE,gl.ONE]];
export function pushBlendLayer(s,opacity,mode,bounded=false,x=0,y=0,w=0,h=0,budget=Number.MAX_SAFE_INTEGER){
    if(![opacity,x,y,w,h].every(Number.isFinite)||opacity<0||opacity>1||w<0||h<0||!(mode>=0&&mode<=11))throw new Error('Invalid GPU blend layer.');
    let b=intersect(s.state.clip,s.target?.rect??[0,0,s.width,s.height]);
    if(bounded)b=intersect(b,bounds(s.state.matrix,x,y,w,h));
    const r=[Math.floor(b[0]),Math.floor(b[1]),Math.max(Math.floor(b[0])+1,Math.ceil(b[2])),Math.max(Math.floor(b[1])+1,Math.ceil(b[3]))];
    pushLayer(s,'blend',null,r,Math.min(budget,textureBudget(s.d)));
    Object.assign(s.layers.at(-1),{opacity,mode});
}
export function popBlendLayer(s){const entry=topLayer(s,'blend');flush(s);s.layers.pop();const prevMask=s.state.mask;s.target=entry.parent;s.state=entry.state;s.d.mask=null;retireMask(s,prevMask);bind(s);
    const gl=s.d.gl,factors=blendFactors(gl)[entry.mode];
    try{
        if(!factors)return; // Destination
        gl.blendFunc(factors[0],factors[1]);
        composite(s,entry.target,'#ffffff'+Math.round(entry.opacity*255).toString(16).padStart(2,'0'));
    }finally{gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);releaseTarget(s.d,entry.target);s.d.texture=null;}}
// Retained subtree layers (CacheMode / BitmapCache): the subtree renders once into a layer texture in the element's
// local space at the current device scale, then is drawn as a textured quad under the current transform while its
// content epoch is unchanged (also a changed translation, opacity or projection). A device-scale change of more than 1%
// records again. Textures belong to their device: they count toward its texture budget and are released with it.
const cachedLayers=new Map();
function deviceScale(m){return [Math.hypot(m[0],m[1]),Math.hypot(m[2],m[3])];}
function drawCached(s,e){quad(s,e.x,e.y,e.w,e.h,'#ffffffff',6,0,0,e.target.texture,[0,1,e.w*e.sx/e.pw,1-e.h*e.sy/e.ph]);}
function replayCachedLayer(s,id){const d=check(s),e=cachedLayers.get(id);if(!e||e.d!==d||!d.resources.has(e.target.texture))throw new Error('Missing GPU cached layer.');drawCached(s,e);}
export function tryDrawCachedLayer(s,id,epoch,slot){return tryDrawCachedLayerWithReason(s,id,epoch,slot)===0;}
// Shared diagnostic protocol: 0 replayed, 1 missing, 2 epoch, 3 slot, 4 raster scale, 5 host.
export function tryDrawCachedLayerWithReason(s,id,epoch,slot){
    const d=check(s),e=cachedLayers.get(id);
    if(!e)return 1;
    if(e.d!==d)return 5;
    if(!d.resources.has(e.target.texture)){cachedLayers.delete(id);return 1;}
    if(e.epoch!==epoch)return 2;
    if(e.slot!==slot)return 3;
    const [sx,sy]=deviceScale(s.state.matrix);
    if(Math.abs(sx-e.sx)>e.sx*.01||Math.abs(sy-e.sy)>e.sy*.01)return 4;
    drawCached(s,e);return 0;
}
export function pushCachedLayer(s,id,epoch,slot,x,y,w,h,budget=Number.MAX_SAFE_INTEGER){
    const d=check(s);
    if(![x,y,w,h].every(Number.isFinite)||w<0||h<0)throw new RangeError('Invalid cached layer bounds.');
    let [sx,sy]=deviceScale(s.state.matrix);if(!(sx>1e-6&&sy>1e-6&&Number.isFinite(sx)&&Number.isFinite(sy)))sx=sy=1;
    const pw=Math.max(1,Math.ceil(w*sx)),ph=Math.max(1,Math.ceil(h*sy));
    if(pw*ph*4*(d.hdr?2:1)>Math.min(budget,textureBudget(d)))throw new Error('GPU cached layer budget exceeded.');
    if(s.layers.length>=16)throw new Error('GPU effect nesting budget exceeded.');
    flush(s);const t=target(d,[0,0,pw,ph],false);
    s.layers.push({kind:'cache',target:t,parent:s.target,state:s.state,depth:s.depth,id,epoch,slot,x,y,w,h,sx,sy,pw,ph});
    s.target=t;s.state={matrix:[sx,0,0,sy,-x*sx,-y*sy],clip:[0,0,pw,ph],mask:null,rclip:null};
    const gl=d.gl;bind(s);gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT|gl.STENCIL_BUFFER_BIT);d.mask=null;
}
export function popCachedLayer(s,retain=true){
    const e=topLayer(s,'cache');flush(s);s.layers.pop();const prevMask=s.state.mask;s.target=e.parent;s.state=e.state;s.d.mask=null;retireMask(s,prevMask);bind(s);
    try{drawCached(s,e);}
    catch(error){destroyTarget(s.d,e.target);throw error;}
    if(!retain||e.pendingShader){destroyTarget(s.d,e.target);return;}
    const old=cachedLayers.get(e.id);if(old&&old.target!==e.target)destroyTarget(old.d,old.target);
    cachedLayers.set(e.id,{d:s.d,target:e.target,epoch:e.epoch,slot:e.slot,x:e.x,y:e.y,w:e.w,h:e.h,sx:e.sx,sy:e.sy,pw:e.pw,ph:e.ph});
}
export function releaseCachedLayer(id){const e=cachedLayers.get(id);cachedLayers.delete(id);if(e)destroyTarget(e.d,e.target);}
function releaseCachedLayersOf(d){for(const [id,e] of cachedLayers)if(e.d===d){cachedLayers.delete(id);destroyTarget(d,e.target);}}
export function getCachedLayerCount(){return cachedLayers.size;}

export function pushPixelLayer(s, bounded, x, y, w, h, budget) {
    const m = s.state.matrix;
    const b = bounded ? bounds(m,x,y,w,h) : s.target?.rect ?? [0,0,s.width,s.height];
    pushLayer(s,'pixels',null,[Math.floor(b[0]),Math.floor(b[1]),Math.ceil(b[2]),Math.ceil(b[3])],budget);
    return [s.target.texture.w, s.target.texture.h, Math.sqrt(Math.abs(m[0]*m[3]-m[1]*m[2])) || 1];
}
function flipRows(bytes,w,h) {
    const stride = 4*w, row = new Uint8Array(stride);
    for (let y=0; y<Math.floor(h/2); y++) {
        const top=y*stride, bottom=(h-1-y)*stride;
        row.set(bytes.subarray(top,top+stride));
        bytes.copyWithin(top,bottom,bottom+stride);
        bytes.set(row,bottom);
    }
}
export function readPixelLayer(s, destination) {
    const {w,h} = topLayer(s,'pixels').target.texture;
    flush(s); bind(s);
    const gl=s.d.gl, bytes=new Uint8Array(w*h*4);
    if (s.d.hdr) {
        const values=new Float32Array(bytes.length);
        gl.readPixels(0,0,w,h,gl.RGBA,gl.FLOAT,values);
        for(let i=0;i<values.length;i+=4) {
            const a=Math.min(1,Math.max(0,values[i+3]));
            bytes[i+3]=Math.round(255*a);
            if(a) for(let j=i;j<i+3;j++) {
                const c=Math.max(0,Math.min(1,values[j]/a));
                bytes[j]=Math.round(255*a*(c<=.0031308?12.92*c:1.055*c**(1/2.4)-.055));
            }
        }
    } else gl.readPixels(0,0,w,h,gl.RGBA,gl.UNSIGNED_BYTE,bytes);
    flipRows(bytes,w,h);
    destination.set(bytes);
}
export function popPixelLayer(s, pixels) {
    const e=topLayer(s,'pixels'), prevMask=s.state.mask;
    s.layers.pop(); s.target=e.parent; s.state=e.state;
    s.d.mask=null; retireMask(s,prevMask); bind(s);
    try {
        if (!pixels.length) return;
        const gl=s.d.gl, {w,h,handle}=e.target.texture, bytes=new Uint8Array(w*h*4);
        if(pixels.copyTo) pixels.copyTo(bytes); else bytes.set(pixels);
        flipRows(bytes,w,h);
        gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,handle);
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,false);
        if(s.d.hdr) {
            const values=new Float32Array(bytes.length);
            for(let i=0;i<bytes.length;i+=4) {
                const a=values[i+3]=bytes[i+3]/255;
                if(a) for(let j=i;j<i+3;j++) {
                    const c=bytes[j]/bytes[i+3];
                    values[j]=a*(c<=.04045?c/12.92:((c+.055)/1.055)**2.4);
                }
            }
            gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,w,h,gl.RGBA,gl.FLOAT,values);
        } else gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,w,h,gl.RGBA,gl.UNSIGNED_BYTE,bytes);
        composite(s,e.target);
    } finally { releaseTarget(s.d,e.target); s.d.texture=null; }
}
