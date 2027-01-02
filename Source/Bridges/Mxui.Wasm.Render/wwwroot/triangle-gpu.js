import {vertex,fragment} from './mesh-shaders.js';
const pipelines=new WeakMap();
const resourceBudget=32*1024*1024,resourceLimit=1024;
function diagnostics(){return {geometryUploads:0,textureUploads:0,uploadedBytes:0,cacheHits:0,evictions:0,residentBytes:0,residentResources:0,lastDecodeMs:0,lastUploadMs:0,lastEncodeMs:0};}
export function getTriangleDiagnostics(gl){return {...(pipelines.get(gl)?.diagnostics??diagnostics())};}
function releaseGeometry(gl,r){gl.deleteVertexArray(r.vao);gl.deleteBuffer(r.vbo);gl.deleteBuffer(r.ibo);}
function releaseImage(gl,r){gl.deleteTexture(r.image);}
function cached(p,map,id,bytes,create,release,kind){
 const existing=map.get(id);if(existing){map.delete(id);map.set(id,existing);p.diagnostics.cacheHits++;return existing;}
 if(bytes>resourceBudget)throw RangeError('Mesh resident resource budget exceeded');
 let total=0;for(const r of map.values())total+=r.bytes;
 while(map.size>=resourceLimit||total+bytes>resourceBudget){const [key,r]=map.entries().next().value;map.delete(key);total-=r.bytes;p.diagnostics.residentBytes-=r.bytes;p.diagnostics.residentResources--;p.diagnostics.evictions++;release(r);}
 const began=performance.now();let r;try{r=create();}finally{p.diagnostics.lastUploadMs+=performance.now()-began;}
 r.bytes=bytes;map.set(id,r);p.diagnostics.residentBytes+=bytes;p.diagnostics.residentResources++;p.diagnostics.uploadedBytes+=bytes;p.diagnostics[kind]++;return r;
}
function geometry(gl,p,b){return cached(p,p.geometry,b.g,(b.v.length+b.i.length)*4,()=>{
 const r={vao:gl.createVertexArray(),vbo:gl.createBuffer(),ibo:gl.createBuffer(),v:new Float32Array(b.v),i:new Uint32Array(b.i)};
 try{if(!r.vao||!r.vbo||!r.ibo)throw Error('Mesh geometry allocation failed');gl.bindVertexArray(r.vao);gl.bindBuffer(gl.ARRAY_BUFFER,r.vbo);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,r.ibo);
 gl.bufferData(gl.ARRAY_BUFFER,r.v,gl.STATIC_DRAW);gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,r.i,gl.STATIC_DRAW);
 ['position','normal','color','uv'].forEach((name,i)=>{const a=gl.getAttribLocation(p.program,name);gl.enableVertexAttribArray(a);gl.vertexAttribPointer(a,[3,3,4,2][i],gl.FLOAT,false,48,[0,12,24,40][i]);});
 const e=gl.getError();if(e!==gl.NO_ERROR)throw Error('Mesh geometry upload error '+e);return r;}catch(e){releaseGeometry(gl,r);throw e;}
 },r=>releaseGeometry(gl,r),'geometryUploads');}
function image(gl,p,b){return cached(p,p.images,b.x,b.w*b.h*4,()=>{
 const r={image:gl.createTexture(),source:b.t,w:b.w,h:b.h};try{if(!r.image)throw Error('Mesh texture allocation failed');gl.bindTexture(gl.TEXTURE_2D,r.image);
 gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
 const pixels=b.t?Uint8Array.from(atob(b.t),c=>c.charCodeAt(0)):new Uint8Array([255,255,255,255]);if(pixels.length!==b.w*b.h*4)throw RangeError('Invalid mesh texture');
 gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA8,b.w,b.h,0,gl.RGBA,gl.UNSIGNED_BYTE,pixels);const e=gl.getError();if(e!==gl.NO_ERROR)throw Error('Mesh texture upload error '+e);return r;}catch(e){releaseImage(gl,r);throw e;}
 },r=>releaseImage(gl,r),'textureUploads');}
