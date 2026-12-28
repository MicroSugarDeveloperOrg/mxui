import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);
const bytesOf = values => new Uint8Array(values.buffer, values.byteOffset, values.byteLength);

test('drawing packets keep Float64 precision at four-byte-aligned Wasm offsets', () => {
    const values = new Float64Array([1.5, -2.75, 0x80402010]);
    const raw = new Uint8Array(new ArrayBuffer(4 + values.byteLength), 4);
    raw.set(bytesOf(values));
    const session = {};
    const copy = api.readDoublePacket(session, { byteLength: raw.byteLength, copyTo: target => {
        assert.ok(target instanceof Uint8Array);
        target.set(raw);
    } });
    assert.deepEqual(copy, values);
    assert.equal(api.readDoublePacket(session, raw).buffer, copy.buffer);
    assert.equal(api.readDoublePacket(session, bytesOf(values)).buffer, values.buffer);
    raw.fill(0);
    assert.deepEqual(copy, values);
});

test('numeric metrics match legacy geometry for Unicode, RTL, wrapping and ellipsis', () => {
    const {canvas}=fixture(), session=api.begin(canvas,1,1,200,100,[]);
    const before=api.getDiagnostics();
    for (const [text,wrap,align,trim,direction] of [['',0,0,0,0],['中文🙂',0,0,0,1],
        ['שלום abc',0,0,0,2],['مرحبا abc',0,2,1,2],['one two three four',1,1,1,1]]) {
        const args=[text,'sans-serif',14,false,false,55,28,wrap,align,trim,direction,2,14,null];
        const legacy=api.createTextLayout(session,...args), output=new Float64Array(64);
        const numeric=api.createTextLayout(session,...args,null,{byteLength:output.byteLength,copyFrom(data){bytesOf(output).set(data);}});
        const expected=JSON.parse(legacy.metricsJson);
        assert.equal(numeric.metricsJson,null);
        // Lines carry two more values, and the packet another version, once a line ends in white space.
        const extended=expected.lines.some(l=>l.trailing>0);
        assert.deepEqual([...output.slice(0,5+(extended?10:8)*expected.lines.length)],
            [extended?2:1,expected.width,expected.height,Number(expected.overflow),expected.lines.length,
             ...expected.lines.flatMap(l=>[l.start,l.length,l.left,l.top,l.width,l.height,l.baseline,Number(l.trimmed),
                 ...(extended?[l.trailing,Number(l.direction==='rtl')]:[])])]);
        output.fill(999);
        assert.equal(numeric.width,expected.width);
        api.disposeTextLayout(legacy);api.disposeTextLayout(numeric);
    }
    assert.equal(api.getDiagnostics().activeTextLayouts,before.activeTextLayouts);
    api.end(session);
});

test('long numeric metrics fetch all lines without reshaping or retaining the Wasm memory', () => {
    const {canvas}=fixture(), session=api.begin(canvas,1,1,200,200,[]);
    let measurements=0; const measure=session.ctx.measureText;
    session.ctx.measureText=text=>{measurements++;return measure(text);};
    const inline=new Float64Array(37);
    const layout=api.createTextLayout(session,'a\nb\nc\nd\ne\nf','sans-serif',14,false,false,100,Infinity,0,0,0,0,0,14,null,null,inline);
    assert.equal(inline[4],6);
    const count=measurements, complete=new Float64Array(5+6*8);
    const unaligned = new Uint8Array(new ArrayBuffer(4 + complete.byteLength), 4);
    api.writeTextLayoutMetrics(layout,{byteLength:complete.byteLength,set(data){
        assert.equal(data.constructor,Uint8Array);unaligned.set(data);
    }});
    bytesOf(complete).set(unaligned);
    assert.equal(measurements,count,'Fetching remaining metrics must reuse the layout.');
    assert.equal(complete[5+5*8],10); assert.equal(complete[5+5*8+3],70);
    assert.equal(complete[5+5*8+6],78);
    api.disposeTextLayout(layout);
    assert.throws(()=>api.writeTextLayoutMetrics(layout,complete),/disposed/);
    api.end(session);
});

test('failed metrics transport rolls back canvas state and never publishes a layout lease', () => {
    const {canvas,calls}=fixture(), session=api.begin(canvas,1,1,200,100,[]);
    const before=api.getDiagnostics();
    assert.throws(()=>api.createTextLayout(session,'label',null,14,false,false,100,20,0,0,0,0,0,0,null,null,
        {byteLength:37*8,copyFrom(){throw new Error('transport rejected');}}),/transport rejected/);
    assert.deepEqual(api.getDiagnostics(),before);
    assert.equal(calls.at(-1)[0],'restore');
    api.end(session);
});

test('private snapshot canvases return straight RGBA bytes and release backing pixels', () => {
    const previous = globalThis.OffscreenCanvas;
    globalThis.OffscreenCanvas = class {
        constructor(width,height) { this.width=width; this.height=height; }
        getContext(kind) { assert.equal(kind,'2d'); return { getImageData: () => ({ data: new Uint8ClampedArray([20,30,40,128]) }) }; }
    };
    try {
        const canvas=api.createSnapshotCanvas(1,1), output=new Uint8Array(4);
        api.readSnapshotPixels(canvas, { copyFrom: pixels => { assert.equal(pixels.constructor, Uint8Array); output.set(pixels); } });
        assert.deepEqual([...output], [20,30,40,128]);
        api.readSnapshotPixels(canvas, { length: 4, set: pixels => { assert.equal(pixels.constructor, Uint8Array); output.set(pixels); } });
        api.releaseSnapshotCanvas(canvas); assert.equal(canvas.width,0); assert.equal(canvas.height,0);
        assert.throws(() => api.createSnapshotCanvas(0,1));
    } finally { globalThis.OffscreenCanvas=previous; }
});

test('shared shaping does not acquire software layout ownership', () => {
    const { canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 200, 100, []);
    const before = api.getDiagnostics();
    const layout = api.createMeasuredTextLayout(session, 'مرحبا\n中文', 'sans-serif', 14, false, false,
        100, 60, 0, 0, 0, 0, 0, 0, null);
    assert.deepEqual(api.getDiagnostics(), before);
    api.disposeTextLayout(layout); api.disposeTextLayout(layout);
    assert.deepEqual(api.getDiagnostics(), before);
    api.end(session);
});

test('primitive packets preserve state, path, color and barrier ordering with one interop batch', () => {
    const { canvas, calls } = fixture();
    const session = api.begin(canvas, 1, 1, 100, 50, []);
    const before = api.getDiagnostics();
    const rgba = 0x80402010; // RGBA #10204080, packed least-significant channel first.
    const packet = new Float64Array([
        0, 0, 2, 6, 1, 0, 0, 1, 4, 5, 3, 4, 0, 0, 40, 20,
        4, 5, 1, 2, 3, 4, rgba,
        8, 19, rgba, 0, 1, 0, 0, 0, 1, 2, 0, 0, 0, 0, 1, 3, 4, 0, 0, 0, 0,
        1, 0
    ]);
    api.executeCommands(session, { byteLength: packet.byteLength, copyTo: target => target.set(bytesOf(packet)) });
    assert.equal(session.ctx.fillStyle, '#10204080');
    assert.equal(session.ctx.strokeStyle, '#10204080');
    assert.equal(session.depth, 0);
    assert.ok(calls.some(call => call[0] === 'transform' && call[5] === 4 && call[6] === 5));
    assert.ok(calls.some(call => call[0] === 'fillRect' && call.slice(1).join(',') === '1,2,3,4'));
    assert.equal(api.getDiagnostics().totalCommandBatches - before.totalCommandBatches, 1);
    assert.equal(api.getDiagnostics().totalBatchedCommands - before.totalBatchedCommands, 6);
    api.drawText(session, 'barrier', 1, 2, '#000000ff', 'sans-serif', 12, false, false);
    api.end(session);
    assert.equal(api.getDiagnostics().activeSessions, 0);
});

test('malformed primitive packets fail without replaying state during session cleanup', () => {
    for (const packet of [[4, 5, 1], [0, 1, 1], [7, 2, 0, 1], [99, 0]]) {
        const { canvas } = fixture(); const session = api.begin(canvas, 1, 1, 100, 50, []);
        assert.throws(() => api.executeCommands(session, new Float64Array(packet)));
        api.end(session); assert.equal(api.getDiagnostics().activeSessions, 0);
    }
});

