// DOM-only layout for a statically described, passive data-template island.
// The framework owns each handle; the drawing tree borrows its real DOM shell.
const hosts = new WeakMap();
const handles = new WeakSet();
let nextId = 0;
const kinds = new Set(['border', 'grid', 'stack', 'text']);
const properties = new Set([
    'display','boxSizing','width','height','minWidth','minHeight','maxWidth','maxHeight',
    'padding','paddingLeft','paddingTop','paddingRight','paddingBottom',
    'margin','marginLeft','marginTop','marginRight','marginBottom',
    'border','borderWidth','borderColor','borderStyle','borderRadius',
    'borderTopLeftRadius','borderTopRightRadius','borderBottomLeftRadius','borderBottomRightRadius',
    'background','backgroundColor','color','opacity',
    'font','fontFamily','fontSize','fontWeight','fontStyle','lineHeight','letterSpacing',
    'whiteSpace','overflow','overflowX','overflowY','overflowWrap','wordBreak','textAlign','direction','unicodeBidi',
    'textOverflow','textDecoration','textDecorationLine','textDecorationColor',
    'gridTemplateRows','gridTemplateColumns','gridAutoRows','gridAutoColumns',
    'gridRow','gridColumn','gridRowStart','gridRowEnd','gridColumnStart','gridColumnEnd',
    'gap','rowGap','columnGap','flexDirection','flexWrap','flexGrow','flexShrink','flexBasis',
    'alignItems','alignSelf','alignContent','justifyItems','justifySelf','justifyContent',
    'webkitLineClamp','webkitBoxOrient','lineClamp'
]);
const normalized = name => name.replace(/^-webkit-/, 'webkit-').replace(/-([a-z])/g, (_, c) => c.toUpperCase());
const px = value => `${value}px`;

