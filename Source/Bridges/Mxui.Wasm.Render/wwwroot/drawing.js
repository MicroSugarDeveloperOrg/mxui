let startupPresented = false;
// A submitted, connected surface is required. Offscreen exports never dismiss
// the document's loading screen, and this does not select a rendering context.
export function notifyFirstFrame(canvas) {
    if (startupPresented || canvas?.isConnected !== true || !(canvas.width > 0 && canvas.height > 0) || typeof document === 'undefined') return;
    startupPresented = true;
    requestAnimationFrame(() => document.dispatchEvent(new Event('mxui:first-frame')));
}

// Same affine sampling policy as DrawingGlyphBitmapPlacement.RasterScale.
export function glyphRasterScale(matrix, dpiX, dpiY) {
    const [a,b,c,d]=matrix, x=Math.hypot(a,b), y=Math.hypot(c,d);
    const shear=Math.sqrt(1+Math.min(1,Math.abs(a/x*c/y+b/x*d/y)));
    const bucket=(value,dpi)=> {
        if(!Number.isFinite(value)||!(value>0)||!Number.isFinite(dpi)||!(dpi>0))throw new Error('Invalid glyph raster scale.');
        return value<=dpi*1.000001?dpi:Math.ceil(value*8)/8;
    };
    return [bucket(x*shear,dpiX),bucket(y*shear,dpiY)];
}
const diagnostics = {
    activeSessions: 0, activeStagingSurfaces: 0, activeImageData: 0,
    activeTextLayouts: 0, peakActiveStagingSurfaces: 0, totalSessions: 0,
    totalStagingSurfaces: 0, totalTextLayouts: 0, totalCommandBatches: 0, totalBatchedCommands: 0
};

export function getDiagnostics() { return { ...diagnostics }; }

// The LLVM runtime may place the .NET buffer at a four-byte-aligned address.
// Use a byte MemoryView and interpret its Float64 values only in aligned memory.
export function readDoublePacket(session, view) {
    if (view instanceof Float64Array) return view;
    const { byteLength } = view;
    const count = byteLength / Float64Array.BYTES_PER_ELEMENT;
    if (!Number.isInteger(count)) throw new Error('Invalid drawing command memory.');
    const rawBytes = view instanceof Uint8Array;
    if (rawBytes && view.byteOffset % Float64Array.BYTES_PER_ELEMENT === 0)
        return new Float64Array(view.buffer, view.byteOffset, count);
    const scratch = session.commandScratch;
    const values = scratch?.length >= count ? scratch : (session.commandScratch = new Float64Array(count));
    const bytes = new Uint8Array(values.buffer, 0, byteLength);
    if (rawBytes) bytes.set(view);
    else view.copyTo(bytes);
    return values.subarray(0, count);
}

export function executeCommandsWithText(session, view, layouts) {
    executeCommands(session, view, layouts);
}

const _colorCache = new Map();
const _roundedRectCache = new Map();
const _textSpriteCache = new Map();
let _textSpriteBytes = 0;
let _nextSessionId = 1;
const MaxTextSpriteEntries = 256;
const MaxTextSpriteBytes = 16 * 1024 * 1024;
function evictOldestTextSprite() {
    const oldestKey = _textSpriteCache.keys().next().value;
    if (oldestKey === undefined) return;
    const entry = _textSpriteCache.get(oldestKey);
    _textSpriteCache.delete(oldestKey);
    if (entry) {
        _textSpriteBytes -= entry.bytes;
        if (entry.layout._sprite === entry) entry.layout._sprite = null;
        entry.canvas.width = entry.canvas.height = 0;
    }
}
function releaseTextSprite(layout) {
    const entry = layout._sprite;
    if (!entry) return;
    layout._sprite = null;
    if (_textSpriteCache.delete(entry.cacheKey)) _textSpriteBytes -= entry.bytes;
    entry.canvas.width = entry.canvas.height = 0;
}
const potentialColorEmoji = /\p{Emoji_Presentation}|\p{Extended_Pictographic}|[\ufe0f\u20e3]/u;
export function mayContainColorEmoji(text) { return potentialColorEmoji.test(text); }