test('text layouts share a primitive packet and preserve geometry, Unicode and resource order', () => {
    const { canvas, calls } = fixture();
    const before = api.getDiagnostics();
    const session = api.begin(canvas, 1, 1, 200, 100, []);
    const layout = api.createTextLayout(session, '中文🙂', 'sans-serif', 12, false, false,
        80, 20, 0, 0, 0, 1, 0, 0, null);
    const packet = new Float64Array([
        0, 0, 3, 4, 0, 0, 100, 50,
        4, 5, 1, 2, 3, 4, 0xff0000ff,
        9, 4, 0, 5, 6, 0xff00ff00,
        4, 5, 7, 8, 9, 10, 0xffff0000,
        9, 4, 0, 11, 12, 0xffffffff, 1, 0
    ]);
    api.executeCommandsWithText(session, { byteLength: packet.byteLength, copyTo: target => target.set(bytesOf(packet)) }, [layout]);
    assert.deepEqual(calls.filter(call => call[0] === 'fillRect' || call[0] === 'fillText'), [
        ['fillRect', 1, 2, 3, 4], ['fillText', '中文🙂', 10, 12 + layout.lines[0].baseline * 2],
        ['fillRect', 7, 8, 9, 10], ['fillText', '中文🙂', 22, 24 + layout.lines[0].baseline * 2]
    ]);
    assert.ok(calls.some(call => call[0] === 'scale' && call[1] === .5 && call[2] === .5), 'Physical text coordinates must be transformed back to logical units.');
    assert.equal(api.getDiagnostics().totalCommandBatches - before.totalCommandBatches, 1);
    assert.equal(api.getDiagnostics().totalBatchedCommands - before.totalBatchedCommands, 7);
    api.disposeTextLayout(layout); api.end(session);
    assert.equal(api.getDiagnostics().activeTextLayouts, before.activeTextLayouts);
    assert.equal(api.getDiagnostics().activeSessions, before.activeSessions);
});

test('invalid or disposed text packet resources fail safely and session cleanup unwinds saves', () => {
    for (const index of [-1, 0.5, 1]) {
        const { canvas } = fixture(); const session = api.begin(canvas, 1, 1, 100, 50, []);
        assert.throws(() => api.executeCommandsWithText(session, new Float64Array([0, 0, 9, 4, index, 0, 0, 0]), []), /resource/);
        api.end(session); assert.equal(api.getDiagnostics().activeSessions, 0);
    }
    const { canvas } = fixture(); const session = api.begin(canvas, 1, 1, 100, 50, []);
    const layout = api.createTextLayout(session, 'expired', null, 12, false, false, 80, 20, 0, 0, 0, 1, 0, 0, null);
    api.disposeTextLayout(layout);
    assert.throws(() => api.executeCommandsWithText(session, new Float64Array([9, 4, 0, 0, 0, 0]), [layout]), /disposed/);
    assert.throws(() => api.executeCommandsWithText(session, new Float64Array([9, 3, 0, 0, 0]), [layout]), /length/);
    api.end(session);
});

test('damage frames accept the Float64Array supplied by the .NET double array marshaller', () => {
    for (const damage of [[10, 20, 30, 40], new Float64Array([10, 20, 30, 40])]) {
        const { canvas, calls } = fixture();
        const session = api.begin(canvas, 1.5, 2, 100, 50, damage);
        assert.deepEqual(calls.find(call => call[0] === 'clearRect'), ['clearRect', 14, 39, 47, 82]);
        const clearIndex = calls.findIndex(call => call[0] === 'clearRect');
        assert.ok(calls.slice(0, clearIndex).some(call => call[0] === 'rect' && call.slice(1).join(',') === '15,40,45,80'));
        assert.ok(calls.slice(0, clearIndex).some(call => call[0] === 'clip'));
        assert.ok(calls.some(call => call[0] === 'rect' && call.slice(1).join(',') === '10,20,30,40'));
        api.end(session);
    }
});

test('separated Canvas2D damage places both pixel-aligned rectangles in one clip before clearing', () => {
    const { canvas, calls } = fixture();
    const session = api.begin(canvas, 1.5, 2, 100, 50,
        new Float64Array([14 / 1.5, 39 / 2, 20 / 1.5, 20 / 2, 75 / 1.5, 2 / 2, 15 / 1.5, 14 / 2]));
    const clearIndex = calls.findIndex(call => call[0] === 'clearRect');
    assert.ok(clearIndex > 0);
    assert.deepEqual(calls.slice(0, clearIndex).filter(call => call[0] === 'rect'), [
        ['rect', 14, 39, 20, 20],
        ['rect', 75, 2, 15, 14]
    ]);
    assert.equal(calls.slice(0, clearIndex).filter(call => call[0] === 'clip').length, 1);
    assert.deepEqual(calls[clearIndex], ['clearRect', 0, 0, canvas.width, canvas.height]);
    api.end(session);
});

function fixture({ filters = false } = {}) {
    const calls = [];
    const textDirections = [];
    globalThis.Path2D = class {
        rect(...args) { calls.push(['rect', ...args]); }
        ellipse(...args) { calls.push(['ellipse', ...args]); }
        moveTo(...args) { calls.push(['moveTo', ...args]); }
        lineTo(...args) { calls.push(['lineTo', ...args]); }
        bezierCurveTo(...args) { calls.push(['bezierCurveTo', ...args]); }
        closePath() { calls.push(['closePath']); }
    };
    const ctx = {};
    const enableFilter = target => {
        let value = 'none';
        Object.defineProperty(target, 'filter', {
            configurable: true,
            get() { return value; },
            set(next) { value = next; }
        });
    };
    if (filters) enableFilter(ctx);
    for (const name of ['save', 'restore', 'setTransform', 'transform', 'translate', 'scale', 'setLineDash', 'clip', 'clearRect', 'fillRect', 'fill', 'stroke', 'drawImage'])
        ctx[name] = (...args) => calls.push([name, ...args]);
    ctx.getTransform = () => ({ a: 1.5, b: 0, c: 0, d: 2, e: 0, f: 0 });
    ctx.fillText = (...args) => {
        calls.push(['fillText', ...args]);
        textDirections.push(ctx.direction);
    };
    ctx.strokeText = (...args) => calls.push(['strokeText', ...args]);
    ctx.createLinearGradient = (...args) => {
        const value = { addColorStop: (...stop) => calls.push(['addColorStop', ...stop]) };
        calls.push(['createLinearGradient', ...args]);
        return value;
    };
    ctx.createRadialGradient = (...args) => {
        const value = { addColorStop: (...stop) => calls.push(['addColorStop', ...stop]) };
        calls.push(['createRadialGradient', ...args]);
        return value;
    };
    ctx.measureText = text => ({
        width: [...text].filter(value => value !== '\u200e' && value !== '\u200f').length * 10,
        actualBoundingBoxAscent: 8,
        actualBoundingBoxDescent: 2
    });
    globalThis.ImageData = class {
        constructor(data, width, height) { this.data = data; this.width = width; this.height = height; }
    };
    globalThis.OffscreenCanvas = class {
        constructor(width, height) {
            this.width = width;
            this.height = height;
            calls.push(['newOffscreenCanvas', width, height]);
        }
        getContext(type) {
            assert.equal(type, '2d');
            const layer = { canvas: this, putImageData: (...args) => calls.push(['putImageData', ...args]) };
            if (filters) enableFilter(layer);
            for (const name of ['save', 'restore', 'fillRect', 'drawImage'])
                layer[name] = (...args) => calls.push([`layer.${name}`, ...args]);
            let layerTransform = ctx.getTransform();
            layer.setTransform = (...args) => {
                calls.push(['layer.setTransform', ...args]);
                layerTransform = args.length === 1 ? args[0] :
                    { a: args[0], b: args[1], c: args[2], d: args[3], e: args[4], f: args[5] };
            };
            layer.getTransform = () => layerTransform;
            return layer;
        }
    };
    const canvas = { width: 150, height: 100, getContext(type) { assert.equal(type, '2d'); return ctx; } };
    ctx.canvas = canvas;
    return { calls, textDirections, ctx, canvas };
}

