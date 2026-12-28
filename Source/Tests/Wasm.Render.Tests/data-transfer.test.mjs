import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { File } from 'node:buffer';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);
const base64 = value => Buffer.from(value).toString('base64');
let nativeDrop;
function fireDrop(event) {
    if (!nativeDrop) {
        const previous = globalThis.window; const listeners = new Map();
        globalThis.window = { addEventListener(name, listener) { listeners.set(name, listener); } };
        try { api.startDropWatching(); nativeDrop = listeners.get('drop'); }
        finally { globalThis.window = previous; }
    }
    nativeDrop(event);
}

function fixture({ denied = false, custom = true } = {}) {
    const saved = { navigator: Object.getOwnPropertyDescriptor(globalThis, 'navigator'), item: globalThis.ClipboardItem };
    let items = [], writes = 0;
    globalThis.ClipboardItem = class {
        static supports(type) { return custom || !type.startsWith('web '); }
        constructor(data) { this.data = data; this.types = Object.keys(data); }
        async getType(type) { return this.data[type]; }
    };
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { clipboard: {
        async write(value) { if (denied) throw new Error('permission'); writes++; items = value; },
        async read() { if (denied) throw new Error('permission'); return items; }
    } } });
    return { get items() { return items; }, get writes() { return writes; }, restore() {
        if (saved.navigator) Object.defineProperty(globalThis, 'navigator', saved.navigator); else delete globalThis.navigator;
        globalThis.ClipboardItem = saved.item;
    } };
}
test('one native item publishes plain/HTML/RTF/custom and round-trips exact bytes', async () => {
    const f = fixture();
    try {
        const formats = ['text/plain', 'text/html', 'text/rtf', 'application/x-node'];
        const values = [base64('中文 😀'), base64('<b>中文</b>'), base64('{\\rtf1 hi}'), base64([0, 255, 7])];
        assert.equal(await api.clipboardWriteData(formats, values), true);
        assert.equal(f.items.length, 1); assert.equal(f.writes, 1);
        assert.deepEqual(f.items[0].types, ['text/plain', 'text/html', 'web text/rtf', 'web application/x-node']);
        const result = JSON.parse(await api.clipboardReadData(formats));
        formats.forEach((format, index) => assert.equal(result[format], values[index]));
        assert.deepEqual(Object.keys(JSON.parse(await api.clipboardReadData(['text/html']))), ['text/html']);
    } finally { f.restore(); }
});
test('unsupported custom format or denied operation never writes a partial item', async () => {
    for (const options of [{ custom: false }, { denied: true }]) {
        const f = fixture(options);
        try {
            assert.equal(await api.clipboardWriteData(['text/plain', 'application/x-node'], [base64('x'), base64([1])]), false);
            assert.equal(f.writes, 0);
            if (options.denied) assert.equal(await api.clipboardReadData(['text/plain']), null);
        } finally { f.restore(); }
    }
});
test('Windows WebKit native commands preserve clipboard formats, denial and focus', async () => {
    const saved = {navigator:Object.getOwnPropertyDescriptor(globalThis,'navigator'), document:globalThis.document, window:globalThis.window};
    const requests = [], stagingListeners = new Map();
    const active = {isConnected:true,focus(){document.activeElement=this;}};
    const anchor = {isConnected:true}, focus = {isConnected:true};
    const domSelection = {anchorNode:anchor,anchorOffset:3,focusNode:focus,focusOffset:1,setBaseAndExtent(...points){this.restored=points;}};
    let denied = false, canceledCopy = false, target;
    Object.defineProperty(globalThis,'navigator',{configurable:true,value:{platform:'Win32',vendor:'Apple Computer, Inc.'}});
    globalThis.window = {isSecureContext:true};
    globalThis.document = {
        body:{appendChild(node){target=node;}},
        activeElement:active,
        addEventListener(name,handler){stagingListeners.set(name,handler);},
        removeEventListener(name,handler){assert.equal(stagingListeners.get(name),handler);stagingListeners.delete(name);},
        getSelection:()=>domSelection,
        createElement(tag) {
            return {tag,style:{},handlers:{},setAttribute(){},focus(){document.activeElement=this;},
                select(){assert.equal(this.value,'plain');},addEventListener(type,handler){this.handlers[type]=handler;},
                remove(){this.removed=true;}};
        },
        execCommand(action) {
            requests.push(action);
            for (const type of ['focus','selectionchange']) {
                let stopped = false;
                stagingListeners.get(type)({type,target:active,relatedTarget:null,stopImmediatePropagation(){stopped=true;}});
                assert.equal(stopped,true);
            }
            if (denied) return false;
            const event = {isTrusted:true,defaultPrevented:canceledCopy,stopPropagation(){},preventDefault(){this.defaultPrevented=true;}};
            if (action==='copy') {
                target.handlers.copy(event);
            } else {
                event.clipboardData={getData:type=>type==='text/plain'?'one\r\ntwo':''};
                target.handlers.paste(event);
                target.handlers.beforeinput({...event,inputType:'insertFromPaste',
                    dataTransfer:{getData:type=>type==='text/html'?'<b>one</b><br>two':'onetwo'}});
            }
            return true;
        }
    };
    try {
        assert.equal(api.clipboardWriteNativeData(['text/plain'],[base64('plain')]),true);
        assert.equal(target.removed,true);
        assert.equal(document.activeElement,active);
        assert.deepEqual(domSelection.restored,[anchor,3,focus,1]);
        assert.deepEqual(JSON.parse(api.clipboardReadNativeData(['text/plain','text/html','text/rtf'])),
            {'text/plain':base64('one\r\ntwo'),'text/html':base64('<b>one</b><br>two')});
        assert.equal(target.removed,true);
        assert.equal(document.activeElement,active);
        denied=true;
        assert.equal(await api.clipboardReadData(['text/plain']),null);
        assert.equal(await api.clipboardWriteText('plain'),false);
        denied=false;canceledCopy=true;
        assert.equal(await api.clipboardWriteText('plain'),false);
        assert.equal(target.removed,true);
        assert.equal(document.activeElement,active);
        assert.equal(await api.clipboardWriteData(['text/html','application/x-node'],[base64('<b>x</b>'),base64('x')]),false);
        assert.deepEqual(requests,['copy','paste','paste','copy','copy']);
        assert.equal(stagingListeners.size,0);
    } finally {
        Object.defineProperty(globalThis,'navigator',saved.navigator);
        globalThis.document=saved.document;
        globalThis.window=saved.window;
    }
});
test('payload budgets and malformed base64 reject before publication', async () => {
    const f = fixture();
    try {
        assert.equal(await api.clipboardWriteData(['application/x'], ['%%%']), false);
        assert.equal(await api.clipboardWriteData(['application/x'], [base64(new Uint8Array(16 * 1024 * 1024 + 1))]), false);
        assert.equal(f.writes, 0);
    } finally { f.restore(); }
});
test('drop captures alternative UTF-8 representations inside the native event lifetime', () => {
        fireDrop({ preventDefault() {}, clientX: 10, clientY: 20, dataTransfer: {
            files: [], types: ['text/plain', 'text/html', 'application/x-node', 'Files'], getData(type) { return type === 'text/plain' ? '你好' : type === 'text/html' ? '<b>你好</b>' : '<flow/>'; }
        } });
        const result = JSON.parse(api.getDropState());
        assert.equal(result.data['text/plain'], base64('你好')); assert.equal(result.data['text/html'], base64('<b>你好</b>'));
        assert.equal(result.data['application/x-node'], base64('<flow/>')); assert.equal(result.fileCount, 0);
});