function validateIdentity(gl,b,geometries,images){
 if(b.g===undefined&&b.x===undefined)return;
 if(typeof b.g!=='string'||!(/^[1-9][0-9]{0,18}$/).test(b.g)||typeof b.x!=='string'||!(/^(0|[1-9][0-9]{0,18})$/).test(b.x)||(b.x==='0')!==(b.t===null))throw RangeError('Invalid mesh resource identity');
 const p=pipelines.get(gl),g=p?.geometry.get(b.g)??geometries.get(b.g),t=p?.images.get(b.x)??images.get(b.x);
 if(g&&(g.v.length!==b.v.length||g.i.length!==b.i.length||b.v.some((x,i)=>Math.fround(x)!==g.v[i])||b.i.some((x,i)=>x!==g.i[i])))throw RangeError('Immutable geometry identity conflict');
 if(t&&(t.w!==b.w||t.h!==b.h||t.source!==b.t))throw RangeError('Immutable texture identity conflict');
 geometries.set(b.g,{v:b.v,i:b.i});images.set(b.x,{w:b.w,h:b.h,source:b.t});
}
function shader(gl,kind,source){const s=gl.createShader(kind);try{gl.shaderSource(s,source);gl.compileShader(s);if(!gl.getShaderParameter(s,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(s));return s;}catch(e){gl.deleteShader(s);throw e;}}
const PRESERVE_NAMES=['DRAW_FRAMEBUFFER_BINDING','READ_FRAMEBUFFER_BINDING','CURRENT_PROGRAM','VERTEX_ARRAY_BINDING','ARRAY_BUFFER_BINDING','RENDERBUFFER_BINDING','ACTIVE_TEXTURE','VIEWPORT','SCISSOR_BOX','COLOR_WRITEMASK','BLEND_SRC_RGB','BLEND_DST_RGB','BLEND_SRC_ALPHA','BLEND_DST_ALPHA','BLEND_EQUATION_RGB','BLEND_EQUATION_ALPHA','DEPTH_WRITEMASK','DEPTH_FUNC','DEPTH_CLEAR_VALUE','COLOR_CLEAR_VALUE','PIXEL_UNPACK_BUFFER_BINDING','UNPACK_ALIGNMENT','UNPACK_ROW_LENGTH','UNPACK_SKIP_ROWS','UNPACK_SKIP_PIXELS','UNPACK_FLIP_Y_WEBGL','UNPACK_PREMULTIPLY_ALPHA_WEBGL','UNPACK_COLORSPACE_CONVERSION_WEBGL'];
const UNPACK_NAMES=['UNPACK_ALIGNMENT','UNPACK_ROW_LENGTH','UNPACK_SKIP_ROWS','UNPACK_SKIP_PIXELS','UNPACK_FLIP_Y_WEBGL','UNPACK_PREMULTIPLY_ALPHA_WEBGL','UNPACK_COLORSPACE_CONVERSION_WEBGL'];
function pipeline(gl){let p=pipelines.get(gl);if(p)return p;let v,f;
 try{v=shader(gl,gl.VERTEX_SHADER,vertex);f=shader(gl,gl.FRAGMENT_SHADER,fragment);p={program:gl.createProgram(),vao:gl.createVertexArray(),vbo:gl.createBuffer(),ibo:gl.createBuffer(),image:gl.createTexture(),uniform:{},geometry:new Map(),images:new Map(),diagnostics:diagnostics(),mat4:new Float32Array(16),vec4:new Float32Array(4)};
 gl.attachShader(p.program,v);gl.attachShader(p.program,f);gl.linkProgram(p.program);if(!gl.getProgramParameter(p.program,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(p.program));
 gl.bindVertexArray(p.vao);gl.bindBuffer(gl.ARRAY_BUFFER,p.vbo);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,p.ibo);
 ['position','normal','color','uv'].forEach((name,i)=>{const a=gl.getAttribLocation(p.program,name);gl.enableVertexAttribArray(a);gl.vertexAttribPointer(a,[3,3,4,2][i],gl.FLOAT,false,48,[0,12,24,40][i]);});
 for(const n of ['transform','normalTransform','tint','light','parameters','image'])p.uniform[n]=gl.getUniformLocation(p.program,n);pipelines.set(gl,p);return p;
 }catch(e){if(p)releasePipeline(gl,p);throw e;}finally{if(v)gl.deleteShader(v);if(f)gl.deleteShader(f);}}
function releasePipeline(gl,p){for(const r of p.geometry.values())releaseGeometry(gl,r);for(const r of p.images.values())releaseImage(gl,r);p.geometry.clear();p.images.clear();if(p.primitives){for(const r of p.primitives.values()){gl.deleteVertexArray(r.vao);gl.deleteBuffer(r.vbo);}p.primitives.clear();}if(p.scene){gl.deleteProgram(p.scene.lineProg);gl.deleteProgram(p.scene.meshProg);gl.deleteProgram(p.scene.instProg);if(p.scene.shadowProg)gl.deleteProgram(p.scene.shadowProg);if(p.scene.shadowInstProg)gl.deleteProgram(p.scene.shadowInstProg);if(p.scene.shadowFbo)gl.deleteFramebuffer(p.scene.shadowFbo);if(p.scene.shadowTex)gl.deleteTexture(p.scene.shadowTex);if(p.scene.flatNormalTex)gl.deleteTexture(p.scene.flatNormalTex);gl.deleteVertexArray(p.scene.instVao);gl.deleteBuffer(p.scene.instVbo);p.scene=null;}p.diagnostics.residentBytes=p.diagnostics.residentResources=0;gl.deleteProgram(p.program);gl.deleteVertexArray(p.vao);gl.deleteBuffer(p.vbo);gl.deleteBuffer(p.ibo);gl.deleteTexture(p.image);}
export function disposeTriangles(gl,lost=false){const p=pipelines.get(gl);pipelines.delete(gl);if(p&&!lost)releasePipeline(gl,p);}
// Preserve the borrowed queue's state, including depth writes/clear values and unpack state.
export function preserve(gl,action){const state={};for(let i=0;i<PRESERVE_NAMES.length;i++)state[PRESERVE_NAMES[i]]=gl.getParameter(gl[PRESERVE_NAMES[i]]);
 const caps=[gl.DEPTH_TEST,gl.BLEND,gl.STENCIL_TEST,gl.SCISSOR_TEST,gl.CULL_FACE,gl.RASTERIZER_DISCARD,gl.POLYGON_OFFSET_FILL];const enabled=caps.map(c=>gl.isEnabled(c));
 const textures=[],samplers=[];for(let u=0;u<3;u++){gl.activeTexture(gl.TEXTURE0+u);textures[u]=gl.getParameter(gl.TEXTURE_BINDING_2D);samplers[u]=gl.getParameter(gl.SAMPLER_BINDING);}gl.activeTexture(state.ACTIVE_TEXTURE);
 try{return action();}finally{gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER,state.DRAW_FRAMEBUFFER_BINDING);gl.bindFramebuffer(gl.READ_FRAMEBUFFER,state.READ_FRAMEBUFFER_BINDING);gl.useProgram(state.CURRENT_PROGRAM);gl.bindVertexArray(state.VERTEX_ARRAY_BINDING);gl.bindBuffer(gl.ARRAY_BUFFER,state.ARRAY_BUFFER_BINDING);gl.bindRenderbuffer(gl.RENDERBUFFER,state.RENDERBUFFER_BINDING);for(let u=0;u<3;u++){gl.activeTexture(gl.TEXTURE0+u);gl.bindTexture(gl.TEXTURE_2D,textures[u]);gl.bindSampler(u,samplers[u]);}gl.activeTexture(state.ACTIVE_TEXTURE);gl.viewport(...state.VIEWPORT);gl.scissor(...state.SCISSOR_BOX);gl.colorMask(...state.COLOR_WRITEMASK);gl.blendFuncSeparate(state.BLEND_SRC_RGB,state.BLEND_DST_RGB,state.BLEND_SRC_ALPHA,state.BLEND_DST_ALPHA);gl.blendEquationSeparate(state.BLEND_EQUATION_RGB,state.BLEND_EQUATION_ALPHA);gl.depthMask(state.DEPTH_WRITEMASK);gl.depthFunc(state.DEPTH_FUNC);gl.clearDepth(state.DEPTH_CLEAR_VALUE);gl.clearColor(...state.COLOR_CLEAR_VALUE);gl.bindBuffer(gl.PIXEL_UNPACK_BUFFER,state.PIXEL_UNPACK_BUFFER_BINDING);for(let i=0;i<UNPACK_NAMES.length;i++)gl.pixelStorei(gl[UNPACK_NAMES[i]],state[UNPACK_NAMES[i]]);caps.forEach((c,i)=>enabled[i]?gl.enable(c):gl.disable(c));}}
