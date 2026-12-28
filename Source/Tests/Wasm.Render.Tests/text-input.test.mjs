import test, { mock } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/render.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

class Element extends EventTarget {
    constructor() { super(); this.style = {}; this.value = ''; this.isConnected = false; this.clientWidth = 200; this.clientHeight = 100; }
    setAttribute() {}
    appendChild(child) { child.isConnected = true; child.parentElement = this; this.lastChild = child; }
    remove() { this.isConnected = false; if (document.activeElement === this) this.blur(); }
    getBoundingClientRect() { return { left: 20, top: 30, width: 200, height: 100 }; }
    focus() {
        if (document.activeElement === this) return;
        document.activeElement?.dispatchEvent(new Event('blur'));
        document.activeElement = this;
        this.dispatchEvent(new Event('focus'));
    }
    blur() {
        if (document.activeElement !== this) return;
        document.activeElement = document.body;
        this.dispatchEvent(new Event('blur'));
    }
}

function event(type, data = {}) { return Object.assign(new Event(type), data); }

test('return action consumes Enter once, preserves IME confirmation and restores automatic keyboard hints', () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true;
    const handle = api.attachTextInput(canvas, () => {}, () => {});
    let calls = 0;
    try {
        api.setTextKeyboardOptions(canvas, 6, false, () => calls++);
        api.setTextCaret(canvas, true, 0, 0, 1, 20); api.requestSurfaceFocus(canvas);
        const editor = document.activeElement;
        assert.equal(editor.enterKeyHint, 'search'); assert.equal(editor.inputMode, 'none'); assert.equal(editor.virtualKeyboardPolicy, 'manual');
        const enter = event('keydown', { key: 'Enter' });
        editor.dispatchEvent(enter); assert.equal(calls, 1);
        editor.dispatchEvent(event('keydown', { key: 'Enter', repeat: true })); assert.equal(calls, 1);
        editor.dispatchEvent(event('keydown', { key: 'Enter', isComposing: true })); assert.equal(calls, 1);
        editor.dispatchEvent(event('compositionstart'));
        editor.dispatchEvent(event('keydown', { key: 'Enter' })); assert.equal(calls, 1);
        editor.dispatchEvent(event('compositionend'));
        editor.dispatchEvent(event('keydown', { key: 'Enter', shiftKey: true })); assert.equal(calls, 1);
        api.setTextKeyboardOptions(canvas, 1, true, () => calls++);
        editor.dispatchEvent(event('keydown', { key: 'Enter' })); assert.equal(calls, 1);
        assert.equal(editor.enterKeyHint, 'enter'); assert.equal(editor.inputMode, 'text'); assert.equal(editor.virtualKeyboardPolicy, 'auto');
    } finally { api.detachTextInput(handle); }
});

test('explicit keyboard requests preserve editor focus and geometry refresh does not reopen it', () => {
    const oldNavigator = Object.getOwnPropertyDescriptor(globalThis, 'navigator');
    const oldSecure = globalThis.isSecureContext;
    let shown = 0, hidden = 0;
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { virtualKeyboard: { show() { shown++; }, hide() { hidden++; } }, userActivation: { hasBeenActive: false } } });
    globalThis.isSecureContext = true;
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true;
    const handle = api.attachTextInput(canvas, () => {}, () => {});
    try {
        assert.equal(api.softKeyboardCapabilities(), 7);
        assert.equal(api.setSoftKeyboardVisible(canvas, true), 1);
        api.setTextCaret(canvas, true, 1, 2, 1, 20); api.requestSurfaceFocus(canvas);
        const editor = document.activeElement;
        assert.equal(api.setSoftKeyboardVisible(canvas, true), 2);
        navigator.userActivation.hasBeenActive = true;
        assert.equal(api.setSoftKeyboardVisible(canvas, true), 3); assert.equal(shown, 1);
        assert.equal(api.setSoftKeyboardVisible(canvas, false), 3); assert.equal(hidden, 1);
        api.setTextCaret(canvas, true, 2, 2, 1, 20);
        assert.equal(shown, 1); assert.equal(document.activeElement, editor);
        globalThis.isSecureContext = false; assert.equal(api.setSoftKeyboardVisible(canvas, true), 0);
    } finally {
        api.detachTextInput(handle);
        if (oldNavigator) Object.defineProperty(globalThis, 'navigator', oldNavigator); else delete globalThis.navigator;
        globalThis.isSecureContext = oldSecure;
    }
});