// GPU text accepts CSS ink from direct JS callers as well as packed managed
// colors. Resolve names once through the browser, including transparent ink.
let inkProbe;
function glyphInk(value) {
    if (typeof value !== 'string' || /^#[0-9a-f]{8}$/i.test(value)) return value;
    if (!CSS.supports('color', value)) throw new Error('Invalid GPU color.');
    if (!inkProbe) {
        const canvas = document.createElement('canvas');
        canvas.width = canvas.height = 1;
        inkProbe = canvas.getContext('2d', {willReadFrequently:true});
        inkProbe.globalCompositeOperation = 'copy';
    }
    inkProbe.fillStyle = value;
    if (/^#[0-9a-f]{6}$/i.test(inkProbe.fillStyle)) return inkProbe.fillStyle + 'ff';
    inkProbe.fillRect(0,0,1,1);
    return '#' + Array.from(inkProbe.getImageData(0,0,1,1).data, c => c.toString(16).padStart(2,'0')).join('');
}

export function decodeColor(value) {
    if (typeof value === "string") return glyphInk(value);
    const key = value >>> 0;
    let css = _colorCache.get(key);
    if (css !== undefined) return css;
    css = '#' + (((key & 255) << 24 | (key & 65280) << 8 |
        (key >>> 8 & 65280) | key >>> 24) >>> 0).toString(16).padStart(8, '0');
    if (_colorCache.size >= 256) _colorCache.delete(_colorCache.keys().next().value);
    _colorCache.set(key, css);
    return css;
}
function paintState(session) {
    let state = session._ps;
    if (!state) {
        state = {
            fill: null, stroke: null,
            font: null, lang: undefined, fontStretch: null, letterSpacing: null,
            fontKerning: null, textBaseline: null, textAlign: null, direction: null,
            dashEmpty: false,
            stack: []
        };
        session._ps = state;
    }
    return state;
}
function resetPaintState(state) {
    state.fill = state.stroke = null;
    state.font = state.fontStretch = state.letterSpacing = null;
    state.fontKerning = state.textBaseline = state.textAlign = state.direction = null;
    state.lang = undefined;
    state.dashEmpty = false;
}
function pushPaintState(state) {
    state.stack.push(
        state.fill, state.stroke,
        state.font, state.lang, state.fontStretch, state.letterSpacing,
        state.fontKerning, state.textBaseline, state.textAlign, state.direction,
        state.dashEmpty);
}
function popPaintState(state) {
    const s = state.stack;
    if (s.length >= 11) {
        state.dashEmpty = s.pop();
        state.direction = s.pop();
        state.textAlign = s.pop();
        state.textBaseline = s.pop();
        state.fontKerning = s.pop();
        state.letterSpacing = s.pop();
        state.fontStretch = s.pop();
        state.lang = s.pop();
        state.font = s.pop();
        state.stroke = s.pop();
        state.fill = s.pop();
    } else {
        resetPaintState(state);
    }
}
function snapshotPaintState(state) {
    return [
        state.fill, state.stroke,
        state.font, state.lang, state.fontStretch, state.letterSpacing,
        state.fontKerning, state.textBaseline, state.textAlign, state.direction,
        state.dashEmpty
    ];
}
function restorePaintSnapshot(state, snap) {
    if (!snap) { resetPaintState(state); return; }
    [
        state.fill, state.stroke,
        state.font, state.lang, state.fontStretch, state.letterSpacing,
        state.fontKerning, state.textBaseline, state.textAlign, state.direction,
        state.dashEmpty
    ] = snap;
}
function setFillColor(session, ctx, color) {
    const state = paintState(session);
    if (state.fill !== color) {
        ctx.fillStyle = color;
        state.fill = color;
    }
}
function setStrokeColor(session, ctx, color) {
    const state = paintState(session);
    if (state.stroke !== color) {
        ctx.strokeStyle = color;
        state.stroke = color;
    }
}
function setEmptyLineDash(session, ctx) {
    const state = paintState(session);
    if (!state.dashEmpty) {
        ctx.setLineDash([]);
        ctx.lineDashOffset = 0;
        state.dashEmpty = true;
    }
}
function invalidateFillColor(session) {
    const state = session._ps;
    if (state) state.fill = null;
}
function invalidateTextState(session) {
    const state = session._ps;
    if (!state) return;
    state.font = state.fontStretch = state.letterSpacing = null;
    state.fontKerning = state.textBaseline = state.textAlign = state.direction = null;
    state.lang = undefined;
}

export function executeCommands(session, view, layouts) {
    context(session);
    const data = readDoublePacket(session, view);
    diagnostics.totalCommandBatches++;
    const lengths = [0, 0, 6, 4, 5, 5, 6];
    for (let cursor = 0; cursor < data.length;) {
        const operation = data[cursor++], length = data[cursor++];
        if (!Number.isInteger(length) || length < 0 || cursor + length > data.length)
            throw new Error('Truncated drawing command packet.');
        const base = cursor; cursor += length;
        if (operation <= 6 ? lengths[operation] !== length :
            operation === 7 ? (length < 1 || (length - 1) % 7 !== 0) :
            operation === 8 ? (length < 5 || (length - 5) % 7 !== 0) :
            operation === 9 ? length !== 4 :
            operation === 10 ? length !== 6 :
            operation === 11 ? length !== 7 :
            operation === 13 ? (length < 2 || (length - 2) % 7 !== 0) :
            operation === 14 ? (length < 6 || (length - 6) % 7 !== 0) :
            operation === 15 || operation === 16 ? length !== 1 :
            operation === 17 ? (length < 12 || (length - 8) % 2 !== 0) :
            operation === 18 ? (length < 14 || (length - 10) % 2 !== 0) :
            operation === 19 ? (length < 15 || !Number.isInteger(data[base + 10]) || data[base + 10] < 2 || length - 11 - data[base + 10] * 2 < 0 || (length - 11 - data[base + 10] * 2) % 7 !== 0) :
            operation === 20 ? (length < 17 || !Number.isInteger(data[base + 12]) || data[base + 12] < 2 || length - 13 - data[base + 12] * 2 < 0 || (length - 13 - data[base + 12] * 2) % 7 !== 0) :
            operation === 21 ? length !== 5 :
            operation === 22 ? length !== 1 :
            true)
            throw new Error('Invalid drawing command length.');
        switch (operation) {
            case 0: save(session); break;
            case 1: restore(session); break;
            case 2: transform(session, data[base], data[base + 1], data[base + 2], data[base + 3], data[base + 4], data[base + 5]); break;
            case 3: clip(session, data[base], data[base + 1], data[base + 2], data[base + 3]); break;
            case 4: fillRectangle(session, data[base], data[base + 1], data[base + 2], data[base + 3], decodeColor(data[base + 4])); break;
            case 5: fillEllipse(session, data[base], data[base + 1], data[base + 2], data[base + 3], decodeColor(data[base + 4])); break;
            case 6: drawLine(session, data[base], data[base + 1], data[base + 2], data[base + 3], decodeColor(data[base + 4]), data[base + 5]); break;
            case 7: clipPath(session, data.subarray(base + 1, cursor), data[base] !== 0); break;
            case 8: drawPath(session, data.subarray(base + 5, cursor), decodeColor(data[base]), data[base + 1] !== 0, data[base + 2], data[base + 3], data[base + 4]); break;
            case 9: {
                const layoutIndex = data[base];
                if (!Number.isInteger(layoutIndex) || layoutIndex < 0 || !layouts || layoutIndex >= layouts.length || !layouts[layoutIndex])
                    throw new Error('Invalid text layout command resource.');
                drawTextLayout(session, layouts[layoutIndex], data[base + 1], data[base + 2], decodeColor(data[base + 3])); break;
            }
            case 10: fillRoundedRectangle(session, data[base], data[base + 1], data[base + 2], data[base + 3], data[base + 4], decodeColor(data[base + 5])); break;
            case 11: strokeRoundedRectangle(session, data[base], data[base + 1], data[base + 2], data[base + 3], data[base + 4], data[base + 5], decodeColor(data[base + 6])); break;
            case 13: clipPathCached(session, data[base], data.subarray(base + 2, cursor), data[base + 1] !== 0); break;
            case 14: drawPathCached(session, data[base], data.subarray(base + 6, cursor), decodeColor(data[base + 1]), data[base + 2] !== 0, data[base + 3], data[base + 4], data[base + 5]); break;
            case 15: pushOpacity(session); break;
            case 16: popOpacity(session, data[base]); break;
            case 17: fillLinearGradientRectangleNumeric(session, data[base], data[base + 1], data[base + 2], data[base + 3], data[base + 4], data[base + 5], data[base + 6], data[base + 7], data, base + 8, cursor); break;
            case 18: fillRadialGradientRectangleNumeric(session, data[base], data[base + 1], data[base + 2], data[base + 3], data[base + 4], data[base + 5], data[base + 6], data[base + 7], data[base + 8], data[base + 9], data, base + 10, cursor); break;
            case 19: {
                const stopsEnd = base + 11 + data[base + 10] * 2;
                fillLinearGradientPathNumeric(session, data[base], data.subarray(stopsEnd, cursor), data[base + 1] !== 0, data[base + 2], data[base + 3], data[base + 4], data[base + 5], data[base + 6], data[base + 7], data[base + 8], data[base + 9], data, base + 11, stopsEnd);
                break;
            }
            case 20: {
                const stopsEnd = base + 13 + data[base + 12] * 2;
                fillRadialGradientPathNumeric(session, data[base], data.subarray(stopsEnd, cursor), data[base + 1] !== 0, data[base + 2], data[base + 3], data[base + 4], data[base + 5], data[base + 6], data[base + 7], data[base + 8], data[base + 9], data[base + 10], data[base + 11], data, base + 13, stopsEnd);
                break;
            }
            case 21: clipRoundedRectangle(session, data[base], data[base + 1], data[base + 2], data[base + 3], data[base + 4]); break;
            case 22: replayCachedLayer(session, data[base]); break;
            default: throw new Error('Unknown drawing command operation.');
        }
        diagnostics.totalBatchedCommands++;
    }
}

// Optional Canvas2D backend. Importing this module does not select a context.
// damage: null = full-frame repaint; [x, y, width, height] (logical units) = damage frame.
// Canvas pixels persist between RAFs, so a damage frame clears only the damaged band —
// pixels outside it are guaranteed unaffected: the managed SceneCuller skips only elements
// proven outside the damage region (the same contract WinForms/Android hosts live under).
// This canvas is never attached to a native host and cannot change its selected context type.
export function releaseSnapshotCanvas(canvas) { canvas.width = canvas.height = 0; }
export function createSnapshotCanvas(width, height) {
    if (!Number.isSafeInteger(width) || !Number.isSafeInteger(height) || width <= 0 || height <= 0)
        throw new RangeError('Snapshot dimensions must be positive integers.');
    // Use one rasterizer for fractional clips whether or not the page supports
    // OffscreenCanvas. Workers without a document still need the offscreen API.
    const canvas = typeof document !== 'undefined' ? document.createElement('canvas') : new OffscreenCanvas(width, height);
    canvas.width = width; canvas.height = height;
    return canvas;
}
export function readSnapshotPixels(canvas, destination) {
    const ctx = canvas.getContext('2d');
    if (!ctx) throw new Error('Snapshot Canvas2D unavailable.');
    const pixels = ctx.getImageData(0, 0, canvas.width, canvas.height).data;
    // A .NET MemoryView must not escape this synchronous call.
    // .NET Span<byte>'s MemoryView requires Uint8Array, not ImageData's Uint8ClampedArray.
    const bytes = new Uint8Array(pixels.buffer, pixels.byteOffset, pixels.byteLength);
    if (typeof destination.copyFrom === 'function') destination.copyFrom(bytes);
    else {
        if (destination.length !== pixels.length) throw new RangeError('Snapshot pixel length mismatch.');
        destination.set(bytes);
    }
}
export function begin(canvas, scaleX, scaleY, width, height, damage) {
    const ctx = canvas.getContext('2d');
    if (!ctx) throw new Error('Canvas2D unavailable: the canvas may already use another context type.');
    ctx.save();
    try {
        // Clear in physical coordinates before installing the logical drawing transform;
        // otherwise translucent effects accumulate on every hover/press repaint.
        // damage = [x, y, width, height]（逻辑单位）时为脏区帧；空数组/缺省 = 全帧。
        // .NET's double[] marshaller supplies Float64Array, not a JavaScript Array.
        // Clearing a full frame while the managed renderer culls to damage loses
        // unchanged text and controls on every hover/drag.
        const damageCount = (Array.isArray(damage) || ArrayBuffer.isView(damage)) ? damage.length : 0;
        const isDamageFrame = damageCount > 0 && damageCount % 4 === 0;
        const isRegionFrame = isDamageFrame && damageCount > 4;
        ctx.setTransform(1, 0, 0, 1, 0, 0);
        if (isRegionFrame) {
            const physicalClip = new Path2D();
            for (let i = 0; i < damageCount; i += 4) {
                // Managed regions already include the antialiasing margin and
                // are pixel-aligned. Round away conversion noise at fractional DPR.
                const left = Math.round(damage[i] * scaleX);
                const top = Math.round(damage[i + 1] * scaleY);
                const right = Math.round((damage[i] + damage[i + 2]) * scaleX);
                const bottom = Math.round((damage[i + 1] + damage[i + 3]) * scaleY);
                physicalClip.rect(left, top, right - left, bottom - top);
            }
            ctx.clip(physicalClip);
            ctx.clearRect(0, 0, canvas.width, canvas.height);
        } else if (isDamageFrame) {
            // The clear and the repaint must have the same clip. Padding the clear
            // without clipping it first erases pixels outside the promised damage.
            const physicalClip = new Path2D();
            physicalClip.rect(damage[0] * scaleX, damage[1] * scaleY, damage[2] * scaleX, damage[3] * scaleY);
            ctx.clip(physicalClip);
            // One physical pixel of padding: antialiased edges and fractional scaling leave
            // stale border rows exactly on the damage boundary otherwise.
            ctx.clearRect(Math.floor(damage[0] * scaleX) - 1, Math.floor(damage[1] * scaleY) - 1,
                Math.ceil(damage[2] * scaleX) + 2, Math.ceil(damage[3] * scaleY) + 2);
        } else {
            ctx.clearRect(0, 0, canvas.width, canvas.height);
        }
        ctx.setTransform(scaleX, 0, 0, scaleY, 0, 0);
        ctx.globalAlpha = 1;
        ctx.globalCompositeOperation = 'source-over';
        ctx.shadowColor = 'transparent';
        ctx.shadowBlur = ctx.shadowOffsetX = ctx.shadowOffsetY = 0;
        ctx.filter = 'none';
        ctx.setLineDash([]);
        ctx.lineDashOffset = 0;
        ctx.lineCap = 'butt';
        // Path2D avoids modifying the caller's current path (save/restore does not save it).
        const clip = new Path2D();
        if (isRegionFrame) clip.rect(0, 0, width, height); // The device-pixel clip already limits the union.
        else if (isDamageFrame) clip.rect(damage[0], damage[1], damage[2], damage[3]);
        else clip.rect(0, 0, width, height);
        ctx.clip(clip);
        diagnostics.activeSessions++;
        diagnostics.totalSessions++;
        const session = { ctx, ended: false, depth: 0, layers: [] };
        Object.defineProperties(session, {
            _sid: { value: _nextSessionId++ },
            _ps: { value: null, writable: true },
        });
        return session;
    } catch (error) {
        // Keep the initialization failure even if restoring a lost context also fails.
        try { ctx.restore(); } catch { }
        throw error;
    }
}

function context(session) {
    if (session.ended) throw new Error('Drawing session has ended.');
    return session.ctx;
}
export function end(session) {
    if (session.ended) return;
    session.ended = true;
    let failed = false;
    let firstError;
    const restoreState = () => {
        try { session.ctx.restore(); }
        catch (error) {
            // JavaScript may throw any value, including undefined or null.
            if (!failed) { failed = true; firstError = error; }
        }
    };
    try {
        while (session.layers.length) {
            const layerDepth = session.layers[session.layers.length - 1].depth;
            while (session.depth > layerDepth) { session.depth--; restoreState(); }
            session.ctx = session.layers.pop().parent;
            diagnostics.activeStagingSurfaces--;
        }
        while (session.depth > 0) { session.depth--; restoreState(); }
        restoreState(); // The state saved by begin, outside the explicit scopes.
    } finally { session.commandScratch = null; session._ps = null; diagnostics.activeSessions--; }
    if (failed) throw firstError;
    session.ctx.canvas.setAttribute?.('data-mxui-cached-layers',String(cachedLayers.size));
    notifyFirstFrame(session.ctx.canvas);
}
export function save(session) {
    context(session).save();
    session.depth++;
    pushPaintState(paintState(session));
}
export function restore(session) {
    const ctx = context(session);
    if (session.depth === 0) throw new Error('No saved drawing state.');
    // DrawingStateStack consumes its scope before calling native restore. Match that rule:
    // a failed native restore must not cause this scope to be restored again at session end.
    session.depth--;
    ctx.restore();
    const state = session._ps;
    if (state) popPaintState(state);
}
function boundedLayer(parent, x, y, width, height) {
    if (![x, y, width, height].every(Number.isFinite) || width < 0 || height < 0)
        throw new RangeError('Invalid drawing effect bounds.');
    const m = parent.getTransform();
    const points = [
        [x, y], [x + width, y], [x, y + height], [x + width, y + height]
    ].map(([px, py]) => [m.a * px + m.c * py + m.e, m.b * px + m.d * py + m.f]);
    if (points.some(point => !point.every(Number.isFinite)))
        return { x: 0, y: 0, width: parent.canvas.width, height: parent.canvas.height };
    const left = Math.max(0, Math.floor(Math.min(...points.map(point => point[0])) - 2));
    const top = Math.max(0, Math.floor(Math.min(...points.map(point => point[1])) - 2));
    const right = Math.min(parent.canvas.width, Math.ceil(Math.max(...points.map(point => point[0])) + 2));
    const bottom = Math.min(parent.canvas.height, Math.ceil(Math.max(...points.map(point => point[1])) + 2));
    if (right <= left || bottom <= top) return { x: 0, y: 0, width: 1, height: 1 };
    return { x: left, y: top, width: right - left, height: bottom - top };
}
function pushLayer(session, kind, filter = null, bounds = null) {
    const parent = context(session);
    const rect = bounds ?? { x: 0, y: 0, width: parent.canvas.width, height: parent.canvas.height };
    const canvas = typeof OffscreenCanvas === 'function'
        ? new OffscreenCanvas(rect.width, rect.height)
        : Object.assign(document.createElement('canvas'), { width: rect.width, height: rect.height });
    const layer = canvas.getContext('2d');
    if (!layer) throw new Error('Canvas2D effect layer unavailable.');
    const transform = parent.getTransform();
    if (bounds === null) layer.setTransform(transform);
    else layer.setTransform(transform.a, transform.b, transform.c, transform.d,
        transform.e - rect.x, transform.f - rect.y);
    const state = paintState(session);
    session.layers.push({ parent, canvas, depth: session.depth, kind, filter, x: rect.x, y: rect.y, paintSnapshot: snapshotPaintState(state) });
    session.ctx = layer;
    resetPaintState(state);
    diagnostics.activeStagingSurfaces++;
    diagnostics.totalStagingSurfaces++;
    diagnostics.peakActiveStagingSurfaces = Math.max(diagnostics.peakActiveStagingSurfaces, diagnostics.activeStagingSurfaces);
}
export function pushOpacity(session) { pushLayer(session, 'opacity'); }
export function pushTextMask(session,x,y,width,height) {
    if(![x,y,width,height].every(Number.isFinite)||width<0||height<0)throw new Error('Invalid text paint bounds.');
    const area=boundedLayer(context(session),x,y,width,height);
    if(area.width*area.height>4*1024*1024)throw new Error('Text paint mask exceeds its 4-megapixel budget.');
    pushLayer(session,'text-paint',null,area);
}
export function beginTextMask(session) { requireTopLayer(session,'text-paint');pushLayer(session,'text-alpha'); }
export function popTextMask(session) {
    const alpha=requireTopLayer(session,'text-alpha');session.layers.pop();session.ctx=alpha.parent;
    const state = paintState(session); restorePaintSnapshot(state, alpha.paintSnapshot); diagnostics.activeStagingSurfaces--;
    const paint=requireTopLayer(session,'text-paint'), ink=context(session);
    ink.save();
    try{ink.setTransform(1,0,0,1,0,0);ink.globalCompositeOperation='destination-in';ink.drawImage(alpha.canvas,0,0);}
    finally{ink.restore();}
    session.layers.pop();session.ctx=paint.parent;restorePaintSnapshot(state, paint.paintSnapshot);diagnostics.activeStagingSurfaces--;
    paint.parent.save();
    try{paint.parent.setTransform(1,0,0,1,0,0);paint.parent.drawImage(paint.canvas,paint.x,paint.y);}
    finally{paint.parent.restore();}
}
function requireTopLayer(session, kind) {
    context(session);
    const top = session.layers.at(-1);
    if (!top || top.kind !== kind) throw new Error(`No ${kind} layer.`);
    if (session.depth !== top.depth) throw new Error(`${kind} layers must close after nested drawing states.`);
    return top;
}
export function popOpacity(session, opacity) {
    requireTopLayer(session, 'opacity');
    const entry = session.layers.pop();
    session.ctx = entry.parent;
    restorePaintSnapshot(paintState(session), entry.paintSnapshot);
    diagnostics.activeStagingSurfaces--;
    const parent = entry.parent;
    parent.save();
    try {
        parent.setTransform(1, 0, 0, 1, 0, 0);
        parent.globalAlpha = opacity;
        parent.drawImage(entry.canvas, 0, 0);
    } finally { parent.restore(); }
}
function hasNativeFilter(context) {
    for (let owner = context; owner !== null; owner = Object.getPrototypeOf(owner)) {
        const property = Object.getOwnPropertyDescriptor(owner, 'filter');
        if (property) return typeof property.get === 'function' && typeof property.set === 'function';
    }
    return false;
}
export function pushRasterEffect(session, filter, bounded = false,
    x = 0, y = 0, width = 0, height = 0, budgetBytes = Number.MAX_SAFE_INTEGER) {
    const parent = context(session);
    if (!hasNativeFilter(parent)) throw new Error('Canvas2D filter is unavailable on this browser.');
    const previous = parent.filter;
    try {
        parent.filter = filter;
        if (parent.filter === 'none' || (parent.filter === previous && previous !== filter))
            throw new Error(`Canvas2D rejected effect filter '${filter}'.`);
    } finally { parent.filter = previous; }
    const rect = bounded ? boundedLayer(parent, x, y, width, height) :
        { x: 0, y: 0, width: parent.canvas.width, height: parent.canvas.height };
    if (rect.width * rect.height * 8 > budgetBytes)
        throw new Error('Drawing effect layer budget exceeded.');
    pushLayer(session, 'raster', filter, bounded ? rect : null);
}
function popLayerEntry(session, kind) {
    const entry = requireTopLayer(session, kind);
    session.layers.pop();
    session.ctx = entry.parent;
    restorePaintSnapshot(paintState(session), entry.paintSnapshot);
    diagnostics.activeStagingSurfaces--;
    return entry;
}
export function popRasterEffect(session) {
    const entry = popLayerEntry(session, 'raster');
    const parent = entry.parent;
    parent.save();
    try {
        parent.setTransform(1, 0, 0, 1, 0, 0);
        parent.filter = entry.filter;
        parent.drawImage(entry.canvas, entry.x, entry.y);
    } finally { parent.restore(); }
}
export function transform(session, a, b, c, d, e, f) { context(session).transform(a, b, c, d, e, f); }
export function clip(session, x, y, width, height) {
    const path = new Path2D();
    path.rect(x, y, width, height);
    context(session).clip(path);
}
function roundedRectPath(x, y, width, height, radius) {
    const r = Math.min(Math.max(radius, 0), width / 2, height / 2);
    const ctor = globalThis.Path2D;
    const cacheKey = `${x},${y},${width},${height},${r}`;
    const cached = _roundedRectCache.get(cacheKey);
    if (cached && cached.ctor === ctor) return cached.path;
    const path = new ctor();
    if (r > 0 && typeof path.roundRect === 'function') path.roundRect(x, y, width, height, r);
    else if (r > 0) {
        const right = x + width, bottom = y + height, c = r * 0.44771525016920655;
        path.moveTo(x + r, y); path.lineTo(right - r, y);
        path.bezierCurveTo(right - c, y, right, y + c, right, y + r);
        path.lineTo(right, bottom - r);
        path.bezierCurveTo(right, bottom - c, right - c, bottom, right - r, bottom);
        path.lineTo(x + r, bottom);
        path.bezierCurveTo(x + c, bottom, x, bottom - c, x, bottom - r);
        path.lineTo(x, y + r);
        path.bezierCurveTo(x, y + c, x + c, y, x + r, y);
        path.closePath();
    } else path.rect(x, y, width, height);
    if (width >= 0 && height >= 0) {
        if (_roundedRectCache.size >= 256) _roundedRectCache.delete(_roundedRectCache.keys().next().value);
        _roundedRectCache.set(cacheKey, { ctor, path });
    }
    return path;
}
function clipRoundedRectangle(session, x, y, width, height, radius) {
    context(session).clip(roundedRectPath(x, y, width, height, radius));
}
function fillRoundedRectangle(session, x, y, width, height, radius, color) {
    const ctx = context(session);
    setFillColor(session, ctx, color);
    if (radius <= 0) { ctx.fillRect(x, y, width, height); return; }
    ctx.fill(roundedRectPath(x, y, width, height, radius));
}
function strokeRoundedRectangle(session, x, y, width, height, radius, lineWidth, color) {
    const ctx = context(session);
    setStrokeColor(session, ctx, color);
    ctx.lineWidth = lineWidth;
    ctx.lineCap = 'butt';
    ctx.lineJoin = 'round';
    setEmptyLineDash(session, ctx);
    if (radius <= 0 && typeof ctx.strokeRect === 'function') { ctx.strokeRect(x, y, width, height); return; }
    ctx.stroke(roundedRectPath(x, y, width, height, radius));
}
export function fillRectangle(session, x, y, width, height, color) {
    const ctx = context(session);
    setFillColor(session, ctx, color);
    ctx.fillRect(x, y, width, height);
}
export function fillEllipse(session, x, y, width, height, color) {
    const ctx = context(session);
    const path = new Path2D();
    path.ellipse(x + width / 2, y + height / 2, width / 2, height / 2, 0, 0, 2 * Math.PI);
    setFillColor(session, ctx, color);
    ctx.fill(path);
}
export function drawLine(session, x1, y1, x2, y2, color, width) {
    const ctx = context(session);
    const path = new Path2D();
    path.moveTo(x1, y1);
    path.lineTo(x2, y2);
    setStrokeColor(session, ctx, color);
    ctx.lineWidth = width;
    ctx.lineCap = 'butt';
    setEmptyLineDash(session, ctx);
    ctx.stroke(path);
}
// ---- 解码图片的跨帧上传缓存（2026-10-01）----
// rgba 以 MemoryView 编组：Uint8Array 视图直接架在 wasm 堆上，零拷贝过界（此前每个像素
// 字节被编成一个 JS Number —— 1MB 图片一帧就是百万级 Number 垃圾）。putImageData 内部
// 对 ImageData 做快照，视图只在调用期间有效没有问题。
// token 是按托管 DrawingImage 实例铸造的opaque对象：WeakMap 条目随 token 失活，缓存
// 生命周期自动跟随托管图片，不需要清扫器。命中帧完全跳过 putImageData 与新画布分配。
const _imageCache = new WeakMap();
export function createImageToken() { return {}; }
export function drawExternalImage(session, image, sx, sy, sw, sh, x, y, width, height) {
    const ctx = context(session), source = image.source ?? image;
    ctx.drawImage(source, sx, sy, sw, sh, x, y, width, height);
    return true;
}

export function drawImage(session, token, rgba, imageWidth, imageHeight, sourceX, sourceY, sourceWidth, sourceHeight,
    destinationX, destinationY, destinationWidth, destinationHeight, smoothing) {
    const ctx = context(session);
    const surface = imageSurface(token, rgba, imageWidth, imageHeight);
    try {
        if (token && sourceX >= 0 && sourceY >= 0 && sourceWidth > 0 && sourceHeight > 0 &&
            sourceX + sourceWidth <= imageWidth && sourceY + sourceHeight <= imageHeight &&
            destinationWidth > 0 && destinationHeight > 0) {
            ctx.imageSmoothingEnabled = smoothing;
            ctx.drawImage(surface, sourceX, sourceY, sourceWidth, sourceHeight,
                destinationX, destinationY, destinationWidth, destinationHeight);
            return;
        }
        ctx.save();
        try {
            ctx.imageSmoothingEnabled = smoothing;
            const clip = new Path2D();
            clip.rect(destinationX, destinationY, destinationWidth, destinationHeight);
            ctx.clip(clip);
            ctx.translate(destinationX, destinationY);
            ctx.scale(destinationWidth / sourceWidth, destinationHeight / sourceHeight);
            ctx.translate(-sourceX, -sourceY);
            ctx.drawImage(surface, 0, 0);
        } finally { ctx.restore(); }
    } finally { if (!token) releaseImageSurface(); }
}
// A Canvas2D session borrows the Wasm span for this call only. Keep the
// staging pixels and canvas per output canvas, including across partial frames.
const rasterFrames = new WeakMap();
export function drawRasterFrame(session, rgba, width, height, rowBytes) {
    const ctx = context(session);
    const packed = width * 4;
    const length = (height - 1) * rowBytes + packed;
    if (width <= 0 || height <= 0 || rowBytes < packed || rgba.byteLength !== length)
        throw new RangeError('Invalid raster frame storage.');
    let frame = rasterFrames.get(ctx.canvas);
    if (!frame || frame.surface.width !== width || frame.surface.height !== height || frame.bytes.length !== length) {
        const surface = typeof OffscreenCanvas === 'function'
            ? new OffscreenCanvas(width, height)
            : Object.assign(document.createElement('canvas'), { width, height });
        const staging = surface.getContext('2d');
        if (!staging) throw new Error('Canvas2D raster staging context is unavailable.');
        const bytes = new Uint8Array(length);
        const image = new ImageData(new Uint8ClampedArray(bytes.buffer, 0, packed * height), width, height);
        frame = { surface, staging, bytes, image };
        rasterFrames.set(ctx.canvas, frame);
    }

    const { bytes, image, staging, surface } = frame;
    if (ArrayBuffer.isView(rgba)) bytes.set(rgba);
    else rgba.copyTo(bytes);
    if (rowBytes !== packed)
        for (let y = 1; y < height; y++) bytes.copyWithin(y * packed, y * rowBytes, y * rowBytes + packed);
    const data = image.data;
    for (let i = 0; i < data.length; i += 4) {
        const alpha = data[i + 3];
        if (alpha === 255) continue;
        const scale = alpha === 0 ? 0 : 255 / alpha;
        data[i] = Math.round(data[i] * scale);
        data[i + 1] = Math.round(data[i + 1] * scale);
        data[i + 2] = Math.round(data[i + 2] * scale);
    }
    staging.putImageData(image, 0, 0);

    // putImageData ignores transforms and clipping. Present through drawImage
    // so the begin() clip still protects the pixels outside separated damage.
    ctx.save();
    try {
        ctx.setTransform(1, 0, 0, 1, 0, 0);
        ctx.drawImage(surface, 0, 0);
    } finally { ctx.restore(); }
}

function imageSurface(token, rgba, imageWidth, imageHeight) {
    if (token) {
        const cached = _imageCache.get(token);
        if (cached) return cached;
    }
    if (!rgba || rgba.byteLength === 0)
        throw new Error('Image pixels were not provided for an uncached image surface.');
    diagnostics.activeStagingSurfaces++;
    diagnostics.totalStagingSurfaces++;
    diagnostics.peakActiveStagingSurfaces = Math.max(diagnostics.peakActiveStagingSurfaces, diagnostics.activeStagingSurfaces);
    try {
        const surface = typeof OffscreenCanvas === 'function'
            ? new OffscreenCanvas(imageWidth, imageHeight)
            : Object.assign(document.createElement('canvas'), { width: imageWidth, height: imageHeight });
        const source = surface.getContext('2d');
        if (!source) throw new Error('Canvas2D image staging context is unavailable.');
        diagnostics.activeImageData++;
        try {
            // Span<byte> is marshalled as IMemoryView, not Uint8Array. It has no
            // .buffer/.byteOffset; reading those silently produced transparent pixels.
            // Copy only the first upload, while the short-lived memory view is valid.
            let pixels;
            if (ArrayBuffer.isView(rgba)) {
                pixels = new Uint8ClampedArray(rgba.buffer, rgba.byteOffset, rgba.byteLength);
            } else {
                const bytes = new Uint8Array(rgba.byteLength);
                rgba.copyTo(bytes);
                pixels = new Uint8ClampedArray(bytes.buffer);
            }
            source.putImageData(new ImageData(pixels, imageWidth, imageHeight), 0, 0);
        } finally { diagnostics.activeImageData--; }
        if (token) _imageCache.set(token, surface);   // 缓存面常驻：activeStagingSurfaces 不回落
        return surface;
    } catch (error) {
        diagnostics.activeStagingSurfaces--;
        throw error;
    }
}
function releaseImageSurface() { diagnostics.activeStagingSurfaces--; }
export function fillImageBrush(session, token, rgba, imageWidth, imageHeight, path, hasPath, evenOdd,
    boundsX, boundsY, boundsWidth, boundsHeight, tiles, smoothing) {
    const ctx = context(session);
    const surface = imageSurface(token, rgba, imageWidth, imageHeight);
    try {
        ctx.save();
        try {
            ctx.imageSmoothingEnabled = smoothing;
            if (hasPath) ctx.clip(createPath(path), evenOdd ? 'evenodd' : 'nonzero');
            const viewport = new Path2D();
            viewport.rect(boundsX, boundsY, boundsWidth, boundsHeight);
            ctx.clip(viewport);
            for (let i = 0; i < tiles.length; i += 10) {
                const [sx, sy, sw, sh, dx, dy, dw, dh, flipX, flipY] = tiles.slice(i, i + 10);
                ctx.save();
                try {
                    const tileClip = new Path2D();
                    tileClip.rect(dx, dy, dw, dh);
                    ctx.clip(tileClip);
                    ctx.translate(dx + (flipX ? dw : 0), dy + (flipY ? dh : 0));
                    ctx.scale((flipX ? -1 : 1) * dw / sw, (flipY ? -1 : 1) * dh / sh);
                    ctx.translate(sx === 0 ? 0 : -sx, sy === 0 ? 0 : -sy);
                    ctx.drawImage(surface, 0, 0);
                } finally { ctx.restore(); }
            }
        } finally { ctx.restore(); }
    } finally { if (!token) releaseImageSurface(); }
}
export function drawText(session, text, x, y, color, family, size, bold, italic) {
    const ctx = context(session);
    // Canvas's text origin is a baseline. 'top' turns it into the common layout-box origin.
    invalidateTextState(session);
    ctx.font = `${italic ? 'italic ' : ''}${typeof bold === 'boolean' ? (bold ? 'bold ' : '') : String(bold) + ' '}${size}px ${family || 'sans-serif'}`;
    ctx.fontKerning = 'normal';
    ctx.textBaseline = 'top';
    ctx.textAlign = 'left';
    setFillColor(session, ctx, color);
    ctx.fillText(text, x, y);
}
function setTextState(ctx, family, size, bold, italic, direction, typography = null, scale = 1) {
    ctx.font = `${italic ? 'italic ' : ''}${typeof bold === 'boolean' ? (bold ? 'bold ' : '') : String(bold) + ' '}${size}px ${family || 'sans-serif'}`;
    ctx.fontKerning = 'normal';
    ctx.textBaseline = 'top';
    ctx.textAlign = 'left';
    ctx.direction = ['inherit', 'ltr', 'rtl'][direction];
    applyTypography(ctx, typography, scale);
}
// Letter spacing (logical px, scaled with the raster font) and width class; features have no canvas API.
function parseTypography(value) {
    if (!value) return null;
    const [stretch, spacing] = value.split('|');
    return { stretch: stretch || 'normal', spacing: Number(spacing) || 0 };
}
function applyTypography(ctx, typography, scale = 1) {
    if ('fontStretch' in ctx) ctx.fontStretch = typography?.stretch ?? 'normal';
    if ('letterSpacing' in ctx) ctx.letterSpacing = `${(typography?.spacing ?? 0) * scale}px`;
}
const _segmenters = new Map();
function getSegmenter(language, granularity) {
    if (typeof Intl?.Segmenter !== 'function') return null;
    const key = granularity + '|' + (language || '');
    let instance = _segmenters.get(key);
    if (instance) return instance;
    instance = new Intl.Segmenter(language || undefined, { granularity });
    if (_segmenters.size >= 64) _segmenters.delete(_segmenters.keys().next().value);
    _segmenters.set(key, instance);
    return instance;
}
function segments(text, language, granularity) {
    const segmenter = getSegmenter(language, granularity);
    if (segmenter)
        return [...segmenter.segment(text)].map(value => ({ text: value.segment, index: value.index }));
    const result = [];
    let index = 0;
    for (const value of text) { result.push({ text: value, index }); index += value.length; }
    return result;
}
function measured(ctx, text, scale = 1) { return ctx.measureText(text).width / scale; }
// Keep ink overhang from the same measurement as the advance. Layout/caret
// geometry still uses width; bitmap painters must not clip ink to that advance.
function measuredRun(line, metrics, scale) {
    line.width = metrics.width / scale;
    line.inkLeft = Number.isFinite(metrics.actualBoundingBoxLeft) ? -metrics.actualBoundingBoxLeft / scale : 0;
    line.inkRight = Number.isFinite(metrics.actualBoundingBoxRight) ? metrics.actualBoundingBoxRight / scale : line.width;
    line.inkAscent = Number.isFinite(metrics.actualBoundingBoxAscent) ? metrics.actualBoundingBoxAscent / scale : 0;
    line.inkDescent = Number.isFinite(metrics.actualBoundingBoxDescent) ? metrics.actualBoundingBoxDescent / scale : 0;
    return line;
}
function measuredLineRun(ctx, paragraph, line, scale) {
    return measuredRun(line, ctx.measureText(nativeLine(paragraph, line.text, line.start)), scale);
}
function splitParagraphs(text) {
    const result = [];
    const breaks = /\r\n|\r|\n/g;
    let start = 0;
    for (let match = breaks.exec(text); match; match = breaks.exec(text)) {
        result.push({ text: text.slice(start, match.index), start });
        start = match.index + match[0].length;
    }
    result.push({ text: text.slice(start), start });
    return result;
}
function nativePrefix(paragraph, start) {
    if(start===paragraph.start||!paragraph.hasExplicitControls)return '';
    return (paragraph.nativeText ?? paragraph.text).slice(0,start-paragraph.start).replace(/[^\u202a-\u202e\u2066-\u2069]/gu,'');
}
function nativeLine(paragraph, text, start) {
    return nativePrefix(paragraph,start)+(paragraph.nativeText??paragraph.text).slice(start-paragraph.start,start-paragraph.start+text.length);
}
function measuredLine(ctx,paragraph,text,start,scale) { return measured(ctx,nativeLine(paragraph,text,start),scale); }
function graphemeLines(ctx, text, start, maxWidth, language, paragraph, scale) {
    const result = [];
    const segmenter = getSegmenter(language, 'grapheme');
    const iterable = segmenter ? segmenter.segment(text) : segments(text, language, 'grapheme');
    let value = '', valueStart = start, valueLength = 0;
    for (const part of iterable) {
        const seg = segmenter ? part.segment : part.text;
        const candidate = value + seg;
        if (value && measuredLine(ctx, paragraph, candidate, valueStart, scale) > maxWidth) {
            result.push(measuredLineRun(ctx, paragraph, { text: value, start: valueStart, length: valueLength }, scale));
            value = seg; valueStart = start + part.index; valueLength = seg.length;
        } else {
            if (!value) valueStart = start + part.index;
            value = candidate; valueLength += seg.length;
        }
    }
    if (value || text.length === 0)
        result.push(measuredLineRun(ctx, paragraph, { text: value, start: valueStart, length: valueLength }, scale));
    return result;
}
function wrapParagraph(ctx, paragraph, maxWidth, language, scale) {
    if (!Number.isFinite(maxWidth))
        return [measuredLineRun(ctx, paragraph, { text: paragraph.text, start: paragraph.start, length: paragraph.text.length }, scale)];
    if (paragraph.text.length === 0)
        return [{ text: '', start: paragraph.start, length: 0, width: 0 }];
    const result = [];
    let line = null;
    const flush = () => { if (line) result.push(line); line = null; };
    const segmenter = getSegmenter(language, 'word');
    const iterable = segmenter ? segmenter.segment(paragraph.text) : segments(paragraph.text, language, 'word');
    for (const part of iterable) {
        const seg = segmenter ? part.segment : part.text;
        const partStart = paragraph.start + part.index;
        const candidate = line ? line.text + seg : seg;
        const candidateMetrics = ctx.measureText(nativeLine(paragraph, candidate, line?.start ?? partStart));
        const candidateWidth = candidateMetrics.width / scale;
        if (candidateWidth <= maxWidth || !line) {
            if (!line && candidateWidth > maxWidth) {
                const split = graphemeLines(ctx, seg, partStart, maxWidth, language, paragraph, scale);
                result.push(...split.slice(0, -1));
                line = split.at(-1);
            } else {
                line = measuredRun({ text: candidate, start: line?.start ?? partStart,
                    length: (line?.length ?? 0) + seg.length }, candidateMetrics, scale);
            }
        } else {
            flush();
            const partMetrics = ctx.measureText(nativeLine(paragraph, seg, partStart));
            if (partMetrics.width / scale > maxWidth) {
                const split = graphemeLines(ctx, seg, partStart, maxWidth, language, paragraph, scale);
                result.push(...split.slice(0, -1));
                line = split.at(-1);
            } else line = measuredRun({ text: seg, start: partStart, length: seg.length }, partMetrics, scale);
        }
    }
    flush();
    return result;
}
function closeControls(text) {
    const stack=[];
    for(const c of text) {
        if(/[\u202a\u202b\u202d\u202e\u2066-\u2068]/u.test(c))stack.push(c);
        else if(c==='\u202c'&&stack.length&&stack.at(-1)<'\u2066')stack.pop();
        else if(c==='\u2069') {const i=stack.findLastIndex(c=>c>='\u2066');if(i>=0)stack.length=i;}
    }
    return stack.reverse().map(c=>c>='\u2066'?'\u2069':'\u202c').join('');
}
function ellipsize(ctx, line, maxWidth, mode, language, scale) {
    ctx.direction = line.direction;
    ctx.fontKerning = line.kerning;
    if (!Number.isFinite(maxWidth)) return { ...line, trimmed: true };
    const ellipsis = '…';
    const directionalEllipsis = line.direction === 'rtl' ? '\u200f' + ellipsis : ellipsis;
    const prefix = (line.nativeText ?? line.text).slice(0, line.prefixLength ?? 0);
    const nativeRest = (line.nativeText ?? line.text).slice(prefix.length);
    const ellipsisMetrics = ctx.measureText(ellipsis), ellipsisWidth = ellipsisMetrics.width / scale;
    if (ellipsisWidth > maxWidth) return { ...line, text: '', nativeText: '', prefixLength: 0, length: 0, width: 0, inkLeft: 0, inkRight: 0, inkAscent: 0, inkDescent: 0, trimmed: true };
    const granularity = mode === 2 ? 'word' : 'grapheme';
    const segmenter = getSegmenter(language, granularity);
    const ends = [];
    if (segmenter) {
        for (const item of segmenter.segment(line.text)) ends.push(item.index + item.segment.length);
    } else {
        for (const item of segments(line.text, language, granularity)) ends.push(item.index + item.text.length);
    }
    let lo = 1, hi = ends.length, best = null;
    while (lo <= hi) {
        const mid = (lo + hi) >> 1;
        const end = ends[mid - 1];
        const candidate = line.text.slice(0, end).trimEnd();
        const nativeCandidate = nativeRest.slice(0, candidate.length);
        const native = prefix + nativeCandidate + closeControls(prefix + nativeCandidate) + directionalEllipsis;
        const metrics = ctx.measureText(native);
        if (metrics.width / scale <= maxWidth) {
            best = { candidate, native, metrics };
            lo = mid + 1;
        } else {
            hi = mid - 1;
        }
    }
    if (best)
        return measuredRun({ ...line, text: best.candidate + directionalEllipsis, nativeText: best.native, length: best.candidate.length,
            trimmed: true, directionalEllipsis: line.direction === 'rtl' }, best.metrics, scale);
    return measuredRun({ ...line, text: directionalEllipsis, nativeText: directionalEllipsis, prefixLength: 0, length: 0, trimmed: true,
        directionalEllipsis: line.direction === 'rtl' }, line.direction === 'rtl' ? ctx.measureText(directionalEllipsis) : ellipsisMetrics, scale);
}
function resolveDirection(text, requested) {
    if (requested !== 0) return requested;
    for (const value of text) {
        const scalar = value.codePointAt(0);
        if (scalar >= 0x0590 && scalar <= 0x08ff ||
            scalar >= 0xfb1d && scalar <= 0xfdff ||
            scalar >= 0xfe70 && scalar <= 0xfeff ||
            scalar >= 0x10800 && scalar <= 0x10fff ||
            scalar >= 0x1e800 && scalar <= 0x1eeff)
            return 2;
        if (/^\p{Letter}$/u.test(value)) return 1;
    }
    return 1;
}
export function createTextMeasurementContext(canvas) {
    const ctx = canvas.getContext('2d');
    if (!ctx) throw new Error('Canvas2D text measurement is unavailable.');
    return {ctx, ended: false};
}
export function createTextLayout(session, ...arguments_) {
    return createTextLayoutCore(session, ...arguments_.slice(0, 14), diagnostics, arguments_[14], arguments_[15], arguments_[16]);
}
// Shared shaping only: independent backends own their layouts and diagnostics.
export function createMeasuredTextLayout(session, ...arguments_) {
    return createTextLayoutCore(session, ...arguments_.slice(0, 14), null, arguments_[14], arguments_[15], arguments_[16]);
}
function createTextLayoutCore(session, text, family, size, bold, italic, maxWidth, maxHeight,
    wrapping, alignment, trimming, direction, maxLines, lineHeight, language, ownerDiagnostics, paragraphBidiJson, metrics, typographyText = null) {
    const typography = parseTypography(typographyText);
    const bases = paragraphBidiJson ? new Map(JSON.parse(paragraphBidiJson).map(p=>[p[0],p])) : null;
    const ctx = context(session);
    const localeCanvas = session.measureLocaleCanvas;
    const previousLanguage = localeCanvas?.getAttribute('lang');
    ctx.save();
    try {
        // The DOM painter and caret ranges must use the same locale as
        // measurement. Engines without context.lang can use the attached
        // font-measurement canvas's language instead.
        const textLanguage = language || (ctx.lang && ctx.lang !== 'inherit' ? ctx.lang :
            ctx.canvas?.closest?.('[lang]')?.lang || globalThis.document?.documentElement?.lang ||
            globalThis.navigator?.language || 'en');
        if (localeCanvas) {
            if (previousLanguage !== textLanguage) localeCanvas.setAttribute('lang', textLanguage);
        } else ctx.lang = textLanguage;
        setTextState(ctx, family, size, bold, italic, direction === 0 ? 1 : direction, typography);
        const font = ctx.font;
        // Bitmap fallback fonts can have nonlinear advances at small sizes.
        // Shape at the page's physical font size, then retain logical metrics.
        // Small bitmap emoji also need supersampling on DPR=1 displays: a
        // logical-size canvas font otherwise has a different advance from DOM.
        // Painting uses this same font/scale pair, including GPU glyph masks.
        const pixelRatio = Number.isFinite(globalThis.devicePixelRatio) && globalThis.devicePixelRatio > 0
            ? globalThis.devicePixelRatio : 1;
        let hasNonAscii = false;
        for (let i = 0; i < text.length; i++) if (text.charCodeAt(i) >= 128) { hasNonAscii = true; break; }
        const emojiScale = hasNonAscii && /[\p{Extended_Pictographic}\p{Regional_Indicator}\u20e3]/u.test(text)
            ? Math.max(2, 24 / Math.max(1, size)) : 1;
        const fontScale = Math.max(pixelRatio, emojiScale);
        if (fontScale !== 1) setTextState(ctx, family, size * fontScale, bold, italic, direction === 0 ? 1 : direction, typography, fontScale);
        // Prefer font-box vertical metrics so line height and baseline centering
        // reflect the typeface rather than tight ASCII ink bounds ('Mg'), which
        // otherwise shift text upward and clip taller CJK/accented glyphs.
        // Fall back to actualBoundingBox when fontBoundingBox is unavailable.
        ctx.textBaseline = 'alphabetic';
        const sample = ctx.measureText('Mg');
        const fontAscent = Number.isFinite(sample.fontBoundingBoxAscent)
            ? Math.max(sample.fontBoundingBoxAscent, Number.isFinite(sample.actualBoundingBoxAscent) ? sample.actualBoundingBoxAscent : 0)
            : sample.actualBoundingBoxAscent;
        const fontDescent = Number.isFinite(sample.fontBoundingBoxDescent)
            ? Math.max(sample.fontBoundingBoxDescent, Number.isFinite(sample.actualBoundingBoxDescent) ? sample.actualBoundingBoxDescent : 0)
            : sample.actualBoundingBoxDescent;
        const ascent = Number.isFinite(fontAscent) ? Math.max(0, fontAscent / fontScale) : size * 0.8;
        const descent = Number.isFinite(fontDescent) ? Math.max(0, fontDescent / fontScale) : size * 0.2;
        const naturalHeight = Math.max(size, ascent + descent);
        const resolvedLineHeight = lineHeight > 0 ? lineHeight : naturalHeight;
        const baselineOffset = Math.min(resolvedLineHeight,
            Math.max(0, (resolvedLineHeight - naturalHeight) / 2 + ascent));
        let all = [];
        if (text.length > 0) {
            for (const paragraph of splitParagraphs(text)) {
                const metadata=bases?.get(paragraph.start);
                // A live inline object is split out before native shaping.
                // Literal replacement slots have no object to measure; shape a
                // regular fallback glyph in both canvas and DOM geometry.
                paragraph.nativeText=(metadata?.[2]??paragraph.text).replaceAll('\uFFFC','\uFFFD');
                const paragraphDirection = metadata?.[1] ?? resolveDirection(paragraph.text, direction);
                const cssDirection = paragraphDirection === 2 ? 'rtl' : 'ltr';
                ctx.direction = cssDirection;
                // Chromium DOM and Canvas can kern across formatting-control run
                // boundaries differently. Preserve native shaping/ligatures, but
                // disable pair kerning for these paragraphs in every consumer.
                paragraph.hasExplicitControls = /[\u202a-\u202e\u2066-\u2069]/u.test(paragraph.text);
                const kerning = paragraph.hasExplicitControls ? 'none' : 'normal';
                ctx.fontKerning = kerning;
                const paragraphLines = wrapping === 0
                    ? [measuredLineRun(ctx, paragraph, { text: paragraph.text, start: paragraph.start, length: paragraph.text.length }, fontScale)]
                    : wrapParagraph(ctx, paragraph, maxWidth, language, fontScale);
                all.push(...paragraphLines.map(line => ({ ...line, direction: cssDirection, kerning, nativeText:nativeLine(paragraph,line.text,line.start), prefixLength:nativePrefix(paragraph,line.start).length })));
            }
        }
        const heightCapacity = Number.isFinite(maxHeight)
            ? (maxHeight <= 0 ? 0 : Math.ceil(maxHeight / resolvedLineHeight)) : Number.POSITIVE_INFINITY;
        const lineCapacity = Math.min(maxLines > 0 ? maxLines : Number.POSITIVE_INFINITY, heightCapacity);
        const visibleCount = Math.min(all.length, lineCapacity);
        let overflow = visibleCount < all.length;
        let visible = all.slice(0, visibleCount);
        visible = visible.map((line, index) => {
            ctx.direction = line.direction;
            const widthOverflow = Number.isFinite(maxWidth) && line.width > maxWidth;
            const hiddenAfter = overflow && index === visible.length - 1;
            if (widthOverflow) overflow = true;
            if (trimming !== 0 && (widthOverflow || hiddenAfter)) return ellipsize(ctx, line, maxWidth, trimming, language, fontScale);
            return { ...line, trimmed: false };
        });
        const widest = visible.reduce((value, line) => Math.max(value, line.width), 0);
        // A finite width is the layout box used by Start/Center/End, not merely a measurement ceiling.
        const layoutWidth = Number.isFinite(maxWidth) ? maxWidth : widest;
        const contentHeight = visible.length * resolvedLineHeight;
        const layoutHeight = Number.isFinite(maxHeight) ? Math.min(maxHeight, contentHeight) : contentHeight;
        const lines = visible.map((line, index) => {
            // Mirror TextLineEnd.Whitespace, including directional controls but not non-breaking spaces.
            let first = line.text.length;
            for (let i = first - 1; !line.trimmed && i >= 0; i--) {
                const ch = line.text[i];
                if (/[\u200e\u200f\u202a-\u202e\u2066-\u2069]/u.test(ch)) continue;
                if (!/[\p{White_Space}\u200b]/u.test(ch) || /[\u00a0\u2007\u202f]/u.test(ch)) break;
                first = i;
            }
            const rtl = line.direction === 'rtl';
            let trailing = 0;
            if (first < line.text.length) {
                ctx.direction = line.direction;
                ctx.fontKerning = line.kerning;
                trailing = Math.min(line.width, measured(ctx, line.text.slice(first), fontScale));
            }
            const spare = layoutWidth - (line.width - trailing);
            let left = alignment === 1 ? spare / 2 : (alignment === 0) === rtl ? spare : 0;
            if (rtl) left -= trailing;
            const rasterAscent = Math.max(ascent, line.inkAscent ?? 0);
            const rasterHeight = Math.max(size * 1.6, naturalHeight, rasterAscent + (line.inkDescent ?? 0));
            return { ...line, trailing, rasterAscent, rasterHeight, left, top: index * resolvedLineHeight, height: resolvedLineHeight,
                baseline: index * resolvedLineHeight + baselineOffset };
        });
        // Keep the legacy JS-only form; managed callers receive exact numeric
        // metrics in this same call, without JSON construction or a second read.
        const metricsJson = metrics ? null : JSON.stringify({ width: layoutWidth, height: layoutHeight, overflow, lines });
        const layout = { disposed: false, font, rasterFont: ctx.font, fontScale, fontStretch: typography?.stretch ?? 'normal', letterSpacing: typography?.spacing ?? 0, language: textLanguage, direction: lines[0]?.direction ?? 'ltr', width: layoutWidth,
            height: layoutHeight, ascent, rasterHeight: Math.max(size * 1.6, naturalHeight), overflow, lines, metricsJson, ownerDiagnostics };
        if (metrics) writeTextLayoutMetrics(layout, metrics);
        if (ownerDiagnostics) { ownerDiagnostics.activeTextLayouts++; ownerDiagnostics.totalTextLayouts++; }
        return layout;
    } finally {
        if (localeCanvas && localeCanvas.getAttribute('lang') !== previousLanguage) {
            if (previousLanguage === null) localeCanvas.removeAttribute('lang');
            else localeCanvas.setAttribute('lang', previousLanguage);
        }
        ctx.restore();
    }
}
export function writeTextLayoutMetrics(layout, output) {
    if (!layout || layout.disposed) throw new Error('Text layout has been disposed.');
    const capacity = output?.byteLength / 8;
    if (!Number.isInteger(capacity) || capacity < 5) throw new Error('Invalid text metrics memory.');
    // MemoryView is synchronous: never retain it or a view into the Wasm heap.
    const direct = output instanceof Float64Array ? output
        : output instanceof Uint8Array && output.byteOffset % Float64Array.BYTES_PER_ELEMENT === 0
            ? new Float64Array(output.buffer, output.byteOffset, capacity)
            : null;
    const data = direct ?? new Float64Array(capacity);
    data.fill(0);
    const extended = layout.lines.some(line => line.trailing > 0);
    const stride = extended ? 10 : 8;
    data[0] = extended ? 2 : 1; data[1] = layout.width; data[2] = layout.height;
    data[3] = layout.overflow ? 1 : 0; data[4] = layout.lines.length;
    const count = Math.min(layout.lines.length, Math.floor((capacity - 5) / stride));
    for (let index = 0; index < count; index++) {
        const line = layout.lines[index], offset = 5 + index * stride;
        data[offset] = line.start; data[offset + 1] = line.length;
        data[offset + 2] = line.left; data[offset + 3] = line.top;
        data[offset + 4] = line.width; data[offset + 5] = line.height;
        data[offset + 6] = line.baseline; data[offset + 7] = line.trimmed ? 1 : 0;
        if (extended) {
            data[offset + 8] = line.trailing;
            data[offset + 9] = line.direction === 'rtl' ? 1 : 0;
        }
    }
    if (!direct) {
        const bytes = new Uint8Array(data.buffer);
        if (typeof output.copyFrom === 'function') output.copyFrom(bytes);
        else output.set(bytes);
    }
}
export function makeTextStroke(width,cap,join,miter,dashOffset,dashes) {
    const pad=width*.5*(join===2?miter:1)+1;
    if(!Number.isFinite(pad)||width<=0||pad>2048||!Number.isFinite(dashOffset)||!Array.isArray(dashes)||dashes.length>1024||dashes.some(v=>!Number.isFinite(v)||v<=0))throw new Error('Invalid text stroke or extent budget.');
    return {width,cap,join,miter,dashOffset,dashes,pad,key:JSON.stringify([width,cap,join,miter,dashOffset,dashes])};
}
export function configureTextStroke(ctx,stroke,scale=1) {
    ctx.lineWidth=stroke.width*scale;ctx.lineCap=['butt','round','square'][stroke.cap];ctx.lineJoin=['round','bevel','miter'][stroke.join];
    ctx.miterLimit=stroke.miter;ctx.setLineDash(scale===1?stroke.dashes:stroke.dashes.map(value=>value*scale));ctx.lineDashOffset=stroke.dashOffset*scale;
}
// Caller owns save/restore. Coordinates passed to fillText/strokeText are
// multiplied by the returned scale so logical placement stays unchanged.
// Retained text y coordinates are alphabetic baselines, including line-height leading.
export function configureTextLayoutPaint(ctx,layout,color,stroke=null) {
    const scale=layout.fontScale??1;
    if(scale!==1)ctx.scale(1/scale,1/scale);
    ctx.font=layout.rasterFont??layout.font;ctx.lang=layout.language;
    applyTypography(ctx,{stretch:layout.fontStretch,spacing:layout.letterSpacing},scale);
    ctx.fontKerning='normal';ctx.textBaseline='alphabetic';ctx.textAlign='left';ctx.fillStyle=color;
    if(stroke){ctx.strokeStyle=color;configureTextStroke(ctx,stroke,scale);}
    return scale;
}
export function strokeTextLayout(session,layout,x,y,color,width,cap,join,miter,dashOffset,dashes) {
    drawTextLayout(session,layout,x,y,color,makeTextStroke(width,cap,join,miter,dashOffset,dashes));
}
function canSkipTextClip(layout) {
    if (layout._canSkipClip !== undefined) return layout._canSkipClip;
    if (layout.overflow || !(layout.width >= 0 && layout.height >= 0)) return layout._canSkipClip = false;
    const lines = layout.lines;
    for (let i = 0; i < lines.length; i++) {
        const line = lines[i];
        const left = line.left ?? 0;
        const inkLeft = left + Math.min(0, line.inkLeft ?? 0);
        const inkRight = left + Math.max(line.width ?? 0, line.inkRight ?? line.width ?? 0);
        const inkTop = (line.baseline ?? 0) - Math.max(layout.ascent ?? 0, line.inkAscent ?? 0);
        const inkBottom = (line.baseline ?? 0) + (line.inkDescent ?? 0);
        if (inkLeft < -0.01 || inkRight > layout.width + 0.01 || inkTop < -0.01 || inkBottom > layout.height + 0.01)
            return layout._canSkipClip = false;
    }
    return layout._canSkipClip = true;
}
function tryGetOrCreateTextSprite(ctx, layout, color) {
    const ctor = globalThis.OffscreenCanvas;
    if (typeof ctor !== 'function' || typeof ctx.getTransform !== 'function') return null;
    if (!(layout.width > 0 && layout.height > 0 && layout.width <= 1024 && layout.height <= 256) || !layout.lines.length) return null;
    const t = ctx.getTransform();
    if (!t || t.b !== 0 || t.c !== 0 || !(t.a > 0 && t.d > 0)) return null;
    const sx = t.a, sy = t.d;
    const key = `${color}|${sx}|${sy}`;
    const existing = layout._sprite;
    if (existing && existing.key === key && existing.ctor === ctor) {
        // Touch LRU order.
        if (_textSpriteCache.has(existing.cacheKey)) {
            _textSpriteCache.delete(existing.cacheKey);
            _textSpriteCache.set(existing.cacheKey, existing);
        }
        return existing;
    }
    const pad = canSkipTextClip(layout) ? 2 : 0;
    const pw = Math.max(1, Math.ceil((layout.width + pad * 2) * sx));
    const ph = Math.max(1, Math.ceil((layout.height + pad * 2) * sy));
    const bytes = pw * ph * 4;
    if (pw * ph > 262144 || bytes > MaxTextSpriteBytes) return null;
    releaseTextSprite(layout);
    const canvas = new ctor(pw, ph);
    const sctx = canvas.getContext('2d');
    if (!sctx) { canvas.width = canvas.height = 0; return null; }
    sctx.setTransform(sx, 0, 0, sy, pad * sx, pad * sy);
    if (pad === 0) { sctx.beginPath(); sctx.rect(0, 0, layout.width, layout.height); sctx.clip(); }
    const scale = configureTextLayoutPaint(sctx, layout, color);
    for (let i = 0; i < layout.lines.length; i++) {
        const line = layout.lines[i];
        sctx.direction = line.direction;
        sctx.fontKerning = line.kerning;
        sctx.fillText(line.nativeText ?? line.text, line.left * scale, line.baseline * scale);
    }
    while (_textSpriteCache.size >= MaxTextSpriteEntries || _textSpriteBytes + bytes > MaxTextSpriteBytes) {
        if (_textSpriteCache.size === 0) break;
        evictOldestTextSprite();
    }
    const entry = {
        ctor, layout, key, cacheKey: layout, canvas, bytes,
        pad, logicalW: pw / sx, logicalH: ph / sy,
    };
    layout._sprite = entry;
    _textSpriteCache.set(entry.cacheKey, entry);
    _textSpriteBytes += bytes;
    return entry;
}

export function drawTextLayout(session, layout, x, y, color, stroke=null) {
    if (layout.disposed) throw new Error('Text layout has been disposed.');
    const ctx = context(session);
    if (!stroke) {
        if (layout._lastSessionId && layout._lastSessionId !== session._sid) {
            const sprite = tryGetOrCreateTextSprite(ctx, layout, color);
            if (sprite) {
                layout._lastSessionId = session._sid;
                ctx.drawImage(sprite.canvas, x - sprite.pad, y - sprite.pad, sprite.logicalW, sprite.logicalH);
                return;
            }
        }
        layout._lastSessionId = session._sid;
    }
    const fontScale = layout.fontScale ?? 1;
    if (!stroke && fontScale === 1 && canSkipTextClip(layout)) {
        const state = paintState(session);
        const font = layout.rasterFont ?? layout.font;
        if (state.font !== font) { ctx.font = font; state.font = font; }
        if (state.lang !== layout.language) { ctx.lang = layout.language; state.lang = layout.language; }
        const stretch = layout.fontStretch ?? 'normal';
        if (state.fontStretch !== stretch) {
            if ('fontStretch' in ctx) ctx.fontStretch = stretch;
            state.fontStretch = stretch;
        }
        const spacing = layout.letterSpacing ?? 0;
        if (state.letterSpacing !== spacing) {
            if ('letterSpacing' in ctx) ctx.letterSpacing = `${spacing}px`;
            state.letterSpacing = spacing;
        }
        if (state.textBaseline !== 'alphabetic') { ctx.textBaseline = 'alphabetic'; state.textBaseline = 'alphabetic'; }
        if (state.textAlign !== 'left') { ctx.textAlign = 'left'; state.textAlign = 'left'; }
        if (state.fill !== color) { ctx.fillStyle = color; state.fill = color; }
        const lines = layout.lines;
        for (let i = 0; i < lines.length; i++) {
            const line = lines[i];
            if (state.direction !== line.direction) { ctx.direction = line.direction; state.direction = line.direction; }
            if (state.fontKerning !== line.kerning) { ctx.fontKerning = line.kerning; state.fontKerning = line.kerning; }
            ctx.fillText(line.nativeText ?? line.text, x + line.left, y + line.baseline);
        }
        return;
    }
    ctx.save();
    try {
        if (stroke || !canSkipTextClip(layout)) {
            const clip = new Path2D();
            const pad=stroke?.pad??0;
            clip.rect(x-pad, y-pad, layout.width+pad*2, layout.height+pad*2);
            ctx.clip(clip);
        }
        const scale=configureTextLayoutPaint(ctx,layout,color,stroke);
        for (const line of layout.lines) {
            ctx.direction = line.direction;
            ctx.fontKerning = line.kerning;
            if(stroke)ctx.strokeText(line.nativeText ?? line.text, (x + line.left)*scale, (y + line.baseline)*scale);
            else ctx.fillText(line.nativeText ?? line.text, (x + line.left)*scale, (y + line.baseline)*scale);
        }
    } finally { ctx.restore(); }
}
// Query the browser's shaped text ranges on the exact retained visual lines.
// This temporary DOM is never an input target or a replacement drawing surface.
export function getTextGeometryJson(layout, lineBidiJson) {
    if (layout.disposed) throw new Error('Text layout has been disposed.');
    if (!lineBidiJson) throw new Error('Text geometry requires resolved bidi levels from the retained managed layout.');
    const key = lineBidiJson;
    if (layout.geometryJson && layout.geometryKey === key) return layout.geometryJson;
    const resolved = lineBidiJson ? JSON.parse(lineBidiJson) : null;
    if (resolved && (resolved.length !== layout.lines.length || resolved.some((item, i) =>
        item.length !== 2 || item[0] !== (layout.lines[i].direction === 'rtl' ? 1 : 0) ||
        item[1].length !== layout.lines[i].text.length || item[1].some(level => !Number.isInteger(level) || level < 0 || level > 126))))
        throw new Error('Bidi metadata does not match the retained native lines.');
    if (typeof document === 'undefined') throw new Error('Text geometry requires a browser document.');
    const host = document.createElement('div');
    host.style.cssText = 'all:initial;display:block;position:fixed;left:-100000px;top:0;visibility:hidden;pointer-events:none;white-space:pre;width:max-content;contain:layout style;';
    host.lang = layout.language;
    // all:initial also resets Chromium/WebKit's inherited locale; lang alone
    // cannot override that inline reset. Keep fallback shaping identical.
    if (layout.language) host.style.setProperty('-webkit-locale', JSON.stringify(layout.language));
    host.style.font = layout.font;
    host.style.fontKerning = 'normal';
    host.style.fontStretch = layout.fontStretch ?? 'normal';
    host.style.letterSpacing = `${layout.letterSpacing ?? 0}px`;
    host.style.wordSpacing = '0';
    const result = [];
    document.body.append(host);
    try {
        for (const [lineIndex, line] of layout.lines.entries()) {
            host.dir = line.direction;
            host.style.fontKerning = line.kerning;
            host.textContent = line.nativeText ?? line.text;
            const node = host.firstChild;
            const origin = host.getBoundingClientRect();
            if (Math.abs(origin.width - line.width) > Math.max(0.5, line.width * 0.001))
                throw new Error(`Browser DOM and canvas shaping disagree (DOM ${origin.width}, canvas ${line.width}, characters ${line.text.length}); geometry cannot be advertised.`);
            const cells = [];
            if (node) {
                const ranges = new Intl.Segmenter(undefined, {granularity:'grapheme'}).segment(line.text);
                const range = document.createRange();
                for (const item of ranges) {
                    const start = item.index, end = start + item.segment.length;
                    range.setStart(node, (line.prefixLength??0)+start); range.setEnd(node, (line.prefixLength??0)+end);
                    const box = range.getBoundingClientRect();
                    // A collapsed Range exposes only one primary bidi caret.
                    // Orient both native grapheme edges with resolved UAX #9 levels,
                    // including neutral punctuation, nested overrides and isolates.
                    const rtl = (resolved[lineIndex][1][start] & 1) !== 0;
                    const leading = rtl ? box.right : box.left, trailing = rtl ? box.left : box.right;
                    cells.push({start:line.start + start, end:line.start + end,
                        leading:line.left + leading - origin.left, trailing:line.left + trailing - origin.left});
                }
            }
            result.push(cells);
        }
        layout.geometryKey = key;
        return layout.geometryJson = JSON.stringify(result);
    } finally { host.remove(); }
}
export function disposeTextLayout(layout) {
    if (layout.disposed) return;
    releaseTextSprite(layout);
    layout._lastSessionId = 0;
    layout.disposed = true;
    layout.lines = [];
    layout.geometryJson = null;
    layout.geometryKey = null;
    if (layout.ownerDiagnostics) layout.ownerDiagnostics.activeTextLayouts--;
}
function gradient(ctx, startX, startY, endX, endY, encoded) {
    const value = ctx.createLinearGradient(startX, startY, endX, endY);
    for (const stop of encoded.split(';')) {
        const [offset, color] = stop.split(',');
        value.addColorStop(Number(offset), color);
    }
    return value;
}
function radialGradient(ctx, originX, originY, encoded) {
    const value = ctx.createRadialGradient(originX, originY, 0, 0, 0, 1);
    for (const stop of encoded.split(';')) {
        const [offset, color] = stop.split(',');
        value.addColorStop(Number(offset), color);
    }
    return value;
}
export function fillLinearGradientRectangle(session, x, y, width, height, startX, startY, endX, endY, stops) {
    const ctx = context(session);
    invalidateFillColor(session);
    ctx.fillStyle = gradient(ctx, startX, startY, endX, endY, stops);
    ctx.fillRect(x, y, width, height);
}
export function fillLinearGradientPath(session, data, evenOdd, x, y, width, height, startX, startY, endX, endY, stops) {
    const ctx = context(session);
    invalidateFillColor(session);
    ctx.fillStyle = gradient(ctx, startX, startY, endX, endY, stops);
    ctx.fill(createPath(data), evenOdd ? 'evenodd' : 'nonzero');
}
export function fillRadialGradientRectangle(session, x, y, width, height, centerX, centerY, originX, originY, radiusX, radiusY, stops) {
    const ctx = context(session);
    ctx.save();
    try {
        const clip = new Path2D();
        clip.rect(x, y, width, height);
        ctx.clip(clip);
        ctx.translate(centerX, centerY);
        ctx.scale(radiusX, radiusY);
        invalidateFillColor(session);
        ctx.fillStyle = radialGradient(ctx, (originX - centerX) / radiusX, (originY - centerY) / radiusY, stops);
        ctx.fillRect((x - centerX) / radiusX, (y - centerY) / radiusY, width / radiusX, height / radiusY);
    } finally { ctx.restore(); }
}
export function fillRadialGradientPath(session, data, evenOdd, x, y, width, height, centerX, centerY, originX, originY, radiusX, radiusY, stops) {
    const ctx = context(session);
    ctx.save();
    try {
        ctx.clip(createPath(data), evenOdd ? 'evenodd' : 'nonzero');
        ctx.translate(centerX, centerY);
        ctx.scale(radiusX, radiusY);
        invalidateFillColor(session);
        ctx.fillStyle = radialGradient(ctx, (originX - centerX) / radiusX, (originY - centerY) / radiusY, stops);
        ctx.fillRect((x - centerX) / radiusX, (y - centerY) / radiusY, width / radiusX, height / radiusY);
    } finally { ctx.restore(); }
}

function gradientNumeric(ctx, startX, startY, endX, endY, data, start, end) {
    const value = ctx.createLinearGradient(startX, startY, endX, endY);
    for (let i = start; i < end; i += 2)
        value.addColorStop(data[i], decodeColor(data[i + 1]));
    return value;
}
function radialGradientNumeric(ctx, originX, originY, data, start, end) {
    const value = ctx.createRadialGradient(originX, originY, 0, 0, 0, 1);
    for (let i = start; i < end; i += 2)
        value.addColorStop(data[i], decodeColor(data[i + 1]));
    return value;
}
function fillLinearGradientRectangleNumeric(session, x, y, width, height, startX, startY, endX, endY, data, start, end) {
    const ctx = context(session);
    invalidateFillColor(session);
    ctx.fillStyle = gradientNumeric(ctx, startX, startY, endX, endY, data, start, end);
    ctx.fillRect(x, y, width, height);
}
function fillLinearGradientPathNumeric(session, pathId, pathData, evenOdd, x, y, width, height, startX, startY, endX, endY, data, start, end) {
    const ctx = context(session);
    invalidateFillColor(session);
    ctx.fillStyle = gradientNumeric(ctx, startX, startY, endX, endY, data, start, end);
    ctx.fill(cachedPath(pathId, pathData), evenOdd ? 'evenodd' : 'nonzero');
}
function fillRadialGradientRectangleNumeric(session, x, y, width, height, centerX, centerY, originX, originY, radiusX, radiusY, data, start, end) {
    const ctx = context(session);
    ctx.save();
    try {
        const clip = new Path2D();
        clip.rect(x, y, width, height);
        ctx.clip(clip);
        ctx.translate(centerX, centerY);
        ctx.scale(radiusX, radiusY);
        invalidateFillColor(session);
        ctx.fillStyle = radialGradientNumeric(ctx, (originX - centerX) / radiusX, (originY - centerY) / radiusY, data, start, end);
        ctx.fillRect((x - centerX) / radiusX, (y - centerY) / radiusY, width / radiusX, height / radiusY);
    } finally { ctx.restore(); }
}
function fillRadialGradientPathNumeric(session, pathId, pathData, evenOdd, x, y, width, height, centerX, centerY, originX, originY, radiusX, radiusY, data, start, end) {
    const ctx = context(session);
    ctx.save();
    try {
        ctx.clip(cachedPath(pathId, pathData), evenOdd ? 'evenodd' : 'nonzero');
        ctx.translate(centerX, centerY);
        ctx.scale(radiusX, radiusY);
        invalidateFillColor(session);
        ctx.fillStyle = radialGradientNumeric(ctx, (originX - centerX) / radiusX, (originY - centerY) / radiusY, data, start, end);
        ctx.fillRect((x - centerX) / radiusX, (y - centerY) / radiusY, width / radiusX, height / radiusY);
    } finally { ctx.restore(); }
}

// Seven doubles per command: kind, control/point1, control2, endpoint.
// Data comes from the validated immutable managed DrawingPath.
const _pathCache = new Map();
function createPath(data) {
    const path = new Path2D();
    for (let i = 0; i < data.length; i += 7) {
        switch (data[i]) {
            case 0: path.moveTo(data[i + 1], data[i + 2]); break;
            case 1: path.lineTo(data[i + 1], data[i + 2]); break;
            case 2: path.bezierCurveTo(data[i + 1], data[i + 2], data[i + 3], data[i + 4], data[i + 5], data[i + 6]); break;
            case 3: path.closePath(); break;
            default: throw new Error('Unknown drawing path command.');
        }
    }
    return path;
}
function cachedPath(pathId, data) {
    if (!(pathId > 0)) return createPath(data);
    let path = _pathCache.get(pathId);
    if (path) return path;
    path = createPath(data);
    if (_pathCache.size >= 512) _pathCache.delete(_pathCache.keys().next().value);
    _pathCache.set(pathId, path);
    return path;
}
export function clipPath(session, data, evenOdd) {
    clipPathCached(session, 0, data, evenOdd);
}
function clipPathCached(session, pathId, data, evenOdd) {
    const ctx = context(session);
    ctx.clip(cachedPath(pathId, data), evenOdd ? 'evenodd' : 'nonzero');
}
export function drawPath(session, data, color, evenOdd, width, cap = 0, join = 0) {
    drawPathCached(session, 0, data, color, evenOdd, width, cap, join);
}
function drawPathCached(session, pathId, data, color, evenOdd, width, cap = 0, join = 0) {
    const ctx = context(session);
    const path = cachedPath(pathId, data);
    if (width === 0) {
        setFillColor(session, ctx, color);
        ctx.fill(path, evenOdd ? 'evenodd' : 'nonzero');
    } else {
        setStrokeColor(session, ctx, color);
        ctx.lineWidth = width;
        ctx.lineCap = ['butt', 'round', 'square'][cap];
        ctx.lineJoin = ['round', 'bevel'][join];
        setEmptyLineDash(session, ctx);
        ctx.stroke(path);
    }
}
export function strokeDashedPath(session, data, color, width, join, dashes, offset) {
    const ctx = context(session);
    const path = createPath(data);
    setStrokeColor(session, ctx, color);
    ctx.lineWidth = width;
    ctx.lineCap = 'butt';
    ctx.lineJoin = ['round', 'bevel'][join];
    const state = paintState(session);
    state.dashEmpty = false;
    ctx.setLineDash(dashes);
    ctx.lineDashOffset = offset;
    ctx.stroke(path);
}
// 3D projection (Canvas2D has no perspective): the subtree is captured in a layer, then composited through the device
// homography as an N×N mesh of affine triangles (native clipped drawImage calls, no per-pixel script). N follows the
// strength of the perspective.
export function pushProjection(session, m, bounded = false, x = 0, y = 0, width = 0, height = 0, budgetBytes = Number.MAX_SAFE_INTEGER) {
    if (m?.length !== 9 || !Array.from(m).every(Number.isFinite)) throw new RangeError('Invalid projection.');
    const parent = context(session);
    const rect = bounded ? boundedLayer(parent, x, y, width, height) : { x: 0, y: 0, width: parent.canvas.width, height: parent.canvas.height };
    if (rect.width * rect.height * 4 > budgetBytes) throw new Error('Drawing projection layer budget exceeded.');
    const t = parent.getTransform();
    pushLayer(session, 'projection', null, bounded ? rect : null);
    Object.assign(session.layers.at(-1), { matrix: Array.from(m), ctm: [t.a, t.b, t.c, t.d, t.e, t.f], width: rect.width, height: rect.height });
}
function projectTriangle(ctx, image, s0, s1, s2, d0, d1, d2) {
    if (!d0 || !d1 || !d2) return;
    const [u0, v0] = s0, [u1, v1] = s1, [u2, v2] = s2, [x0, y0] = d0, [x1, y1] = d1, [x2, y2] = d2;
    const den = (u1 - u0) * (v2 - v0) - (u2 - u0) * (v1 - v0);
    if (!den) return;
    const a = ((x1 - x0) * (v2 - v0) - (x2 - x0) * (v1 - v0)) / den, c = ((x2 - x0) * (u1 - u0) - (x1 - x0) * (u2 - u0)) / den;
    const b = ((y1 - y0) * (v2 - v0) - (y2 - y0) * (v1 - v0)) / den, d = ((y2 - y0) * (u1 - u0) - (y1 - y0) * (u2 - u0)) / den;
    // Grow each destination triangle by ~0.6px so neighbouring triangles leave no seams.
    const cx = (x0 + x1 + x2) / 3, cy = (y0 + y1 + y2) / 3;
    const grow = (px, py) => { const dx = px - cx, dy = py - cy, l = Math.hypot(dx, dy) || 1; return [px + dx / l * .6, py + dy / l * .6]; };
    const g0 = grow(x0, y0), g1 = grow(x1, y1), g2 = grow(x2, y2);
    ctx.save();
    try {
        ctx.setTransform(1, 0, 0, 1, 0, 0);
        ctx.beginPath(); ctx.moveTo(g0[0], g0[1]); ctx.lineTo(g1[0], g1[1]); ctx.lineTo(g2[0], g2[1]); ctx.closePath(); ctx.clip();
        ctx.setTransform(a, b, c, d, x0 - a * u0 - c * v0, y0 - b * u0 - d * v0);
        ctx.drawImage(image, 0, 0);
    } finally { ctx.restore(); }
}
export function popProjection(session) {
    const entry = popLayerEntry(session, 'projection');
    const [a, b, c, d, e, f] = entry.ctm, det = a * d - b * c;
    if (!det || !Number.isFinite(det)) return;
    const ia = d / det, ib = -b / det, ic = -c / det, id = a / det, ie = -(ia * e + ic * f), iff = -(ib * e + id * f);
    const [m11, m12, m13, m21, m22, m23, m31, m32, m33] = entry.matrix;
    // Layer pixel (device) → local → projected local → device.
    const map = (X, Y) => {
        const lx = ia * X + ic * Y + ie, ly = ib * X + id * Y + iff, w = m13 * lx + m23 * ly + m33;
        if (!(w > 1e-7)) return null;
        const px = (m11 * lx + m21 * ly + m31) / w, py = (m12 * lx + m22 * ly + m32) / w;
        return [a * px + c * py + e, b * px + d * py + f, w];
    };
    const x0 = entry.x, y0 = entry.y, W = entry.width, H = entry.height;
    const corners = [map(x0, y0), map(x0 + W, y0), map(x0, y0 + H), map(x0 + W, y0 + H)];
    const ws = corners.filter(Boolean).map(p => p[2]);
    const n = ws.length === 4 ? Math.min(24, Math.max(2, Math.ceil(2 + (Math.max(...ws) / Math.min(...ws) - 1) * 16))) : 24;
    const points = [];
    for (let j = 0; j <= n; j++) for (let i = 0; i <= n; i++) points.push(map(x0 + W * i / n, y0 + H * j / n));
    const parent = entry.parent;
    parent.save();
    try {
        for (let j = 0; j < n; j++)
            for (let i = 0; i < n; i++) {
                const s00 = [W * i / n, H * j / n], s10 = [W * (i + 1) / n, H * j / n], s01 = [W * i / n, H * (j + 1) / n], s11 = [W * (i + 1) / n, H * (j + 1) / n];
                const d00 = points[j * (n + 1) + i], d10 = points[j * (n + 1) + i + 1], d01 = points[(j + 1) * (n + 1) + i], d11 = points[(j + 1) * (n + 1) + i + 1];
                projectTriangle(parent, entry.canvas, s00, s10, s01, d00, d10, d01);
                projectTriangle(parent, entry.canvas, s10, s11, s01, d10, d11, d01);
            }
    } finally { parent.restore(); }
}
// Blend layers (opacity mask, element / image blend modes): the subtree is drawn into an offscreen canvas, then drawn
// back with globalAlpha and globalCompositeOperation (every DrawingBlendMode has a Canvas2D operation). The composite is
// clipped to the layer rectangle, because several Porter-Duff operations clear outside the drawn image.
const compositeOperations = ['source-over', 'copy', null, 'destination-over', 'source-in', 'destination-in', 'source-out', 'destination-out',
    'source-atop', 'destination-atop', 'xor', 'lighter', 'screen', 'overlay', 'darken', 'lighten', 'color-dodge', 'color-burn', 'hard-light',
    'soft-light', 'difference', 'exclusion', 'multiply', 'hue', 'saturation', 'color', 'luminosity'];
export function pushBlendLayer(session, opacity, mode, bounded = false, x = 0, y = 0, width = 0, height = 0, budgetBytes = Number.MAX_SAFE_INTEGER) {
    if (![opacity, x, y, width, height].every(Number.isFinite) || opacity < 0 || opacity > 1 || width < 0 || height < 0 ||
        !(mode >= 0 && mode < compositeOperations.length)) throw new RangeError('Invalid blend layer.');
    const parent = context(session);
    const rect = bounded ? boundedLayer(parent, x, y, width, height) : { x: 0, y: 0, width: parent.canvas.width, height: parent.canvas.height };
    if (rect.width * rect.height * 4 > budgetBytes) throw new Error('Drawing blend layer budget exceeded.');
    pushLayer(session, 'blend', null, bounded ? rect : null);
    Object.assign(session.layers.at(-1), { opacity, operation: compositeOperations[mode], width: rect.width, height: rect.height });
}
export function popBlendLayer(session) {
    const entry = popLayerEntry(session, 'blend');
    if (entry.operation === null || entry.opacity === 0 && entry.operation === 'source-over') return; // Destination keeps what is drawn
    const parent = entry.parent;
    parent.save();
    try {
        parent.setTransform(1, 0, 0, 1, 0, 0);
        parent.beginPath(); parent.rect(entry.x, entry.y, entry.width, entry.height); parent.clip();
        parent.globalAlpha = entry.opacity;
        parent.globalCompositeOperation = entry.operation;
        parent.drawImage(entry.canvas, entry.x, entry.y);
    } finally { parent.restore(); }
}
// Retained subtree layers (CacheMode / BitmapCache): the subtree is recorded into an offscreen canvas in the element's
// local space at the current device scale, then drawn with drawImage while its content epoch is unchanged, also under a
// changed translation, opacity or projection. A device-scale change of more than 1% records again (stays sharp).
const cachedLayers = new Map();
function replayCachedLayer(session, id) {
    const entry = cachedLayers.get(id);
    if (!entry) throw new Error('Missing cached layer.');
    context(session).drawImage(entry.canvas, entry.x, entry.y, entry.width, entry.height);
}
function deviceScale(ctx) { const t = ctx.getTransform(); return [Math.hypot(t.a, t.b), Math.hypot(t.c, t.d)]; }
export function tryDrawCachedLayer(session, id, epoch, slot) {
    return tryDrawCachedLayerWithReason(session, id, epoch, slot) === 0;
}
// Shared diagnostic protocol: 0 replayed, 1 missing, 2 epoch, 3 slot, 4 raster scale, 5 host.
export function tryDrawCachedLayerWithReason(session, id, epoch, slot) {
    const entry = cachedLayers.get(id); const ctx = context(session);
    if (!entry) return 1;
    if (entry.epoch !== epoch) return 2;
    if (entry.slot !== slot) return 3;
    const [sx, sy] = deviceScale(ctx);
    if (Math.abs(sx - entry.sx) > entry.sx * .01 || Math.abs(sy - entry.sy) > entry.sy * .01) return 4;
    ctx.drawImage(entry.canvas, entry.x, entry.y, entry.width, entry.height);
    return 0;
}
export function pushCachedLayer(session, id, epoch, slot, x, y, width, height, budgetBytes = Number.MAX_SAFE_INTEGER) {
    if (![x, y, width, height].every(Number.isFinite) || width < 0 || height < 0) throw new RangeError('Invalid cached layer bounds.');
    const parent = context(session); const [sx, sy] = deviceScale(parent);
    const pixelWidth = Math.max(1, Math.ceil(width * sx)), pixelHeight = Math.max(1, Math.ceil(height * sy));
    if (pixelWidth * pixelHeight * 4 > budgetBytes) throw new Error('Drawing cached layer budget exceeded.');
    const canvas = typeof OffscreenCanvas === 'function' ? new OffscreenCanvas(pixelWidth, pixelHeight)
        : Object.assign(document.createElement('canvas'), { width: pixelWidth, height: pixelHeight });
    const layer = canvas.getContext('2d');
    if (!layer) throw new Error('Canvas2D cached layer unavailable.');
    layer.setTransform(sx, 0, 0, sy, -x * sx, -y * sy);
    const state = paintState(session);
    session.layers.push({ parent, canvas, depth: session.depth, kind: 'cache', id, epoch, slot, x, y, width, height, sx, sy, paintSnapshot: snapshotPaintState(state) });
    session.ctx = layer;
    resetPaintState(state);
    diagnostics.activeStagingSurfaces++; diagnostics.totalStagingSurfaces++;
    diagnostics.peakActiveStagingSurfaces=Math.max(diagnostics.peakActiveStagingSurfaces,diagnostics.activeStagingSurfaces);
}
export function popCachedLayer(session,retain=true) {
    const entry = requireTopLayer(session, 'cache');
    session.layers.pop(); session.ctx = entry.parent;
    restorePaintSnapshot(paintState(session), entry.paintSnapshot);
    diagnostics.activeStagingSurfaces--;
    const { canvas, epoch, slot, x, y, width, height, sx, sy } = entry;
    entry.parent.drawImage(canvas, x, y, width, height);
    if(retain){
        const old=cachedLayers.get(entry.id);
        if(old&&old.canvas!==canvas)old.canvas.width=old.canvas.height=0;
        cachedLayers.set(entry.id, { canvas, epoch, slot, x, y, width, height, sx, sy });
    }else canvas.width=canvas.height=0;
}
export function releaseCachedLayer(id) {
    const entry=cachedLayers.get(id);cachedLayers.delete(id);
    if(entry)entry.canvas.width=entry.canvas.height=0;
}
export function getCachedLayerCount() { return cachedLayers.size; }

// The managed callback consumes top-down premultiplied pixels. Canvas ImageData is straight.
export function pushPixelLayer(s, bounded, x, y, w, h, budget) {
    const parent = context(s), m = parent.getTransform();
    const rect = bounded ? boundedLayer(parent, x, y, w, h) : parent.canvas;
    if (rect.width * rect.height * 12 > budget) throw new Error('Pixel layer exceeds budget.');
    pushLayer(s, 'pixels', null, bounded ? rect : null);
    return [rect.width, rect.height, Math.sqrt(Math.abs(m.a*m.d - m.b*m.c)) || 1];
}
export function readPixelLayer(s, destination) {
    const e = requireTopLayer(s, 'pixels');
    const data = context(s).getImageData(0, 0, e.canvas.width, e.canvas.height).data;
    for (let i = 0; i < data.length; i += 4)
        for (let c = i; c < i + 3; c++) data[c] = Math.round(data[c] * data[i+3] / 255);
    destination.set(new Uint8Array(data.buffer));
}
export function popPixelLayer(s, pixels) {
    const layer = context(s), e = popLayerEntry(s, 'pixels');
    if (!pixels.length) return;
    const image = layer.createImageData(e.canvas.width, e.canvas.height), data = image.data;
    const bytes = new Uint8Array(data.buffer);
    if (pixels.copyTo) pixels.copyTo(bytes); else bytes.set(pixels);
    for (let i = 0; i < data.length; i += 4)
        if (data[i+3]) for (let c = i; c < i + 3; c++) data[c] = Math.round(data[c] * 255 / data[i+3]);
    layer.putImageData(image, 0, 0);
    e.parent.save();
    try { e.parent.resetTransform(); e.parent.drawImage(e.canvas, e.x, e.y); }
    finally { e.parent.restore(); }
}