export function createTriangleTarget(gl,w,h){if(!Number.isInteger(w)||!Number.isInteger(h)||w<=0||h<=0||w>4096||h>4096)throw RangeError('Invalid mesh target dimensions');return preserve(gl,()=>{const t={gl,w,h,texture:gl.createTexture(),framebuffer:gl.createFramebuffer(),depth:gl.createRenderbuffer(),disposed:false};try{gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,t.texture);gl.bindBuffer(gl.PIXEL_UNPACK_BUFFER,null);gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA8,w,h,0,gl.RGBA,gl.UNSIGNED_BYTE,null);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);gl.bindFramebuffer(gl.FRAMEBUFFER,t.framebuffer);gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,t.texture,0);gl.bindRenderbuffer(gl.RENDERBUFFER,t.depth);gl.renderbufferStorage(gl.RENDERBUFFER,gl.DEPTH_COMPONENT24,w,h);gl.framebufferRenderbuffer(gl.FRAMEBUFFER,gl.DEPTH_ATTACHMENT,gl.RENDERBUFFER,t.depth);if(gl.checkFramebufferStatus(gl.FRAMEBUFFER)!==gl.FRAMEBUFFER_COMPLETE)throw Error('Mesh framebuffer incomplete');return t;}catch(e){releaseTriangleTarget(t);throw e;}});}
export function releaseTriangleTarget(t,lost=false){if(!t||t.disposed)return;t.disposed=true;if(!lost){t.image?.delete();if(!t.image)t.gl.deleteTexture(t.texture);t.gl.deleteFramebuffer(t.framebuffer);t.gl.deleteRenderbuffer(t.depth);}}
export function renderTriangles(t,json,transparent){if(t.disposed||t.gl.isContextLost())throw Error('Stale mesh target');if(typeof json!=='string'||json.length>256*1024*1024)throw RangeError('Mesh packet size exceeded');const gl=t.gl,decodeStarted=performance.now(),batches=JSON.parse(json);if(!Array.isArray(batches)||batches.length>1024)throw RangeError('Invalid mesh scene');let bytes=0;const geometries=new Map(),images=new Map();for(const b of batches){if(!b||!Array.isArray(b.v)||!Array.isArray(b.i)||!Array.isArray(b.u)||b.v.length===0||b.i.length===0||b.v.length%12||b.v.length>3000000||b.i.length%3||b.i.length>1500000||b.u.length!==44||!Number.isInteger(b.w)||!Number.isInteger(b.h)||b.w<1||b.h<1||b.w>4096||b.h>4096||(b.t!==null&&typeof b.t!=='string')||(b.t!==null&&b.t.length>Math.ceil(b.w*b.h*4/3)*4)||(!b.t&&(b.w!==1||b.h!==1)))throw RangeError('Invalid mesh packet');if(b.v.some(x=>!Number.isFinite(x))||b.u.some(x=>!Number.isFinite(x))||b.i.some(x=>!Number.isInteger(x)||x<0||x>=b.v.length/12))throw RangeError('Invalid mesh values');if(b.u[42]!==0&&b.u[42]!==1)throw RangeError('Invalid mesh alpha mode');validateIdentity(gl,b,geometries,images);bytes+=(b.v.length+b.i.length)*4+(b.t?b.w*b.h*4:0);if(bytes>32*1024*1024)throw RangeError('Mesh staging budget exceeded');}batches.sort((a,b)=>{const aa=a.u[42],bb=b.u[42];return aa!==bb?aa-bb:aa?depth(b)-depth(a):0;});preserve(gl,()=>{const p=pipeline(gl);p.diagnostics.lastDecodeMs=performance.now()-decodeStarted;p.diagnostics.lastUploadMs=0;const encodeStarted=performance.now();try{gl.bindFramebuffer(gl.FRAMEBUFFER,t.framebuffer);gl.viewport(0,0,t.w,t.h);for(const c of [gl.BLEND,gl.STENCIL_TEST,gl.SCISSOR_TEST,gl.CULL_FACE,gl.RASTERIZER_DISCARD])gl.disable(c);gl.enable(gl.DEPTH_TEST);gl.depthMask(true);gl.depthFunc(gl.LESS);gl.colorMask(true,true,true,true);gl.clearColor(0,0,0,transparent?0:1);gl.clearDepth(1);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);gl.useProgram(p.program);gl.bindVertexArray(p.vao);gl.bindBuffer(gl.ARRAY_BUFFER,p.vbo);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,p.ibo);gl.activeTexture(gl.TEXTURE0);gl.bindSampler(0,null);gl.bindTexture(gl.TEXTURE_2D,p.image);gl.bindBuffer(gl.PIXEL_UNPACK_BUFFER,null);gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,false);gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.NONE);gl.pixelStorei(gl.UNPACK_ALIGNMENT,1);gl.pixelStorei(gl.UNPACK_ROW_LENGTH,0);gl.pixelStorei(gl.UNPACK_SKIP_ROWS,0);gl.pixelStorei(gl.UNPACK_SKIP_PIXELS,0);
 gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);gl.uniform1i(p.uniform.image,0);
 for(const b of batches){const blend=b.u[42]===1;blend?gl.enable(gl.BLEND):gl.disable(gl.BLEND);gl.depthMask(!blend);gl.blendFuncSeparate(gl.ONE,gl.ONE_MINUS_SRC_ALPHA,gl.ONE,gl.ONE_MINUS_SRC_ALPHA);gl.blendEquationSeparate(gl.FUNC_ADD,gl.FUNC_ADD);if(b.g!==undefined){const r=geometry(gl,p,b);gl.bindVertexArray(r.vao);const tex=image(gl,p,b);gl.bindTexture(gl.TEXTURE_2D,tex.image);}else{
 gl.bindVertexArray(p.vao);gl.bindBuffer(gl.ARRAY_BUFFER,p.vbo);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,p.ibo);gl.bindTexture(gl.TEXTURE_2D,p.image);
 const uploadStarted=performance.now();gl.bufferData(gl.ARRAY_BUFFER,new Float32Array(b.v),gl.STREAM_DRAW);gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,new Uint32Array(b.i),gl.STREAM_DRAW);p.diagnostics.geometryUploads++;p.diagnostics.uploadedBytes+=(b.v.length+b.i.length)*4;p.diagnostics.lastUploadMs+=performance.now()-uploadStarted;}for(let k=0;k<16;k++)p.mat4[k]=b.u[k];gl.uniformMatrix4fv(p.uniform.transform,false,p.mat4);for(let k=0;k<16;k++)p.mat4[k]=b.u[16+k];gl.uniformMatrix4fv(p.uniform.normalTransform,false,p.mat4);for(const [name,start] of [['tint',32],['light',36],['parameters',40]]){for(let k=0;k<4;k++)p.vec4[k]=b.u[start+k];gl.uniform4fv(p.uniform[name],p.vec4);}if(b.g===undefined){const uploadStarted=performance.now();const pixels=b.t?Uint8Array.from(atob(b.t),c=>c.charCodeAt(0)):new Uint8Array([255,255,255,255]);if(b.w<1||b.h<1||b.w>4096||b.h>4096||pixels.length!==b.w*b.h*4)throw RangeError('Invalid mesh texture');gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA8,b.w,b.h,0,gl.RGBA,gl.UNSIGNED_BYTE,pixels);p.diagnostics.textureUploads++;p.diagnostics.uploadedBytes+=pixels.length;p.diagnostics.lastUploadMs+=performance.now()-uploadStarted;}gl.drawElements(gl.TRIANGLES,b.i.length,gl.UNSIGNED_INT,0);}
 const e=gl.getError();if(e!==gl.NO_ERROR)throw Error('Mesh GL error '+e);}finally{p.diagnostics.lastEncodeMs=Math.max(0,performance.now()-encodeStarted-p.diagnostics.lastUploadMs);}});}

function depth(b){const min=[Infinity,Infinity,Infinity],max=[-Infinity,-Infinity,-Infinity];for(let i=0;i<b.v.length;i+=12)for(let k=0;k<3;k++){min[k]=Math.min(min[k],b.v[i+k]);max[k]=Math.max(max[k],b.v[i+k]);}const c=min.map((v,k)=>v*.5+max[k]*.5),m=b.u;const z=c[0]*m[2]+c[1]*m[6]+c[2]*m[10]+m[14],w=c[0]*m[3]+c[1]*m[7]+c[2]*m[11]+m[15];return w>0?z/w:Infinity;}