test('browser text lease keeps canvas focus and commits IME text once', async () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true;
    const committed = [], composing = [];
    let focused = 0, blurred = 0;
    canvas.addEventListener('focus', () => focused++);
    canvas.addEventListener('blur', () => blurred++);
    const handle = api.attachTextInput(canvas,
        () => committed.push(api.getLastTextData()),
        () => composing.push(api.getLastTextData()));
    api.setTextCaret(canvas, true, 12, 8, 1, 18);
    assert.equal(api.requestSurfaceFocus(canvas), true);
    assert.equal(focused, 1);
    const editor = document.activeElement;
    assert.equal(editor.style.left, '32px');
    assert.equal(editor.style.top, '38px');
    editor.dispatchEvent(event('compositionstart'));
    assert.equal(api.isTextComposing(canvas), true);
    assert.deepEqual(composing, ['']);
    editor.dispatchEvent(event('compositionupdate', { data: 'に' }));
    editor.value = '日本';
    editor.dispatchEvent(event('compositionend', { data: '日本' }));
    await Promise.resolve();
    editor.dispatchEvent(event('input', { data: '日本', inputType: 'insertFromComposition' }));
    editor.dispatchEvent(event('keydown', { isComposing: false }));
    editor.value = 'A';
    editor.dispatchEvent(event('input', { data: 'A', inputType: 'insertText' }));
    assert.deepEqual(committed, ['日本', 'A']);
    assert.deepEqual(composing, ['', 'に', '']);
    assert.equal(api.isTextComposing(canvas), false);
    api.setTextCaret(canvas, false, 0, 0, 0, 0);
    assert.equal(document.activeElement, canvas);
    assert.equal(blurred, 0);
    api.detachTextInput(handle);
    assert.equal(editor.isConnected, false);
});

test('text lease releases logical focus when browser focus leaves the surface', () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true;
    let blurred = 0;
    canvas.addEventListener('blur', () => blurred++);
    const handle = api.attachTextInput(canvas, () => {}, () => {});
    api.setTextCaret(canvas, true, 0, 0, 1, 16);
    api.requestSurfaceFocus(canvas);
    const other = new Element(); other.isConnected = true;
    other.focus();
    assert.equal(blurred, 1);
    api.detachTextInput(handle);
});

test('canvas-to-textarea focus transfer is not a logical blur', () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true;
    let focus = 0, blur = 0;
    canvas.addEventListener('focus', () => focus++);
    canvas.addEventListener('blur', () => {
        if (!api.isSurfaceTextFocusTransfer(canvas)) blur++;
    });
    const handle = api.attachTextInput(canvas, () => {}, () => {});
    canvas.focus();
    api.setTextCaret(canvas, true, 10, 5, 1, 16);
    assert.equal(focus, 1);
    assert.equal(blur, 0);
    assert.notEqual(document.activeElement, canvas);
    assert.throws(() => api.attachTextInput(canvas, () => {}, () => {}), /already bound/);
    api.detachTextInput(handle);
});

test('text proxy reattaches after application root replacement', () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true;
    const committed = [];
    const handle = api.attachTextInput(canvas, () => committed.push(api.getLastTextData()), () => {});
    // ApplicationLifeCycle.ClearChildren(body) runs after attachTextInput in the real app.
    // The mock marks the proxy detached in the same way.
    const proxy = body.lastChild;
    proxy.remove();
    assert.equal(proxy.isConnected, false);
    api.setTextCaret(canvas, true, 8, 4, 1, 16);
    assert.equal(proxy.isConnected, true);
    assert.equal(api.requestSurfaceFocus(canvas), true);
    assert.equal(document.activeElement, proxy);
    proxy.value = 'A';
    proxy.dispatchEvent(event('input', { data: 'A', inputType: 'insertText' }));
    assert.deepEqual(committed, ['A']);
    api.detachTextInput(handle);
});