function dragFixture() {
    const previous = { document: globalThis.document, ImageData: globalThis.ImageData };
    const listeners = new Map(), ghosts = [], calls = [];
    globalThis.document = { body: { appendChild(value) { ghosts.push(value); } }, createElement(kind) {
        return { kind, style: {}, removed: false, remove() { this.removed = true; }, getContext(name) {
            calls.push(name); return { putImageData(image) { calls.push(image); } };
        } };
    } };
    globalThis.ImageData = class { constructor(data, width, height) { Object.assign(this, { data, width, height }); } };
    const view = { draggable: true, getBoundingClientRect() { return { left: 20, top: 30 }; },
        addEventListener(name, callback, capture) { listeners.set(name, { callback, capture }); },
        removeEventListener(name, callback, capture) { assert.deepEqual(listeners.get(name), { callback, capture }); listeners.delete(name); }
    };
    const values = new Map(); const transfer = { effectAllowed: '', dropEffect: 'none', files: [],
        setData(name, value) { values.set(name, value); }, getData(name) { return values.get(name) || ''; }, get types() { return [...values.keys()]; },
        setDragImage(value) { this.image = value; }
    };
    return { view, transfer, ghosts, calls, listeners, fire(name, detail = {}) {
        const event = { button: 0, pointerType: 'mouse', clientX: 27, clientY: 39, dataTransfer: transfer, preventDefault() { this.prevented = true; }, ...detail };
        listeners.get(name)?.callback(event); return event;
    }, restore() { globalThis.document = previous.document; globalThis.ImageData = previous.ImageData; } };
}

