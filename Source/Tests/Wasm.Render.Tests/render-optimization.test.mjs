import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';

function makeCanvas2DFixture() {
    const counts = {
        path2dCreated: 0,
        fillStyleWrites: 0,
        strokeStyleWrites: 0,
        clipCalls: 0,
        gradients: [],
        fillRects: 0,
        offscreenCreated: 0,
    };
    const prevPath2D = globalThis.Path2D;
    const prevOffscreen = globalThis.OffscreenCanvas;
    const prevImageData = globalThis.ImageData;
    if (!globalThis.ImageData)
        globalThis.ImageData = class MockImageData { constructor(data, w, h) { this.data = data; this.width = w; this.height = h; } };

    globalThis.Path2D = class MockPath2D {
        constructor() { counts.path2dCreated++; this.ops = []; }
        rect(x, y, w, h) { this.ops.push(['rect', x, y, w, h]); }
        ellipse(...a) { this.ops.push(['ellipse', ...a]); }
        moveTo(x, y) { this.ops.push(['moveTo', x, y]); }
        lineTo(x, y) { this.ops.push(['lineTo', x, y]); }
        bezierCurveTo(...a) { this.ops.push(['bezier', ...a]); }
        closePath() { this.ops.push(['close']); }
    };

    const makeCtx = (w, h) => {
        let fill = '#000000', stroke = '#000000';
        const stack = [];
        const ctx = {
            canvas: { width: w, height: h },
            globalAlpha: 1,
            globalCompositeOperation: 'source-over',
            font: '',
            textBaseline: 'alphabetic',
            textAlign: 'left',
            direction: 'inherit',
            fontKerning: 'auto',
            imageSmoothingEnabled: true,
            lineWidth: 1,
            lineCap: 'butt',
            lineJoin: 'miter',
            lineDashOffset: 0,
            get fillStyle() { return fill; },
            set fillStyle(v) { fill = v; counts.fillStyleWrites++; },
            get strokeStyle() { return stroke; },
            set strokeStyle(v) { stroke = v; counts.strokeStyleWrites++; },
            save() { stack.push([fill, stroke]); },
            restore() { if (stack.length) [fill, stroke] = stack.pop(); },
            setTransform() {},
            transform() {},
            getTransform() { return { a: 1, b: 0, c: 0, d: 1, e: 0, f: 0 }; },
            clearRect() {},
            beginPath() {},
            rect() {},
            clip() { counts.clipCalls++; },
            fillRect() { counts.fillRects++; },
            fill() {},
            stroke() {},
            setLineDash() {},
            drawImage() {},
            putImageData() {},
            fillText() {},
            strokeText() {},
            createLinearGradient(x0, y0, x1, y1) {
                const g = { kind: 'linear', args: [x0, y0, x1, y1], stops: [], addColorStop(o, c) { this.stops.push([o, c]); } };
                counts.gradients.push(g);
                return g;
            },
            createRadialGradient(x0, y0, r0, x1, y1, r1) {
                const g = { kind: 'radial', args: [x0, y0, r0, x1, y1, r1], stops: [], addColorStop(o, c) { this.stops.push([o, c]); } };
                counts.gradients.push(g);
                return g;
            },
            measureText(text) {
                return {
                    width: text.length * 8,
                    actualBoundingBoxAscent: 10,
                    actualBoundingBoxDescent: 3,
                    actualBoundingBoxLeft: 0,
                    actualBoundingBoxRight: text.length * 8,
                };
            },
        };
        return ctx;
    };

    globalThis.OffscreenCanvas = class MockOffscreen {
        constructor(w, h) { counts.offscreenCreated++; this.width = w; this.height = h; this._ctx = makeCtx(w, h); }
        getContext() { return this._ctx; }
    };

    const mainCtx = makeCtx(400, 200);
    const canvas = { width: 400, height: 200, getContext: () => mainCtx };
    const cleanup = () => { globalThis.Path2D = prevPath2D; globalThis.OffscreenCanvas = prevOffscreen; globalThis.ImageData = prevImageData; };
    return { canvas, counts, cleanup };
}

test('drawing.js deduplicates fill/stroke color writes and syncs across save/restore and gradients', async () => {
    const drawing = await import('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js');
    const { canvas, counts, cleanup } = makeCanvas2DFixture();
    try {
        const s = drawing.begin(canvas, 1, 1, 400, 200, []);
        // Repeating same color writes fillStyle only once; reset across save/restore.
        drawing.fillRectangle(s, 0, 0, 10, 10, '#ff0000ff');
        drawing.fillRectangle(s, 10, 0, 10, 10, '#ff0000ff');
        drawing.fillRectangle(s, 20, 0, 10, 10, '#ff0000ff');
        assert.equal(counts.fillStyleWrites, 1);

        drawing.save(s);
        drawing.fillRectangle(s, 30, 0, 10, 10, '#00ff00ff');
        assert.equal(counts.fillStyleWrites, 2);
        drawing.restore(s);

        // Restoring outside save must restore '#ff0000ff' as cached fillStyle so no extra write happens.
        drawing.fillRectangle(s, 40, 0, 10, 10, '#ff0000ff');
        assert.equal(counts.fillStyleWrites, 2);

        // Gradient packet (op 17) invalidates fillStyle cache so subsequent solid '#ff0000ff' rewrites it cleanly.
        const packet = new Float64Array([
            17, 12, 0, 20, 50, 20, 0, 20, 50, 20, 0, 0xff0000ff, 1, 0xff00ff00,
        ]);
        drawing.executeCommands(s, packet, []);
        assert.equal(counts.gradients.length, 1);
        assert.equal(counts.gradients[0].stops.length, 2);
        assert.equal(counts.gradients[0].stops[0][1], '#ff0000ff');
        drawing.fillRectangle(s, 0, 40, 10, 10, '#ff0000ff');
        assert.equal(counts.fillStyleWrites, 4);
        drawing.end(s);
    } finally { cleanup(); }
});

test('drawing.js caches Path2D by pathId across frames and supports op 13..20', async () => {
    const drawing = await import('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js');
    const { canvas, counts, cleanup } = makeCanvas2DFixture();
    try {
        const pathPayload = [0, 0, 0, 0, 0, 0, 0, 1, 20, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0];
        const pathId = 9001;
        // Frame 1 constructs 1 Path2D for begin() + 1 Path2D for pathId=9001; frames 2-3 construct ONLY 1 for begin() (0 for pathId)!
        for (let frame = 0; frame < 3; frame++) {
            const s = drawing.begin(canvas, 1, 1, 400, 200, []);
            const beforeOps = counts.path2dCreated;
            const pkt = new Float64Array([
                0, 0,
                13, 2 + pathPayload.length, pathId, 0, ...pathPayload,
                14, 6 + pathPayload.length, pathId, 0xff0000ff, 0, 0, 0, 0, ...pathPayload,
                15, 1, 0.5,
                16, 1, 0.5,
                1, 0,
            ]);
            drawing.executeCommands(s, pkt, []);
            assert.equal(counts.path2dCreated - beforeOps, frame === 0 ? 1 : 0);
            drawing.end(s);
        }
        assert.equal(counts.path2dCreated, 4);
        assert.equal(counts.offscreenCreated, 3);
    } finally { cleanup(); }
});