test('raster effect layers use Canvas filter once, enforce LIFO and release staging', () => {
    const { canvas, ctx, calls } = fixture({ filters: true });
    const before = api.getDiagnostics().activeStagingSurfaces;
    const session = api.begin(canvas, 2, 2, 75, 50);
    api.pushRasterEffect(session, 'blur(4px)');
    api.fillRectangle(session, 10, 10, 20, 20, '#ff0000ff');
    api.save(session);
    assert.throws(() => api.popRasterEffect(session), /nested drawing states/);
    api.restore(session);
    ctx.drawImage = (...args) => calls.push(['filteredDrawImage', ctx.filter, ...args]);
    api.popRasterEffect(session);
    assert.equal(calls.find(call => call[0] === 'filteredDrawImage')[1], 'blur(4px)');
    assert.equal(api.getDiagnostics().activeStagingSurfaces, before);
    api.pushRasterEffect(session, 'drop-shadow(5px 0px 2px #00000080)');
    assert.throws(() => api.popOpacity(session, 0.5), /No opacity layer/);
    api.end(session);
    assert.equal(api.getDiagnostics().activeStagingSurfaces, before);
});

test('raster effects fail before allocating when Canvas filter is unavailable', () => {
    const { canvas } = fixture();
    const before = api.getDiagnostics().activeStagingSurfaces;
    const session = api.begin(canvas, 1, 1, 150, 100);
    assert.throws(() => api.pushRasterEffect(session, 'blur(2px)'), /unavailable/);
    assert.equal(api.getDiagnostics().activeStagingSurfaces, before);
    api.end(session);
});

test('bounded raster effects shrink nested staging surfaces and restore physical offsets', () => {
    const { canvas, calls } = fixture({ filters: true });
    const session = api.begin(canvas, 1.5, 2, 100, 50);
    api.pushRasterEffect(session, 'blur(4px)', true, 10, 10, 20, 10, 10_000);
    api.pushRasterEffect(session, 'drop-shadow(2px 0px 2px #0008)', true,
        12, 12, 8, 6, 10_000);
    assert.deepEqual(calls.filter(call => call[0] === 'newOffscreenCanvas'), [
        ['newOffscreenCanvas', 34, 24], ['newOffscreenCanvas', 16, 16]
    ]);
    assert.deepEqual(calls.filter(call => call[0] === 'layer.setTransform').at(-1),
        ['layer.setTransform', 1.5, 0, 0, 2, -16, -22]);
    api.popRasterEffect(session);
    api.popRasterEffect(session);
    assert.deepEqual(calls.filter(call => call[0] === 'layer.drawImage').map(call => call.slice(2)),
        [[3, 4]]);
    assert.deepEqual(calls.filter(call => call[0] === 'drawImage').at(-1).slice(2), [13, 18]);
    api.end(session);
});

test('bounded raster budget is checked before staging allocation', () => {
    const { canvas, calls } = fixture({ filters: true });
    const session = api.begin(canvas, 1.5, 2, 100, 50);
    assert.throws(() => api.pushRasterEffect(session, 'blur(4px)', true,
        10, 10, 20, 10, 100), /budget exceeded/);
    assert.equal(calls.filter(call => call[0] === 'newOffscreenCanvas').length, 0);
    api.pushRasterEffect(session, 'blur(4px)', true, 10, 10, 20, 10, 10_000);
    api.popRasterEffect(session);
    api.end(session);
});

test('opacity layers isolate drawing and composite once with the parent clip and transform', () => {
    const { calls, ctx, canvas } = fixture();
    const before = api.getDiagnostics().activeStagingSurfaces;
    const session = api.begin(canvas, 1.5, 2, 100, 50);
    api.pushOpacity(session);
    assert.notEqual(session.ctx, ctx);
    api.fillRectangle(session, 0, 0, 20, 20, '#ff0000ff');
    api.fillRectangle(session, 10, 0, 20, 20, '#0000ffff');
    api.popOpacity(session, 0.5);
    assert.equal(session.ctx, ctx);
    assert.equal(calls.filter(call => call[0] === 'drawImage').length, 1);
    assert.equal(calls.find(call => call[0] === 'layer.setTransform')[1].a, 1.5);
    assert.equal(api.getDiagnostics().activeStagingSurfaces, before);
    api.end(session);
});

test('nested opacity enforces LIFO and abandoned layers release staging surfaces', () => {
    const { canvas } = fixture();
    const before = api.getDiagnostics().activeStagingSurfaces;
    const session = api.begin(canvas, 1, 1, 100, 50);
    api.pushOpacity(session);
    api.save(session);
    assert.throws(() => api.popOpacity(session, 0.5), /nested drawing states/);
    api.pushOpacity(session);
    assert.equal(api.getDiagnostics().activeStagingSurfaces, before + 2);
    api.end(session);
    assert.equal(api.getDiagnostics().activeStagingSurfaces, before);
    assert.equal(api.getDiagnostics().activeSessions, 0);
});

test('each frame clears the physical canvas before applying the drawing scale', () => {
    const { calls, ctx, canvas } = fixture();
    const session = api.begin(canvas, 1.5, 2, 100, 50);
    assert.deepEqual(calls[0], ['save']);
    assert.deepEqual(calls[1], ['setTransform', 1, 0, 0, 1, 0, 0]);
    assert.deepEqual(calls[2], ['clearRect', 0, 0, 150, 100]);
    assert.deepEqual(calls[3], ['setTransform', 1.5, 0, 0, 2, 0, 0]);
    assert.equal(ctx.globalCompositeOperation, 'source-over');
    assert.equal(ctx.globalAlpha, 1);
    assert.equal(ctx.lineCap, 'butt');
    assert.equal(ctx.filter, 'none');
    assert.ok(calls.some(c => c[0] === 'rect' && c[3] === 100 && c[4] === 50));
    api.end(session);
    api.end(session);
    assert.equal(calls.filter(c => c[0] === 'restore').length, 1);
    assert.throws(() => api.fillRectangle(session, 0, 0, 1, 1, '#ff000080'), /ended/);
});

test('hover redraws clear the old translucent effect before compositing again', () => {
    const { calls, canvas } = fixture({ filters: true });
    for (let i = 0; i < 3; i++) {
        const session = api.begin(canvas, 1.5, 1.5, 100, 50);
        api.pushRasterEffect(session, 'drop-shadow(3px 4px 2px #232d46a0)');
        api.fillRectangle(session, 10, 10, 20, 20, '#285887ff');
        api.popRasterEffect(session);
        api.end(session);
    }
    const clears = calls.flatMap((call, index) => call[0] === 'clearRect' ? [index] : []);
    const composites = calls.flatMap((call, index) => call[0] === 'drawImage' ? [index] : []);
    assert.equal(clears.length, 3);
    assert.equal(composites.length, 3);
    for (let i = 0; i < 3; i++) {
        assert.deepEqual(calls[clears[i]], ['clearRect', 0, 0, 150, 100]);
        assert.ok(clears[i] < composites[i]);
    }
});

test('failed begin restores state, leaves counters unchanged and permits retry', () => {
    const { ctx, canvas } = fixture();
    const before = api.getDiagnostics();
    const expected = new Error('initialization failed');
    const originalSetTransform = ctx.setTransform;
    let depth = 0;
    ctx.save = () => { depth++; };
    ctx.restore = () => { depth--; };
    ctx.setTransform = () => { throw expected; };
    assert.throws(() => api.begin(canvas, 1, 1, 100, 50), error => error === expected);
    assert.equal(depth, 0);
    assert.deepEqual(api.getDiagnostics(), before);

    ctx.setTransform = originalSetTransform;
    const session = api.begin(canvas, 1, 1, 100, 50);
    api.end(session);
    assert.equal(depth, 0);
    assert.equal(api.getDiagnostics().activeSessions, before.activeSessions);
});

