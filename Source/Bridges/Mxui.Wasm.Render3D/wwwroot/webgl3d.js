import * as mesh from '/Mxui.Wasm.Render/triangle-gpu.js';
// Optional GPU-only native viewport. No Canvas2D selection, per-frame readback, timer,
// drawImage/cross-canvas copies, or engine discovery. All commands use this context's ordered queue.
const counts = { devices: 0, targets: 0, pipelines: 0, allocatedBytes: 0, draws: 0, presents: 0 };
export function getDiagnostics() { return { ...counts }; }
function checkDevice(d) {
    if (!d || d.disposed) throw new Error("WebGL device disposed");
    if (d.gl.isContextLost()) throw new Error("WebGL context lost");
}
function checkTarget(d, t) {
    checkDevice(d);
    if (!t || t.disposed || t.device !== d || t.epoch !== d.epoch) throw new Error("Foreign/stale WebGL target");
}
function checkError(gl) { const e = gl.getError(); if (e !== gl.NO_ERROR) throw new Error(`WebGL error: 0x${e.toString(16)}`); }
export function createDevice(canvas) {
    const gl = canvas.getContext("webgl2", { alpha: true, premultipliedAlpha: true, antialias: false,
        depth: false, stencil: false, preserveDrawingBuffer: false, failIfMajorPerformanceCaveat: true });
    if (!gl || gl.isContextLost()) throw new Error("WebGL2 is unavailable or has a major performance caveat");
    if ("drawingBufferColorSpace" in gl) gl.drawingBufferColorSpace = "srgb";
    let renderer = gl.getParameter(gl.RENDERER), hardware = "unknown";
    const extension = gl.getExtension("WEBGL_debug_renderer_info");
    if (extension) {
        renderer = gl.getParameter(extension.UNMASKED_RENDERER_WEBGL);
        hardware = /swiftshader|llvmpipe|softpipe|software rasterizer|microsoft basic render/i.test(renderer) ? "no" : "unknown";
        // A renderer name alone is not evidence that the complete presentation path is hardware accelerated.
    }
    const d = { gl, canvas, epoch: 1, renderer: String(renderer), hardware, disposed: false,
        targets: new Set(), pipelines: new Set(), bytes: 0, maxSize: Math.min(4096, gl.getParameter(gl.MAX_TEXTURE_SIZE), gl.getParameter(gl.MAX_RENDERBUFFER_SIZE)) };
    counts.devices++; return d;
}
export function isLost(d) { return !d || d.disposed || d.gl.isContextLost(); }
export function createTarget(d, width, height) {
    checkDevice(d);
    const bytes = width * height * 8;
    if (!Number.isInteger(width) || !Number.isInteger(height) || width <= 0 || height <= 0 ||
        width > d.maxSize || height > d.maxSize || d.targets.size >= 3 || d.bytes + bytes > 64 * 1024 * 1024) throw new RangeError("WebGL output budget exceeded");
    const gl = d.gl, t = { device: d, epoch: d.epoch, width, height, bytes, texture: null, framebuffer: null, depth: null, disposed: false };
    try {
        t.texture = gl.createTexture(); t.framebuffer = gl.createFramebuffer(); t.depth = gl.createRenderbuffer();
        if (!t.texture || !t.framebuffer || !t.depth) throw new Error("WebGL target allocation failed");
        gl.bindTexture(gl.TEXTURE_2D, t.texture);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
        gl.texStorage2D(gl.TEXTURE_2D, 1, gl.RGBA8, width, height);
        gl.bindRenderbuffer(gl.RENDERBUFFER, t.depth); gl.renderbufferStorage(gl.RENDERBUFFER, gl.DEPTH24_STENCIL8, width, height);
        gl.bindFramebuffer(gl.FRAMEBUFFER, t.framebuffer);
        gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t.texture, 0);
        gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_STENCIL_ATTACHMENT, gl.RENDERBUFFER, t.depth);
        if (gl.checkFramebufferStatus(gl.FRAMEBUFFER) !== gl.FRAMEBUFFER_COMPLETE) throw new Error("Incomplete WebGL framebuffer");
        checkError(gl);
        d.targets.add(t); d.bytes += bytes; counts.targets++; counts.allocatedBytes += bytes; return t;
    } catch (e) { releaseTarget(t); throw e; }
    finally { gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.bindRenderbuffer(gl.RENDERBUFFER, null); gl.bindTexture(gl.TEXTURE_2D, null); }
}
function releaseTarget(t) {
    const gl = t.device.gl;
    gl.deleteFramebuffer(t.framebuffer); gl.deleteRenderbuffer(t.depth); gl.deleteTexture(t.texture);
    t.framebuffer = t.depth = t.texture = null; t.disposed = true;
}
export function disposeTarget(t) {
    if (!t || t.disposed) return;
    if (t.device.targets.delete(t)) { t.device.bytes -= t.bytes; counts.targets--; counts.allocatedBytes -= t.bytes; }
    releaseTarget(t);
}
function shader(gl, kind, text) {
    const s = gl.createShader(kind); if (!s) throw new Error("No WebGL shader");
    gl.shaderSource(s, text); gl.compileShader(s);
    if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) { const message = gl.getShaderInfoLog(s); gl.deleteShader(s); throw new Error(`WebGL shader: ${message}`); }
    return s;
}
export function createPipeline(d) {
    checkDevice(d); const gl = d.gl;
    const p = { device: d, epoch: d.epoch, program: null, vertices: null, indices: null, vao: null, matrix: null,
        matrixInput: new Float64Array(16), uniform: new Float32Array(16), disposed: false };
    let vs = null, fs = null;
    try {
        vs = shader(gl, gl.VERTEX_SHADER, `#version 300 es
            layout(location=0) in vec3 position; layout(location=1) in vec3 color;
            uniform mat4 transform; out mediump vec3 rgb;
            void main() { vec4 clip = transform * vec4(position,1.0); clip.z = 2.0*clip.z-clip.w; gl_Position=clip; rgb=color; }`);
        fs = shader(gl, gl.FRAGMENT_SHADER, `#version 300 es
            precision mediump float; in mediump vec3 rgb; out vec4 result;
            void main() { result=vec4(rgb,1.0); }`);
        p.program = gl.createProgram(); if (!p.program) throw new Error("No WebGL program");
        gl.attachShader(p.program, vs); gl.attachShader(p.program, fs); gl.linkProgram(p.program);
        if (!gl.getProgramParameter(p.program, gl.LINK_STATUS)) throw new Error(`WebGL link: ${gl.getProgramInfoLog(p.program)}`);
        p.matrix = gl.getUniformLocation(p.program, "transform");
        p.vao = gl.createVertexArray(); p.vertices = gl.createBuffer(); p.indices = gl.createBuffer();
        if (!p.vao || !p.vertices || !p.indices || p.matrix === null) throw new Error("WebGL cube pipeline allocation failed");
        // Six independently colored faces, fixed buffers uploaded only once. Depth, not painter order, determines visibility.
        const vertices = [], indices = [];
        const faces = [
            [[-.5,-.5,.5],[.5,-.5,.5],[.5,.5,.5],[-.5,.5,.5],[.1,.47,1]],
            [[.5,-.5,-.5],[-.5,-.5,-.5],[-.5,.5,-.5],[.5,.5,-.5],[1,.2,.2]],
            [[.5,-.5,.5],[.5,-.5,-.5],[.5,.5,-.5],[.5,.5,.5],[.2,.8,.3]],
            [[-.5,-.5,-.5],[-.5,-.5,.5],[-.5,.5,.5],[-.5,.5,-.5],[1,.7,.1]],
            [[-.5,.5,.5],[.5,.5,.5],[.5,.5,-.5],[-.5,.5,-.5],[.6,.3,1]],
            [[-.5,-.5,-.5],[.5,-.5,-.5],[.5,-.5,.5],[-.5,-.5,.5],[.1,.8,.9]]
        ];
        for (let f=0; f<6; f++) { const face=faces[f]; for(let v=0; v<4; v++) vertices.push(...face[v], ...face[4]); const b=f*4; indices.push(b,b+1,b+2,b,b+2,b+3); }
        gl.bindVertexArray(p.vao); gl.bindBuffer(gl.ARRAY_BUFFER,p.vertices); gl.bufferData(gl.ARRAY_BUFFER,new Float32Array(vertices),gl.STATIC_DRAW);
        gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0,3,gl.FLOAT,false,24,0);
        gl.enableVertexAttribArray(1); gl.vertexAttribPointer(1,3,gl.FLOAT,false,24,12);
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,p.indices); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,new Uint16Array(indices),gl.STATIC_DRAW);
        checkError(gl); d.pipelines.add(p); counts.pipelines++; return p;
    } catch(e) { releasePipeline(p); throw e; }
    finally { if(vs)gl.deleteShader(vs); if(fs)gl.deleteShader(fs); gl.bindVertexArray(null); gl.bindBuffer(gl.ARRAY_BUFFER,null); }
}
function releasePipeline(p) {
    const gl=p.device.gl; gl.deleteVertexArray(p.vao); gl.deleteBuffer(p.vertices); gl.deleteBuffer(p.indices); gl.deleteProgram(p.program);
    p.vao=p.vertices=p.indices=p.program=null; p.disposed=true;
}
export function disposePipeline(p) {
    if(!p || p.disposed)return; if(p.device.pipelines.delete(p))counts.pipelines--; releasePipeline(p);
}
export function drawCube(p, t, matrix, transparent, hasContent) {
    const d=p.device; checkTarget(d,t);
    if(p.disposed || p.epoch!==d.epoch)throw new Error("Stale WebGL pipeline");
    // .NET supports Span<double> MemoryView, not Span<float>. Reuse both tiny buffers;
    // never retain the scoped Wasm view or create a per-frame pixel/matrix array.
    let values;
    if(ArrayBuffer.isView(matrix)) values=matrix;
    else { if(matrix.byteLength!==128)throw new RangeError("Invalid cube matrix"); matrix.copyTo(p.matrixInput); values=p.matrixInput; }
    if(values.length!==16)throw new RangeError("Invalid cube matrix");
    for(let i=0;i<16;i++) { if(!Number.isFinite(values[i]))throw new RangeError("Invalid cube matrix"); p.uniform[i]=values[i]; }
    const gl=d.gl;
    try {
        gl.bindFramebuffer(gl.FRAMEBUFFER,t.framebuffer); gl.viewport(0,0,t.width,t.height);
        gl.disable(gl.SCISSOR_TEST); gl.disable(gl.BLEND); gl.disable(gl.CULL_FACE);
        gl.colorMask(true,true,true,true); gl.depthMask(true); gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LESS);
        gl.clearColor(0,0,0,transparent?0:1); gl.clearDepth(1); gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT|gl.STENCIL_BUFFER_BIT);
        if(hasContent) { gl.useProgram(p.program); gl.uniformMatrix4fv(p.matrix,false,p.uniform); gl.bindVertexArray(p.vao); gl.drawElements(gl.TRIANGLES,36,gl.UNSIGNED_SHORT,0); }
        checkError(gl); counts.draws++;
    } finally { gl.bindVertexArray(null); gl.useProgram(null); gl.bindFramebuffer(gl.FRAMEBUFFER,null); }
}
export function present(d,t,x,y,width,height) {
    checkTarget(d,t);
    if (!Number.isInteger(x) || !Number.isInteger(y) || !Number.isInteger(width) || !Number.isInteger(height) ||
        width<=0 || height<=0) throw new RangeError("Invalid presentation bounds");
    const gl=d.gl;
    try {
        gl.disable(gl.SCISSOR_TEST); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER,null);
        gl.colorMask(true,true,true,true); gl.clearColor(0,0,0,0); gl.clear(gl.COLOR_BUFFER_BIT);
        gl.bindFramebuffer(gl.READ_FRAMEBUFFER,t.framebuffer); gl.readBuffer(gl.COLOR_ATTACHMENT0);
        gl.blitFramebuffer(0,0,t.width,t.height,x,y,x+width,y+height,gl.COLOR_BUFFER_BIT,gl.LINEAR);
        checkError(gl); counts.presents++;
    } finally { gl.bindFramebuffer(gl.READ_FRAMEBUFFER,null); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER,null); }
}
export function disposeDevice(d) {
    if(!d || d.disposed)return;
    // Leases release textures after active read/write scopes end. Do not forcibly destroy
    // deferred targets here. The managed host retires every lease before retiring the device.
    for(const p of d.pipelines)disposePipeline(p);
    mesh.disposeTriangles(d.gl);
    d.disposed=true; d.epoch++; counts.devices--;
    // Do not force WEBGL_lose_context: a hide/remount reuses this DOM canvas context.
}

export function drawMeshes(p,t,json,transparent){checkTarget(p.device,t);if(p.disposed||p.epoch!==p.device.epoch)throw new Error("Stale WebGL pipeline");mesh.renderTriangles({gl:p.device.gl,w:t.width,h:t.height,framebuffer:t.framebuffer,disposed:t.disposed},json,transparent);counts.draws++;}
export function drawScene(p,t,bytes,transparent){checkTarget(p.device,t);if(p.disposed||p.epoch!==p.device.epoch)throw new Error("Stale WebGL pipeline");mesh.renderSceneBinary({gl:p.device.gl,w:t.width,h:t.height,framebuffer:t.framebuffer,disposed:t.disposed},bytes,transparent);counts.draws++;}

export function getMeshDiagnostics(p){return mesh.getTriangleDiagnostics(p.device.gl);}