function parse(json) {
    if (typeof json !== 'string' || json.length > 2097152) throw new TypeError('Invalid DOM template packet.');
    const plan = JSON.parse(json);
    if (!plan || !Array.isArray(plan.nodes) || !plan.nodes.length || plan.nodes.length > 4096)
        throw new TypeError('A DOM template needs a bounded node tree.');
    let textLength = 0;
    const children = new Uint16Array(plan.nodes.length);
    const nodes = plan.nodes.map((node, index) => {
        if (!node || !kinds.has(node.kind) || !Number.isInteger(node.parent) ||
            (index === 0 ? node.parent !== -1 : node.parent < 0 || node.parent >= index))
            throw new TypeError('Invalid DOM template node or parent.');
        if (index) {
            const parent = plan.nodes[node.parent];
            if (parent.kind === 'text' || parent.kind === 'border' && ++children[node.parent] > 1)
                throw new TypeError('Invalid DOM template child content.');
        }
        if (node.text !== undefined && typeof node.text !== 'string') throw new TypeError('Template text must be a string.');
        const text = node.text ?? '';
        if (node.kind !== 'text' && text.length || (textLength += text.length) > 1048576)
            throw new TypeError('Invalid DOM template text.');
        const style = {};
        if (node.style !== undefined && (!node.style || typeof node.style !== 'object' || Array.isArray(node.style)))
            throw new TypeError('Template style must be a CSS property map.');
        for (const [key, value] of Object.entries(node.style ?? {})) {
            const name = normalized(key);
            if (!properties.has(name) || !(typeof value === 'string' || typeof value === 'number' && Number.isFinite(value)) ||
                String(value).length > 4096 || /url\s*\(/i.test(String(value)))
                throw new TypeError('Unsupported DOM template style.');
            style[name] = String(value);
        }
        // CSS layout owns inner geometry. No absolute descendants, native input,
        // scrolling or browser focus is introduced by the passive wire format.
        return { parent: node.parent, kind: node.kind, text, style };
    });
    return nodes;
}

function check(handle) {
    if (!handle || !handles.has(handle) || handle.disposed || handle.host.disposed)
        throw new Error('DOM template layout has been disposed.');
}

function hostFor(value) {
    const root = value?.root ?? value; // Drawing session or its surface root.
    if (!root?.ownerDocument?.body) throw new TypeError('A DOM surface document is required.');
    let host = hosts.get(root);
    if (!host) {
        const container = root.ownerDocument.createElement('div');
        Object.assign(container.style, { position: 'absolute', left: '-100000px', top: '0px',
            visibility: 'hidden', pointerEvents: 'none', contain: 'strict', width: '0px', height: '0px' });
        container.setAttribute('data-mxui-dom-template-measure', '');
        root.ownerDocument.body.appendChild(container);
        host = { root, container, handles: new Set(), disposed: false };
        hosts.set(root, host);
    }
    return host;
}

function elementStyle(node) {
    return {
        display: node.kind === 'grid' || node.kind === 'border' ? 'grid' : node.kind === 'stack' ? 'flex' : 'block',
        boxSizing: 'border-box', minWidth: '0px', margin: '0px', padding: '0px', border: '0px',
        ...(node.kind === 'stack' ? { flexDirection: 'column' } : {}),
        ...(node.kind === 'text' ? { whiteSpace: 'pre-wrap', overflowWrap: 'break-word' } : {}),
        ...node.style,
        position: 'relative', pointerEvents: 'none', userSelect: 'none', flexShrink: node.style.flexShrink ?? '0'
    };
}

function update(handle, nodes) {
    const previous = handle.nodes;
    const sameTree = previous.length === nodes.length && nodes.every((node, i) =>
        previous[i].parent === node.parent && previous[i].kind === node.kind);
    const elements = sameTree ? handle.elements : nodes.map(() => handle.root.ownerDocument.createElement('span'));
    for (let index = 0; index < nodes.length; index++) {
        const node = nodes[index], element = elements[index], style = elementStyle(node);
        const priorStyle = sameTree ? elementStyle(previous[index]) : {};
        for (const key of Object.keys(priorStyle)) if (!(key in style)) element.style[key] = '';
        for (const [key, value] of Object.entries(style)) if (priorStyle[key] !== value) element.style[key] = value;
        if (node.kind === 'text' && style.unicodeBidi === 'plaintext') element.setAttribute('dir', 'auto');
        else element.removeAttribute('dir');
        if (!sameTree || previous[index].text !== node.text) {
            if (node.kind === 'text') element.textContent = node.text;
        }
        if (!sameTree && index) elements[node.parent].appendChild(element);
    }
    if (!sameTree) {
        handle.root.textContent = '';
        handle.root.appendChild(elements[0]);
    }
    handle.nodes = nodes; handle.elements = elements;
}

export function createTemplateLayout(hostRoot, json) {
    const nodes = parse(json); // Fail before allocating a host or changing live DOM.
    const host = hostFor(hostRoot), root = host.root.ownerDocument.createElement('span');
    Object.assign(root.style, { display: 'grid', position: 'relative', boxSizing: 'border-box',
        margin: '0px', padding: '0px', border: '0px', pointerEvents: 'none' });
    const handle = { id: ++nextId, root, host, nodes: [], elements: [], disposed: false };
    root.setAttribute('data-mxui-dom-template', String(handle.id));
    handles.add(handle); host.handles.add(handle);
    try { update(handle, nodes); host.container.appendChild(root); return handle; }
    catch (error) { disposeTemplateLayout(handle); throw error; }
}

export function updateTemplateLayout(handle, json) {
    check(handle); const nodes = parse(json); update(handle, nodes);
    if (handle.measurement) update(handle.measurement, nodes);
}

// A paint-only refresh keeps the validated node tree, text and CSS geometry.
// Validate the entire bounded patch before touching either live or mirror DOM.
export function updateTemplateLayoutPaint(handle, json) {
    check(handle);
    if (typeof json !== 'string' || json.length > 2097152) throw new TypeError('Invalid DOM template paint packet.');
    const input = JSON.parse(json), seen = new Set();
    if (!Array.isArray(input) || input.length > handle.nodes.length) throw new TypeError('Invalid DOM template paint updates.');
    const paint = new Set(['color', 'backgroundColor', 'borderColor', 'borderRadius', 'opacity']);
    const patches = input.map(change => {
        if (!Array.isArray(change) || change.length !== 2 || !Number.isInteger(change[0]) ||
            change[0] < 0 || change[0] >= handle.nodes.length || seen.has(change[0]) ||
            !change[1] || typeof change[1] !== 'object' || Array.isArray(change[1]))
            throw new TypeError('Invalid DOM template paint node.');
        seen.add(change[0]);
        const values = Object.entries(change[1]).map(([key, value]) => {
            const name = normalized(key);
            if (!paint.has(name) || value !== null && (!(typeof value === 'string' || typeof value === 'number' && Number.isFinite(value)) ||
                String(value).length > 4096 || /url\s*\(/i.test(String(value))))
                throw new TypeError('Unsupported DOM template paint style.');
            return [name, value === null ? null : String(value)];
        });
        return [change[0], values];
    });
    for (const [index, values] of patches) {
        const node = handle.nodes[index];
        for (const [key, value] of values) {
            if (value === null ? !(key in node.style) : node.style[key] === value) continue;
            if (value === null) delete node.style[key]; else node.style[key] = value;
            handle.elements[index].style[key] = value ?? '';
            if (handle.measurement) handle.measurement.elements[index].style[key] = value ?? '';
        }
    }
}
function constraint(value) {
    if (!Number.isFinite(value) || value < 0 && value !== -1) throw new RangeError('Invalid DOM template constraint.');
}

export function measureTemplateLayout(handle, width, height) {
    check(handle); constraint(width); constraint(height);
    // Moving the presented shell out and back invalidates the visible page's
    // layout for every item. Keep a passive mirror in the size-contained host;
    // both copies receive the same typed updates, with no geometry cache.
    if (!handle.measurement) {
        const root = handle.root.ownerDocument.createElement('span');
        Object.assign(root.style, { display: 'grid', position: 'relative', boxSizing: 'border-box',
            margin: '0px', padding: '0px', border: '0px', height: 'auto', maxWidth: 'none', visibility: 'hidden' });
        const measurement = {root,nodes:[],elements:[]};
        update(measurement, handle.nodes); handle.host.container.appendChild(root); handle.measurement = measurement;
    }
    const root = handle.measurement.root;
    const style = {width: width === -1 ? 'max-content' : px(width), maxHeight: height === -1 ? 'none' : px(height)};
    for (const [name, value] of Object.entries(style)) if (root.style[name] !== value) root.style[name] = value;
    const rect = root.getBoundingClientRect();
    if (![rect.width, rect.height].every(value => Number.isFinite(value) && value >= 0))
        throw new RangeError('DOM template layout produced non-finite geometry.');
    return { width: width === -1 ? rect.width : Math.min(width, rect.width),
        height: height === -1 ? rect.height : Math.min(height, rect.height) };
}

// Called by dom.js to borrow a retained node in the current frame's reconciliation.
export function templateLayoutNode(handle, hostRoot) {
    check(handle);
    if (handle.host.root !== hostRoot) throw new Error('A DOM template belongs to another render surface.');
    return { root: handle.root, key: `template:${handle.id}` };
}

export function disposeTemplateLayout(handle) {
    if (!handle || !handles.has(handle) || handle.disposed) return;
    handle.disposed = true; handle.root.remove(); handle.nodes = []; handle.elements = [];
    handle.measurement?.root.remove(); handle.measurement = null;
    const host = handle.host; host.handles.delete(handle);
    if (!host.handles.size) { host.container.remove(); hosts.delete(host.root); host.disposed = true; }
}

export function disposeTemplateLayouts(hostRoot) {
    const host = hosts.get(hostRoot); if (!host) return;
    for (const handle of [...host.handles]) disposeTemplateLayout(handle);
}