// Compact binary Scene3D multi-primitive / engineering PBR / instancing / clip-plane pipeline
const SCENE_LP_VS=`#version 300 es
precision highp float;
in vec3 position;in vec4 color;
uniform mat4 world,viewProjection;uniform float pointSize;
out vec4 vColor;out vec3 vWorldPos;
void main(){vec4 wp=world*vec4(position,1.0);vWorldPos=wp.xyz;vec4 p=viewProjection*wp;p.z=2.0*p.z-p.w;gl_Position=p;gl_PointSize=pointSize;vColor=color;}`;
const SCENE_LP_FS=`#version 300 es
precision highp float;
in vec4 vColor;in vec3 vWorldPos;
uniform int clipCount;uniform vec4 clipPlanes[6];
out vec4 result;
void main(){for(int i=0;i<6;i++){if(i<clipCount&&dot(clipPlanes[i].xyz,vWorldPos)+clipPlanes[i].w<0.0)discard;}float a=clamp(vColor.a,0.0,1.0);result=vec4(vColor.rgb*a,a);}`;
const SCENE_MESH_VS=`#version 300 es
precision highp float;
layout(location=0) in vec3 position;in vec3 normal;in vec4 color;in vec2 uv;
uniform mat4 world,normalTransform,viewProjection;uniform vec4 tint;
out vec3 vWorldPos,vNormal;out vec4 vColor;out vec2 vUv;
void main(){vec4 wp=world*vec4(position,1.0);vWorldPos=wp.xyz;vec4 p=viewProjection*wp;p.z=2.0*p.z-p.w;gl_Position=p;vNormal=mat3(normalTransform)*normal;vColor=color*tint;vUv=uv;}`;
const SCENE_INST_VS=`#version 300 es
precision highp float;
in vec3 position;in vec3 normal;in vec4 color;in vec2 uv;
in vec4 instCol0,instCol1,instCol2,instCol3,instColor;
uniform mat4 viewProjection;uniform vec4 tint;
out vec3 vWorldPos,vNormal;out vec4 vColor;out vec2 vUv;
void main(){mat4 w=mat4(instCol0,instCol1,instCol2,instCol3);vec4 wp=w*vec4(position,1.0);vWorldPos=wp.xyz;vec4 p=viewProjection*wp;p.z=2.0*p.z-p.w;gl_Position=p;vNormal=mat3(w)*normal;vColor=color*tint*instColor;vUv=uv;}`;
const SCENE_SHADOW_VS=`#version 300 es
precision highp float;
layout(location=0) in vec3 position;
uniform mat4 world,shadowViewProjection;
out vec3 vWorldPos;
void main(){vec4 wp=world*vec4(position,1.0);vWorldPos=wp.xyz;vec4 p=shadowViewProjection*wp;p.z=2.0*p.z-p.w;gl_Position=p;}`;
const SCENE_SHADOW_INST_VS=`#version 300 es
precision highp float;
in vec3 position;in vec4 instCol0,instCol1,instCol2,instCol3;
uniform mat4 shadowViewProjection;
out vec3 vWorldPos;
void main(){mat4 w=mat4(instCol0,instCol1,instCol2,instCol3);vec4 wp=w*vec4(position,1.0);vWorldPos=wp.xyz;vec4 p=shadowViewProjection*wp;p.z=2.0*p.z-p.w;gl_Position=p;}`;
const SCENE_SHADOW_FS=`#version 300 es
precision highp float;
in vec3 vWorldPos;
uniform int clipCount;uniform vec4 clipPlanes[6];
void main(){for(int i=0;i<6;i++){if(i<clipCount&&dot(clipPlanes[i].xyz,vWorldPos)+clipPlanes[i].w<0.0)discard;}}`;
const SCENE_MESH_FS=`#version 300 es
precision highp float;
in vec3 vWorldPos,vNormal;in vec4 vColor;in vec2 vUv;
uniform sampler2D image,shadowMap,normalMap;
uniform mat4 shadowViewProjection;
uniform vec4 cameraPos,ambientSky,ambientGround,pbrParams,emissiveBlend,shadowParams; // shadowParams: x=enabled,y=bias,z=strength,w=texelSize
uniform float normalScale;
uniform int clipCount,lightCount;uniform vec4 clipPlanes[6],lightPosDir[4],lightColorInt[4],lightSpotRange[4],lightConeFlags[4];
out vec4 result;
const float PI=3.14159265359;
float distGGX(float nh,float r){float a=r*r,a2=a*a,d=nh*nh*(a2-1.0)+1.0;return a2/max(PI*d*d,1e-5);}
float geomS(float nx,float r){float k=(r+1.0)*(r+1.0)*0.125;return nx/max(nx*(1.0-k)+k,1e-5);}
vec3 perturbNormal(vec3 N,vec3 pos,vec2 uv,vec3 mapN,float scale){
 vec3 dp1=dFdx(pos),dp2=dFdy(pos);vec2 duv1=dFdx(uv),duv2=dFdy(uv);
 float det=duv1.x*duv2.y-duv2.x*duv1.y;if(abs(det)<=1e-10)return N;
 float invDet=1.0/det;
 vec3 T=(dp1*duv2.y-dp2*duv1.y)*invDet,B=(dp2*duv1.x-dp1*duv2.x)*invDet;
 T-=N*dot(N,T);B-=N*dot(N,B);
 float tl=length(T),bl=length(B);if(tl<=1e-6||bl<=1e-6)return N;
 T/=tl;B/=bl;vec3 nTS=mapN*2.0-1.0;nTS.xy*=scale;nTS=normalize(nTS);
 return normalize(T*nTS.x+B*nTS.y+N*nTS.z);
}
float evalShadow(vec3 worldPos,float NdotL){
 if(shadowParams.x<0.5)return 1.0;
 vec4 sc=shadowViewProjection*vec4(worldPos,1.0);
 vec3 proj=sc.xyz/max(sc.w,1e-6);
 vec2 uv=proj.xy*0.5+0.5;
 if(uv.x<0.002||uv.x>0.998||uv.y<0.002||uv.y>0.998||proj.z<0.0||proj.z>1.0)return 1.0;
 float bias=max(shadowParams.y*(1.0-NdotL),shadowParams.y*0.35);
 float occ=0.0,ts=shadowParams.w;
 for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++){
  float d=texture(shadowMap,uv+vec2(float(dx),float(dy))*ts).r;
  occ+=((proj.z-bias)>d)?1.0:0.0;
 }
 return mix(1.0,1.0-shadowParams.z,occ/9.0);
}
vec3 evalProceduralStudioEnv(vec3 R,float roughness,vec3 sky,vec3 ground){
 float blur=roughness*roughness;float ry=R.y;
 float domeT=clamp(ry*0.5+0.5,0.0,1.0);
 float wrapSky=mix(smoothstep(0.08,0.72,domeT),domeT,0.35+0.45*blur);
 vec3 floorColor=mix(ground,sky,0.22);vec3 baseEnv=mix(floorColor,sky,wrapSky);
 float zenithExp=mix(7.0,1.4,blur);float overhead=pow(clamp(ry,0.0,1.0),zenithExp)*mix(0.85,0.25,blur);
 vec3 keyDir=vec3(0.6797,0.2199,0.6997),fillDir=vec3(-0.7621,-0.1805,0.6217);
 float panelExp=mix(6.0,1.6,blur);
 float keyPanel=pow(clamp(dot(R,keyDir),0.0,1.0),panelExp)*mix(0.85,0.32,blur);
 float fillPanel=pow(clamp(dot(R,fillDir),0.0,1.0),panelExp)*mix(0.55,0.24,blur);
 float band=exp(-(ry+0.12)*(ry+0.12)*mix(7.0,1.8,blur))*mix(0.38,0.16,blur);
 return baseEnv*(1.0+band)+sky*(overhead+keyPanel)+mix(ground,sky,0.75)*fillPanel;
}
vec3 envBrdfApprox(vec3 F0,float roughness,float NdotV){
 const vec4 c0=vec4(-1.0,-0.0275,-0.572,0.022),c1=vec4(1.0,0.0425,1.040,-0.040);
 vec4 r=roughness*c0+c1;float a004=min(r.x*r.x,exp2(-9.28*NdotV))*r.x+r.y;
 vec2 ab=vec2(-1.04,1.04)*a004+r.zw;return F0*ab.x+vec3(ab.y);
}
void main(){
 for(int i=0;i<6;i++){if(i<clipCount&&dot(clipPlanes[i].xyz,vWorldPos)+clipPlanes[i].w<0.0)discard;}
 vec4 bs=texture(image,vUv)*vColor;if(bs.a<pbrParams.w)discard;
 float alpha=emissiveBlend.w>0.5?clamp(bs.a,0.0,1.0):1.0;vec3 albedo=bs.rgb;
 if(pbrParams.z>0.5&&pbrParams.z<1.5){vec3 u=clamp(albedo+emissiveBlend.xyz,0.0,1.0);result=vec4(u*alpha,alpha);return;}
 vec3 N=length(vNormal)>1e-6?normalize(vNormal):vec3(0.0,1.0,0.0);
 vec3 V=normalize(cameraPos.xyz-vWorldPos+vec3(0.0,0.0,1e-6));if(dot(N,V)<0.0)N=-N;
 if(normalScale>0.001){N=perturbNormal(N,vWorldPos,vUv,texture(normalMap,vUv).xyz,normalScale);}
 float met=clamp(pbrParams.x,0.0,1.0),rough=clamp(pbrParams.y,0.04,1.0);vec3 F0=mix(vec3(0.04),albedo,met);float nv=max(dot(N,V),1e-4);
 float ambInt=max(ambientSky.w,0.0);vec3 diffEnv=mix(ambientGround.xyz,ambientSky.xyz,N.y*0.5+0.5)*ambInt;vec3 total;
 if(pbrParams.z>1.5){
  vec3 F_env=F0+(max(vec3(1.0-rough),F0)-F0)*pow(clamp(1.0-nv,0.0,1.0),5.0);
  vec3 kD_env=(1.0-F_env)*(1.0-met);vec3 R=reflect(-V,N);
  vec3 studioEnv=evalProceduralStudioEnv(R,rough,ambientSky.xyz,ambientGround.xyz);
  vec3 specBrdf=envBrdfApprox(F0,rough,nv);float envScale=(ambInt*3.40)/(1.0+ambInt*0.62);
  total=kD_env*albedo*diffEnv+studioEnv*specBrdf*envScale;
 }else{total=albedo*diffEnv;}
 for(int i=0;i<4;i++){if(i>=lightCount||lightConeFlags[i].z<0.5)continue;vec3 L;float att=1.0;
  if(lightPosDir[i].w<0.5){L=normalize(lightPosDir[i].xyz);}else{vec3 tl=lightPosDir[i].xyz-vWorldPos;float d=length(tl);L=tl/max(d,1e-5);float rg=lightSpotRange[i].w;if(rg>0.0){float rt=clamp(1.0-d/rg,0.0,1.0);att=rt*rt;}if(lightPosDir[i].w>1.5){float th=dot(-L,normalize(lightSpotRange[i].xyz));att*=clamp((th-lightConeFlags[i].y)/max(lightConeFlags[i].x-lightConeFlags[i].y,1e-4),0.0,1.0);}}
  float nl=max(dot(N,L),0.0);if(nl<=0.0)continue;
  float sh=(i==0&&lightPosDir[i].w<0.5)?evalShadow(vWorldPos,nl):1.0;
  vec3 rad=lightColorInt[i].xyz*lightColorInt[i].w*att*sh;
  if(pbrParams.z>1.5){vec3 H=normalize(V+L);float D=distGGX(max(dot(N,H),0.0),rough),G=geomS(nv,rough)*geomS(nl,rough);vec3 F=F0+(1.0-F0)*pow(clamp(1.0-max(dot(H,V),0.0),0.0,1.0),5.0);total+=((1.0-F)*(1.0-met)*albedo/PI+(D*G*F)/max(4.0*nv*nl,1e-4))*rad*nl;}
  else{total+=albedo*rad*nl;}}
 vec3 rgb=total+emissiveBlend.xyz;rgb=clamp(rgb/(rgb+vec3(1.0))*1.15,0.0,1.0);result=vec4(rgb*alpha,alpha);
}`;