test('native source arms only an eligible gesture and preserves binary alternatives across browser windows', () => {
    const f = dragFixture(); let began = 0; const ended = [], prepared = [];
    const formats = { 'text/plain': base64('中文'), 'text/html': base64('<b>中文</b>'), 'application/x-ink': base64([0, 255, 7]) };
    const id = api.bindDragSource(f.view, (x, y, modifiers) => {
        prepared.push([x, y, modifiers]); return modifiers === 4 ? JSON.stringify({ formats, preview: { label: '<unsafe>', foreground: 'blue', background: 'white', border: 'red' } }) : null;
    }, () => { began++; return true; }, value => ended.push(value));
    try {
        assert.equal(f.view.draggable, false); f.fire('pointerdown'); assert.equal(f.view.draggable, false);
        assert.equal(f.fire('dragstart').prevented, true); assert.equal(began, 0);
        f.fire('pointerdown', { altKey: true }); assert.equal(f.view.draggable, true);
        assert.equal(f.fire('dragstart').prevented, undefined); assert.equal(began, 1);
        assert.equal(f.transfer.effectAllowed, 'copy'); assert.equal(f.transfer.getData('text/html'), '<b>中文</b>');
        assert.equal(f.transfer.getData('application/x-ink'), '');
        assert.equal(f.transfer.image.textContent, '<unsafe>'); assert.equal(f.transfer.image.style.color, 'blue'); assert.equal(f.calls.length, 0);
        fireDrop({ preventDefault() {}, clientX: 50, clientY: 60, dataTransfer: f.transfer });
        assert.deepEqual(JSON.parse(api.getDropState()).data, formats);
        f.transfer.dropEffect = 'copy'; f.fire('dragend'); f.fire('dragend'); assert.deepEqual(ended, [true]);
        assert.equal(f.ghosts[0].removed, true); assert.deepEqual(prepared.at(-1), [7, 9, 4]);
    } finally { api.unbindDragSource(id); assert.equal(f.view.draggable, true); assert.equal(f.listeners.size, 0); f.restore(); }
});

test('pointer cancellation retires pending data, native disposal finishes only once', () => {
    const f = dragFixture(), ended = []; let modifiers;
    const id = api.bindDragSource(f.view, (_x, _y, keys) => { modifiers = keys; return JSON.stringify({ formats: { 'text/plain': base64('copy') } }); }, () => true, value => ended.push(value));
    try {
        f.fire('pointerdown', { pointerType: 'touch' }); assert.equal(modifiers, -1);
        f.fire('pointercancel'); f.fire('pointercancel'); assert.deepEqual(ended, [false]); assert.equal(f.view.draggable, false);
        f.fire('pointerdown'); f.fire('dragstart'); api.unbindDragSource(id); api.unbindDragSource(id);
        assert.deepEqual(ended, [false, false]); assert.equal(f.ghosts[0].removed, true); assert.equal(f.listeners.size, 0);
    } finally { api.unbindDragSource(id); f.restore(); }
});

test('retired sources and invalid previews cancel without borrowing the app canvas', () => {
    for (const invalid of [false, true]) {
        const f = dragFixture(), ended = []; let starts = 0;
        const id = api.bindDragSource(f.view, () => JSON.stringify({ formats: { 'text/plain': base64('copy') }, preview: { pixels: base64([1, 2, 3, 255]), width: invalid ? 2048 : 1, height: 1 } }),
            () => { starts++; return false; }, value => ended.push(value));
        try {
            f.fire('pointerdown'); assert.equal(f.fire('dragstart').prevented, true); assert.deepEqual(ended, [false]);
            assert.equal(starts, invalid ? 0 : 1);
            if (!invalid) { assert.equal(f.transfer.image.kind, 'canvas'); assert.equal(f.calls[0], '2d'); assert.equal(f.ghosts[0].removed, true); }
        } finally { api.unbindDragSource(id); f.restore(); }
    }
});

test('oversized or malformed browser envelopes cannot inject unbounded native packets', () => {
    for (const formats of [{ 'application/x': '%%%' }, Object.fromEntries(Array.from({ length: 33 }, (_, i) => [`application/x-${i}`, base64('x')]))]) {
        fireDrop({ preventDefault() {}, clientX: 0, clientY: 0, dataTransfer: { files: [], types: ['application/vnd.mxui.transfer+json', 'text/plain'],
            getData(type) { return type === 'text/plain' ? 'fallback' : JSON.stringify({ version: 1, formats }); }
        } });
        assert.deepEqual(JSON.parse(api.getDropState()).data, { 'text/plain': base64('fallback') });
    }
});