test('drawing.js ellipsize binary search and unclipped text fast-path', async () => {
    const drawing = await import('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js');
    const { canvas, counts, cleanup } = makeCanvas2DFixture();
    try {
        const s = drawing.begin(canvas, 1, 1, 400, 200, []);
        // Unclipped wide box skips Path2D allocation in drawTextLayout.
        const layout = drawing.createTextLayout(s, 'Hello 中文', 'sans-serif', 12, false, false,
            400, 100, 0, 0, 0, 1, 0, 0, null);
        const beforePaths = counts.path2dCreated;
        const beforeClips = counts.clipCalls;
        drawing.drawTextLayout(s, layout, 0, 0, '#ffffffff');
        assert.equal(counts.path2dCreated, beforePaths);
        assert.equal(counts.clipCalls, beforeClips);
        drawing.disposeTextLayout(layout);

        // Constrained width with character ellipsis (trimming = 1): each glyph is 8px, maxWidth=48 -> 5 chars + '…' (6*8=48)
        const trimmed = drawing.createTextLayout(s, 'ABCDEFGHIJ', 'sans-serif', 12, false, false,
            48, 20, 0, 0, 1, 1, 0, 0, null);
        assert.equal(trimmed.lines[0].text, 'ABCDE…');
        assert.ok(trimmed.lines[0].width <= 48);
        drawing.disposeTextLayout(trimmed);
        drawing.end(s);
    } finally { cleanup(); }
});

test('render.js handles incremental semantic delta packet \\u0001D without redundant DOM churn', async () => {
    const prevDoc = globalThis.document;
    const prevGetComputedStyle = globalThis.getComputedStyle;
    const prevWin = globalThis.window;
    let rectCalls = 0, elementsCreated = 0;

    function makeNode(tag) {
        const node = {
            tagName: tag.toUpperCase(),
            children: [],
            parentNode: null,
            isConnected: true,
            style: {},
            attrs: new Map(),
            get firstChild() { return this.children[0] ?? null; },
            get lastChild() { return this.children.at(-1) ?? null; },
            append(child) { this.appendChild(child); },
            appendChild(child) {
                if (child.parentNode) child.parentNode.removeChild(child);
                child.parentNode = this;
                this.children.push(child);
            },
            insertBefore(child, ref) {
                if (child.parentNode) child.parentNode.removeChild(child);
                child.parentNode = this;
                if (!ref) { this.children.push(child); return; }
                const i = this.children.indexOf(ref);
                this.children.splice(i < 0 ? this.children.length : i, 0, child);
            },
            removeChild(child) {
                const i = this.children.indexOf(child);
                if (i >= 0) this.children.splice(i, 1);
                child.parentNode = null;
            },
            remove() { this.parentNode?.removeChild(this); },
            getAttribute(k) { return this.attrs.get(k) ?? null; },
            setAttribute(k, v) { this.attrs.set(k, String(v)); },
            removeAttribute(k) { this.attrs.delete(k); },
            contains(other) { return other === this || this.children.some(c => c.contains(other)); },
            addEventListener() {},
            removeEventListener() {},
        };
        return node;
    }

    globalThis.window = { innerWidth: 800, innerHeight: 600, addEventListener() {}, removeEventListener() {} };
    globalThis.getComputedStyle = () => ({ visibility: 'visible', opacity: '1', display: 'block' });
    const body = makeNode('body');
    globalThis.document = {
        body,
        createElement(tag) { elementsCreated++; return makeNode(tag); },
        activeElement: null,
    };

    try {
        const render = await import('../../Bridges/Mxui.Wasm.Render/wwwroot/render.js');
        const canvas = makeNode('canvas');
        const host = makeNode('div');
        canvas.width = 400; canvas.height = 300;
        canvas.ownerDocument = globalThis.document;
        canvas.checkVisibility = () => true;
        canvas.getBoundingClientRect = () => { rectCalls++; return { left: 10, top: 20, width: 400, height: 300 }; };
        host.appendChild(canvas);
        body.appendChild(host);

        const s = { canvas, semanticsHost: host, semanticRoot: host, semanticNodes: new Map(), semanticOrder: [], semanticTextboxes: new Set() };
        const row1 = '1\t0\tbutton\t%E7%A1%AE%E5%AE%9A\t1\t0\t1\t10\t20\t80\t32\t\t0\t0\t0\t0\t-1\t-1\t-1\t0\t0\t0';
        const row2 = '2\t0\tcheckbox\t%E9%80%89%E9%A1%B9\t1\t0\t0\t10\t60\t80\t24\t\t0\t0\t0\t0\t-1\t-1\t-1\t0\t0\t0';
        render.syncSemantics(s, `\u0001D\nO=1,2\n${row1}\n${row2}`);
        assert.equal(s.semanticNodes.size, 2);
        assert.equal(rectCalls, 1);

        // Unchanged delta "\u0001D" must NOT call getBoundingClientRect or create new nodes!
        const createdAfterInit = elementsCreated;
        render.syncSemantics(s, '\u0001D');
        assert.equal(rectCalls, 1);
        assert.equal(elementsCreated, createdAfterInit);

        // Reorder and remove node 1 via delta packet.
        render.syncSemantics(s, '\u0001D\nR=1\nO=2');
        assert.equal(s.semanticNodes.size, 1);
        assert.equal(s.semanticNodes.has(2), true);
        assert.equal(s.semanticNodes.has(1), false);
    } finally {
        globalThis.document = prevDoc;
        globalThis.getComputedStyle = prevGetComputedStyle;
        globalThis.window = prevWin;
    }
});