function linkProgram(gl,vsSrc,fsSrc){const v=shader(gl,gl.VERTEX_SHADER,vsSrc),f=shader(gl,gl.FRAGMENT_SHADER,fsSrc),prog=gl.createProgram();try{gl.attachShader(prog,v);gl.attachShader(prog,f);gl.linkProgram(prog);if(!gl.getProgramParameter(prog,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(prog));return prog;}catch(e){gl.deleteProgram(prog);throw e;}finally{gl.deleteShader(v);gl.deleteShader(f);}}
function sceneUniforms(gl,prog){const u={};for(const n of ['world','normalTransform','viewProjection','tint','cameraPos','ambientSky','ambientGround','pbrParams','emissiveBlend','clipCount','clipPlanes','lightCount','lightPosDir','lightColorInt','lightSpotRange','lightConeFlags','image','shadowMap','normalMap','shadowViewProjection','shadowParams','normalScale'])u[n]=gl.getUniformLocation(prog,n);return u;}
function ensureScene(gl,p){if(p.scene)return p.scene;p.primitives??=new Map();const lineProg=linkProgram(gl,SCENE_LP_VS,SCENE_LP_FS),meshProg=linkProgram(gl,SCENE_MESH_VS,SCENE_MESH_FS),instProg=linkProgram(gl,SCENE_INST_VS,SCENE_MESH_FS);
 const shadowProg=linkProgram(gl,SCENE_SHADOW_VS,SCENE_SHADOW_FS),shadowInstProg=linkProgram(gl,SCENE_SHADOW_INST_VS,SCENE_SHADOW_FS);
 const lpU={world:gl.getUniformLocation(lineProg,'world'),vp:gl.getUniformLocation(lineProg,'viewProjection'),pointSize:gl.getUniformLocation(lineProg,'pointSize'),clipCount:gl.getUniformLocation(lineProg,'clipCount'),clipPlanes:gl.getUniformLocation(lineProg,'clipPlanes')};
 const shU={world:gl.getUniformLocation(shadowProg,'world'),vp:gl.getUniformLocation(shadowProg,'shadowViewProjection'),clipCount:gl.getUniformLocation(shadowProg,'clipCount'),clipPlanes:gl.getUniformLocation(shadowProg,'clipPlanes')};
 const shiU={vp:gl.getUniformLocation(shadowInstProg,'shadowViewProjection'),clipCount:gl.getUniformLocation(shadowInstProg,'clipCount'),clipPlanes:gl.getUniformLocation(shadowInstProg,'clipPlanes')};
 const lpA=[gl.getAttribLocation(lineProg,'position'),gl.getAttribLocation(lineProg,'color')];
 const instA=['position','normal','color','uv','instCol0','instCol1','instCol2','instCol3','instColor'].map(n=>gl.getAttribLocation(instProg,n));
 const shInstA=['position','instCol0','instCol1','instCol2','instCol3'].map(n=>gl.getAttribLocation(shadowInstProg,n));
 const flatNormalTex=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,flatNormalTex);
 gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.NEAREST);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
 gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA8,1,1,0,gl.RGBA,gl.UNSIGNED_BYTE,new Uint8Array([128,128,255,255]));
 p.scene={lineProg,meshProg,instProg,shadowProg,shadowInstProg,lpU,shU,shiU,lpA,smU:sceneUniforms(gl,meshProg),siU:sceneUniforms(gl,instProg),instA,shInstA,instVao:gl.createVertexArray(),instVbo:gl.createBuffer(),flatNormalTex,shadowFbo:null,shadowTex:null,shadowSize:1024,shadowFailed:false};return p.scene;}
function ensureShadowTarget(gl,sc){if(sc.shadowFbo||sc.shadowFailed)return sc.shadowFbo!==null;
 const sz=sc.shadowSize,tex=gl.createTexture(),fbo=gl.createFramebuffer();
 try{gl.bindTexture(gl.TEXTURE_2D,tex);
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.NEAREST);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
  gl.texImage2D(gl.TEXTURE_2D,0,gl.DEPTH_COMPONENT24,sz,sz,0,gl.DEPTH_COMPONENT,gl.UNSIGNED_INT,null);
  gl.bindFramebuffer(gl.FRAMEBUFFER,fbo);gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.DEPTH_ATTACHMENT,gl.TEXTURE_2D,tex,0);
  gl.drawBuffers([gl.NONE]);gl.readBuffer(gl.NONE);
  if(gl.checkFramebufferStatus(gl.FRAMEBUFFER)!==gl.FRAMEBUFFER_COMPLETE){gl.deleteFramebuffer(fbo);gl.deleteTexture(tex);sc.shadowFailed=true;return false;}
  sc.shadowFbo=fbo;sc.shadowTex=tex;return true;
 }catch{if(fbo)gl.deleteFramebuffer(fbo);if(tex)gl.deleteTexture(tex);sc.shadowFailed=true;return false;}}