test('failed begin preserves initialization error when rollback also fails', () => {
    const { ctx, canvas } = fixture();
    const before = api.getDiagnostics();
    const expected = new Error('initialization failed');
    let restores = 0;
    ctx.clip = () => { throw expected; };
    ctx.restore = () => { restores++; throw new Error('restore failed'); };
    assert.throws(() => api.begin(canvas, 1, 1, 100, 50), error => error === expected);
    assert.equal(restores, 1);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('begin does not restore a context whose save failed', () => {
    const { ctx, canvas, calls } = fixture();
    const before = api.getDiagnostics();
    const expected = new Error('save failed');
    ctx.save = () => { throw expected; };
    assert.throws(() => api.begin(canvas, 1, 1, 100, 50), error => error === expected);
    assert.equal(calls.filter(call => call[0] === 'restore').length, 0);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('shapes use isolated paths and pass RGBA colors and logical widths unchanged', () => {
    const { calls, ctx, canvas } = fixture();
    const session = api.begin(canvas, 2, 3, 100, 50);
    api.fillRectangle(session, 1, 2, 3, 4, '#ff000080');
    assert.equal(ctx.fillStyle, '#ff000080');
    api.fillEllipse(session, 10, 20, 30, 40, '#00ff00ff');
    assert.deepEqual(calls.find(c => c[0] === 'ellipse'), ['ellipse', 25, 40, 15, 20, 0, 0, 2 * Math.PI]);
    api.drawLine(session, 1, 2, 3, 4, '#ffffffff', 5);
    assert.equal(ctx.lineWidth, 5);
    assert.equal(ctx.strokeStyle, '#ffffffff');
    assert.ok(calls.some(c => c[0] === 'stroke'));
    api.end(session);
});

test('paths replay cubic commands, fill rules and explicit stroke style', () => {
    const { calls, ctx, canvas } = fixture();
    const session = api.begin(canvas, 2, 3, 100, 50);
    const commands = [0, 1, 2, 0, 0, 0, 0, 2, 3, 4, 5, 6, 7, 8, 3, 0, 0, 0, 0, 0, 0];
    api.drawPath(session, commands, '#ff0000ff', true, 0);
    assert.deepEqual(calls.find(c => c[0] === 'bezierCurveTo'), ['bezierCurveTo', 3, 4, 5, 6, 7, 8]);
    assert.equal(calls.find(c => c[0] === 'fill')[2], 'evenodd');
    assert.ok(calls.some(c => c[0] === 'closePath'));
    api.drawPath(session, commands, '#ffffffff', false, 3);
    assert.equal(ctx.lineWidth, 3);
    assert.equal(ctx.lineCap, 'butt');
    assert.equal(ctx.lineJoin, 'round');
    assert.equal(ctx.strokeStyle, '#ffffffff');
    api.end(session);
    assert.throws(() => api.drawPath(session, commands, '#ffffffff', false, 3), /ended/);
});

test('path clipping forwards rules, includes empty paths and checks lifetime', () => {
    const { calls, canvas } = fixture();
    const session = api.begin(canvas, 2, 3, 100, 50);
    api.save(session);
    api.clipPath(session, [0, 1, 2, 0, 0, 0, 0, 1, 4, 5, 0, 0, 0, 0], true);
    api.clipPath(session, [], false);
    const clips = calls.filter(c => c[0] === 'clip');
    assert.equal(clips.length, 3);
    assert.equal(clips[1][2], 'evenodd');
    assert.equal(clips[2][2], 'nonzero');
    assert.notEqual(clips[1][1], clips[2][1]);
    assert.ok(calls.some(c => c[0] === 'lineTo' && c[1] === 4 && c[2] === 5));
    api.restore(session);
    api.end(session);
    assert.throws(() => api.clipPath(session, [], false), /ended/);
});

test('styled strokes map caps and joins without leaking into default lines', () => {
    const { canvas, ctx } = fixture();
    const session = api.begin(canvas, 2, 3, 100, 50);
    for (const [cap, expected] of [[0, 'butt'], [1, 'round'], [2, 'square']]) {
        api.drawPath(session, [], '#ffffffff', false, 4, cap, 1);
        assert.equal(ctx.lineCap, expected);
        assert.equal(ctx.lineJoin, 'bevel');
        api.drawLine(session, 0, 0, 10, 0, '#ffffffff', 2);
        assert.equal(ctx.lineCap, 'butt');
        api.drawPath(session, [], '#ffffffff', false, 2);
        assert.equal(ctx.lineCap, 'butt');
        assert.equal(ctx.lineJoin, 'round');
    }
    api.end(session);
});

test('dash lengths and phase are forwarded in logical units and reset for solids', () => {
    const { canvas, ctx, calls } = fixture();
    const session = api.begin(canvas, 2, 3, 100, 50);
    api.strokeDashedPath(session, [], '#ffffffff', 4, 1, [4, 6], 2);
    assert.deepEqual(calls.filter(c => c[0] === 'setLineDash').at(-1), ['setLineDash', [4, 6]]);
    assert.equal(ctx.lineDashOffset, 2);
    assert.equal(ctx.lineCap, 'butt');
    assert.equal(ctx.lineJoin, 'bevel');
    api.drawPath(session, [], '#ffffffff', false, 2);
    assert.deepEqual(calls.filter(c => c[0] === 'setLineDash').at(-1), ['setLineDash', []]);
    assert.equal(ctx.lineDashOffset, 0);
    api.strokeDashedPath(session, [], '#ffffffff', 4, 0, [4, 6], 2);
    api.drawLine(session, 0, 0, 10, 0, '#ffffffff', 2);
    assert.deepEqual(calls.filter(c => c[0] === 'setLineDash').at(-1), ['setLineDash', []]);
    assert.equal(ctx.lineDashOffset, 0);
    api.end(session);
    assert.throws(() => api.strokeDashedPath(session, [], '#ffffffff', 4, 0, [4, 6], 2), /ended/);
});

test('incompatible context fails explicitly', () => {
    assert.throws(() => api.begin({ getContext: () => null }, 1, 1, 10, 10), /Canvas2D unavailable/);
});

test('failed initialization restores borrowed state', () => {
    const { calls, ctx, canvas } = fixture();
    ctx.clip = () => { throw new Error('clip failed'); };
    assert.throws(() => api.begin(canvas, 1, 1, 10, 10), /clip failed/);
    assert.equal(calls.filter(c => c[0] === 'restore').length, 1);
});

test('state operations forward affine order and end unwinds abandoned native saves', () => {
    const { calls, canvas } = fixture();
    const session = api.begin(canvas, 2, 3, 100, 50);
    assert.throws(() => api.restore(session), /No saved/);
    api.save(session);
    api.transform(session, 1, 0, 0, 1, 10, 20);
    api.clip(session, 1, 2, 3, 4);
    api.save(session);
    api.transform(session, 2, 0, 0, 3, 0, 0);
    api.restore(session);
    assert.equal(session.depth, 1);
    api.end(session);
    assert.equal(session.depth, 0);
    assert.equal(calls.filter(c => c[0] === 'save').length, 3);
    assert.equal(calls.filter(c => c[0] === 'restore').length, 3);
    assert.deepEqual(calls.filter(c => c[0] === 'transform'), [
        ['transform', 1, 0, 0, 1, 10, 20], ['transform', 2, 0, 0, 3, 0, 0]
    ]);
    assert.ok(calls.some(c => c[0] === 'rect' && c[1] === 1 && c[2] === 2 && c[3] === 3 && c[4] === 4));
    assert.throws(() => api.save(session), /ended/);
});

for (const failures of [[1], [2], [4], [1, 2, 3, 4]]) {
    test(`end attempts every state and preserves the first failure at restores ${failures}`, () => {
        const { ctx, canvas } = fixture();
        const before = api.getDiagnostics();
        const session = api.begin(canvas, 1, 1, 10, 10);
        for (let i = 0; i < 3; i++) api.save(session);
        const expected = new Error('first restore failed');
        let attempts = 0;
        ctx.restore = () => {
            attempts++;
            if (attempts === failures[0]) throw expected;
            if (failures.includes(attempts)) throw new Error('later restore failed');
        };

        assert.throws(() => api.end(session), error => error === expected);
        assert.equal(attempts, 4);
        assert.equal(session.depth, 0);
        assert.equal(session.ended, true);
        assert.equal(api.getDiagnostics().activeSessions, before.activeSessions);
        api.end(session);
        assert.equal(attempts, 4);
        assert.equal(api.getDiagnostics().activeSessions, before.activeSessions);
        assert.throws(() => api.save(session), /ended/);
        assert.throws(() => api.restore(session), /ended/);
        assert.throws(() => api.fillRectangle(session, 0, 0, 1, 1, '#ffffffff'), /ended/);
    });
}

test('failed explicit restore consumes its scope once before end cleans the remaining states', () => {
    const { ctx, canvas } = fixture();
    const before = api.getDiagnostics();
    // Include a state borrowed from the host beneath begin's state.
    let nativeDepth = 1;
    ctx.save = () => { nativeDepth++; };
    const session = api.begin(canvas, 1, 1, 10, 10);
    api.save(session);
    api.save(session);
    const expected = new Error('restore failed after popping state');
    let attempts = 0;
    ctx.restore = () => {
        nativeDepth--;
        if (++attempts === 1) throw expected;
    };

    assert.throws(() => api.restore(session), error => error === expected);
    assert.equal(session.depth, 1);
    api.end(session);
    assert.equal(attempts, 3);
    assert.equal(nativeDepth, 1, 'end must not pop the host state by retrying the consumed scope');
    assert.equal(api.getDiagnostics().activeSessions, before.activeSessions);
});

test('end preserves a falsy thrown value and tolerates reentrant end', () => {
    const { ctx, canvas } = fixture();
    const before = api.getDiagnostics();
    const session = api.begin(canvas, 1, 1, 10, 10);
    api.save(session);
    let attempts = 0;
    ctx.restore = () => {
        attempts++;
        api.end(session);
        if (attempts === 1) throw undefined;
        throw new Error('later failure');
    };
    let caught = false;
    try { api.end(session); }
    catch (error) { caught = true; assert.equal(error, undefined); }
    assert.equal(caught, true);
    assert.equal(attempts, 2);
    assert.equal(session.depth, 0);
    assert.equal(api.getDiagnostics().activeSessions, before.activeSessions);
});

test('images use an RGBA staging surface with destination clipping and source mapping', () => {
    const { calls, ctx, canvas } = fixture();
    const session = api.begin(canvas, 2, 3, 100, 50);
    api.drawImage(session, null, new Uint8Array([255, 0, 0, 255, 0, 255, 0, 255]), 2, 1,
        1, 0, 1, 1, 2, 3, 4, 5, false);
    assert.equal(ctx.imageSmoothingEnabled, false);
    const staging = calls.find(c => c[0] === 'putImageData');
    assert.equal(staging[1].width, 2);
    assert.equal(staging[1].height, 1);
    assert.deepEqual([...staging[1].data], [255, 0, 0, 255, 0, 255, 0, 255]);
    assert.ok(calls.some(c => c[0] === 'rect' && c[1] === 2 && c[2] === 3 && c[3] === 4 && c[4] === 5));
    const translates = calls.filter(c => c[0] === 'translate').slice(-2);
    assert.deepEqual(translates[0], ['translate', 2, 3]);
    assert.equal(translates[1][0], 'translate');
    assert.equal(translates[1][1], -1);
    assert.equal(Math.abs(translates[1][2]), 0);
    assert.deepEqual(calls.find(c => c[0] === 'scale'), ['scale', 4, 5]);
    assert.ok(calls.some(c => c[0] === 'drawImage'));
    api.end(session);
    assert.throws(() => api.drawImage(session, null, new Uint8Array(4), 1, 1, 0, 0, 1, 1, 0, 0, 1, 1, true), /ended/);
});

test('images accept the actual .NET MemoryView shape and never reread it on a cache hit', () => {
    const { calls, canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 20, 20);
    const bytes = new Uint8Array([255, 0, 0, 255, 0, 255, 0, 255]);
    let copies = 0;
    const memory = { byteLength: bytes.byteLength, copyTo(target) { copies++; target.set(bytes); } };
    const token = api.createImageToken();
    api.drawImage(session, token, memory, 2, 1, 0, 0, 2, 1, 0, 0, 2, 1, true);
    api.fillImageBrush(session, token, { get byteLength() { throw new Error('expired view'); } },
        2, 1, [], false, false, 0, 0, 2, 1, [0, 0, 2, 1, 0, 0, 2, 1, 0, 0], true);
    assert.equal(copies, 1);
    assert.deepEqual([...calls.find(c => c[0] === 'putImageData')[1].data], [...bytes]);
    api.end(session);
});

test('image brushes stage once, clip path and viewport, and mirror resolved tiles', () => {
    const { calls, ctx, canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 100, 50);
    const path = [0, 10, 20, 0, 0, 0, 0, 1, 18, 20, 0, 0, 0, 0, 1, 10, 25, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0];
    const tiles = [
        0, 0, 2, 1, 10, 20, 4, 5, 0, 0,
        0, 0, 2, 1, 14, 20, 4, 5, 1, 0
    ];

    api.fillImageBrush(session, null, new Uint8Array([255, 0, 0, 255, 0, 0, 255, 255]), 2, 1,
        path, true, true, 10, 20, 8, 5, tiles, true);

    assert.equal(ctx.imageSmoothingEnabled, true);
    assert.equal(calls.filter(c => c[0] === 'putImageData').length, 1);
    assert.equal(calls.filter(c => c[0] === 'drawImage').length, 2);
    assert.ok(calls.some(c => c[0] === 'clip' && c[2] === 'evenodd'));
    assert.ok(calls.some(c => c[0] === 'rect' && c[1] === 10 && c[2] === 20 && c[3] === 8 && c[4] === 5));
    assert.deepEqual(calls.filter(c => c[0] === 'scale').slice(-2), [
        ['scale', 2, 5], ['scale', -2, 5]
    ]);
    assert.deepEqual(calls.filter(c => c[0] === 'translate').slice(-4), [
        ['translate', 10, 20], ['translate', 0, 0],
        ['translate', 18, 20], ['translate', 0, 0]
    ]);
    api.end(session);
});

test('repeated image fills retain no staging surfaces on the session', () => {
    const before = api.getDiagnostics();
    const { calls, canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 20, 20);
    assert.equal(api.getDiagnostics().activeSessions, before.activeSessions + 1);
    const rgba = new Uint8Array([255, 0, 0, 255]);
    const tiles = [0, 0, 1, 1, 0, 0, 1, 1, 0, 0];

    for (let iteration = 0; iteration < 128; iteration++)
        api.fillImageBrush(session, null, rgba, 1, 1, [], false, false, 0, 0, 1, 1, tiles, true);

    assert.equal(calls.filter(c => c[0] === 'newOffscreenCanvas').length, 128);
    assert.equal(calls.filter(c => c[0] === 'putImageData').length, 128);
    assert.deepEqual(Object.keys(session).sort(), ['ctx', 'depth', 'ended', 'layers']);
    const during = api.getDiagnostics();
    assert.equal(during.activeStagingSurfaces, before.activeStagingSurfaces);
    assert.equal(during.activeImageData, before.activeImageData);
    assert.equal(during.peakActiveStagingSurfaces, Math.max(before.peakActiveStagingSurfaces, 1));
    assert.equal(during.totalStagingSurfaces, before.totalStagingSurfaces + 128);
    api.end(session);
    assert.equal(api.getDiagnostics().activeSessions, before.activeSessions);
});

test('failed staging creation releases diagnostic ownership', () => {
    const before = api.getDiagnostics();
    const { canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 20, 20);
    globalThis.OffscreenCanvas = class { getContext() { return null; } };
    assert.throws(() => api.drawImage(session, null, new Uint8Array(4), 1, 1, 0, 0, 1, 1, 0, 0, 1, 1, true), /staging context/);
    const afterFailure = api.getDiagnostics();
    assert.equal(afterFailure.activeStagingSurfaces, before.activeStagingSurfaces);
    assert.equal(afterFailure.activeImageData, before.activeImageData);
    api.end(session);
    assert.equal(api.getDiagnostics().activeSessions, before.activeSessions);
});

test('text uses a top-left origin and sets only the requested native font state', () => {
    const { calls, ctx, canvas } = fixture();
    const session = api.begin(canvas, 2, 3, 100, 50);
    api.drawText(session, 'Hello', 4, 6, '#12345678', 'Example Sans', 18, true, true);
    assert.equal(ctx.font, 'italic bold 18px Example Sans');
    api.drawText(session, 'Medium', 4, 6, '#12345678', 'Example Sans', 18, 500, false);
    assert.equal(ctx.font, '500 18px Example Sans');
    assert.equal(ctx.textBaseline, 'top');
    assert.equal(ctx.textAlign, 'left');
    assert.equal(ctx.fillStyle, '#12345678');
    assert.deepEqual(calls.find(c => c[0] === 'fillText'), ['fillText', 'Hello', 4, 6]);
    api.drawText(session, 'Fallback', 0, 0, '#ffffffff', null, 14, false, false);
    assert.equal(ctx.font, '14px sans-serif');
    api.end(session);
    assert.throws(() => api.drawText(session, 'x', 0, 0, '#ffffffff', null, 14, false, false), /ended/);
});

test('text layout measures Unicode lines, alignment, wrapping and deterministic baselines', () => {
    const before = api.getDiagnostics();
    const { calls, canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 200, 100);
    const layout = api.createTextLayout(session, 'one two three', 'sans-serif', 10, false, false,
        60, 100, 1, 1, 0, 1, 0, 12, 'en');
    const metrics = JSON.parse(layout.metricsJson);
    assert.equal(metrics.width, 60);
    assert.equal(metrics.height, 36);
    assert.equal(metrics.overflow, false);
    assert.deepEqual(metrics.lines.map(line => [line.start, line.length, line.left, line.top, line.baseline]), [
        [0, 4, 15, 0, 9], [4, 4, 15, 12, 21], [8, 5, 5, 24, 33]
    ]);
    api.drawTextLayout(session, layout, 7, 9, '#ffffffff');
    assert.deepEqual(calls.filter(call => call[0] === 'fillText').slice(-3), [
        ['fillText', 'one ', 22, 18], ['fillText', 'two ', 22, 30], ['fillText', 'three', 12, 42]
    ]);
    assert.equal(api.getDiagnostics().activeTextLayouts, before.activeTextLayouts + 1);
    api.disposeTextLayout(layout);
    api.disposeTextLayout(layout);
    assert.equal(api.getDiagnostics().activeTextLayouts, before.activeTextLayouts);
    assert.throws(() => api.drawTextLayout(session, layout, 0, 0, '#ffffffff'), /disposed/);
    api.end(session);
});

test('literal object placeholders retain source offsets and shape an ordinary fallback glyph', () => {
    const { canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 200, 100);
    const source = 'A\uFFFCB';
    const layout = api.createTextLayout(session, source, 'sans-serif', 16, false, false,
        180, 100, 0, 0, 0, 1, 0, 'en');
    assert.equal(layout.lines[0].text, source);
    assert.equal(layout.lines[0].nativeText, 'A\uFFFDB');
    assert.equal(layout.lines[0].length, source.length);
    api.disposeTextLayout(layout);
    api.end(session);
});

test('text layout reports ellipsis overflow and resolves RTL start alignment', () => {
    const { canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 200, 100);
    const trimmed = api.createTextLayout(session, 'abcdef', null, 10, false, false,
        40, 20, 0, 0, 1, 1, 0, 0, null);
    const trimmedMetrics = JSON.parse(trimmed.metricsJson);
    assert.equal(trimmedMetrics.overflow, true);
    assert.equal(trimmedMetrics.lines[0].text, 'abc…');
    assert.equal(trimmedMetrics.lines[0].length, 3);
    assert.equal(trimmedMetrics.lines[0].trimmed, true);

    const rtl = api.createTextLayout(session, 'مرحبا\nا', null, 10, false, false,
        Number.POSITIVE_INFINITY, 100, 0, 0, 0, 0, 0, 10, 'ar');
    const rtlMetrics = JSON.parse(rtl.metricsJson);
    assert.deepEqual(rtlMetrics.lines.map(line => line.left), [0, 40]);
    assert.equal(rtl.direction, 'rtl');
    const compact = api.createTextLayout(session, 'x', null, 10, false, false,
        20, 20, 0, 0, 0, 1, 0, 4, null);
    assert.equal(JSON.parse(compact.metricsJson).lines[0].baseline, 4);
    api.disposeTextLayout(trimmed);
    api.disposeTextLayout(rtl);
    api.disposeTextLayout(compact);
    api.end(session);
});

test('text layout resolves Auto per paragraph and preserves RTL visual-end ellipsis', () => {
    const { canvas, textDirections } = fixture();
    const session = api.begin(canvas, 1, 1, 240, 120);
    const mixed = api.createTextLayout(session, 'English\nمرحبا\nSecond', null, 10, false, false,
        100, 60, 0, 0, 0, 0, 0, 20, null);
    const mixedMetrics = JSON.parse(mixed.metricsJson);
    assert.deepEqual(mixedMetrics.lines.map(line => line.direction), ['ltr', 'rtl', 'ltr']);
    assert.deepEqual(mixedMetrics.lines.map(line => line.left), [0, 50, 0]);
    api.drawTextLayout(session, mixed, 0, 0, '#ffffffff');
    assert.deepEqual(textDirections.slice(-3), ['ltr', 'rtl', 'ltr']);

    const firstStrong = api.createTextLayout(session, 'abc مرحبا', null, 10, false, false,
        120, 20, 0, 0, 0, 0, 0, 20, null);
    assert.equal(JSON.parse(firstStrong.metricsJson).lines[0].direction, 'ltr');

    const adlam = api.createTextLayout(session, '𞤀𞤢𞤤𞤢', null, 10, false, false,
        100, 20, 0, 0, 0, 0, 0, 20, null);
    assert.equal(JSON.parse(adlam.metricsJson).lines[0].direction, 'rtl');

    const trimmed = api.createTextLayout(session, 'مرحبا بالعالم هذا اختبار', null, 10, false, false,
        60, 20, 0, 0, 1, 0, 0, 20, 'ar');
    const trimmedLine = JSON.parse(trimmed.metricsJson).lines[0];
    assert.equal(trimmedLine.direction, 'rtl');
    assert.equal(trimmedLine.directionalEllipsis, true);
    assert.ok(trimmedLine.text.endsWith('\u200f…'));
    assert.ok(!trimmedLine.text.slice(0, -2).includes('\u200f'));

    for (const layout of [mixed, firstStrong, adlam, trimmed]) api.disposeTextLayout(layout);
    api.end(session);
});

test('linear gradients preserve local bounds and ordered stops', () => {
    const { calls, ctx, canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 100, 50);
    api.fillLinearGradientRectangle(session, 10, 20, 30, 40, 10, 40, 40, 40, '0,#ff0000ff;0.5,#00ff00ff;1,#0000ffff');
    assert.deepEqual(calls.find(c => c[0] === 'createLinearGradient'), ['createLinearGradient', 10, 40, 40, 40]);
    assert.deepEqual(calls.filter(c => c[0] === 'addColorStop'), [
        ['addColorStop', 0, '#ff0000ff'], ['addColorStop', 0.5, '#00ff00ff'], ['addColorStop', 1, '#0000ffff']
    ]);
    assert.equal(ctx.fillStyle.addColorStop instanceof Function, true);
    api.fillLinearGradientPath(session, [], true, 2, 3, 4, 5, 2, 3, 6, 8,
        '0,#ff000000;0.5,#00ff00ff;0.5,#0000ffff;1,#ffffffff');
    assert.deepEqual(calls.filter(c => c[0] === 'addColorStop').slice(-4), [
        ['addColorStop', 0, '#ff000000'], ['addColorStop', 0.5, '#00ff00ff'],
        ['addColorStop', 0.5, '#0000ffff'], ['addColorStop', 1, '#ffffffff']
    ]);
    assert.ok(calls.some(c => c[0] === 'fill' && c[2] === 'evenodd'));
    api.end(session);
});

test('radial gradients clip and fill within the transformed unit circle', () => {
    const { calls, ctx, canvas } = fixture();
    const session = api.begin(canvas, 1, 1, 100, 50);
    api.fillRadialGradientRectangle(session, 10, 20, 30, 40, 25, 40, 28, 36, 15, 20,
        '0,#ff000000;0.5,#00ff00ff;0.5,#0000ffff;1,#ffffffff');
    assert.deepEqual(calls.filter(c => c[0] === 'translate').at(-1), ['translate', 25, 40]);
    assert.deepEqual(calls.filter(c => c[0] === 'scale').at(-1), ['scale', 15, 20]);
    assert.deepEqual(calls.find(c => c[0] === 'createRadialGradient'), ['createRadialGradient', 0.2, -0.2, 0, 0, 0, 1]);
    assert.deepEqual(calls.filter(c => c[0] === 'fillRect').at(-1), ['fillRect', -1, -1, 2, 2]);
    assert.deepEqual(calls.filter(c => c[0] === 'addColorStop').slice(-4), [
        ['addColorStop', 0, '#ff000000'], ['addColorStop', 0.5, '#00ff00ff'],
        ['addColorStop', 0.5, '#0000ffff'], ['addColorStop', 1, '#ffffffff']
    ]);
    api.fillRadialGradientPath(session, [], true, 10, 20, 30, 40, 25, 40, 20, 34, 15, 20,
        '0,#ff0000ff;1,#0000ffff');
    assert.equal(ctx.fillStyle.addColorStop instanceof Function, true);
    assert.deepEqual(calls.filter(c => c[0] === 'createRadialGradient').at(-1),
        ['createRadialGradient', -1 / 3, -0.3, 0, 0, 0, 1]);
    assert.equal(calls.filter(c => c[0] === 'clip').at(-1)[2], 'evenodd');
    assert.deepEqual(calls.filter(c => c[0] === 'fillRect').at(-1), ['fillRect', -1, -1, 2, 2]);
});


test('glyph sampling policy preserves DPI and covers affine magnification',()=>{
    assert.deepEqual(api.glyphRasterScale([1.5,0,0,1.25,10,10],1.5,1.25),[1.5,1.25]);
    assert.deepEqual(api.glyphRasterScale([-3,0,0,4],1,1),[3,4]);
    assert.deepEqual(api.glyphRasterScale([2.01,0,0,3.03],1,1),[2.125,3.125]);
    const scale=api.glyphRasterScale([2,1,3,4],1,1);
    for(let i=0;i<360;i++) {
        const a=i*Math.PI/180,x=Math.cos(a)/scale[0],y=Math.sin(a)/scale[1];
        assert.ok(Math.hypot(2*x+3*y,x+4*y)<=1.000001);
    }
    assert.throws(()=>api.glyphRasterScale([Infinity,0,0,1],1,1));
});

test('text stroke reuses retained shaping, expands the clip and preserves fill ink',()=>{
    const {canvas,calls,ctx}=fixture(); const s=api.begin(canvas,2,2,200,100);
    const layout=api.createTextLayout(s,'Hello','sans-serif',18,false,false,100,60,0,0,0,0,0,0,null);
    api.strokeTextLayout(s,layout,10,20,'#ff0000ff',4,1,2,4,1,[2,3]);
    assert.deepEqual(calls.filter(c=>c[0]==='strokeText'),[['strokeText','Hello',10,20+layout.lines[0].baseline]]);
    assert.equal(ctx.lineWidth,4);assert.equal(ctx.lineCap,'round');assert.equal(ctx.lineJoin,'miter');
    assert.ok(calls.some(c=>c[0]==='rect'&&c[1]===1&&c[2]===11&&c[3]===layout.width+18));
    api.drawTextLayout(s,layout,10,20,'#0000ffff');assert.ok(calls.some(c=>c[0]==='fillText'&&c[1]==='Hello'));
    assert.throws(()=>api.makeTextStroke(5000,0,2,4,0,[]));
    api.disposeTextLayout(layout);assert.throws(()=>api.strokeTextLayout(s,layout,0,0,'red',1,0,0,4,0,[]));api.end(s);
});


for (const dpr of [1, 2]) test(`DPR=${dpr} shaping keeps nonlinear emoji advances and wrapping in logical units`, () => {
    const prior=globalThis.devicePixelRatio;globalThis.devicePixelRatio=dpr;
    const {canvas,ctx,calls}=fixture();
    ctx.measureText=text=>{const size=Number(ctx.font.match(/([\d.]+)px/)[1]);return {
        width:[...text].reduce((width,c)=>width+(c==='😀'?(size<24?size+4:size):size/2),0),
        actualBoundingBoxAscent:size*.8,actualBoundingBoxDescent:size*.2};};
    const session=api.begin(canvas,2,2,200,100);
    try {
        const layout=api.createTextLayout(session,'A😀B','sans-serif',14,false,false,29,100,1,0,0,1,0,0,'en');
        assert.equal(layout.lines.length,1,'The emoji must not force a premature line break.');
        assert.equal(layout.lines[0].width,28);
        assert.equal(layout.font,'14px sans-serif');assert.equal(layout.rasterFont,'28px sans-serif');
        assert.ok(Math.abs(layout.height-14)<1e-9);assert.ok(Math.abs(layout.lines[0].baseline-14*.8)<1e-9);
        let paintedFont;const fill=ctx.fillText;ctx.fillText=(...args)=>{paintedFont=ctx.font;fill(...args);};
        api.drawTextLayout(session,layout,10,20,'black');
        assert.equal(paintedFont,'28px sans-serif');
        assert.ok(calls.some(c=>c[0]==='scale'&&c[1]===.5&&c[2]===.5));
        assert.deepEqual(calls.filter(c=>c[0]==='fillText').at(-1),['fillText','A😀B',20,(20+14*.8)*2]);
        api.strokeTextLayout(session,layout,10,20,'black',2,0,0,4,1,[2,3]);
        assert.equal(ctx.lineWidth,4);assert.equal(ctx.lineDashOffset,2);
        assert.deepEqual(calls.filter(c=>c[0]==='setLineDash').at(-1),['setLineDash',[4,6]]);
        api.disposeTextLayout(layout);
    } finally {api.end(session);if(prior===undefined)delete globalThis.devicePixelRatio;else globalThis.devicePixelRatio=prior;}
});

test('3D projection composites the layer as an affine triangle mesh that follows the device homography', () => {
    const { canvas, ctx, calls } = fixture();
    for (const name of ['beginPath', 'moveTo', 'lineTo', 'closePath']) ctx[name] = (...args) => calls.push([name, ...args]);
    const before = api.getDiagnostics().activeStagingSurfaces;
    const session = api.begin(canvas, 1, 1, 150, 100);
    // Perspective along x: w = 0.002·x + 1 (local), CTM = scale(1.5, 2) from the fixture.
    const m = [1, 0, 0.002, 0, 1, 0, 0, 0, 1];
    api.pushProjection(session, new Float64Array(m), true, 0, 0, 40, 20, 1e9);
    api.fillRectangle(session, 0, 0, 40, 20, '#ff0000ff');
    api.popProjection(session);
    assert.equal(api.getDiagnostics().activeStagingSurfaces, before);
    assert.deepEqual(calls.filter(call => call[0] === 'newOffscreenCanvas'), [['newOffscreenCanvas', 62, 42]]);
    const device = (X, Y) => { const x = X / 1.5, y = Y / 2, w = m[2] * x + m[5] * y + m[8];
        return [1.5 * (m[0] * x + m[3] * y + m[6]) / w, 2 * (m[1] * x + m[4] * y + m[7]) / w]; };
    const affine = calls.filter(call => call[0] === 'setTransform' && !(call[1] === 1 && call[2] === 0 && call[3] === 0 && call[4] === 1 && call[5] === 0 && call[6] === 0));
    const draws = calls.filter(call => call[0] === 'drawImage');
    const n = Math.round(Math.sqrt(draws.length / 2));
    assert.equal(draws.length, 2 * n * n); assert.ok(n >= 2 && n <= 24);
    // Every triangle maps its source cell corners onto the projected device corners.
    const W = 62, H = 42; let k = 0;
    for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) for (const tri of [[[i, j], [i + 1, j], [i, j + 1]], [[i + 1, j], [i + 1, j + 1], [i, j + 1]]]) {
        const [, a, b, c, d, e, f] = affine[k++];
        for (const [ci, cj] of tri) {
            const u = W * ci / n, v = H * cj / n, [X, Y] = device(u, v);
            assert.ok(Math.abs(a * u + c * v + e - X) < 1e-6 && Math.abs(b * u + d * v + f - Y) < 1e-6, `cell ${i},${j}`);
        }
    }
    assert.throws(() => api.popProjection(session), /No projection layer/);
    api.end(session);
});

test('blend layers composite with the Canvas2D operation and opacity, clipped to the layer rectangle', () => {
    const { canvas, ctx, calls } = fixture();
    for (const name of ['beginPath', 'rect']) ctx[name] = (...args) => calls.push([name, ...args]);
    const composites = []; const draw = ctx.drawImage;
    ctx.drawImage = (...args) => { composites.push([ctx.globalCompositeOperation, ctx.globalAlpha]); draw(...args); };
    const before = api.getDiagnostics().activeStagingSurfaces;
    const session = api.begin(canvas, 1, 1, 150, 100);
    api.pushBlendLayer(session, 1, 22, true, 0, 0, 40, 20, 1e9); // Multiply, bounded
    api.fillRectangle(session, 0, 0, 40, 20, '#00ffffff');
    api.popBlendLayer(session);
    api.pushBlendLayer(session, .5, 5, false); // DestinationIn at half opacity
    api.popBlendLayer(session);
    api.pushBlendLayer(session, 1, 2, false); // Destination draws nothing
    api.popBlendLayer(session);
    assert.deepEqual(composites, [['multiply', 1], ['destination-in', .5]]);
    // Bounded: local 40x20 under scale(1.5, 2) is device 60x40, padded by 2px and clamped at the origin.
    assert.ok(calls.some(call => call[0] === 'rect' && call[1] === 0 && call[2] === 0 && call[3] === 62 && call[4] === 42));
    assert.equal(api.getDiagnostics().activeStagingSurfaces, before);
    assert.throws(() => api.pushBlendLayer(session, 1, 99, false), /Invalid blend layer/);
    assert.throws(() => api.popBlendLayer(session), /No blend layer/);
    api.end(session);
});

test('cached layers record once, replay while the epoch matches and record again on a scale change', () => {
    const { canvas, ctx, calls } = fixture();
    const session = api.begin(canvas, 1, 1, 150, 100);
    assert.equal(api.tryDrawCachedLayer(session, 7, 1, 1), false);
    assert.equal(api.tryDrawCachedLayerWithReason(session, 7, 1, 1), 1, 'Missing backend resource.');
    api.pushCachedLayer(session, 7, 1, 1, 0, 0, 40, 20, 1e9);
    api.fillRectangle(session, 0, 0, 40, 20, '#ff0000ff');
    api.popCachedLayer(session);
    // Recorded at the fixture's device scale (1.5, 2): a 60x40 canvas, drawn back into the local 40x20 rectangle.
    assert.deepEqual(calls.filter(call => call[0] === 'newOffscreenCanvas').at(-1), ['newOffscreenCanvas', 60, 40]);
    const fills = calls.filter(call => call[0] === 'fillRect').length;
    assert.equal(api.tryDrawCachedLayer(session, 7, 1, 1), true, 'Same epoch replays.');
    assert.equal(calls.filter(call => call[0] === 'fillRect').length, fills, 'Replay does not paint the subtree.');
    assert.deepEqual(calls.filter(call => call[0] === 'drawImage').at(-1).slice(2), [0, 0, 40, 20]);
    assert.equal(api.tryDrawCachedLayer(session, 7, 2, 1), false, 'A newer epoch records again.');
    assert.equal(api.tryDrawCachedLayerWithReason(session, 7, 2, 1), 2);
    assert.equal(api.tryDrawCachedLayerWithReason(session, 7, 1, 2), 3);
    ctx.getTransform = () => ({ a: 3, b: 0, c: 0, d: 2, e: 0, f: 0 });
    assert.equal(api.tryDrawCachedLayer(session, 7, 1, 1), false, 'A device-scale change records again (stays sharp).');
    assert.equal(api.tryDrawCachedLayerWithReason(session, 7, 1, 1), 4);
    api.releaseCachedLayer(7);
    assert.equal(api.getCachedLayerCount(), 0);
    api.end(session);
});


test('retired and abandoned Canvas recordings cannot retain pixel storage or staging counters',()=>{
    const {canvas,calls}=fixture();const initial=api.getDiagnostics().activeStagingSurfaces;
    let s=api.begin(canvas,1,1,150,100);
    api.pushCachedLayer(s,904,1,1,0,0,40,20,1e9);
    api.fillRectangle(s,0,0,40,20,'red');api.popCachedLayer(s,false);
    assert.equal(api.tryDrawCachedLayer(s,904,1,1),false);
    assert.equal(api.getDiagnostics().activeStagingSurfaces,initial);
    api.pushCachedLayer(s,904,2,1,0,0,40,20,1e9);api.popCachedLayer(s);
    assert.equal(api.getCachedLayerCount(),1);api.releaseCachedLayer(904);assert.equal(api.getCachedLayerCount(),0);
    api.end(s);
    s=api.begin(canvas,1,1,150,100);api.pushCachedLayer(s,905,1,1,0,0,40,20,1e9);
    api.end(s);assert.equal(api.getDiagnostics().activeStagingSurfaces,initial);
    assert.equal(api.getCachedLayerCount(),0,'Abandoned paint scopes publish no cached bitmap.');
});

// The line box is unchanged: glyph ink must honor its published baseline,
// including the leading used by Input's explicit 22/24px line heights.
test('retained text uses alphabetic baselines for fill and stroke at every line height', () => {
    for (const lineHeight of [10, 22, 96]) {
        const { canvas, ctx, calls } = fixture(); const s = api.begin(canvas, 1, 1, 200, 160);
        const layout = api.createTextLayout(s, 'Mg', 'sans-serif', 10, false, false,
            100, 160, 0, 0, 0, 1, 0, lineHeight, 'en');
        try {
            assert.equal(layout.lines[0].baseline, (lineHeight - 10) / 2 + 8);
            api.drawTextLayout(s, layout, 7, 5, 'white');
            assert.equal(ctx.textBaseline, 'alphabetic');
            assert.deepEqual(calls.filter(c => c[0] === 'fillText').at(-1),
                ['fillText', 'Mg', 7, 5 + (lineHeight - 10) / 2 + 8]);
            api.strokeTextLayout(s, layout, 7, 5, 'white', 1, 0, 0, 4, 0, []);
            assert.deepEqual(calls.filter(c => c[0] === 'strokeText').at(-1),
                ['strokeText', 'Mg', 7, 5 + (lineHeight - 10) / 2 + 8]);
        } finally { api.disposeTextLayout(layout); api.end(s); }
    }
});

test('ink bounds reuse the advance measurement and stay outside numeric caret geometry', () => {
    const {canvas,ctx}=fixture(),s=api.begin(canvas,1,1,200,100), measured=[];
    ctx.measureText=text=>{
        measured.push(text);const width=[...text].length*20;
        return {width,actualBoundingBoxLeft:6,actualBoundingBoxRight:width+12,
            actualBoundingBoxAscent:text==='Mg'?16:32,actualBoundingBoxDescent:8};
    };
    const output=new Float64Array(13),layout=api.createTextLayout(s,'j😀','Arial',14,false,false,200,48,0,0,0,1,0,48,'en',null,output);
    try {
        assert.deepEqual(measured,['Mg','j😀'],'Ink capture must not remeasure the final text.');
        const line=layout.lines[0];assert.equal(layout.fontScale,2);
        assert.equal(line.width,20);assert.equal(line.inkLeft,-3);assert.equal(line.inkRight,26);
        assert.equal(line.rasterAscent,16,'Accent ink can extend above the sample ascent.');
        assert.ok(line.rasterHeight>=line.rasterAscent+4);
        assert.equal(output[9],20,'Wire/caret width is the advance, not the ink extent.');
        assert.equal(output[11],line.baseline);
    } finally {api.disposeTextLayout(layout);api.end(s);}
});

test('wrapped and ellipsized lines retain the final shaped ink extents', () => {
    const {canvas,ctx}=fixture(),s=api.begin(canvas,1,1,200,160);
    ctx.measureText=text=>({width:[...text].length*10,actualBoundingBoxLeft:2,
        actualBoundingBoxRight:[...text].length*10+4,actualBoundingBoxAscent:12,actualBoundingBoxDescent:3});
    for(const [wrap,trim] of [[1,0],[0,1],[1,1]]) {
        const layout=api.createTextLayout(s,'one two three four','Arial',14,false,false,45,44,wrap,0,trim,1,2,22,'en');
        try {
            assert.ok(layout.lines.length>0);
            for(const line of layout.lines) {
                assert.equal(line.inkLeft,-2);assert.equal(line.inkRight,line.width+4);
                assert.equal(line.rasterAscent,12);
            }
        } finally {api.disposeTextLayout(layout);}
    }
    api.end(s);
});

test('fontBoundingBox vertical metrics prevent CJK top clipping and preserve baseline centering', () => {
    const { canvas, ctx, calls } = fixture();
    const s = api.begin(canvas, 1, 1, 200, 160);
    ctx.measureText = text => text === 'Mg'
        ? { width: 20, actualBoundingBoxAscent: 10, actualBoundingBoxDescent: 3, fontBoundingBoxAscent: 15, fontBoundingBoxDescent: 5 }
        : { width: 56, actualBoundingBoxAscent: 12, actualBoundingBoxDescent: 2, fontBoundingBoxAscent: 15, fontBoundingBoxDescent: 5, actualBoundingBoxLeft: 0, actualBoundingBoxRight: 56 };
    const natural = api.createTextLayout(s, '搜索组件', 'Alibaba PuHuiTi 3.0', 14, false, false, 120, 100, 0, 0, 0, 1, 0, 0, 'zh-CN');
    const fixed = api.createTextLayout(s, '搜索组件', 'Alibaba PuHuiTi 3.0', 14, false, false, 120, 100, 0, 0, 0, 1, 0, 22, 'zh-CN');
    try {
        assert.equal(natural.height, 20);
        assert.equal(natural.lines[0].baseline, 15);
        assert.equal(fixed.height, 22);
        assert.equal(fixed.lines[0].baseline, 16);
        const clipsBefore = calls.filter(c => c[0] === 'clip').length;
        api.drawTextLayout(s, natural, 10, 10, '#ffffffff');
        assert.equal(calls.filter(c => c[0] === 'clip').length, clipsBefore, 'CJK ink inside font box must not trigger top/box clip.');
        assert.deepEqual(calls.filter(c => c[0] === 'fillText').at(-1), ['fillText', '搜索组件', 10, 25]);
    } finally {
        api.disposeTextLayout(natural);
        api.disposeTextLayout(fixed);
        api.end(s);
    }
});