test('multiline native insert proposal commits once without splitting paragraph breaks or IME', () => {
 const body=new Element();body.isConnected=true;
 globalThis.document={body,activeElement:body,createElement:()=>new Element()};
 const canvas=new Element();canvas.isConnected=true;const committed=[];
 const handle=api.attachTextInput(canvas,()=>committed.push(api.getLastTextData()),()=>{});
 api.setTextCaret(canvas,true,0,0,1,16);api.requestSurfaceFocus(canvas);const editor=document.activeElement;
 const multiline='A\nאב\r\n😀';
 const insert=()=>Object.assign(new Event('beforeinput',{cancelable:true}),{inputType:'insertText',data:multiline,isComposing:false});
 const proposal=insert();editor.dispatchEvent(proposal);assert.equal(proposal.defaultPrevented,true);
 assert.deepEqual(committed,[multiline]);assert.equal(editor.value,'');
 editor.dispatchEvent(event('compositionstart'));
 const composing=insert();editor.dispatchEvent(composing);assert.equal(composing.defaultPrevented,false);
 assert.equal(committed.length,1);
 editor.dispatchEvent(event('compositionend',{data:multiline}));
 const echo=insert();editor.dispatchEvent(echo);assert.equal(echo.defaultPrevented,true);
 assert.deepEqual(committed,[multiline,multiline]);
 api.detachTextInput(handle);editor.dispatchEvent(insert());assert.equal(committed.length,2);
});

test('pressing the already focused editor again keeps browser focus on the text proxy (C96)', () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true; canvas.tabIndex = 0;
    const handle = api.attachTextInput(canvas, () => committed++, () => {});
    let committed = 0, moveFocus = false;
    // The managed press keeps the same logical editor, or moves focus to a non-text element.
    const pointer = api.attachPointerListener(canvas, 'pointerdown', () => { if (moveFocus) api.setTextCaret(canvas, false, 0, 0, 0, 0); });
    const press = () => {
        const ev = Object.assign(new Event('pointerdown', { cancelable: true }), { pointerType: 'mouse', pointerId: 1, button: 0, buttons: 1, clientX: 40, clientY: 40 });
        canvas.dispatchEvent(ev); return ev;
    };
    try {
        api.setTextCaret(canvas, true, 0, 0, 1, 20); api.requestSurfaceFocus(canvas);
        const editor = document.activeElement;
        assert.notEqual(editor, canvas);
        const again = press();
        assert.equal(document.activeElement, editor, 'a second press on the focused editor returns browser focus to the text proxy');
        assert.equal(again.defaultPrevented, true, 'the browser default must not move focus back to the canvas');
        editor.dispatchEvent(event('input', { data: 'b', inputType: 'insertText' }));
        assert.equal(committed, 1, 'typing after the second press reaches the editor');
        moveFocus = true; press();
        assert.equal(document.activeElement, canvas, 'a press that leaves the text editor keeps focus on the canvas');
    } finally { api.detachListener(pointer); api.detachTextInput(handle); }
});