test('file drops transfer owned Blob references without eager reads or a retired global cache', async () => {
    let read = 0;
    const original = new Blob([new Uint8Array([0, 255, 3, 4])], { type: 'application/octet-stream' });
    original.name = 'data.bin'; const slice = original.slice.bind(original);
    original.slice = (...args) => { read++; return slice(...args); };
    const drop = files => fireDrop({ preventDefault() {}, clientX: 0, clientY: 0, dataTransfer: { files, types: ['Files'], getData() { return ''; } } });
    drop([original]); const first = api.captureDroppedFileImports();
    assert.equal(read, 0); assert.deepEqual(api.captureDroppedFileImports(), []);
    drop([new Blob(['next'])]); const second = api.captureDroppedFileImports(); assert.notEqual(first[0], second[0]);
    assert.deepEqual(Buffer.from(await api.readImportFileChunk(first[0], 1, 2), 'base64'), Buffer.from([255, 3])); assert.equal(read, 1);
});

test('browser file chunks reject oversized requests and preserve large file byte offsets', async () => {
    const bytes = Uint8Array.from({ length: 131073 }, (_, i) => i % 251); const blob = new Blob([bytes]);
    assert.deepEqual(Buffer.from(await api.readImportFileChunk(blob, 65536, 65536), 'base64'), Buffer.from(bytes.slice(65536, 131072)));
    for (const [offset, count] of [[-1, 2], [0, 65537], [Number.MAX_SAFE_INTEGER + 1, 1], [0, -1]])
        await assert.rejects(api.readImportFileChunk(blob, offset, count));
    assert.equal(await api.readImportFileChunk(blob, bytes.length, 1), '');
});