test('gpu2d.js batches multi-texture quads, pools clip targets, and caches pathId geometry', async () => {
    const hdrUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/hdr-output.js', import.meta.url).href;
    const triUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-gpu.js', import.meta.url).href;
    const workerUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-worker-client.js', import.meta.url).href;
    const drawingUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url).href;
    const geomUrl = new URL('../../Bridges/Mxui.Wasm.Render.WebGL2/wwwroot/gpu2d-geometry.js', import.meta.url).href;
    const raw = await readFile(new URL('../../Bridges/Mxui.Wasm.Render.WebGL2/wwwroot/gpu2d.js', import.meta.url), 'utf8');
    const patched = raw
        .replaceAll("'/Mxui.Wasm.Render/hdr-output.js'", JSON.stringify(hdrUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-gpu.js'", JSON.stringify(triUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-worker-client.js'", JSON.stringify(workerUrl))
        .replaceAll("'/Mxui.Wasm.Render/drawing.js'", JSON.stringify(drawingUrl))
        .replaceAll("'./gpu2d-geometry.js'", JSON.stringify(geomUrl));
    const gpu = await import(`data:text/javascript;base64,${Buffer.from(patched).toString('base64')}`);

    const calls = {
        texturesCreated: 0, texturesDeleted: 0,
        fbsCreated: 0, fbsDeleted: 0,
        rbosCreated: 0, rbosDeleted: 0,
        texParams: 0, draws: 0,
    };
    const gl = {
        NO_ERROR: 0, FRAMEBUFFER_COMPLETE: 36053, MAX_TEXTURE_SIZE: 3379, MAX_TEXTURE_IMAGE_UNITS: 34930,
        RENDERER: 7937, VERTEX_SHADER: 35633, FRAGMENT_SHADER: 35632, COMPILE_STATUS: 35713, LINK_STATUS: 35714,
        ARRAY_BUFFER: 34962, STREAM_DRAW: 35040, FLOAT: 5126, TRIANGLES: 4, STATIC_DRAW: 35044,
        TEXTURE_2D: 3553, TEXTURE0: 33984, TEXTURE_MIN_FILTER: 10241, TEXTURE_MAG_FILTER: 10240,
        TEXTURE_WRAP_S: 10242, TEXTURE_WRAP_T: 10243, LINEAR: 9729, NEAREST: 9728, CLAMP_TO_EDGE: 33071,
        RGBA: 6408, RGBA16F: 34842, UNSIGNED_BYTE: 5121, HALF_FLOAT: 5131,
        FRAMEBUFFER: 36160, COLOR_ATTACHMENT0: 36064, RENDERBUFFER: 36161, STENCIL_INDEX8: 36168, STENCIL_ATTACHMENT: 36128,
        SCISSOR_TEST: 3089, STENCIL_TEST: 2960, DEPTH_TEST: 2929, CULL_FACE: 2884, BLEND: 3042,
        COLOR_BUFFER_BIT: 16384, STENCIL_BUFFER_BIT: 1024,
        ONE: 1, ZERO: 0, ONE_MINUS_SRC_ALPHA: 771, SRC_ALPHA: 770, DST_ALPHA: 772, ONE_MINUS_DST_ALPHA: 773,
        ALWAYS: 519, KEEP: 7680, INVERT: 5386, INCR_WRAP: 34055, DECR_WRAP: 34056, FRONT: 1028, BACK: 1029, NOTEQUAL: 517,
        UNPACK_PREMULTIPLY_ALPHA_WEBGL: 37440, UNPACK_FLIP_Y_WEBGL: 37441,
        getExtension: () => null,
        isContextLost: () => false,
        getError: () => 0,
        getParameter: k => k === 34930 ? 16 : k === 3379 ? 4096 : 'mock-gl',
        createShader: () => ({}), shaderSource() {}, compileShader() {}, getShaderParameter: () => true, deleteShader() {},
        createProgram: () => ({}), attachShader() {}, linkProgram() {}, getProgramParameter: () => true, deleteProgram() {},
        getUniformLocation: (_, n) => ({ name: n }),
        useProgram() {},
        uniform1i() {}, uniform1iv() {}, uniform2f() {}, uniform4f() {}, uniform4fv() {}, uniform1fv() {}, uniformMatrix3fv() {}, uniform3f() {},
        createVertexArray: () => ({}), bindVertexArray() {}, deleteVertexArray() {}, enableVertexAttribArray() {}, vertexAttribPointer() {},
        createBuffer: () => ({}), bindBuffer() {}, bufferData() {}, deleteBuffer() {},
        createTexture: () => ({ id: ++calls.texturesCreated }),
        deleteTexture: () => { calls.texturesDeleted++; },
        bindTexture() {}, activeTexture() {},
        texParameteri: () => { calls.texParams++; },
        texImage2D() {}, pixelStorei() {},
        createFramebuffer: () => ({ id: ++calls.fbsCreated }),
        deleteFramebuffer: () => { calls.fbsDeleted++; },
        bindFramebuffer() {}, framebufferTexture2D() {},
        checkFramebufferStatus: () => 36053,
        createRenderbuffer: () => ({ id: ++calls.rbosCreated }),
        deleteRenderbuffer: () => { calls.rbosDeleted++; },
        bindRenderbuffer() {}, renderbufferStorage() {}, framebufferRenderbuffer() {},
        viewport() {}, disable() {}, enable() {}, blendFunc() {}, colorMask() {}, stencilMask() {}, stencilFunc() {}, stencilOp() {}, stencilOpSeparate() {},
        clearColor() {}, clearStencil() {}, clear() {},
        drawArrays: () => { calls.draws++; },
    };
    const canvas = { width: 200, height: 200, getContext: () => gl, addEventListener() {}, removeEventListener() {} };
    const prevOffscreen = globalThis.OffscreenCanvas;
    globalThis.OffscreenCanvas = class MockOffscreen {
        constructor(w, h) { this.width = w; this.height = h; }
        getContext() { return { measureText: t => ({ width: t.length * 8 }) }; }
    };
    try {
    const s = gpu.begin(canvas, 1, 1, 200, 200, []);
    // Two distinct cached image textures drawn repeatedly without intermediate flush!
    const t1 = gpu.createImageToken(), t2 = gpu.createImageToken();
    const px = new Uint8Array([255, 0, 0, 255]);
    gpu.drawImage(s, t1, px, 1, 1, 0, 0, 1, 1, 0, 0, 10, 10, true);
    gpu.drawImage(s, t2, px, 1, 1, 0, 0, 1, 1, 10, 0, 10, 10, true);
    const drawsBeforeAlternation = calls.draws;
    const paramsBeforeAlternation = calls.texParams;
    for (let i = 0; i < 6; i++) {
        gpu.drawImage(s, t1, new Uint8Array(0), 1, 1, 0, 0, 1, 1, i * 20, 20, 10, 10, true);
        gpu.drawImage(s, t2, new Uint8Array(0), 1, 1, 0, 0, 1, 1, i * 20, 40, 10, 10, true);
    }
    // Same-filter multi-texture alternation produces ZERO intermediate flushes and ZERO extra texParameteri calls!
    assert.equal(calls.draws, drawsBeforeAlternation);
    assert.equal(calls.texParams, paramsBeforeAlternation);

    // Alternating filter on t1 triggers ONE flush + texParameteri only when filter flips.
    gpu.drawImage(s, t1, new Uint8Array(0), 1, 1, 0, 0, 1, 1, 0, 60, 10, 10, false);
    assert.equal(calls.draws, drawsBeforeAlternation + 1);

    // 10 identical sequential save/clipPath/fill/restore allocate ONE pooled target instead of 10 FBOs!
    const pathRect = [0, 0, 0, 0, 0, 0, 0, 1, 10, 0, 0, 0, 0, 0, 1, 10, 10, 0, 0, 0, 0, 1, 0, 10, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0];
    const fbsBeforeLoop = calls.fbsCreated;
    for (let i = 0; i < 10; i++) {
        gpu.executeCommands(s, new Float64Array([
            0, 0,
            13, 2 + pathRect.length, 42, 0, ...pathRect,
            4, 5, 0, 0, 10, 10, 0xff00ff00,
            1, 0,
        ]), []);
    }
    assert.equal(calls.fbsCreated - fbsBeforeLoop, 1);

    // Gradient packet (op 17) executes inside command batch cleanly.
    gpu.executeCommands(s, new Float64Array([17, 12, 0, 0, 20, 20, 0, 0, 20, 0, 0, 0xff0000ff, 1, 0xff00ff00]), []);
    gpu.end(s);
    gpu.disposeCanvas(canvas);
    assert.equal(gpu.getDiagnostics().activeTextures, 0);
    assert.equal(gpu.getDiagnostics().textureBytes, 0);
    assert.equal(calls.fbsCreated, calls.fbsDeleted);
    assert.equal(calls.rbosCreated, calls.rbosDeleted);
    } finally { globalThis.OffscreenCanvas = prevOffscreen; }
});

test('skia-gpu.js caches native SkPath by pathId and deletes cached paths on dispose', async () => {
    const hdrUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/hdr-output.js', import.meta.url).href;
    const triUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-gpu.js', import.meta.url).href;
    const workerUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-worker-client.js', import.meta.url).href;
    const drawingUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url).href;
    const skiaKitUrl = new URL('../../Bridges/Mxui.Wasm.Render.Skia/wwwroot/canvaskit/', import.meta.url).href;
    const raw = await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Skia/wwwroot/skia-gpu.js', import.meta.url), 'utf8');
    const patched = raw
        .replaceAll("'/Mxui.Wasm.Render/hdr-output.js'", JSON.stringify(hdrUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-gpu.js'", JSON.stringify(triUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-worker-client.js'", JSON.stringify(workerUrl))
        .replaceAll("'/Mxui.Wasm.Render/drawing.js'", JSON.stringify(drawingUrl))
        .replace("new URL('./canvaskit/', import.meta.url)", JSON.stringify(skiaKitUrl));
    const skia = await import(`data:text/javascript;base64,${Buffer.from(patched).toString('base64')}`);

    const counters = { pathBuilt: 0, pathsDeleted: 0, draws: 0, gradientsCreated: 0, gradientsDeleted: 0 };
    const prevDoc = globalThis.document;
    const prevOffscreen = globalThis.OffscreenCanvas;
    const prevKitInit = globalThis.CanvasKitInit;

    globalThis.OffscreenCanvas = class MockOffscreen {
        constructor(w, h) { this.width = w; this.height = h; }
        getContext() { return { measureText: t => ({ width: t.length * 8 }) }; }
    };
    const fakeCanvas = {
        width: 100, height: 100,
        getContext: () => ({ getExtension: () => null, getParameter: () => 'mock-skia' }),
        addEventListener() {}, removeEventListener() {},
    };
    const surfaceCanvas = {
        save() { return 1; }, restore() {}, restoreToCount() {}, scale() {}, concat() {}, clear() {},
        getSaveCount: () => 1, getTotalMatrix: () => [1, 0, 0, 1, 0, 0], getDeviceClipBounds: () => [0, 0, 100, 100],
        clipRect() {}, clipPath() {}, drawRect() {}, drawPath() { counters.draws++; },
        saveLayer() { return 1; },
    };
    globalThis.CanvasKitInit = async () => ({
        ColorSpace: { SRGB: 1, DISPLAY_P3: 2 },
        FillType: { Winding: 0, EvenOdd: 1 },
        ClipOp: { Intersect: 0 },
        TileMode: { Clamp: 0 },
        PaintStyle: { Stroke: 1 },
        StrokeCap: { Butt: 0, Round: 1, Square: 2 },
        StrokeJoin: { Miter: 0, Round: 1, Bevel: 2 },
        TRANSPARENT: [0, 0, 0, 0],
        XYWHRect: (x, y, w, h) => [x, y, w, h],
        Color: (r, g, b, a) => [r, g, b, a],
        parseColorString: s => s,
        GetWebGLContext: () => 1,
        MakeWebGLContext: () => ({ delete() {} }),
        deleteContext() {},
        MakeOnScreenGLSurface: () => ({
            getCanvas: () => surfaceCanvas, flush() {}, delete() {},
        }),
        Paint: class { setAntiAlias() {} setColor() {} setAlphaf() {} setShader() {} setStyle() {} setStrokeWidth() {} setStrokeCap() {} setStrokeJoin() {} delete() {} },
        PathBuilder: class {
            setFillType() {} moveTo() {} lineTo() {} cubicTo() {} close() {} delete() {}
            detach() { counters.pathBuilt++; return { delete() { counters.pathsDeleted++; } }; }
        },
        Shader: {
            MakeLinearGradient() { counters.gradientsCreated++; return { delete() { counters.gradientsDeleted++; } }; },
            MakeTwoPointConicalGradient() { counters.gradientsCreated++; return { delete() { counters.gradientsDeleted++; } }; },
        },
    });
    globalThis.document = {
        head: { appendChild(el) { queueMicrotask(() => el.onload?.()); } },
        createElement: () => ({}),
    };

    try {
        await skia.initialize();
        const pathPayload = [0, 0, 0, 0, 0, 0, 0, 1, 10, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0];
        for (let frame = 0; frame < 4; frame++) {
            const s = skia.begin(fakeCanvas, 1, 1, 100, 100, []);
            skia.executeCommands(s, new Float64Array([
                14, 6 + pathPayload.length, 77, 0xff0000ff, 0, 0, 0, 0, ...pathPayload,
                19, 15 + pathPayload.length, 77, 0, 0, 0, 10, 10, 0, 0, 10, 0, 2, 0, 0xff0000ff, 1, 0xff00ff00, ...pathPayload,
                15, 1, 0.5,
                16, 1, 0.5,
            ]), []);
            skia.end(s);
        }
        // Path id=77 built once across 8 draws in 4 frames!
        assert.equal(counters.pathBuilt, 1);
        assert.equal(counters.draws, 8);
        assert.equal(counters.gradientsCreated, 4);
        assert.equal(counters.gradientsDeleted, 4);

        skia.disposeCanvas(fakeCanvas);
        assert.equal(counters.pathsDeleted, 1);
    } finally {
        globalThis.document = prevDoc;
        globalThis.OffscreenCanvas = prevOffscreen;
        globalThis.CanvasKitInit = prevKitInit;
    }
});

test('drawing.js executes op 21 clipRoundedRectangle with Path2D.roundRect and bezier fallback', async () => {
    const drawing = await import('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js');
    const createdPaths = [];
    const { canvas, counts, cleanup } = makeCanvas2DFixture();
    const OrigPath = globalThis.Path2D;
    globalThis.Path2D = class TrackingPath extends OrigPath {
        constructor() { super(); createdPaths.push(this); }
        roundRect(...a) { this.ops.push(['roundRect', ...a]); }
    };
    try {
        const s = drawing.begin(canvas, 1, 1, 400, 200, []);
        const clipsBefore = counts.clipCalls;
        drawing.executeCommands(s, new Float64Array([
            0, 0,
            21, 5, 10, 20, 80, 40, 12,
            4, 5, 10, 20, 80, 40, 0xff112233,
            1, 0,
        ]), []);
        assert.equal(counts.clipCalls - clipsBefore, 1);
        const rrPath = createdPaths.find(p => p.ops.some(op => op[0] === 'roundRect'));
        assert.ok(rrPath, 'expected Path2D.roundRect call for op 21');
        assert.deepEqual(rrPath.ops.find(op => op[0] === 'roundRect'), ['roundRect', 10, 20, 80, 40, 12]);
        drawing.end(s);
    } finally { cleanup(); }
});

test('gpu2d.js op 21 clipRoundedRectangle batches SDF rounded clips with zero FBOs and falls back on non-nested overlap', async () => {
    const hdrUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/hdr-output.js', import.meta.url).href;
    const triUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-gpu.js', import.meta.url).href;
    const workerUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-worker-client.js', import.meta.url).href;
    const drawingUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url).href;
    const geomUrl = new URL('../../Bridges/Mxui.Wasm.Render.WebGL2/wwwroot/gpu2d-geometry.js', import.meta.url).href;
    const raw = await readFile(new URL('../../Bridges/Mxui.Wasm.Render.WebGL2/wwwroot/gpu2d.js', import.meta.url), 'utf8');
    const patched = raw
        .replaceAll("'/Mxui.Wasm.Render/hdr-output.js'", JSON.stringify(hdrUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-gpu.js'", JSON.stringify(triUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-worker-client.js'", JSON.stringify(workerUrl))
        .replaceAll("'/Mxui.Wasm.Render/drawing.js'", JSON.stringify(drawingUrl))
        .replaceAll("'./gpu2d-geometry.js'", JSON.stringify(geomUrl));
    const gpu = await import(`data:text/javascript;base64,${Buffer.from(patched).toString('base64')}`);

    const calls = { fbsCreated: 0, draws: 0 };
    const gl = {
        NO_ERROR: 0, FRAMEBUFFER_COMPLETE: 36053, MAX_TEXTURE_SIZE: 3379, MAX_TEXTURE_IMAGE_UNITS: 34930,
        RENDERER: 7937, VERTEX_SHADER: 35633, FRAGMENT_SHADER: 35632, COMPILE_STATUS: 35713, LINK_STATUS: 35714,
        ARRAY_BUFFER: 34962, STREAM_DRAW: 35040, FLOAT: 5126, TRIANGLES: 4, STATIC_DRAW: 35044,
        TEXTURE_2D: 3553, TEXTURE0: 33984, TEXTURE_MIN_FILTER: 10241, TEXTURE_MAG_FILTER: 10240,
        TEXTURE_WRAP_S: 10242, TEXTURE_WRAP_T: 10243, LINEAR: 9729, NEAREST: 9728, CLAMP_TO_EDGE: 33071,
        RGBA: 6408, RGBA16F: 34842, UNSIGNED_BYTE: 5121, HALF_FLOAT: 5131,
        FRAMEBUFFER: 36160, COLOR_ATTACHMENT0: 36064, RENDERBUFFER: 36161, STENCIL_INDEX8: 36168, STENCIL_ATTACHMENT: 36128,
        SCISSOR_TEST: 3089, STENCIL_TEST: 2960, DEPTH_TEST: 2929, CULL_FACE: 2884, BLEND: 3042,
        COLOR_BUFFER_BIT: 16384, STENCIL_BUFFER_BIT: 1024,
        ONE: 1, ZERO: 0, ONE_MINUS_SRC_ALPHA: 771, SRC_ALPHA: 770, DST_ALPHA: 772, ONE_MINUS_DST_ALPHA: 773,
        ALWAYS: 519, KEEP: 7680, INVERT: 5386, INCR_WRAP: 34055, DECR_WRAP: 34056, FRONT: 1028, BACK: 1029, NOTEQUAL: 517,
        UNPACK_PREMULTIPLY_ALPHA_WEBGL: 37440, UNPACK_FLIP_Y_WEBGL: 37441,
        getExtension: () => null, isContextLost: () => false, getError: () => 0,
        getParameter: k => k === 34930 ? 16 : k === 3379 ? 4096 : 'mock-gl',
        createShader: () => ({}), shaderSource() {}, compileShader() {}, getShaderParameter: () => true, deleteShader() {},
        createProgram: () => ({}), attachShader() {}, linkProgram() {}, getProgramParameter: () => true, deleteProgram() {},
        getUniformLocation: (_, n) => ({ name: n }), useProgram() {},
        uniform1i() {}, uniform1iv() {}, uniform2f() {}, uniform4f() {}, uniform4fv() {}, uniform1fv() {}, uniformMatrix3fv() {}, uniform3f() {},
        createVertexArray: () => ({}), bindVertexArray() {}, deleteVertexArray() {}, enableVertexAttribArray() {}, vertexAttribPointer() {},
        createBuffer: () => ({}), bindBuffer() {}, bufferData() {}, deleteBuffer() {},
        createTexture: () => ({}), deleteTexture() {}, bindTexture() {}, activeTexture() {}, texParameteri() {}, texImage2D() {}, pixelStorei() {},
        createFramebuffer: () => ({ id: ++calls.fbsCreated }), deleteFramebuffer() {}, bindFramebuffer() {}, framebufferTexture2D() {},
        checkFramebufferStatus: () => 36053,
        createRenderbuffer: () => ({}), deleteRenderbuffer() {}, bindRenderbuffer() {}, renderbufferStorage() {}, framebufferRenderbuffer() {},
        viewport() {}, disable() {}, enable() {}, blendFunc() {}, colorMask() {}, stencilMask() {}, stencilFunc() {}, stencilOp() {}, stencilOpSeparate() {},
        clearColor() {}, clearStencil() {}, clear() {},
        drawArrays: () => { calls.draws++; },
    };
    const canvas = { width: 400, height: 400, getContext: () => gl, addEventListener() {}, removeEventListener() {} };
    const prevOffscreen = globalThis.OffscreenCanvas;
    globalThis.OffscreenCanvas = class MockOffscreen {
        constructor(w, h) { this.width = w; this.height = h; }
        getContext() { return { measureText: t => ({ width: t.length * 8 }) }; }
    };
    try {
        const s = gpu.begin(canvas, 1, 1, 400, 400, []);
        // 10 rounded-clipped cards + nested inner rect clip + nested contained rounded clip -> 0 FBOs and 1 batched draw call on end(s)!
        const cmds = [];
        for (let i = 0; i < 10; i++) {
            const x = (i % 2) * 180 + 10, y = Math.floor(i / 2) * 70 + 10;
            cmds.push(
                0, 0,
                21, 5, x, y, 160, 60, 8,
                3, 4, x + 4, y + 4, 152, 52,
                0, 0,
                21, 5, x + 24, y + 10, 100, 36, 4,
                4, 5, x + 24, y + 10, 100, 36, 0xff224466,
                1, 0,
                1, 0
            );
        }
        gpu.executeCommands(s, new Float64Array(cmds), []);
        assert.equal(calls.fbsCreated, 0);
        assert.equal(calls.draws, 0);
        gpu.end(s);
        assert.equal(calls.draws, 1);

        // Overlapping / non-contained nested rounded clips fall back to FBO cleanly instead of losing the intersection.
        const s2 = gpu.begin(canvas, 1, 1, 400, 400, []);
        const fbsBeforeFallback = calls.fbsCreated;
        gpu.executeCommands(s2, new Float64Array([
            0, 0,
            21, 5, 0, 0, 100, 100, 20,
            21, 5, 40, 40, 100, 100, 20,
            4, 5, 0, 0, 140, 140, 0xffffffff,
            1, 0,
        ]), []);
        assert.ok(calls.fbsCreated > fbsBeforeFallback, 'expected FBO fallback for diagonally overlapping rounded clips');
        gpu.end(s2);
        gpu.disposeCanvas(canvas);
    } finally { globalThis.OffscreenCanvas = prevOffscreen; }
});

test('skia-gpu.js executes op 21 clipRoundedRectangle via clipRRect or rect fast path', async () => {
    const hdrUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/hdr-output.js', import.meta.url).href;
    const triUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-gpu.js', import.meta.url).href;
    const workerUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-worker-client.js', import.meta.url).href;
    const drawingUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url).href;
    const skiaKitUrl = new URL('../../Bridges/Mxui.Wasm.Render.Skia/wwwroot/canvaskit/', import.meta.url).href;
    const raw = await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Skia/wwwroot/skia-gpu.js', import.meta.url), 'utf8');
    const patched = raw
        .replaceAll("'/Mxui.Wasm.Render/hdr-output.js'", JSON.stringify(hdrUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-gpu.js'", JSON.stringify(triUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-worker-client.js'", JSON.stringify(workerUrl))
        .replaceAll("'/Mxui.Wasm.Render/drawing.js'", JSON.stringify(drawingUrl))
        .replace("new URL('./canvaskit/', import.meta.url)", JSON.stringify(skiaKitUrl))
        + '\n// step-a-op21';
    const skia = await import(`data:text/javascript;base64,${Buffer.from(patched).toString('base64')}`);

    const rrectCalls = [];
    const rectClipCalls = [];
    const prevDoc = globalThis.document;
    const prevOffscreen = globalThis.OffscreenCanvas;
    const prevKitInit = globalThis.CanvasKitInit;
    globalThis.OffscreenCanvas = class MockOffscreen {
        constructor(w, h) { this.width = w; this.height = h; }
        getContext() { return { measureText: t => ({ width: t.length * 8 }) }; }
    };
    const fakeCanvas = { width: 100, height: 100, getContext: () => ({ getExtension: () => null, getParameter: () => 'mock-skia' }), addEventListener() {}, removeEventListener() {} };
    const surfaceCanvas = {
        save() { return 1; }, restore() {}, restoreToCount() {}, scale() {}, concat() {}, clear() {},
        getSaveCount: () => 1, getTotalMatrix: () => [1, 0, 0, 1, 0, 0], getDeviceClipBounds: () => [0, 0, 100, 100],
        clipRect(area) { rectClipCalls.push(area); },
        clipRRect(rrect) { rrectCalls.push(rrect); },
        clipPath() {}, drawRect() {}, drawPath() {}, saveLayer() { return 1; },
    };
    globalThis.CanvasKitInit = async () => ({
        ColorSpace: { SRGB: 1, DISPLAY_P3: 2 }, FillType: { Winding: 0, EvenOdd: 1 }, ClipOp: { Intersect: 0 },
        TileMode: { Clamp: 0 }, PaintStyle: { Stroke: 1 }, StrokeCap: { Butt: 0, Round: 1, Square: 2 }, StrokeJoin: { Miter: 0, Round: 1, Bevel: 2 },
        TRANSPARENT: [0, 0, 0, 0], XYWHRect: (x, y, w, h) => [x, y, w, h], RRectXY: (rect, rx, ry) => [...rect, rx, ry],
        Color: (r, g, b, a) => [r, g, b, a], parseColorString: s => s,
        GetWebGLContext: () => 1, MakeWebGLContext: () => ({ delete() {} }), deleteContext() {},
        MakeOnScreenGLSurface: () => ({ getCanvas: () => surfaceCanvas, flush() {}, delete() {} }),
        Paint: class { setAntiAlias() {} setColor() {} setAlphaf() {} setShader() {} setStyle() {} setStrokeWidth() {} setStrokeCap() {} setStrokeJoin() {} delete() {} },
        PathBuilder: class { setFillType() {} moveTo() {} lineTo() {} cubicTo() {} close() {} delete() {} detach() { return { delete() {} }; } },
        Shader: { MakeLinearGradient() { return { delete() {} }; }, MakeTwoPointConicalGradient() { return { delete() {} }; } },
    });
    globalThis.document = { head: { appendChild(el) { queueMicrotask(() => el.onload?.()); } }, createElement: () => ({}) };
    try {
        await skia.initialize();
        const s = skia.begin(fakeCanvas, 1, 1, 100, 100, []);
        skia.executeCommands(s, new Float64Array([
            0, 0,
            21, 5, 4, 8, 50, 30, 10,
            21, 5, 0, 0, 20, 20, 0,
            1, 0,
        ]), []);
        skia.end(s);
        assert.deepEqual(rrectCalls, [[4, 8, 50, 30, 10, 10]]);
        assert.equal(rectClipCalls.length, 1);
        skia.disposeCanvas(fakeCanvas);
    } finally {
        globalThis.document = prevDoc;
        globalThis.OffscreenCanvas = prevOffscreen;
        globalThis.CanvasKitInit = prevKitInit;
    }
});

test('gpu2d.js, drawing.js, and skia-gpu.js support op 22 batched cached layer replay', async () => {
    const hdrUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/hdr-output.js', import.meta.url).href;
    const triUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-gpu.js', import.meta.url).href;
    const workerUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/triangle-worker-client.js', import.meta.url).href;
    const drawingUrl = new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url).href;
    const geomUrl = new URL('../../Bridges/Mxui.Wasm.Render.WebGL2/wwwroot/gpu2d-geometry.js', import.meta.url).href;
    const gpuRaw = await readFile(new URL('../../Bridges/Mxui.Wasm.Render.WebGL2/wwwroot/gpu2d.js', import.meta.url), 'utf8');
    const gpuPatched = gpuRaw
        .replaceAll("'/Mxui.Wasm.Render/hdr-output.js'", JSON.stringify(hdrUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-gpu.js'", JSON.stringify(triUrl))
        .replaceAll("'/Mxui.Wasm.Render/triangle-worker-client.js'", JSON.stringify(workerUrl))
        .replaceAll("'/Mxui.Wasm.Render/drawing.js'", JSON.stringify(drawingUrl))
        .replaceAll("'./gpu2d-geometry.js'", JSON.stringify(geomUrl)) + '\n// step-b-op22';
    const gpu = await import(`data:text/javascript;base64,${Buffer.from(gpuPatched).toString('base64')}`);

    let gpuDraws = 0;
    const gl = {
        NO_ERROR: 0, FRAMEBUFFER_COMPLETE: 36053, MAX_TEXTURE_SIZE: 3379, MAX_TEXTURE_IMAGE_UNITS: 34930,
        RENDERER: 7937, VERTEX_SHADER: 35633, FRAGMENT_SHADER: 35632, COMPILE_STATUS: 35713, LINK_STATUS: 35714,
        ARRAY_BUFFER: 34962, STREAM_DRAW: 35040, FLOAT: 5126, TRIANGLES: 4, STATIC_DRAW: 35044,
        TEXTURE_2D: 3553, TEXTURE0: 33984, TEXTURE_MIN_FILTER: 10241, TEXTURE_MAG_FILTER: 10240,
        TEXTURE_WRAP_S: 10242, TEXTURE_WRAP_T: 10243, LINEAR: 9729, NEAREST: 9728, CLAMP_TO_EDGE: 33071,
        RGBA: 6408, RGBA16F: 34842, UNSIGNED_BYTE: 5121, HALF_FLOAT: 5131,
        FRAMEBUFFER: 36160, COLOR_ATTACHMENT0: 36064, RENDERBUFFER: 36161, STENCIL_INDEX8: 36168, STENCIL_ATTACHMENT: 36128,
        SCISSOR_TEST: 3089, STENCIL_TEST: 2960, DEPTH_TEST: 2929, CULL_FACE: 2884, BLEND: 3042,
        COLOR_BUFFER_BIT: 16384, STENCIL_BUFFER_BIT: 1024,
        ONE: 1, ZERO: 0, ONE_MINUS_SRC_ALPHA: 771, SRC_ALPHA: 770, DST_ALPHA: 772, ONE_MINUS_DST_ALPHA: 773,
        ALWAYS: 519, KEEP: 7680, INVERT: 5386, INCR_WRAP: 34055, DECR_WRAP: 34056, FRONT: 1028, BACK: 1029, NOTEQUAL: 517,
        UNPACK_PREMULTIPLY_ALPHA_WEBGL: 37440, UNPACK_FLIP_Y_WEBGL: 37441,
        getExtension: () => null, isContextLost: () => false, getError: () => 0,
        getParameter: k => k === 34930 ? 16 : k === 3379 ? 4096 : 'mock-gl',
        createShader: () => ({}), shaderSource() {}, compileShader() {}, getShaderParameter: () => true, deleteShader() {},
        createProgram: () => ({}), attachShader() {}, linkProgram() {}, getProgramParameter: () => true, deleteProgram() {},
        getUniformLocation: (_, n) => ({ name: n }), useProgram() {},
        uniform1i() {}, uniform1iv() {}, uniform2f() {}, uniform4f() {}, uniform4fv() {}, uniform1fv() {}, uniformMatrix3fv() {}, uniform3f() {},
        createVertexArray: () => ({}), bindVertexArray() {}, deleteVertexArray() {}, enableVertexAttribArray() {}, vertexAttribPointer() {},
        createBuffer: () => ({}), bindBuffer() {}, bufferData() {}, deleteBuffer() {},
        createTexture: () => ({}), deleteTexture() {}, bindTexture() {}, activeTexture() {}, texParameteri() {}, texImage2D() {}, pixelStorei() {},
        createFramebuffer: () => ({}), deleteFramebuffer() {}, bindFramebuffer() {}, framebufferTexture2D() {},
        checkFramebufferStatus: () => 36053,
        createRenderbuffer: () => ({}), deleteRenderbuffer() {}, bindRenderbuffer() {}, renderbufferStorage() {}, framebufferRenderbuffer() {},
        viewport() {}, disable() {}, enable() {}, blendFunc() {}, colorMask() {}, stencilMask() {}, stencilFunc() {}, stencilOp() {}, stencilOpSeparate() {},
        clearColor() {}, clearStencil() {}, clear() {},
        drawArrays: () => { gpuDraws++; },
    };
    const canvas = { width: 200, height: 200, getContext: () => gl, addEventListener() {}, removeEventListener() {} };
    const prevOffscreen = globalThis.OffscreenCanvas;
    globalThis.OffscreenCanvas = class MockOffscreen {
        constructor(w, h) { this.width = w; this.height = h; }
        getContext() { return { measureText: t => ({ width: t.length * 8 }) }; }
    };
    try {
        const s1 = gpu.begin(canvas, 1, 1, 200, 200, []);
        gpu.pushCachedLayer(s1, 101, 1, 0, 0, 0, 50, 40, 1024 * 1024);
        gpu.fillRectangle(s1, 0, 0, 50, 40, '#ff0000ff');
        gpu.popCachedLayer(s1, true);
        gpu.pushCachedLayer(s1, 102, 1, 0, 60, 0, 50, 40, 1024 * 1024);
        gpu.fillRectangle(s1, 60, 0, 50, 40, '#00ff00ff');
        gpu.popCachedLayer(s1, true);
        gpu.end(s1);

        // Next frame: replaying both cached layers via op 22 batches into ONE draw call!
        const drawsBeforeReplay = gpuDraws;
        const s2 = gpu.begin(canvas, 1, 1, 200, 200, []);
        gpu.executeCommands(s2, new Float64Array([22, 1, 101, 22, 1, 102]), []);
        assert.equal(gpuDraws, drawsBeforeReplay);
        gpu.end(s2);
        assert.equal(gpuDraws, drawsBeforeReplay + 1);
        gpu.disposeCanvas(canvas);
    } finally { globalThis.OffscreenCanvas = prevOffscreen; }

    // Canvas2D drawing.js op 22
    const drawing = await import('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js');
    const c2d = makeCanvas2DFixture();
    let drawnImages = 0;
    const ctx2d = c2d.canvas.getContext();
    ctx2d.drawImage = () => { drawnImages++; };
    try {
        const ds1 = drawing.begin(c2d.canvas, 1, 1, 400, 200, []);
        drawing.pushCachedLayer(ds1, 201, 1, 0, 0, 0, 40, 20, 1024 * 1024);
        drawing.fillRectangle(ds1, 0, 0, 40, 20, '#ff0000ff');
        drawing.popCachedLayer(ds1, true);
        drawing.end(ds1);
        const beforeC2d = drawnImages;
        const ds2 = drawing.begin(c2d.canvas, 1, 1, 400, 200, []);
        drawing.executeCommands(ds2, new Float64Array([22, 1, 201]), []);
        drawing.end(ds2);
        assert.equal(drawnImages - beforeC2d, 1);
    } finally { c2d.cleanup(); }
});

test('drawing.js supports op 10/11 native rounded rectangles and zero-save state-cached drawTextLayout', async () => {
    const drawing = await import('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js');
    const c2d = makeCanvas2DFixture();
    const ctx = c2d.canvas.getContext();
    let saveCalls = 0, restoreCalls = 0, fontSets = 0, fillTextCalls = 0, fillPathCalls = 0, strokePathCalls = 0;
    const origSave = ctx.save.bind(ctx);
    const origRestore = ctx.restore.bind(ctx);
    ctx.save = () => { saveCalls++; origSave(); };
    ctx.restore = () => { restoreCalls++; origRestore(); };
    ctx.fill = () => { fillPathCalls++; };
    ctx.stroke = () => { strokePathCalls++; };
    ctx.fillText = () => { fillTextCalls++; };
    let currentFont = '';
    Object.defineProperty(ctx, 'font', {
        get() { return currentFont; },
        set(v) { fontSets++; currentFont = v; },
        configurable: true,
    });
    try {
        const s = drawing.begin(c2d.canvas, 1, 1, 400, 200, []);
        const savesAfterBegin = saveCalls;
        const restoresAfterBegin = restoreCalls;
        // op 10: fillRoundedRectangle, op 11: strokeRoundedRectangle
        drawing.executeCommands(s, new Float64Array([
            10, 6, 10, 20, 100, 40, 8, 0xFF1677FF,
            11, 7, 10, 20, 100, 40, 8, 1.5, 0xFFD9D9D9,
        ]), []);
        assert.equal(fillPathCalls, 1);
        assert.equal(strokePathCalls, 1);

        // Two consecutive unclipped scale=1 text layouts with same font:
        // should NOT call ctx.save()/ctx.restore() and should set ctx.font only ONCE!
        const layout = {
            disposed: false,
            font: '400 14px sans-serif',
            rasterFont: '400 14px sans-serif',
            fontScale: 1,
            fontStretch: 'normal',
            letterSpacing: 0,
            language: 'zh-CN',
            width: 80,
            height: 20,
            ascent: 12,
            overflow: false,
            lines: [{ text: 'Hello', left: 0, width: 40, baseline: 14, direction: 'ltr', kerning: 'normal', inkLeft: 0, inkRight: 40, inkAscent: 12, inkDescent: 3 }],
        };
        const fontSetsBefore = fontSets;
        drawing.executeCommands(s, new Float64Array([
            9, 4, 0, 10, 20, 0xFF000000,
            9, 4, 0, 10, 44, 0xFF000000,
        ]), [layout]);
        assert.equal(fillTextCalls, 2);
        assert.equal(saveCalls, savesAfterBegin);
        assert.equal(restoreCalls, restoresAfterBegin);
        assert.equal(fontSets - fontSetsBefore, 1);
        drawing.end(s);
    } finally { c2d.cleanup(); }
});

test('drawing.js caches roundedRect Path2D, skips save/clip on in-bounds drawImage, and promotes warm cross-frame TextLayout sprites', async () => {
    const drawing = await import('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js');
    const c2d = makeCanvas2DFixture();
    const ctx = c2d.canvas.getContext();
    let saveCalls = 0, fillTextCalls = 0, drawImageCalls = 0;
    const origSave = ctx.save.bind(ctx);
    ctx.save = () => { saveCalls++; origSave(); };
    ctx.fillText = () => { fillTextCalls++; };
    ctx.drawImage = () => { drawImageCalls++; };
    try {
        const s1 = drawing.begin(c2d.canvas, 1, 1, 400, 200, []);
        const pathsBeforeRect = c2d.counts.path2dCreated;
        drawing.executeCommands(s1, new Float64Array([
            10, 6, 0, 0, 120, 32, 6, 0xFF1677FF,
            11, 7, 0, 0, 120, 32, 6, 1, 0xFFD9D9D9,
            10, 6, 0, 0, 120, 32, 6, 0xFF1677FF,
        ]), []);
        // Rounded rect (0,0,120,32,6) builds only 1 Path2D across all 3 fill/stroke commands.
        assert.equal(c2d.counts.path2dCreated - pathsBeforeRect, 1);

        // In-bounds drawImage uses 9-arg native Canvas2D blit without save/Path2D clip.
        const savesBeforeImg = saveCalls;
        const pathsBeforeImg = c2d.counts.path2dCreated;
        const token = drawing.createImageToken();
        drawing.drawImage(s1, token, new Uint8Array([255, 0, 0, 255]), 1, 1, 0, 0, 1, 1, 10, 10, 24, 24, true);
        assert.equal(saveCalls, savesBeforeImg);
        assert.equal(c2d.counts.path2dCreated, pathsBeforeImg);
        assert.equal(drawImageCalls, 1);

        // TextLayout frame 1 draws via fillText without allocating a text sprite OffscreenCanvas.
        const offscreensBeforeText = c2d.counts.offscreenCreated;
        const layout = {
            disposed: false,
            font: '400 14px sans-serif',
            rasterFont: '400 14px sans-serif',
            fontScale: 1,
            fontStretch: 'normal',
            letterSpacing: 0,
            language: 'en',
            width: 64,
            height: 20,
            ascent: 12,
            overflow: false,
            lines: [{ text: 'Button', left: 0, width: 42, baseline: 14, direction: 'ltr', kerning: 'normal', inkLeft: 0, inkRight: 42, inkAscent: 12, inkDescent: 3 }],
        };
        drawing.drawTextLayout(s1, layout, 20, 30, '#000000ff');
        assert.equal(fillTextCalls, 1);
        assert.equal(c2d.counts.offscreenCreated, offscreensBeforeText);
        drawing.end(s1);

        // Frame 2 promotes layout to a cached OffscreenCanvas sprite; frame 3 reuses that same sprite.
        const s2 = drawing.begin(c2d.canvas, 1, 1, 400, 200, []);
        drawing.drawTextLayout(s2, layout, 20, 30, '#000000ff');
        assert.equal(fillTextCalls, 1);
        assert.equal(c2d.counts.offscreenCreated, offscreensBeforeText + 1);
        assert.equal(drawImageCalls, 2);
        drawing.end(s2);

        const s3 = drawing.begin(c2d.canvas, 1, 1, 400, 200, []);
        drawing.drawTextLayout(s3, layout, 20, 50, '#000000ff');
        assert.equal(fillTextCalls, 1);
        assert.equal(c2d.counts.offscreenCreated, offscreensBeforeText + 1);
        assert.equal(drawImageCalls, 3);
        const cachedCanvas = layout._sprite?.canvas;
        drawing.disposeTextLayout(layout);
        assert.equal(cachedCanvas.width, 0);
        assert.equal(cachedCanvas.height, 0);
        drawing.end(s3);
    } finally { c2d.cleanup(); }
});