test('leaving uncommitted IME text keeps the press while WebKit commits it, then returns focus to the surface (C101)', async () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true; canvas.tabIndex = 0;
    const committed = [];
    const handle = api.attachTextInput(canvas, () => committed.push(api.getLastTextData()), () => {});
    // Managed WasmSurfaceInput: a surface blur that is not a focus transfer cancels the press and drops focus.
    let lost = 0;
    const onBlur = () => { if (!api.isSurfaceTextFocusTransfer(canvas)) lost++; };
    canvas.addEventListener('blur', onBlur);
    // The press focuses a button: the managed caret becomes inactive.
    let atPress = [];
    const pointer = api.attachPointerListener(canvas, 'pointerdown', () => { atPress = [...committed]; api.setTextCaret(canvas, false, 0, 0, 0, 0); });
    const press = () => canvas.dispatchEvent(Object.assign(new Event('pointerdown', { cancelable: true }),
        { pointerType: 'touch', pointerId: 7, button: 0, buttons: 1, clientX: 40, clientY: 40 }));
    const tick = () => new Promise(resolve => setTimeout(resolve, 0));
    try {
        api.setTextCaret(canvas, true, 0, 0, 1, 20); api.requestSurfaceFocus(canvas);
        const editor = document.activeElement;
        editor.dispatchEvent(event('compositionstart'));
        editor.dispatchEvent(event('compositionupdate', { data: 'ni' }));
        press();
        assert.equal(document.activeElement, canvas);
        // iPadOS Safari: the surface loses focus, the proxy is focused again and commits.
        canvas.blur();
        editor.focus();
        editor.dispatchEvent(event('input', { data: 'ni', inputType: 'insertFromComposition', isComposing: true }));
        editor.dispatchEvent(event('compositionend', { data: 'ni' }));
        assert.equal(lost, 0, 'the WebKit commit blur is part of the press, not a focus loss');
        await tick();
        assert.equal(document.activeElement, canvas, 'focus returns to the surface: the button keeps keyboard focus');
        assert.deepEqual(atPress, ['ni'], 'the pending text is committed to the editor before the press moves focus');
        assert.deepEqual(committed, ['ni'], 'the later WebKit commit of the same text is not delivered again');
        canvas.blur();
        assert.equal(lost, 1, 'after the commit a real blur is reported again');

        // Without composition nothing is deferred.
        canvas.focus(); api.setTextCaret(canvas, true, 0, 0, 1, 20); api.requestSurfaceFocus(canvas);
        press(); canvas.blur();
        assert.equal(lost, 2);

        // Chromium commits during the blur itself: delivered once, nothing deferred.
        canvas.focus(); api.setTextCaret(canvas, true, 0, 0, 1, 20); api.requestSurfaceFocus(canvas);
        const chromium = document.activeElement; committed.length = 0;
        chromium.dispatchEvent(event('compositionstart')); chromium.dispatchEvent(event('compositionupdate', { data: 'hao' }));
        chromium.addEventListener('blur', () => chromium.dispatchEvent(event('compositionend', { data: 'hao' })), { once: true });
        press();
        assert.deepEqual(committed, ['hao']);
        assert.equal(api.isSurfaceTextFocusTransfer(canvas), false);
        canvas.blur(); assert.equal(lost, 3);

        // No commit arrives and focus really left: the loss is reported when the window closes.
        mock.timers.enable({ apis: ['setTimeout'] });
        canvas.focus(); api.setTextCaret(canvas, true, 0, 0, 1, 20); api.requestSurfaceFocus(canvas);
        document.activeElement.dispatchEvent(event('compositionstart'));
        press(); canvas.blur();
        assert.equal(lost, 3);
        mock.timers.tick(1000);
        assert.equal(lost, 4, 'a deferred blur is reported once the commit window closes');
        assert.equal(api.isSurfaceTextFocusTransfer(canvas), false);
    } finally {
        mock.timers.reset();
        canvas.removeEventListener('blur', onBlur); api.detachListener(pointer); api.detachTextInput(handle);
    }
});