test('clipboard file import keeps binary Blobs and URI metadata separate from custom documents', async () => {
    const f = fixture();
    try {
        assert.equal(await api.clipboardWriteData(['text/plain', 'text/uri-list', 'image/png', 'application/x-node'], [base64('label'), base64('https://example.com/\r\n'), base64([0, 255, 7]), base64('<flow/>')]), true);
        const files = await api.clipboardReadFileImports(); assert.equal(files.length, 1); assert.equal(files[0].type, 'image/png');
        assert.equal(files[0].size, 3); assert.equal(files[0].name, 'clipboard-1.png'); assert.match(files.uriList, /https:\/\/example.com\//);
        assert.deepEqual(Buffer.from(await api.readImportFileChunk(files[0], 0, 3), 'base64'), Buffer.from([0, 255, 7]));
    } finally { f.restore(); }
});

test('denied clipboard reads and oversized native file lists do not produce partial batches', async () => {
    const f = fixture({ denied: true });
    try { assert.equal(await api.clipboardReadFileImports(), null); } finally { f.restore(); }
    fireDrop({ preventDefault() {}, clientX: 0, clientY: 0, dataTransfer: { files: Array.from({ length: 129 }, () => new Blob()), types: ['Files'], getData() { return ''; } } });
    assert.throws(() => api.captureDroppedFileImports(), /Too many/); assert.deepEqual(api.captureDroppedFileImports(), []);
});

test('ready files use the native File channel alongside text without URI or app-canvas capture', async () => {
    const previous = globalThis.File; globalThis.File = File;
    const f = dragFixture(), files = [];
    f.transfer.items = { add(file) { files.push(file); f.transfer.files.push(file); return file; } };
    const id = api.bindDragSource(f.view, () => JSON.stringify({ formats: { 'text/plain': base64('two files') }, files: [
        { name: '中文.txt', type: 'text/plain', bytes: base64('hello') }, { name: 'data.bin', type: 'application/octet-stream', bytes: base64([0, 255]) }
    ] }), () => true, () => {});
    try {
        f.fire('pointerdown'); assert.equal(f.fire('dragstart').prevented, undefined);
        assert.equal(files.length, 2); assert.equal(files[0].name, '中文.txt'); assert.equal(await files[0].text(), 'hello');
        assert.deepEqual(new Uint8Array(await files[1].arrayBuffer()), new Uint8Array([0, 255]));
        assert.equal(f.transfer.getData('text/uri-list'), ''); assert.equal(f.calls.length, 0);
        fireDrop({ preventDefault() {}, clientX: 0, clientY: 0, dataTransfer: f.transfer });
        assert.equal(api.captureDroppedFileImports().length, 2);
    } finally { api.unbindDragSource(id); f.restore(); globalThis.File = previous; }
});

test('file-only drag is accepted and unsafe file names or unavailable File channel cancel', () => {
    const previous = globalThis.File; globalThis.File = File;
    for (const name of ['note.txt', '../escape', 'bad\\path']) {
        const f = dragFixture(); let starts = 0; f.transfer.items = { add() { return {}; } };
        const id = api.bindDragSource(f.view, () => JSON.stringify({ formats: {}, files: [{ name, bytes: base64('x') }] }), () => { starts++; return true; }, () => {});
        try { f.fire('pointerdown'); assert.equal(!!f.fire('dragstart').prevented, name !== 'note.txt'); assert.equal(starts, name === 'note.txt' ? 1 : 0); }
        finally { api.unbindDragSource(id); f.restore(); }
    }
    globalThis.File = previous;
});

test('clipboard snapshot reads the first item once and rejects permission denial', async () => {
    const f = fixture();
    try {
        let reads = 0;
        assert.equal(await api.clipboardWriteData(['text/plain'], [base64('first')]), true);
        navigator.clipboard.read = async () => {
            reads++;
            return [...f.items, {types:['image/png'], getType() { throw Error('second item'); }}];
        };
        const snapshot = JSON.parse(await api.clipboardReadSnapshot(['text/plain']));
        assert.equal(JSON.parse(snapshot.data)['text/plain'], base64('first'));
        assert.equal(snapshot.image, null);
        assert.equal(reads, 1);
        navigator.clipboard.read = async () => { throw new DOMException('denied', 'NotAllowedError'); };
        assert.equal(await api.clipboardReadSnapshot(['text/plain']), 'AccessDenied');
    } finally { f.restore(); }
});

test('combined clipboard write submits text and promised PNG in one item without partial fallback', async () => {
    const f = fixture();
    const prior = Object.getOwnPropertyDescriptor(globalThis, 'document');
    try {
        Object.defineProperty(globalThis, 'document', { configurable: true, value: {
            createElement: () => ({
                getContext: () => ({
                    createImageData: () => ({data: new Uint8ClampedArray(4)}),
                    putImageData() {}
                }),
                toBlob: done => done(new Blob(['PNG'], {type: 'image/png'}))
            })
        }});
        const rgba = new Uint8Array([1, 2, 3, 255]);
        assert.equal(await api.clipboardWriteSnapshot(['text/plain'], [base64('abc')], 1, 1, rgba), true);
        assert.equal(f.writes, 1);
        assert.equal(f.items.length, 1);
        assert.equal(await (await f.items[0].getType('text/plain')).text(), 'abc');
        assert.equal((await f.items[0].getType('image/png')).type, 'image/png');
        assert.equal(await api.clipboardWriteSnapshot(['image/png'], [base64('conflict')], 1, 1, rgba), false);
        assert.equal(f.writes, 1);
        navigator.clipboard.write = async () => { throw new DOMException('denied', 'NotAllowedError'); };
        assert.equal(await api.clipboardWriteSnapshotStatus(['text/plain'], [base64('abc')], 1, 1, rgba), 'AccessDenied');
        assert.equal(await api.clipboardWriteSnapshot(['text/plain'], [base64('abc')], 1, 1, rgba), false);
        assert.equal(await api.clipboardWriteData(['text/plain'], [base64('abc')]), false);
    } finally {
        if (prior) Object.defineProperty(globalThis, 'document', prior);
        else delete globalThis.document;
        f.restore();
    }
});

test('window drag reports source operations and modifiers and returns the routed result', () => {
    const previous = globalThis.window, handlers = new Map();
    globalThis.window = { addEventListener(name, callback) {
        const list = handlers.get(name) ?? [];
        list.push(callback); handlers.set(name, list);
    }};
    try {
        api.startDropWatching();
        for (const phase of ['dragenter','dragover','drop']) {
            const event = { preventDefault(){}, ctrlKey:true, shiftKey:true, clientX:3, clientY:9,
                dataTransfer:{effectAllowed:'copyMove',types:[],files:[],getData(){return ''}} };
            api.onWindow(phase, () => {
                const state = JSON.parse(api.getDropState());
                assert.equal(state.modifiers,3);
                assert.equal(state.allowed,3);
                api.setDropEffect(phase === 'dragover' ? 2 : 0);
            });
            for (const handler of handlers.get(phase)) handler(event);
            assert.equal(event.dataTransfer.dropEffect, phase === 'drop' ? 'none' : phase === 'dragover' ? 'move' : 'copy');
        }
    } finally { globalThis.window=previous; }
});
