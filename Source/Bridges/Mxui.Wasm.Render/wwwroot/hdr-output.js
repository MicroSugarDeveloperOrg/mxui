// Optional GPU-only presentation. WebGL keeps an FP16 source; WebGPU publishes
// its color-managed bitmap into an explicitly extended-range float canvas.
let device, starting, failure;
const requested = new WeakSet();
export async function initializeHdr() {
    if (device && !failure) return;
    if (starting) return starting;
    starting = (async () => {
        if (!globalThis.navigator?.gpu) throw Error('HDR requires WebGPU presentation; no SDR/software fallback is selected.');
        const adapter = await navigator.gpu.requestAdapter({ powerPreference: 'high-performance', forceFallbackAdapter: false });
        if (!adapter || (adapter.info?.isFallbackAdapter ?? adapter.isFallbackAdapter) !== false) throw Error('A hardware WebGPU HDR presenter is required.');
        device = await adapter.requestDevice(); failure = null;
        const owned = device;
        device.lost.then(info => { if (device === owned) failure = Error('HDR GPU device lost: ' + info.message); });
    })();
    try { await starting; } finally { starting = null; }
}
export function configureHdr(canvas) { requested.add(canvas); }
export function isHdr(canvas) { return requested.has(canvas); }
export function validateHdrDisplay() {
    if (!globalThis.matchMedia?.('(dynamic-range: high)').matches)
        throw Error('The current browser/display does not expose HDR dynamic range. Retry explicitly on an HDR output.');
    if (!device || failure) throw failure ?? Error('Initialize the explicit HDR presenter before creating a GPU host.');
}
export function drawingCanvas(canvas) {
    if (!isHdr(canvas)) return canvas;
    if (typeof OffscreenCanvas !== 'function') throw Error('HDR needs an offscreen GPU drawing canvas.');
    return new OffscreenCanvas(canvas.width, canvas.height);
}
export function resizeHdr(d) {
    if (!d.hdr) return;
    validateHdrDisplay();
    if (d.hdr.error) throw d.hdr.error;
    const { gl, canvas, drawingCanvas: source } = d;
    if (d.hdr.width !== canvas.width || d.hdr.height !== canvas.height) {
        if (source.width !== canvas.width) source.width = canvas.width;
        if (source.height !== canvas.height) source.height = canvas.height;
        gl.drawingBufferStorage(gl.RGBA16F, canvas.width, canvas.height);
        if (gl.getError() !== gl.NO_ERROR || gl.drawingBufferFormat !== gl.RGBA16F)
            throw Error('The browser did not retain an FP16 WebGL drawing buffer.');
        d.hdr.width = canvas.width; d.hdr.height = canvas.height;
    }
}
export function attachHdr(d) {
    if (!isHdr(d.canvas)) return;
    validateHdrDisplay();
    const gl = d.gl;
    if (!d.drawingCanvas || d.drawingCanvas === d.canvas) throw Error('The HDR input canvas must remain independent of its GL drawing context.');
    if (typeof gl.drawingBufferStorage !== 'function' || !gl.getExtension('EXT_color_buffer_float'))
        throw Error('HDR requires actual FP16 WebGL drawing-buffer storage.');
    if (!('drawingBufferColorSpace' in gl) || !('unpackColorSpace' in gl)) throw Error('HDR needs browser GPU color-space conversion.');
    gl.drawingBufferColorSpace = 'display-p3'; gl.unpackColorSpace = 'display-p3';
    if (gl.drawingBufferColorSpace !== 'display-p3' || gl.unpackColorSpace !== 'display-p3') throw Error('The browser rejected Display P3 GPU color management.');
    const context = d.canvas.getContext('webgpu');
    if (!context) throw Error('The browser cannot create a hardware HDR canvas.');
    d.hdr = { context, width: -1, height: -1, error: null };
    try {
        checkedGpu(d, () => {
            context.configure({ device, format: 'rgba16float', colorSpace: 'display-p3', alphaMode: 'premultiplied',
                usage: GPUTextureUsage.COPY_DST | GPUTextureUsage.RENDER_ATTACHMENT, toneMapping: { mode: 'extended' } });
            const config = context.getConfiguration?.();
            if (config?.format !== 'rgba16float' || config.colorSpace !== 'display-p3' || config.toneMapping?.mode !== 'extended')
                throw Error('The browser did not retain extended-range FP16 presentation.');
        });
        gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL, gl.NONE); resizeHdr(d);
    } catch(error) { try { disposeHdr(d); } catch { /* Preserve creation failure. */ } throw error; }
}
export function presentHdr(d) {
    if (!d.hdr) return;
    resizeHdr(d); d.gl.flush();
    checkedGpu(d, () => device.queue.copyExternalImageToTexture({ source: d.drawingCanvas },
        { texture: d.hdr.context.getCurrentTexture(), colorSpace: 'display-p3', premultipliedAlpha: true },
        { width: d.canvas.width, height: d.canvas.height }));
}
function checkedGpu(d, action) {
    const owner = d.hdr;
    device.pushErrorScope('validation');
    try { action(); }
    finally { device.popErrorScope().then(error => { if (d.hdr === owner && error) owner.error = Error(error.message); },
        error => { if (d.hdr === owner) owner.error = error; }); }
}
export function disposeHdr(d) {
    if (!d.hdr) return;
    const value = d.hdr; d.hdr = null;
    value.context.unconfigure();
}
export function requireHdrVideo(d, image) {
    if ((image.hdr || image.bitDepth > 8) && !d.hdr) throw Error('HDR video requires an explicit high-precision GPU presenter.');
    const format = image.source?.format, depth = /^(?:I420|I422|I444)P(10|12)$/.exec(format ?? '')?.[1];
    if ((image.hdr || image.bitDepth > 8) && (!depth || image.bitDepth !== Number(depth)))
        throw Error('HDR video precision must match the actual 10/12-bit VideoFrame; opaque/8-bit frames are not accepted.');
}
// SDR theme colors are converted once to the encoded Display P3 working space.
export function srgbToP3(rgb) {
    const linear = rgb.map(x => Math.abs(x) <= .04045 ? x / 12.92 : Math.sign(x) * ((Math.abs(x) + .055) / 1.055) ** 2.4);
    return [.82259287*linear[0]+.17753395*linear[1], .03319951*linear[0]+.9667835*linear[1],
        .01708535*linear[0]+.07239572*linear[1]+.91030148*linear[2]].map(x => Math.abs(x) <= .0031308 ? 12.92*x : Math.sign(x)*(1.055*Math.abs(x)**(1/2.4)-.055));
}