test('a tap on the same editor that leaves the native IME session open delivers only the rest at the next press (C101)', async () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true; canvas.tabIndex = 0;
    const committed = [], composing = [];
    const handle = api.attachTextInput(canvas, () => committed.push(api.getLastTextData()),
        () => composing.push(api.getLastTextData()));
    let lost = 0;
    const onBlur = () => { if (!api.isSurfaceTextFocusTransfer(canvas)) lost++; };
    canvas.addEventListener('blur', onBlur);
    // The first press stays in the editor; the second focuses a button.
    let leave = false;
    const pointer = api.attachPointerListener(canvas, 'pointerdown', () => { if (leave) api.setTextCaret(canvas, false, 0, 0, 0, 0); });
    const press = () => canvas.dispatchEvent(Object.assign(new Event('pointerdown', { cancelable: true }),
        { pointerType: 'touch', pointerId: 7, button: 0, buttons: 1, clientX: 40, clientY: 40 }));
    const tick = () => new Promise(resolve => setTimeout(resolve, 0));
    try {
        api.setTextCaret(canvas, true, 0, 0, 1, 20); api.requestSurfaceFocus(canvas);
        const editor = document.activeElement;
        editor.dispatchEvent(event('compositionstart'));
        editor.dispatchEvent(event('compositionupdate', { data: 'n' }));
        press();
        assert.equal(document.activeElement, editor, 'the same editor keeps the text proxy focused (C96)');
        assert.deepEqual(committed, ['n'], 'the tap commits the pending text, as the browser does when it ends the session');
        // iPadOS Safari: the tap blurs and refocuses the proxy but does not end the session,
        // and the next key continues it from "n" to "ni" without a compositionstart.
        editor.blur(); canvas.focus(); editor.focus();
        await tick();
        editor.dispatchEvent(event('compositionupdate', { data: 'ni' }));
        assert.equal(composing.at(-1), 'i', 'only the text after the committed part is composing');
        assert.equal(api.isTextComposing(canvas), true);

        leave = true; press();
        assert.deepEqual(committed, ['n', 'i'], 'the press commits what the editor still lacks');
        canvas.blur(); editor.focus();
        editor.dispatchEvent(event('compositionend', { data: 'ni' }));
        assert.equal(lost, 0, 'the press on the button is kept');
        await tick();
        assert.equal(document.activeElement, canvas);
        assert.deepEqual(committed, ['n', 'i'], 'the session commit of "ni" adds nothing');

        // A later session starts afresh.
        api.setTextCaret(canvas, true, 0, 0, 1, 20); api.requestSurfaceFocus(canvas);
        const next = document.activeElement;
        next.dispatchEvent(event('compositionstart')); next.dispatchEvent(event('compositionupdate', { data: 'ni' }));
        assert.equal(composing.at(-1), 'ni');
        next.dispatchEvent(event('compositionend', { data: '你' }));
        assert.deepEqual(committed, ['n', 'i', '你']);
    } finally {
        canvas.removeEventListener('blur', onBlur); api.detachListener(pointer); api.detachTextInput(handle);
    }
});

test('C102 focuses a routed editor synchronously before first caret, respecting focus ownership and keyboard policy', () => {
    const body = new Element(); body.isConnected = true;
    globalThis.document = { body, activeElement: body, createElement: () => new Element() };
    const canvas = new Element(); canvas.isConnected = true; canvas.tabIndex = 0;
    const handle = api.attachTextInput(canvas, () => {}, () => {});
    const popup = new Element();
    let routeToPopup = false;
    const pointer = api.attachPointerListener(canvas, 'pointerdown', () => {
        if (routeToPopup) popup.focus();
        api.focusPressedEditor(canvas);
    });
    const press = () => {
        const ev = Object.assign(new Event('pointerdown', { cancelable: true }),
            { pointerType: 'touch', pointerId: 1, button: 0, buttons: 1, clientX: 40, clientY: 40 });
        canvas.dispatchEvent(ev);
        return ev;
    };
    const mouseDown = button => {
        const ev = Object.assign(new Event('mousedown', { cancelable: true }), { button });
        canvas.dispatchEvent(ev);
        return ev.defaultPrevented;
    };
    try {
        assert.equal(press().defaultPrevented, true);
        const editor = document.activeElement;
        assert.equal(editor, body.lastChild);
        assert.equal(mouseDown(0), true);
        assert.equal(mouseDown(2), false);
        api.setTextCaret(canvas, true, 2, 5, 1, 20);
        assert.equal(document.activeElement, editor);
        assert.equal(editor.style.left, '22px');
        api.setTextCaret(canvas, false, 0, 0, 0, 0);
        api.setTextKeyboardOptions(canvas, 0, false, () => {});
        press();
        assert.equal(document.activeElement, canvas);
        assert.equal(mouseDown(0), false);
        api.setTextKeyboardOptions(canvas, 0, true, () => {});
        routeToPopup = true;
        press();
        assert.equal(document.activeElement, popup);
    } finally { api.detachListener(pointer); api.detachTextInput(handle); }
});
