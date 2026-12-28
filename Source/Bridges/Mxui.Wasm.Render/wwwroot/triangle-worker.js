import * as mesh from './triangle-gpu.js';
let canvas, gl, target;
let queue = Promise.resolve();
function release() {
    try {
        if (target) { const old = target; target = null; mesh.releaseTriangleTarget(old, gl.isContextLost()); }
    } finally { if (gl) mesh.disposeTriangles(gl, gl.isContextLost()); }
}
async function initialize() {
    if(canvas)return;
    if(typeof OffscreenCanvas!=='function'||typeof createImageBitmap!=='function')
        throw Object.assign(Error('Worker canvas / bitmap API unavailable'),{code:'Unavailable'});
    canvas=new OffscreenCanvas(1,1);
    gl=canvas.getContext('webgl2',{alpha:true,premultipliedAlpha:true,antialias:false,
        depth:false,stencil:false,preserveDrawingBuffer:true,failIfMajorPerformanceCaveat:true});
    if(!gl)throw Object.assign(Error('Worker WebGL2 unavailable'),{code:'Unavailable'});
    canvas.addEventListener('webglcontextlost',e=>{
        e.preventDefault();self.postMessage({fatal:true,code:'ContextLost',error:'Triangle worker context lost'});
    });
    // Probe the actual worker-side bitmap API/options, not only their names.
    try{const bitmap=await createImageBitmap(canvas,{imageOrientation:'flipY',premultiplyAlpha:'premultiply',colorSpaceConversion:'none'});bitmap.close();}
    catch(e){throw Object.assign(Error('Worker ImageBitmap probe failed: '+String(e)),{code:'Unavailable'});}
}
async function render(m,received) {
    if (m.type === 'shutdown') {
        try { release(); } finally { self.postMessage({ type: 'closed' }); self.close(); }
        return;
    }
    if(m.type==='initialize'){await initialize();self.postMessage({type:'ready',version:1});return;}
    if ((m.type !== 'render' && m.type !== 'renderScene') || !Number.isInteger(m.width) || !Number.isInteger(m.height)
        || m.width < 1 || m.height < 1 || m.width > 2048 || m.height > 2048)
        throw RangeError('Invalid worker triangle dimensions/command');
    await initialize();
    const began=m.profile?performance.now():0;
    if (!target || target.w !== m.width || target.h !== m.height) {
        if (target) mesh.releaseTriangleTarget(target);
        target = null; canvas.width = m.width; canvas.height = m.height;
        target = mesh.createTriangleTarget(gl, m.width, m.height);
    }
    if (m.type === 'renderScene')
        mesh.renderSceneBinary(target, m.packet instanceof Uint8Array ? m.packet : new Uint8Array(m.packet), m.transparent);
    else
        mesh.renderTriangles(target, m.packet, m.transparent);
    gl.bindFramebuffer(gl.READ_FRAMEBUFFER, target.framebuffer);
    gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, null);
    gl.disable(gl.SCISSOR_TEST);
    gl.blitFramebuffer(0, 0, m.width, m.height, 0, 0, m.width, m.height, gl.COLOR_BUFFER_BIT, gl.NEAREST);
    const error = gl.getError(); if (error !== gl.NO_ERROR) throw Error('Worker triangle blit failed ' + error);
    const rendered=m.profile?performance.now():0;
    let bitmap = await createImageBitmap(canvas, { imageOrientation: 'flipY', premultiplyAlpha: 'premultiply', colorSpaceConversion: 'none' });
    const timing=m.profile?{queue:Math.max(0,began-received),render:rendered-began,snapshot:performance.now()-rendered}:null;
    try {
        self.postMessage({request:m.request,bitmap,diagnostics:mesh.getTriangleDiagnostics(gl),timing},[bitmap]);
        bitmap = null; // Ownership transferred. Never close a receiver-owned bitmap.
    } finally { bitmap?.close(); }
}
self.onmessage = ({ data: m }) => {
    // Snapshot completion must precede the next draw into this backbuffer.
    const received=m.profile?performance.now():0;
    queue = queue.then(() => render(m,received)).catch(error => {
        self.postMessage({request:m.request,fatal:m.type==='initialize',code:error?.code || 'Protocol',error:String(error?.stack || error)});
    });
};
