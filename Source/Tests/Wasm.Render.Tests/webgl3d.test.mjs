import test from 'node:test';
import {triangleModuleUrl} from './mesh-module.mjs';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm.Render3D/wwwroot/webgl3d.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source.replace("'/Mxui.Wasm.Render/triangle-gpu.js'",JSON.stringify(triangleModuleUrl))).toString('base64')}`);
const identity = new Float64Array([1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1]);

test('context selection is explicit WebGL2 with no mandatory software fallback', () => {
    const {canvas, calls}=fixture(); const d=api.createDevice(canvas);
    assert.equal(calls.contexts[0][0],'webgl2'); assert.equal(calls.contexts[0][1].failIfMajorPerformanceCaveat,true);
    assert.equal(d.hardware,'unknown'); assert.equal(d.gl.drawingBufferColorSpace,'srgb'); api.disposeDevice(d);
    assert.throws(()=>api.createDevice({getContext:()=>null}),/unavailable/);
});
test('same-context RGBA texture/depth output submits without readPixels, waits or canvas copies', () => {
    const {canvas,calls}=fixture(); const d=api.createDevice(canvas), t=api.createTarget(d,100,80), p=api.createPipeline(d);
    api.drawCube(p,t,{byteLength:128,copyTo:target=>target.set(identity)},true,true);
    api.present(d,t,0,0,200,160); assert.equal(calls.draws,1); assert.equal(calls.blits.length,1);
    assert.equal(calls.storage.length,1); assert.deepEqual(calls.blits[0].slice(0,8),[0,0,100,80,0,0,200,160]);
    assert.equal(calls.uniforms[0],p.uniform); assert.equal(calls.shaderText.some(text=>text.includes('2.0*clip.z-clip.w')),true);
    api.disposeTarget(t); api.disposePipeline(p); api.disposeDevice(d);
});
test('repeated updates reuse uniform/vertex/index/texture storage and empty content only clears', () => {
    const {canvas,calls}=fixture(); const d=api.createDevice(canvas), t=api.createTarget(d,100,80), p=api.createPipeline(d);
    const view={byteLength:128,copyTo:target=>target.set(identity)};
    for(let i=0;i<30;i++)api.drawCube(p,t,view,true,true);
    assert.equal(calls.buffers,2); assert.equal(calls.storage.length,1); assert.equal(calls.draws,30);
    assert.equal(new Set(calls.uniforms).size,1);
    api.drawCube(p,t,identity,true,false); assert.equal(calls.draws,30);
    api.disposeTarget(t); api.disposePipeline(p); api.disposeDevice(d);
});
test('cross-context/lost/disposed outputs are rejected and pending leases survive device retirement', () => {
    const f=fixture(), a=api.createDevice(f.canvas), b=api.createDevice(f.canvas), t=api.createTarget(a,32,32);
    assert.throws(()=>api.present(b,t,0,0,32,32),/Foreign/);
    f.gl.lost=true; assert.equal(api.isLost(a),true); assert.throws(()=>api.createTarget(a,32,32),/lost/); f.gl.lost=false;
    api.disposeDevice(a); assert.equal(t.disposed,false); assert.throws(()=>api.present(a,t,0,0,32,32),/disposed/);
    api.disposeTarget(t); api.disposeTarget(t); api.disposeDevice(a); api.disposeDevice(b);
    assert.equal(api.getDiagnostics().targets,0); assert.equal(api.getDiagnostics().devices,0);
});
test('target budget and partial native allocation failures roll back every object', () => {
    const {canvas,gl,calls}=fixture(); const d=api.createDevice(canvas), before=api.getDiagnostics();
    assert.throws(()=>api.createTarget(d,0,10),/budget/); assert.throws(()=>api.createTarget(d,4097,10),/budget/);
    gl.checkFramebufferStatus=()=>-1;
    assert.throws(()=>api.createTarget(d,64,64),/Incomplete/);
    assert.equal(calls.deletions,3); assert.equal(api.getDiagnostics().allocatedBytes,before.allocatedBytes);
    gl.checkFramebufferStatus=()=>gl.FRAMEBUFFER_COMPLETE;
    const targets=[api.createTarget(d,16,16),api.createTarget(d,16,16),api.createTarget(d,16,16)];
    assert.throws(()=>api.createTarget(d,16,16),/budget/); for(const t of targets)api.disposeTarget(t); api.disposeDevice(d);
});
test('shader failure rolls back and no stale program remains after device restoration', () => {
    const {canvas,gl}=fixture(); const before=api.getDiagnostics(), d=api.createDevice(canvas);
    gl.getShaderParameter=()=>false; assert.throws(()=>api.createPipeline(d),/shader/);
    assert.equal(api.getDiagnostics().pipelines,before.pipelines); gl.getShaderParameter=()=>true;
    const p=api.createPipeline(d); api.disposeDevice(d); assert.equal(p.disposed,true);
    const restored=api.createDevice(canvas), target=api.createTarget(restored,32,32), fresh=api.createPipeline(restored);
    assert.throws(()=>api.drawCube(p,target,identity,true,true),/disposed/);
    api.drawCube(fresh,target,identity,true,true); api.disposeTarget(target); api.disposeDevice(restored);
    assert.equal(api.getDiagnostics().allocatedBytes,before.allocatedBytes);
});
test('invalid matrix/presentation bounds fail before submitting and resource counts return to baseline', () => {
    const before=api.getDiagnostics(), {canvas,calls}=fixture(), d=api.createDevice(canvas), t=api.createTarget(d,32,32), p=api.createPipeline(d);
    assert.throws(()=>api.drawCube(p,t,new Float64Array(15),true,true),/matrix/);
    const bad=identity.slice(); bad[3]=NaN; assert.throws(()=>api.drawCube(p,t,bad,true,true),/matrix/);
    assert.throws(()=>api.present(d,t,0,0,0,32),/bounds/); assert.equal(calls.draws,0); assert.equal(calls.blits.length,0);
    api.disposeTarget(t); api.disposeDevice(d);
    const after=api.getDiagnostics(); for(const key of ['devices','targets','pipelines','allocatedBytes'])assert.equal(after[key],before[key]);
});
function fixture() {
    const calls={contexts:[],storage:[],uniforms:[],shaderText:[],blits:[],draws:0,buffers:0,deletions:0};
    const gl={lost:false,drawingBufferColorSpace:'',NO_ERROR:0,FRAMEBUFFER_COMPLETE:1,
        getParameter:kind=>kind===gl.RENDERER?'masked browser adapter':4096,getExtension:()=>null,isContextLost:()=>gl.lost,getError:()=>0,
        getShaderParameter:()=>true,getProgramParameter:()=>true,getShaderInfoLog:()=>'',getProgramInfoLog:()=>'',
        checkFramebufferStatus:()=>1,getUniformLocation:()=>({}),
        bufferData:()=>calls.buffers++,texStorage2D:(...a)=>calls.storage.push(a),shaderSource:(_,text)=>calls.shaderText.push(text),
        uniformMatrix4fv:(_,transpose,values)=>{assert.equal(transpose,false);calls.uniforms.push(values);},
        drawElements:()=>calls.draws++,blitFramebuffer:(...a)=>calls.blits.push(a)};
    let code=2;
    for(const name of ['RENDERER','MAX_TEXTURE_SIZE','MAX_RENDERBUFFER_SIZE','TEXTURE_2D','TEXTURE_MIN_FILTER','TEXTURE_MAG_FILTER',
        'LINEAR','TEXTURE_WRAP_S','TEXTURE_WRAP_T','CLAMP_TO_EDGE','RGBA8','RENDERBUFFER','DEPTH24_STENCIL8','FRAMEBUFFER','COLOR_ATTACHMENT0',
        'DEPTH_STENCIL_ATTACHMENT','VERTEX_SHADER','FRAGMENT_SHADER','COMPILE_STATUS','LINK_STATUS','ARRAY_BUFFER','STATIC_DRAW','FLOAT',
        'ELEMENT_ARRAY_BUFFER','SCISSOR_TEST','BLEND','CULL_FACE','DEPTH_TEST','LESS','COLOR_BUFFER_BIT','DEPTH_BUFFER_BIT','STENCIL_BUFFER_BIT',
        'TRIANGLES','UNSIGNED_SHORT','READ_FRAMEBUFFER','DRAW_FRAMEBUFFER'])gl[name]=code++;
    for(const name of ['Texture','Framebuffer','Renderbuffer','Shader','Program','VertexArray','Buffer']) {
        gl['create'+name]=()=>({kind:name}); gl['delete'+name]=value=>{if(value)calls.deletions++;};
    }
    for(const name of ['bindTexture','texParameteri','bindRenderbuffer','renderbufferStorage','bindFramebuffer','framebufferTexture2D',
        'framebufferRenderbuffer','compileShader','attachShader','linkProgram','bindVertexArray','bindBuffer','enableVertexAttribArray',
        'vertexAttribPointer','viewport','disable','colorMask','depthMask','enable','depthFunc','clearColor','clearDepth','clear',
        'useProgram','readBuffer'])gl[name]=()=>{};
    return {gl,calls,canvas:{getContext:(...a)=>{calls.contexts.push(a);return gl;}}};
}