function invertTranspose4(m){const a00=m[0],a01=m[1],a02=m[2],a03=m[3],a10=m[4],a11=m[5],a12=m[6],a13=m[7],a20=m[8],a21=m[9],a22=m[10],a23=m[11],a30=m[12],a31=m[13],a32=m[14],a33=m[15];
 const b00=a00*a11-a01*a10,b01=a00*a12-a02*a10,b02=a00*a13-a03*a10,b03=a01*a12-a02*a11,b04=a01*a13-a03*a11,b05=a02*a13-a03*a12;
 const b06=a20*a31-a21*a30,b07=a20*a32-a22*a30,b08=a20*a33-a23*a30,b09=a21*a32-a22*a31,b10=a21*a33-a23*a31,b11=a22*a33-a23*a32;
 let det=b00*b11-b01*b10+b02*b09+b03*b08-b04*b07+b05*b06;if(!det)return new Float32Array([1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1]);det=1/det;
 const inv=[ (a11*b11-a12*b10+a13*b09)*det,(a02*b10-a01*b11-a03*b09)*det,(a31*b05-a32*b04+a33*b03)*det,(a22*b04-a21*b05-a23*b03)*det,
  (a12*b08-a10*b11-a13*b07)*det,(a00*b11-a02*b08+a03*b07)*det,(a32*b02-a30*b05-a33*b01)*det,(a20*b05-a22*b02+a23*b01)*det,
  (a10*b10-a11*b08+a13*b06)*det,(a01*b08-a00*b10-a03*b06)*det,(a30*b04-a31*b02+a33*b00)*det,(a21*b02-a20*b04-a23*b00)*det,
  (a11*b07-a10*b09-a12*b06)*det,(a00*b09-a01*b07+a02*b06)*det,(a31*b01-a30*b03-a32*b00)*det,(a20*b03-a21*b01+a22*b00)*det];
 return new Float32Array([inv[0],inv[4],inv[8],inv[12],inv[1],inv[5],inv[9],inv[13],inv[2],inv[6],inv[10],inv[14],inv[3],inv[7],inv[11],inv[15]]);}

function decodeSceneBinary(bytes){
 if(!(bytes instanceof Uint8Array)||bytes.byteLength<128)throw RangeError('Invalid binary Scene3D packet');
 const dv=new DataView(bytes.buffer,bytes.byteOffset,bytes.byteLength);let o=0;
 const u32=()=>{if(o+4>dv.byteLength)throw RangeError('Truncated packet');const v=dv.getUint32(o,true);o+=4;return v;};
 const i64Key=()=>{const lo=u32(),hi=u32();return hi+':'+lo;};
 const f32=()=>{if(o+4>dv.byteLength)throw RangeError('Truncated packet');const v=dv.getFloat32(o,true);o+=4;if(!Number.isFinite(v))throw RangeError('Non-finite float');return v;};
 const f32Arr=n=>{const a=new Float32Array(n);for(let i=0;i<n;i++)a[i]=f32();return a;};
 const u32Arr=n=>{const a=new Uint32Array(n);for(let i=0;i<n;i++)a[i]=u32();return a;};
 const magic=u32(),ver=u32();if(magic!==0x4433584D||(ver!==1&&ver!==2))throw RangeError('Invalid MX3D binary header');
 const flags=u32();u32();const transparent=(flags&1)!==0,reversedZ=(flags&2)!==0,hasShadow=ver>=2&&(flags&4)!==0;
 const vp=f32Arr(16),camPos=f32Arr(3),ambInt=f32(),ambSky=f32Arr(3);f32();const ambGround=f32Arr(3);f32();
 let shadowVp=new Float32Array([1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1]),shadowBias=0.0025,shadowStrength=0.65;
 if(hasShadow){shadowVp=f32Arr(16);shadowBias=f32();shadowStrength=f32();}
 const clipCount=u32();if(clipCount>6)throw RangeError('Clip plane overflow');const clips=f32Arr(clipCount*4);
 const lightCount=u32();if(lightCount>4)throw RangeError('Light overflow');
 const lPos=new Float32Array(16),lCol=new Float32Array(16),lSpot=new Float32Array(16),lCone=new Float32Array(16);
 for(let i=0;i<lightCount;i++){for(let k=0;k<4;k++)lPos[i*4+k]=f32();for(let k=0;k<4;k++)lCol[i*4+k]=f32();for(let k=0;k<4;k++)lSpot[i*4+k]=f32();for(let k=0;k<4;k++)lCone[i*4+k]=f32();}
 const geoCount=u32(),geos=new Map();
 for(let i=0;i<geoCount;i++){const id=i64Key(),vl=u32(),il=u32();geos.set(id,{id,v:f32Arr(vl),i:u32Arr(il)});}
 const texCount=u32(),texs=new Map();
 for(let i=0;i<texCount;i++){const id=i64Key(),w=u32(),h=u32(),len=w*h*4;if(o+len>dv.byteLength)throw RangeError('Truncated texture');texs.set(id,{id,w,h,pixels:bytes.subarray(o,o+len)});o+=len;}
 const readMeshHdr=()=>{const geoId=i64Key(),texId=i64Key(),world=f32Arr(16),tint=f32Arr(4),light=f32Arr(4),ambient=f32(),alphaCutoff=f32(),alphaMode=u32(),matFlags=u32(),metallic=f32(),roughness=f32(),occlusion=f32(),depthBias=f32(),depthBiasSlope=f32(),emissive=f32Arr(3),outline=f32Arr(4);
  const normalTexId=ver>=2?i64Key():'0:0',normalScale=ver>=2?f32():0;
  return {geoId,texId,normalTexId,normalScale,world,tint,light,ambient,alphaCutoff,alphaMode,shading:matFlags&15,cull:(matFlags>>4)&15,fill:(matFlags>>8)&15,depthTest:(matFlags&(1<<12))!==0,depthWrite:(matFlags&(1<<13))!==0,isOverlay:(matFlags&(1<<14))!==0,metallic,roughness,depthBias,depthBiasSlope,emissive,outline};};
 const meshCount=u32(),meshes=[];for(let i=0;i<meshCount;i++)meshes.push(readMeshHdr());
 const instCount=u32(),instanced=[];for(let i=0;i<instCount;i++){const h=readMeshHdr(),c=u32(),data=f32Arr(c*20);instanced.push({h,count:c,data});}
 const lineCount=u32(),lines=[];for(let i=0;i<lineCount;i++){const id=i64Key(),topo=u32(),depthTest=u32()!==0,width=f32(),world=f32Arr(16),vl=u32();lines.push({id,topo,depthTest,width,world,v:f32Arr(vl)});}
 const pointCount=u32(),points=[];for(let i=0;i<pointCount;i++){const id=i64Key(),depthTest=u32()!==0,size=f32(),world=f32Arr(16),vl=u32();points.push({id,depthTest,size,world,v:f32Arr(vl)});}
 return {transparent,reversedZ,hasShadow,shadowVp,shadowBias,shadowStrength,vp,camPos:new Float32Array([camPos[0],camPos[1],camPos[2],0]),ambSky:new Float32Array([ambSky[0],ambSky[1],ambSky[2],ambInt]),ambGround:new Float32Array([ambGround[0],ambGround[1],ambGround[2],0]),clipCount,clips,lightCount,lPos,lCol,lSpot,lCone,geos,texs,meshes,instanced,lines,points};
}

