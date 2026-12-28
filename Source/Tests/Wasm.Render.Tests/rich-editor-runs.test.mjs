import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Dom/wwwroot/rich-editor.js', import.meta.url), 'utf8');
const { bindRichEditor } = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

// A packet row is the run's text and style fields, URI-encoded and tab-separated (DomPresentation.SerializeRichRuns).
const row = fields => fields.map(encodeURIComponent).join('\t');

function editor(submit = () => {}, browser) {
    const children = [], events = new Map(), inputEvents = new Map();
    const document = {
        defaultView: browser,
        activeElement: null, addEventListener(name, handler) { events.set(name, handler); }, removeEventListener() {},
        createDocumentFragment() { const nodes = []; return { nodes, appendChild(node) { nodes.push(node); }, get textContent() { return nodes.map(n => n.textContent ?? '').join(''); } }; },
        createElement(tag) { return { tagName: tag.toUpperCase(), style: {}, textContent: '', setAttribute() {} }; },
    };
    const element = { ownerDocument: document, style: {}, addEventListener(name, handler) { inputEvents.set(name, handler); },
        removeEventListener() {}, setAttribute() {}, replaceChildren(fragment) { children.length = 0; children.push(...fragment.nodes); } };
    return { element, children, document, events, inputEvents, view: bindRichEditor({ element }, submit) };
}

function mountSelection({element, children, document}, text) {
    const node = {length:text.length};
    const selection = {
        anchorNode:node, focusNode:node, anchorOffset:0, focusOffset:0,
        setBaseAndExtent(_, anchor, __, caret) { this.anchorOffset = anchor; this.focusOffset = caret; }
    };
    children.push({firstChild:node});
    Object.assign(element, {children, textContent:text, contains:other=>other===node});
    Object.assign(document, {activeElement:element, getSelection:()=>selection,
        createRange:()=>({selectNodeContents(){}, setEnd(_, offset){ this.offset=offset; },
            toString(){ return text.slice(0,this.offset); }})});
    return selection;
}

test('runs carry their baseline alignment as CSS vertical-align', () => {
    const { children, view } = editor();
    view.render([
        row(['x', '', '', '', '', '', '']),
        row(['2', '', '', '', '', '', '', 'super']),
        row(['i', '', '', '', '', '', '', 'sub']),
    ].join('\n') + '\n');
    assert.deepEqual(children.map(span => span.style.verticalAlign), ['', 'super', 'sub']);
    assert.equal(children.map(span => span.textContent).join(''), 'x2i');
});

test('editor renders only provider-marked discretionary breaks and retains native small caps', () => {
    const { children, view } = editor();
    view.render('@language\ten\n'+row(['typography','Arial','18px','400','normal','','','','','','','3h,6b','small-caps'])+'\n');
    assert.equal(children.length,1);
    assert.equal(children[0].textContent,'typ\u00ADogr\u200Baphy');
    assert.equal(children[0].style.fontVariantCaps,'small-caps');
});

test('a managed selection acknowledgement leaves a newer browser selection intact', () => {
    const submitted = [];
    const fixture = editor((...args) => submitted.push(args));
    const { events, view } = fixture;
    const text = 'ABCDE';
    const selection = mountSelection(fixture, text), node = selection.anchorNode;
    view.sync(text, 0, 0);
    selection.setBaseAndExtent(node, 4, node, 2);
    events.get('selectionchange')();
    assert.deepEqual(submitted, [['selection', '', 4, 2]]);

    selection.setBaseAndExtent(node, 4, node, 1);
    view.sync(text, 4, 2);
    assert.equal(selection.focusOffset, 1);
    events.get('selectionchange')();
    assert.deepEqual(submitted.at(-1), ['selection', '', 4, 1]);

    view.sync(text, 3, 3);
    assert.deepEqual([selection.anchorOffset, selection.focusOffset], [3, 3]);
});

test('a stale browser child index does not interrupt managed selection restoration', () => {
    const submitted = [];
    const fixture = editor((...args) => submitted.push(args));
    const { events, view } = fixture;
    const selection = mountSelection(fixture, 'ABCDE');
    view.sync('ABCDE', 0, 0);
    selection.focusOffset = 6;
    events.get('selectionchange')();
    assert.deepEqual(submitted, []);
    view.restoreSelection();
    assert.deepEqual([selection.anchorOffset, selection.focusOffset], [0, 0]);
});

test('Windows WebKit uses native clipboard I/O and commits approved edits through the managed bridge', () => {
    const submitted = [], timeouts = [];
    let allowCut = true;
    const fixture = editor((...args) => {
        submitted.push(args);
        return args[0] !== 'native-cut' || allowCut;
    }, {
        navigator: {platform:'Win32', vendor:'Apple Computer, Inc.'},
        setTimeout: handler => timeouts.push(handler)
    });
    const selection = mountSelection(fixture, 'ABCDE');
    const { inputEvents, view } = fixture;
    view.sync('ABCDE', 4, 1);
    const dispatch = (name, args = {}) => {
        let prevented = false;
        inputEvents.get(name)({isTrusted:true, preventDefault(){prevented=true;}, ...args});
        return prevented;
    };

    assert.equal(dispatch('copy'), false);
    assert.deepEqual(submitted.pop(), ['native-copy']);
    assert.equal(dispatch('cut'), false);
    assert.deepEqual(submitted.pop(), ['native-cut']);
    assert.equal(dispatch('beforeinput', {inputType:'deleteByCut'}), true);
    assert.deepEqual(submitted.pop(), ['replace', '', 1, 4]);

    allowCut = false;
    assert.equal(dispatch('cut'), true);
    assert.deepEqual(submitted.pop(), ['native-cut']);
    assert.equal(dispatch('beforeinput', {inputType:'deleteByCut'}), true);
    assert.deepEqual(submitted, []);

    allowCut = true;
    assert.equal(dispatch('cut'), false);
    assert.deepEqual(submitted.pop(), ['native-cut']);
    selection.focusOffset = 2;
    dispatch('beforeinput', {inputType:'deleteByCut'});
    assert.deepEqual(submitted, [], 'A selection change invalidates the authorized cut.');
    timeouts.forEach(handler => handler());

    assert.equal(dispatch('paste'), false);
    submitted.length = 0;
    const dataTransfer = {};
    assert.equal(dispatch('beforeinput', {inputType:'insertFromPaste', dataTransfer}), true);
    assert.deepEqual(submitted, [['portable-paste', '', 0, 0, dataTransfer]]);
});

test('packets without the alignment field keep the baseline', () => {
    const { children, view } = editor();
    view.render(row(['plain', 'Arial', '14px', '400', 'normal', '#000000FF', 'underline']) + '\n');
    assert.equal(children[0].style.verticalAlign, '');
    assert.equal(children[0].style.textDecorationLine, 'underline');
});

test('a baseline decoration is an underline raised onto the baseline', () => {
    const { children, view } = editor();
    view.render([
        row(['a', '', '', '', '', '', 'baseline']),
        row(['b', '', '', '', '', '', 'line-through baseline']),
        row(['c', '', '', '', '', '', 'underline']),
    ].join('\n') + '\n');
    assert.deepEqual(children.map(span => span.style.textDecorationLine), ['underline', 'line-through underline', 'underline']);
    assert.deepEqual(children.map(span => span.style.textUnderlineOffset), ['-0.1em', '-0.1em', '']);
});