export function renderSceneBinary(t,bytes,transparentOverride){
 if(t.disposed||t.gl.isContextLost())throw Error('Stale mesh target');
 const gl=t.gl,decodeStarted=performance.now(),s=decodeSceneBinary(bytes),transparent=transparentOverride??s.transparent;
 preserve(gl,()=>{
  const p=pipeline(gl),sc=ensureScene(gl,p);
  p.diagnostics.lastDecodeMs=performance.now()-decodeStarted;p.diagnostics.lastUploadMs=0;const encodeStarted=performance.now();
  try{
   gl.activeTexture(gl.TEXTURE0);gl.bindSampler(0,null);gl.activeTexture(gl.TEXTURE1);gl.bindSampler(1,null);gl.activeTexture(gl.TEXTURE2);gl.bindSampler(2,null);gl.activeTexture(gl.TEXTURE0);
   gl.bindBuffer(gl.PIXEL_UNPACK_BUFFER,null);
   gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL,false);gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL,gl.NONE);gl.pixelStorei(gl.UNPACK_ALIGNMENT,1);
   const getGeo=id=>{const g=s.geos.get(id);return cached(p,p.geometry,'b:'+id,(g.v.length+g.i.length)*4,()=>{
    const r={vao:gl.createVertexArray(),vbo:gl.createBuffer(),ibo:gl.createBuffer(),v:g.v,i:g.i};
    gl.bindVertexArray(r.vao);gl.bindBuffer(gl.ARRAY_BUFFER,r.vbo);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,r.ibo);
    gl.bufferData(gl.ARRAY_BUFFER,g.v,gl.STATIC_DRAW);gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,g.i,gl.STATIC_DRAW);
    ['position','normal','color','uv'].forEach((n,idx)=>{const a=gl.getAttribLocation(sc.meshProg,n);if(a>=0){gl.enableVertexAttribArray(a);gl.vertexAttribPointer(a,[3,3,4,2][idx],gl.FLOAT,false,48,[0,12,24,40][idx]);}});
    return r;},r=>releaseGeometry(gl,r),'geometryUploads');};
   const getTex=id=>{const tx=id==='0:0'?null:s.texs.get(id);return cached(p,p.images,'bt:'+id,tx?tx.w*tx.h*4:4,()=>{
    const r={image:gl.createTexture(),w:tx?tx.w:1,h:tx?tx.h:1};gl.bindTexture(gl.TEXTURE_2D,r.image);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
    gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA8,r.w,r.h,0,gl.RGBA,gl.UNSIGNED_BYTE,tx?tx.pixels:new Uint8Array([255,255,255,255]));return r;},r=>releaseImage(gl,r),'textureUploads');};
   const getPrim=(id,v)=>cached(p,p.primitives,'bp:'+id,v.length*4,()=>{
    const r={vao:gl.createVertexArray(),vbo:gl.createBuffer()};gl.bindVertexArray(r.vao);gl.bindBuffer(gl.ARRAY_BUFFER,r.vbo);gl.bufferData(gl.ARRAY_BUFFER,v,gl.STATIC_DRAW);
    if(sc.lpA[0]>=0){gl.enableVertexAttribArray(sc.lpA[0]);gl.vertexAttribPointer(sc.lpA[0],3,gl.FLOAT,false,28,0);}
    if(sc.lpA[1]>=0){gl.enableVertexAttribArray(sc.lpA[1]);gl.vertexAttribPointer(sc.lpA[1],4,gl.FLOAT,false,28,12);}
    return r;},r=>{gl.deleteVertexArray(r.vao);gl.deleteBuffer(r.vbo);},'geometryUploads');

   // Pass 0: Optional directional depth shadow map
   const useShadows=s.hasShadow&&ensureShadowTarget(gl,sc);
   if(useShadows){
    gl.bindFramebuffer(gl.FRAMEBUFFER,sc.shadowFbo);gl.viewport(0,0,sc.shadowSize,sc.shadowSize);
    for(const c of [gl.BLEND,gl.STENCIL_TEST,gl.SCISSOR_TEST,gl.CULL_FACE,gl.RASTERIZER_DISCARD])gl.disable(c);
    gl.enable(gl.DEPTH_TEST);gl.depthMask(true);gl.depthFunc(gl.LESS);gl.colorMask(false,false,false,false);
    gl.enable(gl.POLYGON_OFFSET_FILL);gl.polygonOffset(2.0,4.0);
    gl.clearDepth(1);gl.clear(gl.DEPTH_BUFFER_BIT);
    if(s.meshes.length){
     gl.useProgram(sc.shadowProg);gl.uniformMatrix4fv(sc.shU.vp,false,s.shadowVp);
     gl.uniform1i(sc.shU.clipCount,s.clipCount);if(s.clipCount>0)gl.uniform4fv(sc.shU.clipPlanes,s.clips);
     for(const h of s.meshes){if(h.isOverlay||h.alphaMode===1)continue;const g=getGeo(h.geoId);gl.bindVertexArray(g.vao);gl.uniformMatrix4fv(sc.shU.world,false,h.world);gl.drawElements(gl.TRIANGLES,g.i.length,gl.UNSIGNED_INT,0);}
    }
    if(s.instanced.length){
     gl.useProgram(sc.shadowInstProg);gl.uniformMatrix4fv(sc.shiU.vp,false,s.shadowVp);
     gl.uniform1i(sc.shiU.clipCount,s.clipCount);if(s.clipCount>0)gl.uniform4fv(sc.shiU.clipPlanes,s.clips);
     for(const item of s.instanced){if(item.h.alphaMode===1)continue;const g=getGeo(item.h.geoId);
      gl.bindVertexArray(sc.instVao);gl.bindBuffer(gl.ARRAY_BUFFER,g.vbo);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,g.ibo);
      if(sc.shInstA[0]>=0){gl.enableVertexAttribArray(sc.shInstA[0]);gl.vertexAttribPointer(sc.shInstA[0],3,gl.FLOAT,false,48,0);gl.vertexAttribDivisor(sc.shInstA[0],0);}
      gl.bindBuffer(gl.ARRAY_BUFFER,sc.instVbo);gl.bufferData(gl.ARRAY_BUFFER,item.data,gl.STREAM_DRAW);
      for(let i=0;i<4;i++){const a=sc.shInstA[1+i];if(a>=0){gl.enableVertexAttribArray(a);gl.vertexAttribPointer(a,4,gl.FLOAT,false,80,i*16);gl.vertexAttribDivisor(a,1);}}
      gl.drawElementsInstanced(gl.TRIANGLES,g.i.length,gl.UNSIGNED_INT,0,item.count);
     }
    }
    gl.disable(gl.POLYGON_OFFSET_FILL);
   }

   // Pass 1: Main color + depth target
   gl.bindFramebuffer(gl.FRAMEBUFFER,t.framebuffer);gl.viewport(0,0,t.w,t.h);
   for(const c of [gl.BLEND,gl.STENCIL_TEST,gl.SCISSOR_TEST,gl.CULL_FACE,gl.RASTERIZER_DISCARD,gl.POLYGON_OFFSET_FILL])gl.disable(c);
   gl.enable(gl.DEPTH_TEST);gl.depthMask(true);gl.depthFunc(s.reversedZ?gl.GREATER:gl.LESS);gl.colorMask(true,true,true,true);
   gl.clearColor(0,0,0,transparent?0:1);gl.clearDepth(s.reversedZ?0:1);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
   gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,useShadows?sc.shadowTex:getTex('0:0').image);
   gl.activeTexture(gl.TEXTURE2);gl.bindTexture(gl.TEXTURE_2D,sc.flatNormalTex);
   gl.activeTexture(gl.TEXTURE0);

   const uploadCommon=u=>{gl.uniformMatrix4fv(u.viewProjection,false,s.vp);gl.uniform4fv(u.cameraPos,s.camPos);gl.uniform4fv(u.ambientSky,s.ambSky);gl.uniform4fv(u.ambientGround,s.ambGround);
    gl.uniform1i(u.clipCount,s.clipCount);if(s.clipCount>0)gl.uniform4fv(u.clipPlanes,s.clips);gl.uniform1i(u.lightCount,s.lightCount);
    if(s.lightCount>0){gl.uniform4fv(u.lightPosDir,s.lPos);gl.uniform4fv(u.lightColorInt,s.lCol);gl.uniform4fv(u.lightSpotRange,s.lSpot);gl.uniform4fv(u.lightConeFlags,s.lCone);}
    gl.uniformMatrix4fv(u.shadowViewProjection,false,s.shadowVp);
    gl.uniform4f(u.shadowParams,useShadows?1.0:0.0,s.shadowBias,s.shadowStrength,1.0/sc.shadowSize);
    gl.uniform1i(u.image,0);gl.uniform1i(u.shadowMap,1);gl.uniform1i(u.normalMap,2);};
   const bindNormal=(h,u)=>{gl.activeTexture(gl.TEXTURE2);gl.bindTexture(gl.TEXTURE_2D,h.normalTexId!=='0:0'?getTex(h.normalTexId).image:sc.flatNormalTex);gl.activeTexture(gl.TEXTURE0);gl.uniform1f(u.normalScale,h.normalTexId!=='0:0'?h.normalScale:0.0);};
   const applyMat=h=>{const blend=h.alphaMode===1;blend?gl.enable(gl.BLEND):gl.disable(gl.BLEND);gl.blendFuncSeparate(gl.ONE,gl.ONE_MINUS_SRC_ALPHA,gl.ONE,gl.ONE_MINUS_SRC_ALPHA);gl.blendEquationSeparate(gl.FUNC_ADD,gl.FUNC_ADD);
    h.depthTest?gl.enable(gl.DEPTH_TEST):gl.disable(gl.DEPTH_TEST);gl.depthMask(!blend&&h.depthWrite);
    if(h.cull===0)gl.disable(gl.CULL_FACE);else{gl.enable(gl.CULL_FACE);gl.cullFace(h.cull===1?gl.BACK:gl.FRONT);}
    if(h.depthBias!==0||h.depthBiasSlope!==0){gl.enable(gl.POLYGON_OFFSET_FILL);gl.polygonOffset(h.depthBiasSlope,h.depthBias);}else gl.disable(gl.POLYGON_OFFSET_FILL);};
   if(s.meshes.length){gl.useProgram(sc.meshProg);uploadCommon(sc.smU);
    for(const h of s.meshes){applyMat(h);const g=getGeo(h.geoId),tx=getTex(h.texId);gl.bindVertexArray(g.vao);gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,tx.image);bindNormal(h,sc.smU);
     gl.uniformMatrix4fv(sc.smU.world,false,h.world);gl.uniformMatrix4fv(sc.smU.normalTransform,false,invertTranspose4(h.world));
     gl.uniform4fv(sc.smU.tint,h.tint);gl.uniform4f(sc.smU.pbrParams,h.metallic,h.roughness,h.shading,h.alphaCutoff);gl.uniform4f(sc.smU.emissiveBlend,h.emissive[0],h.emissive[1],h.emissive[2],h.alphaMode===1?1:0);
     gl.drawElements(gl.TRIANGLES,g.i.length,gl.UNSIGNED_INT,0);}}
   if(s.instanced.length){gl.useProgram(sc.instProg);uploadCommon(sc.siU);
    for(const item of s.instanced){const h=item.h;applyMat(h);const g=getGeo(h.geoId),tx=getTex(h.texId);gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,tx.image);bindNormal(h,sc.siU);
     gl.uniform4fv(sc.siU.tint,h.tint);gl.uniform4f(sc.siU.pbrParams,h.metallic,h.roughness,h.shading,h.alphaCutoff);gl.uniform4f(sc.siU.emissiveBlend,h.emissive[0],h.emissive[1],h.emissive[2],h.alphaMode===1?1:0);
     gl.bindVertexArray(sc.instVao);gl.bindBuffer(gl.ARRAY_BUFFER,g.vbo);gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,g.ibo);
     [3,3,4,2].forEach((sz,i)=>{const a=sc.instA[i];if(a>=0){gl.enableVertexAttribArray(a);gl.vertexAttribPointer(a,sz,gl.FLOAT,false,48,[0,12,24,40][i]);gl.vertexAttribDivisor(a,0);}});
     gl.bindBuffer(gl.ARRAY_BUFFER,sc.instVbo);gl.bufferData(gl.ARRAY_BUFFER,item.data,gl.STREAM_DRAW);
     for(let i=0;i<5;i++){const a=sc.instA[4+i];if(a>=0){gl.enableVertexAttribArray(a);gl.vertexAttribPointer(a,4,gl.FLOAT,false,80,i*16);gl.vertexAttribDivisor(a,1);}}
     gl.drawElementsInstanced(gl.TRIANGLES,g.i.length,gl.UNSIGNED_INT,0,item.count);}}
   gl.disable(gl.POLYGON_OFFSET_FILL);gl.disable(gl.CULL_FACE);
   if(s.lines.length||s.points.length){gl.useProgram(sc.lineProg);gl.uniformMatrix4fv(sc.lpU.vp,false,s.vp);gl.uniform1i(sc.lpU.clipCount,s.clipCount);if(s.clipCount>0)gl.uniform4fv(sc.lpU.clipPlanes,s.clips);
    gl.enable(gl.BLEND);gl.blendFuncSeparate(gl.ONE,gl.ONE_MINUS_SRC_ALPHA,gl.ONE,gl.ONE_MINUS_SRC_ALPHA);gl.blendEquationSeparate(gl.FUNC_ADD,gl.FUNC_ADD);
    for(const l of s.lines){l.depthTest?gl.enable(gl.DEPTH_TEST):gl.disable(gl.DEPTH_TEST);gl.depthMask(true);gl.uniformMatrix4fv(sc.lpU.world,false,l.world);gl.uniform1f(sc.lpU.pointSize,1.0);
     const r=getPrim(l.id,l.v);gl.bindVertexArray(r.vao);gl.drawArrays(l.topo===2?gl.LINE_STRIP:gl.LINES,0,l.v.length/7);}
    for(const pt of s.points){pt.depthTest?gl.enable(gl.DEPTH_TEST):gl.disable(gl.DEPTH_TEST);gl.depthMask(true);gl.uniformMatrix4fv(sc.lpU.world,false,pt.world);gl.uniform1f(sc.lpU.pointSize,pt.size);
     const r=getPrim(pt.id,pt.v);gl.bindVertexArray(r.vao);gl.drawArrays(gl.POINTS,0,pt.v.length/7);}}
   const e=gl.getError();if(e!==gl.NO_ERROR)throw Error('Scene3D GL error '+e);
  }finally{p.diagnostics.lastEncodeMs=Math.max(0,performance.now()-encodeStarted-p.diagnostics.lastUploadMs);}
 });
}
