// Optional backing-store owner (e.g. a transferred OffscreenCanvas). DOM
// dimensions and input remain here; the owner alone changes bitmap size.
const externalBackingStores = new WeakMap();
// Installed only by a DOM surface. Pixel backends retain their input route.
const nativeScrollInputs = new WeakMap();
export function setExternalBackingStore(canvas, resize) {
    if(resize) externalBackingStores.set(canvas,resize); else externalBackingStores.delete(canvas);
}
const diagnostics = { activeHosts: 0, activeObservers: 0, activeEventListeners: 0, pendingFrames: 0 };
let nextSemanticHostId = 0;

export function getLocationOrigin() { return window.location.origin; }

export function getDiagnostics() {
    return { ...diagnostics, activeInputListeners: _inputListeners.size,
        activeTextInputs: _textInputs.size, activeTextInputHandles: _textInputHandles.size };
}

// No getContext call here: the renderer is the sole owner of context selection.
export function create(changed, frame) { return createSurface(changed, frame, "canvas"); }
export function createDom(changed, frame) {
    const s = createSurface(changed, frame, "div");
    const input = { viewports: new Map(), touches: new Set() };
    nativeScrollInputs.set(s.canvas, input);
    // Bind operations to the selected surface module instance. Optional custom
    // URLs/query versions must not create a second module's focus/IME registries.
    s.nativeControlBridge = {
        firstRenderChildIndex: 1,
        publish: (peers, focusId, richEditors) => setNativeControlPeers(s.canvas, peers, focusId, richEditors),
        focus: element => focusSemanticPeer(s, element),
        ownsFocus: () => ownsSemanticFocus(s),
        focusedPeer: () => focusedSemanticEntry(s, true)?.element,
        peer: id => s.semanticNodes?.get(id)?.element,
        presentEditor: (entry, visible) => setNativeEditorPresentation(s, entry, visible),
        scroll: (id, percent) => submitNativeScroll(s, id, percent),
        canScroll: id => canSubmitNativeScroll(s, id),
        publishScrolls: viewports => { if (!s.disposed) input.viewports = viewports; },
        rebindEditorSlots: slots => {
            let moved = false;
            for (const [id, slot] of slots) {
                const entry = s.semanticNodes?.get(id);
                if (!entry?.nativeEditor || entry.domEditorSlot === slot) continue;
                entry.domEditorSlot = slot;
                if (!setNativeEditorPresentation(s, entry, true)) continue;
                moved = true;
                if (document.activeElement === entry.element) entry.richView?.restoreSelection();
            }
            if (moved) positionSemantics(s);
        },
        positionEditors: () => positionSemantics(s)
    };
    return s;
}
function canSubmitNativeScroll(s, id) {
    const entry = s.semanticNodes?.get(id);
    return !s.disposed && entry?.role === 'region' && entry.element.getAttribute('aria-disabled') !== 'true';
}
export function submitNativeScroll(s, id, percent) {
    if (!canSubmitNativeScroll(s, id) || !Number.isFinite(percent) || percent < 0 || percent > 100) return false;
    s.lastSemanticId = id; s.lastSemanticPattern = 'scroll-percent-y'; s.lastSemanticPatternValue = percent;
    s.semanticPattern?.(); return true;
}
function createSurface(changed, frame, tag) {
    const canvas = document.createElement(tag);
    canvas.setAttribute("data-mxui-render-surface", "");
    if (tag === "div") canvas.setAttribute("data-mxui-dom-surface", "");
    Object.assign(canvas.style, { position: "absolute", display: "block", width: "0px", height: "0px", padding: "0", border: "0" });
    if (tag === "canvas") {
        canvas.style.touchAction = "none";
    } else {
        // Touch on drawn content belongs to Drawing. Keep browser gesture policy
        // on a sibling behind DOM controls so native scroll and zoom stay available.
        const drawingInput = document.createElement("div");
        drawingInput.setAttribute("aria-hidden", "true");
        Object.assign(drawingInput.style, { position: "absolute", inset: "0", touchAction: "none" });
        canvas.appendChild(drawingInput);
    }
    canvas.width = canvas.height = 0;
    const s = { canvas, changed, frame, available: false, visible: false, width: 0, height: 0,
        pixelWidth: 0, pixelHeight: 0, scale: 1, generation: 0, lost: false, disposed: false, frameError: null, raf: null, queued: false };
    const schedule = () => {
        if (s.disposed || s.queued) return;
        s.queued = true;
        queueMicrotask(() => { s.queued = false; if (!s.disposed) refresh(s); });
    };
    const rollback = [];
    const listen = (target, name, callback, options) => {
        diagnostics.activeEventListeners++;
        // Register rollback first: an interop wrapper may throw after attaching the listener.
        rollback.push(() => { target.removeEventListener(name, callback, options); diagnostics.activeEventListeners--; });
        target.addEventListener(name, callback, options);
    };
    try {
        s.resize = new ResizeObserver(schedule);
        diagnostics.activeObservers++;
        rollback.push(() => { s.resize.disconnect(); diagnostics.activeObservers--; });
        s.resize.observe(canvas);
        // Observe the canvas's own style/visibility plus its direct parent (host div)
        // for style/childList changes. Scope is deliberately narrow: observing the whole
        // documentElement subtree made every DOM write anywhere (any control update)
        // reschedule every surface — the main render-stall cause. mxui's layout writes
        // each control's own style on SetFrame, so the host/canvas attributes are always
        // written directly; deeper ancestor changes are not re-render triggers.
        s.mutations = new MutationObserver(schedule);
        diagnostics.activeObservers++;
        rollback.push(() => { s.mutations.disconnect(); diagnostics.activeObservers--; });
        s.mutations.observe(canvas, { attributes: true, attributeFilter: ["style", "class", "hidden"] });
        if (canvas.parentElement) {
            s.mutations.observe(canvas.parentElement, { attributes: true, attributeFilter: ["style", "class", "hidden"], childList: true });
        }
        s.onVisibility = schedule;
        s.onResize = schedule;
        s.onScroll = () => { positionSemantics(s); positionTextCaret(canvas); };
        listen(document, "visibilitychange", s.onVisibility);
        listen(window, "resize", s.onResize);
        listen(document, "scroll", s.onScroll, true);
        listen(window, "scroll", s.onScroll);
        if (tag === "div") {
            // A compositor scroll may precede its scroll event. List selection,
            // Tree navigation, PageUp/Down and reveal must use the current virtual viewport before
            // the window's bubbling keyboard route processes the key.
            s.onNativeViewportKey = event => {
                if (event.isComposing) return;
                const input = nativeScrollInputs.get(canvas);
                for (const viewport of input?.viewports.values() ?? [])
                    if (viewport.listBox || viewport.axes) viewport.flush();
            };
            listen(canvas, "keydown", s.onNativeViewportKey, true);
            // Light dismiss can run outside the scroller, including on a native
            // editor. Settle the popup's offset before its closing handler saves it.
            s.onNativeViewportPress = () => {
                const input = nativeScrollInputs.get(canvas);
                for (const viewport of input?.viewports.values() ?? [])
                    if (viewport.popupViewport) viewport.flush();
            };
            listen(canvas, "pointerdown", s.onNativeViewportPress, true);
        }
        s.armDpr = () => {
            s.media?.removeEventListener("change", s.onDpr);
            s.media = window.matchMedia(`(resolution: ${window.devicePixelRatio || 1}dppx)`);
            s.media.addEventListener("change", s.onDpr);
        };
        s.onDpr = () => { if (!s.disposed) { s.armDpr(); schedule(); } };
        diagnostics.activeEventListeners++;
        rollback.push(() => { s.media?.removeEventListener("change", s.onDpr); diagnostics.activeEventListeners--; });
        s.armDpr();
        s.onLost = event => {
            if (s.disposed) return;
            // WebGL restoration is opt-in. Stop callbacks immediately; GPU resources are already lost.
            event.preventDefault();
            s.lost = true;
            refresh(s);
        };
        s.onRestored = () => { if (!s.disposed) { s.lost = false; refresh(s); } };
        for (const name of ["webglcontextlost", "contextlost"]) listen(canvas, name, s.onLost);
        for (const name of ["webglcontextrestored", "contextrestored"]) listen(canvas, name, s.onRestored);
        rollback.length = 0;
        diagnostics.activeHosts++;
        return s; // No managed callbacks before the C# constructor receives this state.
    }
    catch (error) {
        s.disposed = true;
        s.changed = s.frame = null;
        for (const release of rollback.reverse()) {
            try { release(); } catch { /* Continue rollback and preserve the creation error. */ }
        }
        try { canvas.remove(); } catch { /* Preserve the creation error. */ }
        throw error;
    }
}

export function setFrame(s, x, y, width, height) {
    if (s.disposed) throw new Error("Surface disposed");
    if (![x, y, width, height].every(Number.isFinite)) throw new RangeError("Non-finite surface frame");
    const values = { left: `${x}px`, top: `${y}px`, width: `${Math.max(0, width)}px`, height: `${Math.max(0, height)}px` };
    for (const [key, value] of Object.entries(values)) if (s.canvas.style[key] !== value) s.canvas.style[key] = value;
    refresh(s);
}

// DOM peers are accessibility-only: they do not paint or intercept pointer input.
// Keeping them outside the canvas preserves the canvas as the single render/input surface.
const _semanticHosts = new WeakMap();
function activeSemanticText(s, active = document.activeElement) {
    if (!s?.semanticNodes) return false;
    if (active && active === s.nativePopupFocus) return true;
    for (const entry of s.semanticNodes.values())
        if ((entry.role === "textbox" || entry.nativeControl) && entry.element === active) return true;
    return false;
}
function surfaceFocusTarget(s, target) {
    return !!target && (target === s.canvas || target === _textInputs.get(s.canvas)?.editor || activeSemanticText(s, target));
}

function releaseSemanticEntry(entry) {
    for (const release of entry.listeners || []) release();
    entry.listeners = [];
    entry.queryButton?.remove();
    if (entry.role === "textbox") entry.element.removeAttribute("data-mxui-semantic-text");
    // Native presentation owns its nodes. Accessibility only borrows them.
    if (!entry.nativeControl) entry.element.remove();
}

export function focusSemanticPeer(s, element) {
    const previous = s.nativeFocusTransfer;
    s.nativeFocusTransfer = true;
    try { element?.focus?.({ preventScroll: true }); }
    finally { s.nativeFocusTransfer = previous; }
}

export function ownsSemanticFocus(s) {
    const active = document.activeElement;
    return active === s.canvas || activeSemanticText(s) ||
        active === _textInputs.get(s.canvas)?.editor ||
        s.nativePendingFocusId > 0 && (!active || active === document.body);
}

function focusedSemanticEntry(s, nativeOnly = false) {
    for (const entry of s.semanticNodes?.values() || []) {
        if (!entry.isFocused || nativeOnly && !entry.nativeControl) continue;
        if (entry.selectionRole === "row") {
            // The active row represents cursor/selection. The grid is the
            // focus anchor while an independent editor or button is inactive.
            const owner = s.semanticNodes.get(Number(entry.fields?.[31]));
            if (owner?.nativeControl && owner.selectionRole && owner.isFocused) return owner;
        }
        return entry;
    }
    return null;
}

function syncSemanticFocus(s) {
    if (s.disposed) return;
    const active = document.activeElement;
    const peers = [...s.semanticNodes.values()];
    const previous = peers.find(peer => peer.element === active);
    // Native IME owns its editor until compositionend. That event retries this
    // handoff even when the logical focus row has already been published.
    if (previous?.composing) return;
    const focused = focusedSemanticEntry(s);
    if (previous?.role === "textbox" && focused?.role === "textbox") {
        if (focused !== previous && !focused.element.disabled) {
            focusSemanticPeer(s, focused.element);
            focused.richView?.restoreSelection();
        }
    } else if (active === s.canvas || previous?.nativeControl || previous?.role === "textbox") {
        // Ordinary canvas input still uses the IME proxy. Visible DOM editors
        // are promoted and focused by syncEditors after this common pass.
        if (focused?.role !== "textbox")
            focusSemanticPeer(s, focused?.nativeControl ? focused.element : s.canvas);
    }
}

function selectionPresentationRole(element) {
    return element?.getAttribute("data-mxui-dom-selection-role") || null;
}
function nativePresentationChanged(entry, element) {
    return (entry?.nativeControl ? entry.element : undefined) !== element ||
        (entry?.selectionRole || null) !== selectionPresentationRole(element);
}

// Optional DOM renderer seam. Pixel renderers never install native peers.
// Reuse the existing stable semantic identity/actions instead of a second button model.
export function setNativeControlPeers(root, peers, restoreFocusId = 0, richEditors = new Map()) {
    const s = _semanticHosts.get(root);
    if (!s || s.disposed) return;
    const previous = s.nativeControls;
    const previousRich = s.nativeRichEditors;
    const unchanged = previous?.size === peers.size && [...peers].every(([id, el]) =>
        previous.get(id) === el && (s.semanticNodes.get(id)?.selectionRole || null) === selectionPresentationRole(el)) &&
        (previousRich?.size ?? 0) === richEditors.size && [...richEditors.keys()].every(id => previousRich?.has(id));
    s.nativeRichEditors = richEditors;
    if (!unchanged) {
        s.nativeControls = peers;
        s.nativePeersDirty = true;
    }
    if (restoreFocusId > 0) s.nativePendingFocusId = restoreFocusId;
    if (unchanged && restoreFocusId <= 0 || s.nativeCommitQueued) return;
    s.nativeCommitQueued = true;
    queueMicrotask(() => {
        s.nativeCommitQueued = false;
        if (s.disposed) return;
        // The C# frame publishes fresh semantics after drawing. Never replay the
        // previous text/selection/focus inside that frame's DOM commit. Only a
        // geometry-only frame needs this post-callback rebind of unchanged rows.
        if (s.nativePeersDirty && s.semanticRows !== undefined) syncSemantics(s, s.semanticRows);
        const restore = s.nativePendingFocusId > 0;
        s.nativePendingFocusId = 0;
        if (restore && (!document.activeElement || document.activeElement === document.body || document.activeElement === root)) {
            const peer = focusedSemanticEntry(s);
            const target = peer && !peer.element.disabled && (peer.nativeControl || peer.element.hasAttribute?.('data-mxui-dom-editor'))
                ? peer.element : root;
            focusSemanticPeer(s, target);
        }
    });
}

export function attachSemantics(s, invoke, setText, setSelection, focus, pattern) {
    s.semanticInvoke = invoke;
    s.semanticSetText = setText;
    s.semanticSetSelection = setSelection;
    s.semanticFocus = focus;
    s.semanticPattern = pattern;
    s.semanticNodes = new Map();
    s.semanticTextboxes = new Set();
    s.semanticHostId = ++nextSemanticHostId;
    _semanticHosts.set(s.canvas, s);
}

export function clearAnnouncement(canvas) {
    const s = _semanticHosts.get(canvas); if (!s) return;
    clearTimeout(s.announcementTimer); s.announcementTimer = null;
    if (s.announcement) s.announcement.textContent = '';
}
export function announce(canvas, text) {
    const s = _semanticHosts.get(canvas);
    if (!s || s.disposed || !canvas.isConnected || !text) return;
    if (!s.announcement) {
        const node = document.createElement('div');
        node.setAttribute('role', 'status'); node.setAttribute('aria-live', 'polite'); node.setAttribute('aria-atomic', 'true');
        Object.assign(node.style, { position: 'absolute', width: '1px', height: '1px', overflow: 'hidden', clipPath: 'inset(50%)', pointerEvents: 'none' });
        canvas.parentElement?.appendChild(node); s.announcement = node;
    }
    clearTimeout(s.announcementTimer); s.announcement.textContent = '';
    s.announcementTimer = setTimeout(() => {
        s.announcementTimer = null;
        if (!s.disposed && canvas.isConnected && s.announcement) s.announcement.textContent = text;
    }, 20);
}

// DOM accessibility has no native child-index getter. Publish loaded logical items in
// explicitly requested pages, without constructing drawing templates or scrolling.
export function attachSemanticQueries(s, query) { s.semanticQuery = query; }
export function querySemanticChildren(s, parentId, startIndex, count = 100) {
    if (s.disposed || !s.semanticQuery || !Number.isSafeInteger(parentId) || parentId < 0 ||
        !Number.isSafeInteger(startIndex) || startIndex < 0 || !Number.isSafeInteger(count) || count < 1 || count > 256) return 0;
    return Number(s.semanticQuery(parentId, startIndex, count)) || 0;
}
function updateSemanticQueryActions(s) {
    for (const [id, entry] of s.semanticNodes) {
        const hasChildren = !entry.selectionRole && !entry.radioGroup && !(entry.nativeControl && entry.role === 'tablist') &&
            (entry.fields?.[40] === "1" || entry.role === "treeitem" && !!entry.fields?.[30]);
        if (!s.semanticQuery || !hasChildren) { entry.queryButton?.remove(); entry.queryButton = null; continue; }
        if (!entry.queryButton) {
            const button = document.createElement("button"); button.type = "button"; button.tabIndex = -1;
            Object.assign(button.style, { position: "fixed", opacity: "0", pointerEvents: "none", width: "1px", height: "1px" });
            button.id = `${entry.element.id}-query`; button.textContent = "Read next items";
            button.addEventListener("click", () => {
                if (s.disposed || s.semanticNodes.get(id) !== entry) return;
                const start = entry.queryStart || 0;
                const total = querySemanticChildren(s, id, start, 100);
                entry.queryStart = Math.min(start + 100, total);
                button.disabled = entry.queryStart >= total;
            });
            document.body.appendChild(button); entry.queryButton = button;
        }
        entry.queryButton.hidden = !s.visible || !s.canvas.isConnected;
        entry.queryButton.style.left = entry.element.style.left; entry.queryButton.style.top = entry.element.style.top;
        const owned = entry.element.getAttribute("aria-owns")?.split(" ").filter(value => value && value !== entry.queryButton.id) || [];
        setPeerAttribute(entry, "aria-owns", [...owned, entry.queryButton.id].join(" "));
    }
}

function retireSemanticId(s, id, entry) {
    s.semanticTextboxes?.delete(id);
    if (entry.fields?.[39] === "1") {
        const owner = s.semanticNodes.get(entry.parentId);
        if (owner) { owner.queryStart = 0; if (owner.queryButton) owner.queryButton.disabled = false; }
    }
    const wasActive = document.activeElement === entry.element;
    releaseSemanticEntry(entry);
    s.semanticNodes.delete(id);
    if (wasActive && !activeSemanticText(s) &&
        document.activeElement !== s.canvas &&
        document.activeElement !== _textInputs.get(s.canvas)?.editor)
        s.canvas.dispatchEvent(new Event("blur"));
}

function finishSemantics(s, state, updateNativeControls = true) {
    if (updateNativeControls && s.nativeControls?.size) {
        for (const [id, element] of s.nativeControls) {
            const hidden = !s.semanticNodes.has(id);
            element.inert = hidden;
            if (hidden) element.setAttribute("aria-hidden", "true");
            else element.removeAttribute("aria-hidden");
        }
    }
    if (state.hierarchyChanged) {
        const children = new Map();
        const ordered = [...s.semanticNodes.values()].sort((a, b) => a.order - b.order);
        for (const entry of ordered) {
            let parentId = entry.parentId;
            const tree = s.semanticNodes.get(Number(entry.fields?.[31]));
            if (entry.selectionRole === "row") {
                parentId = Number(entry.fields?.[31]);
            } else if (entry.role === 'treeitem' && tree?.nativeControl && tree.role === 'tree') {
                const parent = s.semanticNodes.get(parentId);
                if (parent?.role !== 'treeitem' || parent.fields?.[31] !== entry.fields?.[31]) parentId = Number(entry.fields[31]);
            }
            const peers = children.get(parentId) || []; peers.push(entry); children.set(parentId, peers);
        }
        for (const [id, entry] of s.semanticNodes) {
            const independentAction = entry.nativeControl &&
                (entry.element.getAttribute('data-mxui-dom-combo-mode') === 'split-primary' ||
                 entry.element.getAttribute('data-mxui-dom-control-kind') === 'pagebutton');
            const ownsOnlyVisibleBar = entry.nativeControl && entry.element.getAttribute('data-mxui-dom-combo-mode') === 'navigation-bar';
            const peers = independentAction || entry.selectionRole === "row" || entry.nativeControl && entry.role === 'expander' ? undefined :
                entry.selectionRole ? children.get(id)?.filter(peer => peer.selectionRole === "row") :
                ownsOnlyVisibleBar ? children.get(id)?.filter(peer => entry.element.contains(peer.element)) : entry.nativeControl && entry.role === 'tablist'
                ? children.get(id)?.filter(peer => peer.role === 'tab') : entry.nativeControl && entry.role === 'tree'
                    ? children.get(id)?.filter(peer => peer.role === 'treeitem') : entry.radioGroup ? children.get(id)?.filter(peer => peer.role === 'radio') : children.get(id);
            const itemOrder = peer => peer.selectionRole === "row" ? Number(peer.element.getAttribute("aria-rowindex")) - 1 :
                peer.role === "treeitem" ? Number(peer.fields?.[37] || 0) - 1 :
                peer.role === "row" ? Number(peer.fields?.[17] ?? -1) : Number(peer.fields?.[32] ?? -1);
            const isItem = peer => ["option", "treeitem", "tab", "row", "radio"].includes(peer.role) && itemOrder(peer) >= 0;
            const items = peers?.filter(isItem).sort((a, b) => itemOrder(a) - itemOrder(b));
            let next = 0;
            const owned = peers?.map(peer => (isItem(peer) ? items[next++] : peer).element.id);
            setPeerAttribute(entry, "aria-owns", owned?.length ? owned.join(" ") : null);
        }
    }
    if (state.hierarchyChanged || state.focusChanged) {
        const activeDescendants = new Map();
        for (const entry of s.semanticNodes.values()) if (["gridcell", "option", "treeitem", "tab", "radio"].includes(entry.role) && entry.isFocused) {
            if (entry.role === "radio") {
                const group = s.semanticNodes.get(Number(entry.fields?.[31]));
                if (group?.radioGroup) activeDescendants.set(group, entry.element.id);
                continue;
            }
            const tree = entry.role === 'treeitem' ? s.semanticNodes.get(Number(entry.fields?.[31])) : null;
            if (tree?.nativeControl && tree.role === 'tree') {
                if (!tree.selectionRole || entry.selectionRole === "row") activeDescendants.set(tree, entry.element.id);
                continue;
            }
            for (let parent = s.semanticNodes.get(entry.parentId); parent; parent = s.semanticNodes.get(parent.parentId))
                if (["grid", "treegrid", "listbox", "tree", "tablist"].includes(parent.role)) {
                    if (!parent.selectionRole || entry.selectionRole === "row") activeDescendants.set(parent, entry.element.id);
                    break;
                }
        }
        for (const entry of s.semanticNodes.values()) if (["grid", "treegrid", "listbox", "tree", "tablist"].includes(entry.role))
            setPeerAttribute(entry, "aria-activedescendant", activeDescendants.get(entry) || null);
    }
    if (state.boundsChanged || state.hierarchyChanged || !s.semanticPosition) positionSemantics(s);
    if (state.hierarchyChanged || state.boundsChanged || state.focusChanged || state.anyRowApplied) updateSemanticQueryActions(s);
    if (state.hierarchyChanged || state.focusChanged) syncSemanticFocus(s);
}

export function syncSemantics(s, rows) {
    if (s.disposed || !s.semanticNodes) return;
    if (typeof rows === "string" && rows.startsWith("\u0001D")) {
        const replayNativePeers = s.nativePeersDirty;
        s.nativePeersDirty = false;
        s.semanticRows = "\u0001D";
        const state = { hierarchyChanged: false, focusChanged: false, boundsChanged: false, anyRowApplied: false };
        if (rows.length === 2) {
            if (!replayNativePeers && !s.semanticTextboxes?.size) return;
            if (replayNativePeers) {
                for (const entry of s.semanticNodes.values()) {
                    const nativeControl = s.nativeControls?.get(entry.id);
                    if (nativePresentationChanged(entry, nativeControl) || entry.role === "textbox")
                        applySemanticRow(s, entry.serial, entry.order, state, true);
                }
            } else if (s.semanticTextboxes?.size) {
                for (const id of s.semanticTextboxes) {
                    const entry = s.semanticNodes.get(id);
                    if (entry) applySemanticRow(s, entry.serial, entry.order, state, false);
                }
            }
            if (state.hierarchyChanged || state.focusChanged || state.boundsChanged || state.anyRowApplied || replayNativePeers)
                finishSemantics(s, state, replayNativePeers);
            return;
        }
        const deltaLines = rows.split("\n");
        const touched = replayNativePeers ? new Set() : null;
        let pendingOrder = null, orderUpdated = false;
        for (let i = 1; i < deltaLines.length; i++) {
            const line = deltaLines[i];
            if (!line) continue;
            if (line.startsWith("R=")) {
                for (const raw of line.slice(2).split(",")) {
                    const id = Number(raw);
                    const entry = Number.isSafeInteger(id) && id > 0 ? s.semanticNodes.get(id) : null;
                    if (entry) { retireSemanticId(s, id, entry); state.hierarchyChanged = true; }
                }
            } else if (line.startsWith("O=")) {
                orderUpdated = true;
                pendingOrder = new Map();
                const ids = line.slice(2);
                if (ids.length > 0) {
                    let idx = 0;
                    for (const raw of ids.split(",")) {
                        const id = Number(raw);
                        if (!Number.isSafeInteger(id) || id <= 0) continue;
                        pendingOrder.set(id, idx);
                        const entry = s.semanticNodes.get(id);
                        if (entry && entry.order !== idx) { entry.order = idx; state.hierarchyChanged = true; }
                        idx++;
                    }
                }
            } else {
                const id = Number(line.slice(0, line.indexOf("\t")));
                if (!Number.isSafeInteger(id) || id <= 0) continue;
                touched?.add(id);
                const order = pendingOrder?.get(id) ?? s.semanticNodes.get(id)?.order ?? 0;
                applySemanticRow(s, line, order, state, false);
                state.anyRowApplied = true;
            }
        }
        if (replayNativePeers) {
            for (const [id, entry] of s.semanticNodes) {
                if (touched.has(id)) continue;
                const nativeControl = s.nativeControls?.get(id);
                if (nativePresentationChanged(entry, nativeControl) || entry.role === "textbox")
                    applySemanticRow(s, entry.serial, entry.order, state, true);
            }
        }
        finishSemantics(s, state, orderUpdated || state.hierarchyChanged || replayNativePeers);
        return;
    }
    s.semanticRows = rows;
    s.nativePeersDirty = false;
    const seen = new Set();
    const state = { hierarchyChanged: false, focusChanged: false, boundsChanged: true, anyRowApplied: true };
    for (const row of rows ? rows.split("\n") : []) {
        const id = Number(row.slice(0, row.indexOf("\t")));
        if (!Number.isSafeInteger(id) || id <= 0) continue;
        seen.add(id);
        applySemanticRow(s, row, seen.size - 1, state, false);
    }
    for (const [id, entry] of s.semanticNodes)
        if (!seen.has(id)) {
            retireSemanticId(s, id, entry);
            state.hierarchyChanged = true;
        }
    finishSemantics(s, state, true);
}

function applySemanticRow(s, row, order, state, forceApply) {
    const id = Number(row.slice(0, row.indexOf("\t")));
    if (!Number.isSafeInteger(id) || id <= 0) return;
    let entry = s.semanticNodes.get(id);
    const nativeControl = s.nativeControls?.get(id);
    if (entry && entry.order !== order) state.hierarchyChanged = true;
    if (entry) entry.order = order;
    if (!forceApply && entry?.serial === row && entry.role !== "textbox" &&
        !nativePresentationChanged(entry, nativeControl)) return;
    const selectionRole = selectionPresentationRole(nativeControl);
        const fields = row.split("\t");
        const [rawId, rawParent, wireRole, rawName, rawEnabled, x, y, width, height,
            rawValue, rawReadOnly, rawStart, rawEnd, rawCaret, rawChecked,
            rawRowCount, rawColumnCount, rawRowIndex, rawColumnIndex, rawSelected, rawFocused, rawMultiple, rawAcceptsReturn, rawPassword,
            rangeMin, rangeMax, rangeValue, rangeStep, rangeReadOnly, rangeHasValue, expanded,
            selectionOwner, itemIndex, itemCount, hasSelection] = fields;
        const kind = nativeControl?.getAttribute('data-mxui-dom-control-kind');
        const rawRole = kind === 'timeline' ? 'list' : kind === 'timeline-item' ? 'listitem' : wireRole;
        const multiline = rawAcceptsReturn === "1" || /[\r\n]/.test(decodeURIComponent(rawValue || ""));
        const richEditor = rawRole === "textbox" ? s.nativeRichEditors?.get(id) : undefined;
        if (entry && (entry.role !== rawRole || rawRole === "textbox" && (entry.multiline !== multiline || entry.rich !== !!richEditor) ||
            (entry.nativeControl ? entry.element : undefined) !== nativeControl)) {
            s.semanticTextboxes?.delete(id);
            releaseSemanticEntry(entry);
            s.semanticNodes.delete(id);
            entry = null;
        }
        if (!entry) {
            const tableRole = ["grid", "treegrid", "row", "gridcell", "columnheader", "list", "listitem", "listbox", "tree", "tablist", "option", "treeitem", "tab", "slider", "scrollbar", "spinbutton", "progressbar", "combobox", "region", "group"].includes(rawRole);
            const element = nativeControl || document.createElement(["slider", "spinbutton"].includes(rawRole) ? "input" : tableRole ? "div" : rawRole === "image" ? "span" :
                rawRole === "textbox" ? (richEditor ? "div" : multiline ? "textarea" : "input") : "button");
            const radioGroup = nativeControl?.getAttribute('data-mxui-dom-control-kind') === 'radiogroup';
            const listeners = [];
            const listen = (type, callback) => {
                element.addEventListener(type, callback);
                listeners.push(() => element.removeEventListener(type, callback));
            };
            if (tableRole) {
                const composite = nativeControl && (rawRole === "spinbutton" || rawRole === "combobox" &&
                    !['select','multiple-select','tree-select'].includes(element.getAttribute('data-mxui-dom-combo-mode')));
                const landmark = rawRole === "group" && (element.tagName === "NAV" ? "navigation" :
                    nativeControl?.getAttribute('data-mxui-dom-control-kind') === 'toolbar' ? "toolbar" : null);
                const kind = nativeControl?.getAttribute('data-mxui-dom-control-kind');
                const layoutRole = selectionRole || (kind === 'splitter' ? 'separator' : kind === 'carousel' ? 'region' : null);
                element.setAttribute("role", layoutRole || landmark || (radioGroup ? "radiogroup" : composite ? "group" : rawRole));
                if (["slider", "spinbutton"].includes(rawRole) && element.tagName === "INPUT") element.type = rawRole === "slider" ? "range" : "number";
                element.tabIndex = -1;
                listen("click", event => {
                    // A native composite may contain its own clear/action button.
                    // Its AT click must not also activate the outer picker.
                    if (nativeControl && event.target !== element) return;
                    if ((!nativeControl || event.detail === 0) && !s.disposed &&
                        element.getAttribute("aria-disabled") !== "true" && s.semanticNodes.get(id)?.element === element) {
                        s.lastSemanticId = id; s.semanticInvoke?.();
                    }
                });
            }
            if (rawRole === "image") element.setAttribute("role", "img");
            else if (["button", "togglebutton", "checkbox", "radio", "expander"].includes(rawRole)) {
                const kind = nativeControl?.getAttribute('data-mxui-dom-control-kind');
                if (kind !== 'link') element.type = "button";
                if ((rawRole === "checkbox" || rawRole === "radio") &&
                    !element.getAttribute("data-mxui-dom-control-kind")?.startsWith("menuitem")) element.setAttribute("role", rawRole);
                listen("click", event => {
                    // Pointer activation already ran through Drawing's press/release,
                    // including command/capture policy. AT/programmatic click still invokes.
                    if (kind === 'tag' || kind === 'token' && event.target !== element) return;
                    if ((!nativeControl || event.detail === 0) && !s.disposed && !element.disabled && s.semanticNodes.get(id)?.element === element) {
                        s.lastSemanticId = id; s.semanticInvoke?.();
                    }
                });
            }
            else if (rawRole === "textbox") {
                element.setAttribute("data-mxui-semantic-text", "");
                if (element.tagName === "INPUT") element.type = "text";
                if (richEditor) element.setAttribute("role", "textbox");
                element.setAttribute("aria-multiline", multiline ? "true" : "false");
                element.tabIndex = -1;
                element.autocomplete = "off";
                element.spellcheck = false;
            }
            if (!nativeControl) {
                Object.assign(element.style, { position: "fixed", opacity: "0", pointerEvents: "none",
                    margin: "0", padding: "0", border: "0", contain: "layout style" });
                document.body.appendChild(element);
            }
            entry = { id, element, role: rawRole, multiline, composing: false, order, nativeControl: !!nativeControl, radioGroup, rich: !!richEditor, listeners };
            s.semanticNodes.set(id, entry);
            if (rawRole === "textbox") (s.semanticTextboxes ??= new Set()).add(id);
            state.hierarchyChanged = true;
            if (richEditor) {
                entry.richView = richEditor(entry, (command, text = "", start = 0, end = start, transfer = null) => {
                    if (s.disposed || !(entry.nativeEditor || entry.nativeControl) || entry.element.disabled || s.semanticNodes.get(id) !== entry) return;
                    s.lastSemanticId = id; s.lastSemanticText = text;
                    s.lastSemanticSelectionStart = start; s.lastSemanticSelectionEnd = end;
                    if (command === "selection") s.semanticSetSelection?.();
                    else {
                        s.lastSemanticPattern = "rich-" + command; s.lastSemanticPatternValue = 0;
                        const previous = s.richClipboardTransfer;
                        s.richClipboardTransfer = transfer;
                        try { return s.semanticPattern?.(); }
                        finally { s.richClipboardTransfer = previous; }
                    }
                });
                listeners.push(() => entry.richView.dispose());
            }
            if (nativeControl || richEditor) {
                element.tabIndex = -1; // Scene owns the common tab order, including non-native controls.
                listen("focus", () => {
                    // A scene-to-DOM focus handoff acknowledges existing model
                    // focus. Feeding it back through selection can reveal and
                    // invalidate a radio group again during the same commit.
                    if (s.disposed || s.nativeFocusTransfer || s.semanticNodes.get(id) !== entry) return;
                    s.canvas.dispatchEvent(new Event("focus"));
                    s.lastSemanticId = id; s.semanticFocus?.();
                });
                listen("blur", event => {
                    // Chromium can run a microtask after blur, before the next
                    // focus event. activeElement is BODY in that interval; the
                    // browser's relatedTarget identifies the same-surface handoff.
                    if (surfaceFocusTarget(s, event.relatedTarget)) return;
                    queueMicrotask(() => {
                        if (!s.disposed && s.semanticNodes.get(id) === entry && !ownsSemanticFocus(s))
                            s.canvas.dispatchEvent(new Event("blur"));
                    });
                });
            }
            if (["slider", "scrollbar", "spinbutton", "treeitem", "expander", "option", "tab", "combobox", "region"].includes(rawRole)) {
                // Native AT value changes and keyboard interaction share the guarded managed pattern.
                const submit = (action, value) => {
                    if (s.disposed || s.semanticNodes.get(id) !== entry || entry.element.getAttribute("aria-disabled") === "true") return;
                    s.lastSemanticId = id; s.lastSemanticPattern = action; s.lastSemanticPatternValue = value;
                    s.semanticPattern?.();
                };
                if (["slider", "spinbutton"].includes(rawRole) && element.tagName === "INPUT")
                    listen("input", () => submit("range", Number(element.value)));
                listen("keydown", event => {
                    // Visible range containers keep the scene's capture, snapping,
                    // RTL/reversal and active-thumb keyboard policy. Numeric editor
                    // preedit also belongs to its registered managed editor session.
                    if (nativeControl && ["slider", "scrollbar", "spinbutton", "combobox", "tablist", "tab", "option", "treeitem"].includes(rawRole)) return;
                    const f = entry.fields;
                    if (["slider", "scrollbar", "spinbutton"].includes(rawRole) && ["ArrowUp", "ArrowRight", "ArrowDown", "ArrowLeft", "Home", "End"].includes(event.key)) {
                        event.preventDefault(); event.stopPropagation();
                        if (f[28] === "1") return;
                        const min = Number(f[24]), max = Number(f[25]), value = Number(f[26]), step = Number(f[27]);
                        submit("range", event.key === "Home" ? min : event.key === "End" ? max : Math.min(max, Math.max(min,
                            value + (["ArrowUp", "ArrowRight"].includes(event.key) ? step : -step))));
                    } else if (rawRole === "region" && ["PageUp", "PageDown"].includes(event.key) &&
                        nativeControl?.getAttribute('data-mxui-dom-control-kind') !== 'scrollviewer') {
                        event.preventDefault(); event.stopPropagation(); submit("scroll", event.key === "PageDown" ? 1 : -1);
                    } else if (rawRole === "combobox" && ["ArrowDown", "Escape"].includes(event.key)) {
                        event.preventDefault(); event.stopPropagation(); submit("expand", event.key === "Escape" ? 0 : 1);
                    } else if (rawRole === "treeitem" && ["ArrowLeft", "ArrowRight"].includes(event.key) && f[30]) {
                        event.preventDefault(); event.stopPropagation(); submit("expand", event.key === "ArrowRight" ? 1 : 0);
                    } else if (["option", "treeitem", "tab"].includes(rawRole) && ["Enter", " "].includes(event.key)) {
                        event.preventDefault(); event.stopPropagation(); submit("select", event.ctrlKey ? 2 : 1);
                    }
                });
            }
            if (rawRole === "textbox" && !richEditor) {
                const live = () => !s.disposed && s.semanticNodes.get(id) === entry;
                listen("pointerdown", event => {
                    if (!live() || event.button !== 0 || !element.hasAttribute('data-mxui-dom-combo-search')) return;
                    const ownerId = Number(element.getAttribute('data-mxui-dom-combo'));
                    const owner = s.semanticNodes.get(ownerId);
                    if (!owner?.nativeControl || owner.role !== 'combobox' || owner.fields?.[4] !== '1') return;
                    s.lastSemanticId = ownerId; s.lastSemanticPattern = 'expand'; s.lastSemanticPatternValue = 1;
                    s.semanticPattern?.();
                });
                const submitText = () => {
                    if (!live()) return;
                    s.lastSemanticId = id;
                    s.lastSemanticText = element.value;
                    s.lastSemanticSelectionEnd = element.selectionEnd ?? 0;
                    const masked = entry.password && entry.nativeEditor;
                    try { s.semanticSetText?.(); }
                    finally {
                        if (entry.password) s.lastSemanticText = "";
                        // The browser holds only the published mask and the current edit.
                        // Reapply the mask even when the edit leaves the semantic row unchanged.
                        const published = entry.publishedSelection;
                        if (masked && live() && published && element.value !== published.value) {
                            element.value = published.value;
                            element.setSelectionRange(published.start, published.end, published.backward ? "backward" : "forward");
                        }
                    }
                };
                listen("focus", () => {
                    if (live() && !(entry.nativeEditor && s.nativeFocusTransfer)) {
                        // This peer is the real editor for accessibility-driven input. Keep the
                        // surface's focus lease while it owns DOM focus; do not steal it for IME.
                        s.canvas.dispatchEvent(new Event("focus"));
                        s.lastSemanticId = id;
                        s.semanticFocus?.();
                    }
                });
                listen("blur", event => {
                    if (surfaceFocusTarget(s, event.relatedTarget)) return;
                    queueMicrotask(() => {
                        // Removing an editor slot during a DOM commit can blur the input before the new slot is published.
                        if (live() && !ownsSemanticFocus(s))
                            s.canvas.dispatchEvent(new Event("blur"));
                    });
                });
                // DOM input owns editing here; window key routing would apply deletes twice.
                listen("keydown", event => {
                    // Every text peer, including accessibility editors on pixel surfaces,
                    // delegates navigation and dismissal to the scene/window exactly once.
                    // An already handled key or active IME composition retains ownership.
                    const numberStep = element.hasAttribute('data-mxui-dom-number') &&
                        !event.ctrlKey && !event.altKey && !event.shiftKey && !event.metaKey &&
                        (event.key === "ArrowUp" || event.key === "ArrowDown");
                    const comboKey = element.hasAttribute('data-mxui-dom-combo') && !event.ctrlKey && !event.shiftKey && !event.metaKey &&
                        (!event.altKey && ((element.hasAttribute('data-mxui-dom-picker')?["F4"]:["ArrowUp", "ArrowDown", "F4"]).includes(event.key) ||
                            event.key === "Backspace" && element.hasAttribute('data-mxui-dom-combo-multiple') && element.value.length === 0) ||
                            event.altKey && event.key === "ArrowDown");
                    const pickerSearch = !event.ctrlKey && !event.shiftKey && !event.metaKey &&
                        (event.key === "ArrowDown" || !event.altKey && event.key === "F4") &&
                        Number(element.closest?.('[data-mxui-dom-picker-search]')?.getAttribute('data-mxui-dom-picker-search')) === id;
                    const tabPanel = element.closest?.('[data-mxui-dom-tab-panel]');
                    const tabOwner = s.semanticNodes.get(Number(tabPanel?.getAttribute('data-mxui-dom-tab-panel')));
                    const tabClose = tabOwner?.nativeControl && tabOwner.role === 'tablist' && tabOwner.fields?.[4] === '1' &&
                        !!event.ctrlKey !== !!event.metaKey && !event.altKey && !event.shiftKey && String(event.key).toLowerCase() === 'w';
                    const route = !event.defaultPrevented && !event.isComposing &&
                        event.keyCode !== 229 && !entry.composing &&
                        (numberStep || comboKey || pickerSearch || tabClose || event.key === "Tab" || event.key === "Escape" ||
                            event.key === "Enter" && !entry.acceptsReturn);
                    if (!route) event.stopPropagation();
                });
                listen("beforeinput", event => {
                    if (!entry.acceptsReturn && !event.isComposing &&
                        ["insertParagraph", "insertLineBreak"].includes(event.inputType) ||
                        entry.password && ["historyUndo", "historyRedo"].includes(event.inputType)) event.preventDefault();
                });
                const blockProtectedClipboard = event => { if (entry.password) event.preventDefault(); };
                listen("copy", blockProtectedClipboard);
                listen("cut", blockProtectedClipboard);
                listen("compositionstart", () => { entry.composing = true; });
                listen("compositionend", () => { entry.composing = false; submitText(); syncSemanticFocus(s); });
                listen("input", event => {
                    if (!entry.composing && !event.isComposing) submitText();
                });
                const submitSelection = () => {
                    if (!live() || s.syncingSemantics || entry.composing) return;
                    s.lastSemanticId = id;
                    const start = element.selectionStart ?? 0, end = element.selectionEnd ?? start;
                    const backward = element.selectionDirection === "backward";
                    // setSelectionRange queues a native select event. It may arrive
                    // after syncingSemantics is cleared and after a managed edit.
                    // An unchanged published selection is an echo, not a user action.
                    const published = entry.publishedSelection;
                    if (published && element.value === published.value && start === published.start &&
                        end === published.end && backward === published.backward) return;
                    s.lastSemanticSelectionStart = backward ? end : start;
                    s.lastSemanticSelectionEnd = backward ? start : end;
                    s.semanticSetSelection?.();
                };
                listen("select", submitSelection);
                listen("selectionchange", () => {
                    if (entry.nativeEditor && document.activeElement === element) submitSelection();
                });
            }
        }
        const parentId = Number(rawParent) || 0, isFocused = rawFocused === "1";
        if (entry.parentId !== parentId) state.hierarchyChanged = true;
        if (entry.isFocused !== isFocused) state.focusChanged = true;
        entry.parentId = parentId; entry.isFocused = isFocused;
        entry.acceptsReturn = rawAcceptsReturn === "1";
        entry.password = rawPassword === "1";
        if (rawRole === "textbox" && entry.element.tagName === "INPUT") {
            const type = entry.password ? "password" : "text";
            if (entry.element.type !== type) entry.element.type = type;
        }
        const bounds = [Number(x), Number(y), Number(width), Number(height)];
        if (!entry.bounds || bounds.some((value, index) => value !== entry.bounds[index])) {
            entry.bounds = bounds; entry.positionDirty = true; state.boundsChanged = true;
        }
        // Pixel scrolling usually changes only fields 5..8. Keep metadata and
        // ARIA ownership intact without decoding labels or checking attributes.
        const previousSelectionRole = entry.selectionRole || null;
        const selectionChanged = previousSelectionRole !== selectionRole;
        if (selectionChanged) {
            entry.selectionRole = selectionRole;
            setPeerAttribute(entry, "role", selectionRole || rawRole);
            state.hierarchyChanged = true;
        }
        const metadataChanged = selectionChanged || !entry.fields || fields.length !== entry.fields.length ||
            fields.some((value, index) => (index < 5 || index > 8) && value !== entry.fields[index]);
        if (entry.fields && [17, 32, 37].some(index => fields[index] !== entry.fields[index])) state.hierarchyChanged = true;
        entry.serial = row; entry.fields = fields;
        if (!metadataChanged && rawRole !== "textbox") return;
        const label = decodeURIComponent(rawName);
        const hasScalarValue = fields[43] === "1";
        if (rawRole === "image") setPeerAttribute(entry, "aria-label", label);
        else if (rawRole === "textbox") {
            const element = entry.element;
            setPeerAttribute(entry, "aria-label", label);
            if (element.disabled !== (rawEnabled !== "1")) element.disabled = rawEnabled !== "1";
            if (element.readOnly !== (rawReadOnly === "1")) element.readOnly = rawReadOnly === "1";
            const value = decodeURIComponent(rawValue || "");
            const start = Number(rawStart) || 0, end = Number(rawEnd) || 0;
            const direction = Number(rawCaret) === start && start !== end ? "backward" : "forward";
            if (entry.richView) {
                entry.richView.sync(value, direction === "backward" ? end : start, direction === "backward" ? start : end);
                return;
            }
            const valueChanged = element.value !== value;
            if (!entry.composing && valueChanged) element.value = value;
            const previousSelection = entry.publishedSelection;
            const backward = direction === "backward";
            entry.publishedSelection = { value, start, end, backward };
            // The browser can move a caret before its asynchronous selection event.
            // A repeated managed row must not rewind that move in an active native editor.
            const keepBrowserCaret = entry.nativeEditor && document.activeElement === element &&
                !valueChanged && previousSelection?.start === start && previousSelection.end === end && previousSelection.backward === backward;
            if (!entry.composing && !keepBrowserCaret && element.setSelectionRange &&
                (element.selectionStart !== start || element.selectionEnd !== end ||
                    element.selectionDirection !== direction)) {
                s.syncingSemantics = true;
                try { element.setSelectionRange(start, end, direction); }
                finally { s.syncingSemantics = false; }
            }
        }
        else {
            const display = hasScalarValue ? decodeURIComponent(fields[44] || "") : label;
            if (!entry.nativeControl && entry.label !== display) { entry.element.textContent = display; entry.label = display; }
            setPeerAttribute(entry, "aria-label", entry.nativeControl || hasScalarValue ? label : null);
            setPeerAttribute(entry, "aria-readonly", hasScalarValue && rawRole !== 'group' ? (fields[45] === "1" ? "true" : "false") : null);
            setPeerAttribute(entry, "aria-disabled", rawEnabled === "1" ? "false" : "true");
            if (entry.element.disabled !== (rawEnabled !== "1")) entry.element.disabled = rawEnabled !== "1";
            if (rawRole === "togglebutton") {
                // Switch shares the managed ToggleButton protocol, but its visible
                // native peer exposes two-state switch semantics, never pressed/mixed.
                const nativeSwitch=entry.nativeControl&&entry.element.getAttribute('data-mxui-dom-control-kind')==='switch';
                setPeerAttribute(entry,"aria-pressed",nativeSwitch?null:rawChecked||"false");
                setPeerAttribute(entry,"aria-checked",nativeSwitch?(rawChecked==='true'?'true':'false'):null);
            }
            if (rawRole === "checkbox" || rawRole === "radio") setPeerAttribute(entry, "aria-checked",
                rawRole === "radio" ? (rawChecked === "true" ? "true" : "false") : rawChecked || "false");
        }
        // DOM NumericUpDown puts the spinbutton range on its visible text input
        // in syncEditors. Its native outer node is a group owning that input.
        if (rangeMin !== undefined && rangeMin !== "" && !(entry.nativeControl && rawRole === "spinbutton")) {
            setPeerAttribute(entry, "aria-label", label);
            if (entry.element.tagName === "INPUT") {
                entry.element.min = rangeMin; entry.element.max = rangeMax; entry.element.step = Number(rangeStep) > 0 ? rangeStep : "any";
                entry.element.value = rangeHasValue === "1" ? rangeValue : "";
                entry.element.disabled = rawEnabled !== "1" || rangeReadOnly === "1";
            }
            setPeerAttribute(entry, "aria-valuemin", rangeMin); setPeerAttribute(entry, "aria-valuemax", rangeMax);
            setPeerAttribute(entry, "aria-valuenow", rangeHasValue === "1" ? rangeValue : null);
            setPeerAttribute(entry, "aria-readonly", rawRole === "progressbar" ? null : rangeReadOnly === "1" ? "true" : "false");
        }
        const nativeComboEditor = entry.nativeControl && rawRole === 'combobox' &&
            !['select','multiple-select','tree-select'].includes(entry.element.getAttribute('data-mxui-dom-combo-mode'));
        const splitPrimary = entry.nativeControl && entry.element.getAttribute('data-mxui-dom-combo-mode') === 'split-primary';
        setPeerAttribute(entry, "aria-expanded", nativeComboEditor || splitPrimary ? null : expanded || null);
        if (!entry.radioGroup && hasSelection === "1" && entry.element.getAttribute('data-mxui-dom-control-kind') !== 'carousel')
            setPeerAttribute(entry, "aria-multiselectable", rawMultiple === "true" ? "true" : "false");
        if (Number(selectionOwner) > 0) {
            if (rawRole !== "radio") setPeerAttribute(entry, "aria-selected", rawSelected);
            setPeerAttribute(entry, "aria-posinset", String(Number(itemIndex) + 1));
            const owner = s.semanticNodes.get(Number(selectionOwner));
            setPeerAttribute(entry, "aria-setsize", owner?.fields?.[33] ?? null);
        }
        if (fields[36]) {
            setPeerAttribute(entry, "aria-level", fields[36]); setPeerAttribute(entry, "aria-posinset", fields[37]); setPeerAttribute(entry, "aria-setsize", fields[38]);
        }
        const elementId = `mxui-semantic-${s.semanticHostId}-${id}`;
        if (entry.element.id !== elementId) entry.element.id = elementId;
        applyAutomation(s, entry, fields);
        if (selectionRole === "row" && rawRole === "option") {
            setPeerAttribute(entry, "aria-posinset", null);
            setPeerAttribute(entry, "aria-setsize", null);
        }
        if ((rawRole === "grid" || rawRole === "treegrid")) {
            // ARIA counts include the header row; Core/UIA counts only data rows.
            setPeerAttribute(entry, "aria-rowcount", String(Number(rawRowCount) + 1));
            setPeerAttribute(entry, "aria-colcount", rawColumnCount);
            setPeerAttribute(entry, "aria-multiselectable", rawMultiple === "true" ? "true" : "false");
        }
        if (["row", "gridcell", "columnheader"].includes(rawRole)) {
            setPeerAttribute(entry, "aria-rowindex", String(Number(rawRowIndex) + 2));
            if (Number(rawColumnIndex) >= 0) setPeerAttribute(entry, "aria-colindex", String(Number(rawColumnIndex) + 1));
            setPeerAttribute(entry, "aria-rowspan", Number(fields[41]) > 1 ? fields[41] : null);
            setPeerAttribute(entry, "aria-colspan", Number(fields[42]) > 1 ? fields[42] : null);
            if (Number(rawRowIndex) >= 0) setPeerAttribute(entry, "aria-selected", rawSelected);
        }
}

// Visible DOM editors belong to their render surface, including popup stacking,
// transforms and clipping. Accessibility-only peers remain body-level and hidden.
export function setNativeEditorPresentation(s, entry, visible) {
    const element = entry.element;
    const parent = visible ? entry.domEditorSlot || s.canvas : document.body;
    if (s.disposed || entry.nativeEditor === visible && element.parentNode === parent) return false;
    const restoreFocus = visible && document.hasFocus?.() !== false &&
        (document.activeElement === element || entry.isFocused && ownsSemanticFocus(s));
    entry.nativeEditor = visible;
    element.style.position = visible ? "absolute" : "fixed";
    parent.appendChild(element);
    entry.positionDirty = true;
    // appendChild can blur an active input even within the same document. Keep
    // the committed editor's lease before queued blur handlers dismiss a Popup.
    if (restoreFocus) focusSemanticPeer(s, element);
    return true;
}

export function positionSemantics(s) {
    if (!s.semanticNodes) return;
    const canvas = s.canvas.getBoundingClientRect();
    const sx = s.width > 0 ? canvas.width / s.width : 1;
    const sy = s.height > 0 ? canvas.height / s.height : 1;
    const hidden = !s.canvas.isConnected || !s.visible;
    const previous = s.semanticPosition;
    const moved = !previous || previous.left !== canvas.left || previous.top !== canvas.top ||
        previous.sx !== sx || previous.sy !== sy || previous.hidden !== hidden;
    s.semanticPosition = { left: canvas.left, top: canvas.top, sx, sy, hidden };
    for (const entry of s.semanticNodes.values()) {
        if (entry.nativeControl) { entry.positionDirty = false; continue; }
        if (!moved && !entry.positionDirty) continue;
        const { element, bounds: [x, y, width, height] } = entry;
        const slotted = entry.nativeEditor && entry.domEditorSlot;
        const left = `${slotted ? 0 : entry.nativeEditor ? x : canvas.left + x * sx}px`, top = `${slotted ? 0 : entry.nativeEditor ? y : canvas.top + y * sy}px`;
        const minimum = entry.fields?.[39] === "1" ? 1 : 0;
        // The slot has local dimensions and already inherits its scene transform.
        const w = slotted ? "100%" : `${Math.max(minimum, width * (entry.nativeEditor ? 1 : sx))}px`;
        const h = slotted ? "100%" : `${Math.max(minimum, height * (entry.nativeEditor ? 1 : sy))}px`;
        if (element.style.left !== left) element.style.left = left;
        if (element.style.top !== top) element.style.top = top;
        if (element.style.width !== w) element.style.width = w;
        if (element.style.height !== h) element.style.height = h;
        if (element.hidden !== hidden) element.hidden = hidden;
        if (entry.queryButton) { entry.queryButton.hidden = hidden; entry.queryButton.style.left = left; entry.queryButton.style.top = top; }
        entry.positionDirty = false;
    }
}

export function getLastSemanticPattern(s) { return s.lastSemanticPattern || ""; }
export function getLastSemanticPatternValue(s) { return s.lastSemanticPatternValue ?? NaN; }
export function getLastSemanticId(s) { return s.lastSemanticId || 0; }
export function getLastSemanticText(s) { return s.lastSemanticText || ""; }
export function getLastSemanticSelectionStart(s) { return s.lastSemanticSelectionStart ?? -1; }
export function getLastSemanticSelectionEnd(s) { return s.lastSemanticSelectionEnd ?? -1; }
export function readRichEditorClipboard(s, format) {
    if (format !== "text/plain" && format !== "text/html") return "";
    return s.richClipboardTransfer?.getData(format) ?? "";
}
export function writeRichEditorClipboard(s, text, html) {
    const transfer = s.richClipboardTransfer;
    if (!transfer) return false;
    try {
        transfer.setData("text/plain", text);
        transfer.setData("text/html", html);
        if (transfer.types.includes("text/plain") && transfer.types.includes("text/html")) return true;
    } catch { /* The event rejected the replacement. */ }
    transfer.clearData("text/plain");
    transfer.clearData("text/html");
    return false;
}

export function refresh(s) {
    if (s.disposed) return;
    const available = s.canvas.isConnected && !s.lost;
    let visible = available && !document.hidden;
    let style = null;
    if (visible) {
        if (typeof s.canvas.checkVisibility === "function") {
            visible = s.canvas.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true });
        } else {
            for (let el = s.canvas; visible && el; el = el.parentElement) {
                const computed = getComputedStyle(el);
                if (el === s.canvas) style = computed;
                visible = computed.display !== "none" && computed.visibility !== "hidden" && computed.visibility !== "collapse" && Number(computed.opacity) !== 0;
            }
        }
    }
    style ??= getComputedStyle(s.canvas);
    const width = Math.max(0, parseFloat(style.width) || 0);
    const height = Math.max(0, parseFloat(style.height) || 0);
    const scale = Number.isFinite(window.devicePixelRatio) && window.devicePixelRatio > 0 ? window.devicePixelRatio : 1;
    const px = Math.ceil(width * scale), py = Math.ceil(height * scale);
    if (px > 2147483647 || py > 2147483647) throw new RangeError("Surface dimensions exceed Int32");
    const generation = s.generation + (available && !s.available ? 1 : 0);
    const dirty = s.available !== available || s.visible !== visible || s.width !== width || s.height !== height ||
        s.pixelWidth !== px || s.pixelHeight !== py || s.scale !== scale || s.generation !== generation;
    // Assign only changed attributes: even an identical width assignment resets canvas state.
    // Do not reset a lost or detached context; restoration/reattachment will apply current dimensions.
    if (available) {
        const external = externalBackingStores.get(s.canvas);
        if (external) external(px, py);
        else {
            if (s.canvas.width !== px) s.canvas.width = px;
            if (s.canvas.height !== py) s.canvas.height = py;
        }
    }
    Object.assign(s, { available, visible, width, height, pixelWidth: px, pixelHeight: py, scale, generation });
    if (!visible || px === 0 || py === 0) cancelFrame(s);
    if (dirty) s.changed();
    if (s.semanticNodes) positionSemantics(s);
    positionTextCaret(s.canvas);
}

export function requestFrame(s) {
    if (s.disposed || s.frameError != null || s.raf !== null || !s.available || !s.visible || !s.pixelWidth || !s.pixelHeight) return;
    const request = {};
    const id = window.requestAnimationFrame(timestamp => {
        if (s.disposed || s.frameRequest !== request) return;
        // Keep request pending during refresh so a state callback cannot create a duplicate RAF.
        try { refresh(s); }
        catch (error) {
            // This callback already consumed its RAF. Do not strand it as pending, and do not
            // consume a newer request created by a reentrant state-change callback.
            if (s.frameRequest === request) { s.raf = null; s.frameRequest = null; diagnostics.pendingFrames--; }
            throw error;
        }
        if (s.frameRequest !== request) return;
        s.raf = null;
        s.frameRequest = null;
        diagnostics.pendingFrames--;
        try {
            if (s.available && s.visible) s.frame(timestamp);
        } catch (error) {
            if (s.disposed) return;
            cancelFrame(s);
            s.frameError = String(error?.message || error);
            s.changed();
        }
    });
    s.raf = id;
    s.frameRequest = request;
    diagnostics.pendingFrames++;
}

export function cancelFrame(s) {
    if (s.raf === null) return;
    const id = s.raf;
    s.raf = null;
    s.frameRequest = null;
    diagnostics.pendingFrames--;
    window.cancelAnimationFrame(id);
}

// ---- 输入绑定（IRenderSurfaceInputFeature 的 Wasm 落地）----
// 与主桥 mxui.js 的 onPointerEvent 同模式：JS 侧缓存最近一次事件数据，
// C# 在回调内同步读取（单线程保证"回调执行期间缓存必然属于本次事件"）。
// 区别：这里挂的是宿主画布自己的 canvas 元素，且 pointerdown/up 时同步
// 抢占/释放指针捕获（对应 WinForms Control.Capture / WinUI CapturePointer ——
// 没有捕获，按住移出画布后 move/up 会改派给别的元素，拖拽轨迹断线）。
let _lastPointerData = "";
let _lastPointerId = -1;
const _inputListeners = new Map();
let _inputNextHandle = 1;

const _cachePointer = (type, ev, surface = null, capture = true) => {
    const captureTarget = surface || ev.target;
    if (capture && type === "pointerdown") { try { captureTarget.setPointerCapture(ev.pointerId); } catch { /* 平台拒绝时按无捕获继续 */ } }
    _lastPointerId = ev.pointerId ?? 0;
    // WheelEvent is not a PointerEvent: it has neither pointerType nor pointerId.
    // Keep the managed payload complete and normalize line/page deltas to CSS pixels.
    const deltaXScale = ev.deltaMode === 1 ? 40 : ev.deltaMode === 2 ? (ev.target.clientWidth || 1) : 1;
    const deltaYScale = ev.deltaMode === 1 ? 40 : ev.deltaMode === 2 ? (ev.target.clientHeight || 1) : 1;
    // ⚠️ pressure/width/height/tiltX/tiltY/twist 必须写进缓存：WasmSurfaceInput 对
    // touch/pen 会读这些键（缺键 GetProperty 抛 KeyNotFoundException → 事件被静默丢弃）。
    let x = ev.offsetX, y = ev.offsetY;
    // Native DOM controls bubble to the surface. offsetX/Y belong to the child;
    // normalize only that path, preserving the zero-readback canvas input path.
    if (surface && ev.target !== surface && Number.isFinite(ev.clientX) && Number.isFinite(ev.clientY)) {
        const bounds = surface.getBoundingClientRect();
        x = (ev.clientX - bounds.left) * (bounds.width > 0 ? surface.clientWidth / bounds.width : 1);
        y = (ev.clientY - bounds.top) * (bounds.height > 0 ? surface.clientHeight / bounds.height : 1);
    }
    _lastPointerData = JSON.stringify({
        x, y, button: ev.button, buttons: ev.buttons,
        ctrlKey: ev.ctrlKey, shiftKey: ev.shiftKey, altKey: ev.altKey, metaKey: ev.metaKey,
        deltaX: ev.deltaX * deltaXScale, deltaY: ev.deltaY * deltaYScale,
        isPreciseWheel: type === "wheel" && (ev.deltaMode === 0 || ev.deltaMode === 2),
        touchpadPinch: type === "wheel" && isTouchPadPinch(ev),
        pointerType: ev.pointerType ?? "mouse", pointerId: _lastPointerId,
        pressure: ev.pressure ?? 0, width: ev.width ?? 0, height: ev.height ?? 0,
        tiltX: ev.tiltX ?? 0, tiltY: ev.tiltY ?? 0, twist: ev.twist ?? 0,
    });
};

function nativeViewport(input, root, target) {
    let found = null;
    for (let node = target; node; node = node.parentElement) {
        if (node === root) return found;
        if (!found && input?.viewports.has(node)) found = { element: node, range: input.viewports.get(node) };
    }
    return null;
}
function ownsViewport(viewport) {
    return viewport?.range.ownsInput === true && viewport.range.canScroll?.() !== false;
}
export function attachNativePointerPreviewListener(el, callback) {
    const native = nativeScrollInputs.get(el);
    if (!native) return 0; // Pixel surfaces have no presented DOM editors or modal regions.
    const handler = ev => {
        if (ev.defaultPrevented || ev.button !== 0 || ev.isPrimary === false) return;
        const s = _semanticHosts.get(el);
        if (!s || s.disposed) return;
        const editor = ev.target?.closest?.('[data-mxui-dom-editor]');
        const outsideModal = s.nativePopupFocus && !s.nativePopupFocus.contains(ev.target);
        if (!outsideModal) {
            if (!editor) return;
            let registered = false;
            for (const entry of s.semanticNodes.values())
                if (entry.nativeEditor && entry.element === editor) { registered = true; break; }
            if (!registered) return;
        }
        nativeViewport(native, el, editor ?? ev.target)?.range.flush();
        _cachePointer('pointerdown', ev, el, false);
        // A backdrop tap can otherwise synthesize a focus-changing mouse press
        // after the next frame has restored focus to the popup's trigger.
        if (callback()) { ev.preventDefault(); ev.stopPropagation(); }
    };
    el.addEventListener('pointerdown', handler, { capture: true });
    const handle = _inputNextHandle++;
    _inputListeners.set(handle, { el, type: 'pointerdown', handler, capture: true });
    return handle;
}
export function attachPointerListener(el, type, callback) {
    if (!el) return 0;
    const native = nativeScrollInputs.get(el);
    const handler = ev => {
        // Presented editors now live inside the surface. Their browser-owned
        // selection/drag/focus must not also enter Drawing's pointer/capture path.
        if (ev.target?.closest?.('[data-mxui-dom-editor]') ||
            ev.target?.closest?.('[data-mxui-dom-rich-text-block][tabindex]')) return;
        const viewport = nativeViewport(native, el, ev.target);
        const contact = ev.pointerType === 'touch' || ev.pointerType === 'pen';
        if (native && contact && type === 'pointerdown' && !viewport?.range.axes && ownsViewport(viewport)) {
            if (ev.isPrimary !== false) native.touches.clear();
            native.touches.add(ev.pointerId);
        }
        const browserPan = contact && native?.touches.has(ev.pointerId);
        // Keep the press/release pair for taps, but let the browser decide pan
        // and issue pointercancel. Drawing must not independently move content.
        if (browserPan && type === 'pointermove') return;
        if (browserPan && (type === 'pointerup' || type === 'pointercancel')) native.touches.delete(ev.pointerId);
        const pointerFocus = type === "pointerdown" && el.tabIndex !== -1;
        if (pointerFocus) {
            // This pointer targets drawn content, outside the native editor peer.
            // Complete focus transfer before managed press/capture starts. Otherwise
            // the browser's later default focus action can cancel the pending click.
            const text = _textInputs.get(el), wasActive = text?.active, wasTransfer = text?.transfer;
            // leaving uncommitted IME text (iOS pinyin). Taking focus does not end the native
            // composition there: WebKit blurs the surface again and refocuses the proxy to commit it.
            const composing = text?.composingNow === true && document.activeElement === text.editor;
            const ends = text?.compositionEnds, session = text?.compositionText;
            if (text) { text.active = false; text.transfer = true; }
            try { el.focus({ preventScroll: true }); }
            finally { if (text) { text.active = wasActive; text.transfer = wasTransfer; } }
            // Chromium commits during the blur above, into the editor still focused. Do the same here,
            // before the press can move logical focus, and drop WebKit's later commit of this text.
            if (composing && text.compositionEnds === ends) {
                beginImeCommit(text);
                const pending = unsentComposition(text, session);
                // A press that keeps the same editor may not end the native session: WebKit then goes on
                // composing after this text, and only what follows it is still owed to the editor.
                if (pending) { text.sessionCommitted = session; text.committed(pending); }
            }
        }
        _cachePointer(type, ev, el, !browserPan);
        try { callback(); } catch (error) { if (browserPan) native.touches.delete(ev.pointerId); throw error; }
        finally {
            if (!browserPan && type === "pointerup" && !ev.buttons && el.hasPointerCapture?.(ev.pointerId)) {
                try { el.releasePointerCapture(ev.pointerId); } catch { /* The callback can tear the surface down. */ }
            }
        }
        // The press above moved browser focus to the surface. A press that keeps the same logical editor
        // focused changes no caret state, so nothing returned focus to the text proxy and typing stopped.
        if (pointerFocus) { const text = _textInputs.get(el); if (text?.active && document.activeElement === el) focusTextInput(text); }
        // A managed press may open/focus a native popup or an editor. The
        // browser's later mousedown default must not focus the old surface again
        // and immediately light-dismiss that popup. A tabindex=-1 overflow can
        // also steal focus and cancel a drawn press. Drawing uses pointer events;
        // browser-owned touch/pen pans still keep their defaults above.
        if (!browserPan && pointerFocus && (document.activeElement && document.activeElement !== el ||
            ev.target?.closest?.('[data-mxui-dom-control]') || viewport)) ev.preventDefault();
    };
    el.addEventListener(type, handler);
    const handle = _inputNextHandle++;
    _inputListeners.set(handle, { el, type, handler });
    return handle;
}

// Ctrl+wheel belongs to the drawing viewport only when its scroll input consumed it.
export function attachWheelListener(el, callback) {
    if (!el) return 0;
    _trackCtrl();
    const native = nativeScrollInputs.get(el);
    const handler = ev => {
        const editor = ev.target?.closest?.('[data-mxui-dom-editor-scroll]');
        if (editor && !editor.disabled && !ev.ctrlKey && !ev.altKey && !ev.metaKey && !ev.buttons) {
            const canMove = (delta, offset, maximum) => maximum > 0 && (delta < 0 ? offset > .01 : delta > 0 && offset < maximum - .01);
            const sign = getComputedStyle(editor).direction === 'rtl' ? -1 : 1;
            if (canMove(sign * (ev.deltaX || (ev.shiftKey ? ev.deltaY : 0)), sign * editor.scrollLeft, editor.scrollWidth - editor.clientWidth) ||
                !ev.shiftKey && canMove(ev.deltaY, editor.scrollTop, editor.scrollHeight - editor.clientHeight)) return;
        }
        const viewport = nativeViewport(native, el, ev.target);
        if (viewport?.range.axes) {
            if (ev.defaultPrevented) return;
            const {element,range}=viewport;
            const plain=!ev.ctrlKey&&!ev.shiftKey&&!ev.altKey&&!ev.metaKey&&!ev.buttons;
            const canMove=(delta,offset,maximum)=>Number.isFinite(delta)&&maximum>0&&
                (delta<0 ? offset>.01 : delta>0&&offset<maximum-.01);
            let enabled=plain&&ownsViewport(viewport);
            range.setInput(enabled);
            const horizontalSign=range.rightToLeft?-1:1;
            const dx=horizontalSign*ev.deltaX,dy=ev.deltaY;
            const horizontalAlias=range.horizontalItems&&ev.deltaX===0&&ev.cancelable;
            const deltaForHorizontal=horizontalAlias?dy:dx;
            const maximum=element.scrollWidth-element.clientWidth,verticalMaximum=element.scrollHeight-element.clientHeight;
            let horizontal=horizontalSign*element.scrollLeft;
            let flushed=false;
            // The browser may reach a segment edge before its scroll event
            // runs. Commit that position and check the newly centered window.
            if (enabled && (range.segmentedX&&deltaForHorizontal&&!canMove(deltaForHorizontal,horizontal,maximum) ||
                range.segmentedY&&dy&&!canMove(dy,element.scrollTop,verticalMaximum))) {
                range.flush();
                flushed=true;
                enabled=ownsViewport(viewport);
                range.setInput(enabled);
                horizontal=horizontalSign*element.scrollLeft;
            }
            if (enabled && horizontalAlias && canMove(dy,horizontal,maximum)) {
                // A plain vertical wheel advances a horizontal list in its logical direction.
                // Keep the move in the same browser viewport and report its actual offset.
                const scale=ev.deltaMode===1?40:ev.deltaMode===2?element.clientWidth:1;
                element.scrollBy({left:horizontalSign*ev.deltaY*scale,behavior:'instant'});
                ev.preventDefault();
                return;
            }
            if (enabled && (range.maxX>0&&canMove(dx,horizontal,maximum) ||
                range.maxY>0&&canMove(dy,element.scrollTop,verticalMaximum))) return;
            if(!flushed)range.flush();
        } else if (ownsViewport(viewport) && !ev.ctrlKey && !ev.shiftKey && !ev.altKey && !ev.metaKey && !ev.buttons &&
            !ev.deltaX && Number.isFinite(ev.deltaY) && ev.deltaY !== 0) {
            if (ev.defaultPrevented) return;
            const offset = viewport.element.scrollTop, maximum = viewport.range.maximum;
            if (ev.deltaY < 0 ? offset > .01 : offset < maximum - .01) return;
            // The browser can be ahead of its last scroll event. Boundary
            // routing to a Drawing ancestor must hit-test the current offset.
            viewport.range.flush();
        }
        _cachePointer("wheel", ev, el); if (callback()) ev.preventDefault();
    };
    el.addEventListener("wheel", handler, { passive: false });
    const handle = _inputNextHandle++;
    _inputListeners.set(handle, { el, type: "wheel", handler });
    return handle;
}

// Standard AutomationProperties: the trailing field starting with '@' holds query-encoded values (see WasmSemanticSerializer).
function applyAutomation(s, entry, fields) {
    const raw = fields.find(field => typeof field === "string" && field.startsWith("@"));
    const a = raw ? Object.fromEntries(new URLSearchParams(raw.slice(1))) : {};
    const scalarDescription = entry.role === "group" && fields[43] === "1" ? decodeURIComponent(fields[44] || "") : null;
    setPeerAttribute(entry, "aria-description", [a.help, a.status].filter(Boolean).join(". ") || scalarDescription);
    setPeerAttribute(entry, "aria-keyshortcuts", a.accel || a.access || null);
    setPeerAttribute(entry, "aria-roledescription", a.type || null);
    setPeerAttribute(entry, "data-automation-id", a.id || null);
    setPeerAttribute(entry, "aria-required", a.required === "1" || entry.radioGroup && fields[35] === "1" ? "true" : null);
    setPeerAttribute(entry, "aria-labelledby", a.label ? `mxui-semantic-${s.semanticHostId}-${a.label}` : null);
    // Heading, landmark and header roles replace the control role while set and restore it afterwards.
    const role = a.heading ? "heading" : a.header ? `${a.header}header` : a.landmark || null;
    if (role) {
        entry.automationBaseRole ??= entry.element.getAttribute("role");
        entry.element.setAttribute("role", role);
        if (a.heading) entry.element.setAttribute("aria-level", a.heading);
    } else if (entry.automationBaseRole !== undefined) {
        if (entry.automationBaseRole === null) entry.element.removeAttribute("role"); else entry.element.setAttribute("role", entry.automationBaseRole);
        entry.automationBaseRole = undefined;
    }
}

function setPeerAttribute(entry, name, value) {
    entry.attributes ??= new Map();
    if (entry.attributes.get(name) === value) return;
    entry.attributes.set(name, value);
    if (value === null) entry.element.removeAttribute(name);
    else entry.element.setAttribute(name, value);
}

// Suppress the browser's menu only when the bound framework source actually handled the request.
export function attachContextMenuListener(el, callback) {
    if (!el) return 0;
    const handler = ev => {
        _cachePointer("contextmenu", {
            target: ev.target, offsetX: ev.offsetX, offsetY: ev.offsetY, button: 2, buttons: ev.buttons,
            clientX: ev.clientX, clientY: ev.clientY,
            ctrlKey: ev.ctrlKey, shiftKey: ev.shiftKey, altKey: ev.altKey, metaKey: ev.metaKey,
            pointerType: "mouse", pointerId: -1
        }, ev.target === el ? null : el);
        if (callback()) ev.preventDefault();
    };
    el.addEventListener("contextmenu", handler);
    const handle = _inputNextHandle++;
    _inputListeners.set(handle, { el, type: "contextmenu", handler });
    return handle;
}

// focus / blur 等无载荷事件的通用订阅（不写指针缓存 —— 焦点事件没有 offsetX）。
export function attachListener(el, type, callback) {
    if (!el) return 0;
    el.addEventListener(type, callback);
    const handle = _inputNextHandle++;
    _inputListeners.set(handle, { el, type, handler: callback });
    return handle;
}

export function detachListener(handle) {
    const listener = _inputListeners.get(handle);
    if (!listener) return;
    _inputListeners.delete(handle);
    listener.el.removeEventListener(listener.type, listener.handler, { capture: listener.capture ?? false });
}

export function getLastPointerData() { return _lastPointerData; }

// Touchpad gestures. Chromium and Firefox deliver a touchpad pinch as a wheel event with a synthesized ctrlKey;
// a physically held Control key is tracked so a real Ctrl+wheel stays a wheel. Safari reports
// gesturestart/gesturechange with cumulative scale and clockwise rotation in degrees.
let _physicalCtrl = false, _ctrlTracking = false, _lastTouchPadData = "";
const _trackCtrl = () => {
    if (_ctrlTracking || typeof window === "undefined") return;
    _ctrlTracking = true;
    window.addEventListener("keydown", ev => { if (ev.key === "Control") _physicalCtrl = true; }, true);
    window.addEventListener("keyup", ev => { if (ev.key === "Control") _physicalCtrl = false; }, true);
    window.addEventListener("blur", () => { _physicalCtrl = false; });
};
export function isTouchPadPinch(ev) { return !!ev?.ctrlKey && !_physicalCtrl; }
export function attachTouchPadListener(el, type, callback) {
    if (!el) return 0;
    _trackCtrl();
    const state = { scale: 1, rotation: 0 };
    const handler = ev => {
        const bounds = el.getBoundingClientRect();
        const x = (ev.clientX - bounds.left) * (bounds.width > 0 ? el.clientWidth / bounds.width : 1);
        const y = (ev.clientY - bounds.top) * (bounds.height > 0 ? el.clientHeight / bounds.height : 1);
        if (type === "gesturestart") { state.scale = ev.scale || 1; state.rotation = ev.rotation || 0; ev.preventDefault(); return; }
        const scale = ev.scale || 1, rotation = ev.rotation || 0;
        _lastTouchPadData = JSON.stringify({ magnify: scale / (state.scale || 1) - 1, rotate: -(rotation - state.rotation), x, y });
        state.scale = scale; state.rotation = rotation;
        if (callback()) ev.preventDefault();
    };
    el.addEventListener(type, handler, { passive: false });
    const handle = _inputNextHandle++;
    _inputListeners.set(handle, { el, type, handler });
    return handle;
}
export function getLastTouchPadData() { return _lastTouchPadData; }

export function releasePointerCaptureFor(el) {
    try { if (el && el.hasPointerCapture(_lastPointerId)) el.releasePointerCapture(_lastPointerId); } catch { /* 指针已失效时静默 */ }
}

// 画布默认不可聚焦，focus/blur 永不来 —— 绑定输入时给 tabIndex，启用命中测试。
// tabIndex = -1 仍可编程聚焦（与 WinForms TabStop=false 后仍可 Focus() 同语义）。
export function setSurfaceInputState(el, hitTest, focusable) {
    if (!el) return;
    el.style.pointerEvents = hitTest ? "" : "none";
    el.tabIndex = focusable ? 0 : -1;
}

export function requestSurfaceFocus(el) {
    if (!el || !el.isConnected) return false;
    if (activeSemanticText(_semanticHosts.get(el))) return true;
    const text = _textInputs.get(el);
    if (text?.active) {
        focusTextInput(text);
        return document.activeElement === text.editor;
    }
    try { el.focus({ preventScroll: true }); } catch { try { el.focus(); } catch { return false; } }
    return document.activeElement === el;
}

// A real edit host is needed for browser IME/soft keyboards. The canvas remains the
// pointer surface; the transparent textarea owns only native text composition.
const _textInputs = new Map();
const _textInputHandles = new Map();
let _nextTextInputHandle = 1;
let _nextTextInputId = 1;
let _lastTextData = "";
export function getLastTextData() { return _lastTextData; }

function focusTextInput(text) {
    if (activeSemanticText(_semanticHosts.get(text.canvas))) return;
    // The application installs its root after handlers are constructed and clears body
    // in the process. Reattach the early-created IME proxy once the canvas is mounted.
    if (!text.editor.isConnected && text.canvas.isConnected) document.body.appendChild(text.editor);
    if (!text.editor.isConnected) return;
    if (document.activeElement === text.editor) return;
    const fromCanvas = document.activeElement === text.canvas;
    text.transfer = true;
    try { text.editor.focus({ preventScroll: true }); }
    catch { try { text.editor.focus(); } catch { /* Detached editor. */ } }
    finally { text.transfer = false; }
    // The managed focus lease listens on the canvas, not on this implementation detail.
    if (!fromCanvas && document.activeElement === text.editor)
        text.canvas.dispatchEvent(new Event("focus"));
}

function positionTextCaret(canvas) {
    const text = _textInputs.get(canvas);
    if (!text?.active) return;
    if (!text.editor.isConnected && canvas.isConnected) document.body.appendChild(text.editor);
    const rect = canvas.getBoundingClientRect();
    const sx = canvas.clientWidth > 0 ? rect.width / canvas.clientWidth : 1;
    const sy = canvas.clientHeight > 0 ? rect.height / canvas.clientHeight : 1;
    text.editor.style.left = `${rect.left + text.caret.x * sx}px`;
    text.editor.style.top = `${rect.top + text.caret.y * sy}px`;
    text.editor.style.height = `${Math.max(1, text.caret.height * sy)}px`;
}

export function isTextComposing(canvas) { return _textInputs.get(canvas)?.composingNow === true; }

// (iPadOS Safari, uncommitted pinyin): a press on drawn content moves focus to the surface, but WebKit
// still owes the native commit. It blurs the surface, focuses the proxy, delivers the text and ends the
// composition, all while the finger is down. That blur is part of this focus transfer, not the window
// losing focus: treated as one, it cancelled the press and the first tap on a button never clicked.
// Until the composition ends (or a short limit passes) surface blur is a transfer; afterwards focus goes
// back to the surface unless the press focused another text editor, and a real loss is reported then.
// The pending text is committed to the editor at the press, as Chromium does on blur; the WebKit commit
// that follows would otherwise reach whatever the press focused (a button) and be lost.
const IME_COMMIT_LIMIT_MS = 1000;
function beginImeCommit(text) {
    clearTimeout(text.imeCommit);
    text.imeCommit = setTimeout(() => endImeCommit(text), IME_COMMIT_LIMIT_MS);
}
// The part of the native composition not yet committed at a press. iPadOS Safari keeps the session open
// after a tap on the same editor, so the next pinyin key updates "n" to "ni" without a compositionstart.
function unsentComposition(text, value) {
    const sent = text.sessionCommitted;
    return sent && value.startsWith(sent) ? value.slice(sent.length) : value;
}
function endImeCommit(text) {
    if (!text.imeCommit) return;
    clearTimeout(text.imeCommit);
    text.imeCommit = null;
    if (!_textInputs.has(text.canvas)) return;
    const focused = document.activeElement;
    if (focused === text.editor && !text.active) {
        text.transfer = true;
        try { text.canvas.focus({ preventScroll: true }); }
        catch { try { text.canvas.focus(); } catch { /* Detached canvas. */ } }
        finally { text.transfer = false; }
    } else if (focused !== text.canvas && focused !== text.editor && !activeSemanticText(_semanticHosts.get(text.canvas)))
        text.canvas.dispatchEvent(new Event("blur"));
}

export function attachTextInput(canvas, committed, composing) {
    if (_textInputs.has(canvas)) throw new Error("Text input already bound");
    let editor = document.createElement("textarea");
    do { editor.id = `mxui-ime-${_nextTextInputId++}`; }
    while (document.getElementById?.(editor.id));
    editor.setAttribute("aria-label", "Drawing text input");
    editor.setAttribute("autocomplete", "off");
    editor.setAttribute("autocorrect", "off");
    editor.setAttribute("spellcheck", "false");
    editor.tabIndex = -1;
    Object.assign(editor.style, { position: "fixed", opacity: "0", pointerEvents: "none",
        width: "1px", height: "1px", padding: "0", border: "0", resize: "none", zIndex: "2147483647" });
    const text = { canvas, editor,
        committed: value => { _lastTextData = value; committed(); },
        composing: value => { _lastTextData = value; composing(); },
        active: false, transfer: false, imeCommit: null, sessionCommitted: "", compositionEnds: 0, compositionText: "",
        composingNow: false, caret: null, ignoreInput: null, ignoreTimer: null };
    text.onCanvasFocus = () => { if (text.active) focusTextInput(text); };
    // WebKit can still dispatch a compatibility mouse press after a cancelled
    // pointerdown. Its default action would take focus back from the editor.
    text.onCanvasMouseDown = ev => {
        if (ev.target === canvas && ev.button === 0 && document.activeElement === text.editor)
            ev.preventDefault();
    };
    text.onEditorBlur = () => {
        text.composingNow = false;
        text.composing("");
        if (!text.transfer && document.activeElement !== canvas &&
            !activeSemanticText(_semanticHosts.get(canvas)))
            canvas.dispatchEvent(new Event("blur"));
    };
    text.onKeyDown = ev => {
        if (ev.defaultPrevented) return;
        if (!ev.isComposing && !text.composingNow && ev.key === "Enter" && text.returnKey > 1 && !ev.shiftKey && !ev.ctrlKey && !ev.altKey && !ev.metaKey) {
            ev.preventDefault(); ev.stopPropagation(); if (!ev.repeat) text.action?.(); return;
        }
        if (!ev.isComposing) { text.ignoreInput = null; clearTimeout(text.ignoreTimer); }
    };
    text.onCompositionStart = () => {
        text.composingNow = true; text.compositionText = ""; text.sessionCommitted = ""; text.composing("");
    };
    text.onCompositionUpdate = ev => {
        // The editor blur of a press clears composingNow; a session WebKit kept open is composing again.
        text.composingNow = true;
        text.compositionText = ev.data || "";
        text.composing(unsentComposition(text, text.compositionText));
    };
    text.onCompositionEnd = ev => {
        text.compositionEnds++;
        // WebKit is still inside its commit; return focus once it has finished.
        if (text.imeCommit) setTimeout(() => endImeCommit(text), 0);
        text.composingNow = false;
        text.composing("");
        const value = ev.data || editor.value;
        editor.value = "";
        // Text committed at a press is not delivered again. While that press is still settling,
        // a commit that no longer starts with it is WebKit's form of the same text and is dropped too.
        const sent = text.sessionCommitted, rest = unsentComposition(text, value);
        text.sessionCommitted = "";
        if (rest && !(sent && rest === value && text.imeCommit)) text.committed(rest);
        text.ignoreInput = value;
        clearTimeout(text.ignoreTimer);
        text.ignoreTimer = setTimeout(() => { text.ignoreInput = null; text.ignoreTimer = null; }, 0);
    };
    text.onBeforeInput = ev => {
        // Chromium can emit several input events for one insertText containing
        // paragraph breaks. Committing each fragment while clearing the proxy
        // loses those breaks. Consume the complete, cancelable native proposal.
        if (text.composingNow || ev.isComposing || !ev.cancelable || ev.inputType !== "insertText" ||
            !/[\r\n]/.test(ev.data || "")) return;
        ev.preventDefault(); editor.value = "";
        if (text.ignoreInput === ev.data) { text.ignoreInput = null; return; }
        text.committed(ev.data);
    };
    text.onInput = ev => {
        if (text.composingNow || ev.isComposing) return;
        const value = ev.data || editor.value;
        editor.value = "";
        if (text.ignoreInput !== null && value === text.ignoreInput) { text.ignoreInput = null; return; }
        if (value && !ev.inputType?.startsWith("delete")) text.committed(value);
    };
    text.setPassword = password => {
        if (text.password === password) return;
        text.password = password;
        const focused = document.activeElement === editor;
        text.transfer = true;
        try {
            const old = editor;
            editor = document.createElement(password ? "input" : "textarea");
            editor.id = old.id;
            if (password) editor.type = "password";
            // CSSStyleDeclaration has read-only indexed properties in real browsers.
            // Copy authored CSS, not its numeric enumeration (DOM doubles hid this error).
            editor.style.cssText = old.style.cssText;
            editor.setAttribute("aria-label", "Drawing text input");
            editor.setAttribute("autocomplete", "off"); editor.setAttribute("autocorrect", "off"); editor.setAttribute("spellcheck", "false");
            editor.tabIndex = -1;
            for (const [name, handler] of [["blur", text.onEditorBlur], ["keydown", text.onKeyDown], ["compositionstart", text.onCompositionStart],
                ["compositionupdate", text.onCompositionUpdate], ["compositionend", text.onCompositionEnd], ["beforeinput", text.onBeforeInput], ["input", text.onInput]]) {
                old.removeEventListener(name, handler); editor.addEventListener(name, handler);
            }
            old.value = ""; old.remove(); text.editor = editor; document.body.appendChild(editor);
            if (focused && text.active) focusTextInput(text);
        } finally { text.transfer = false; }
    };
    canvas.addEventListener("focus", text.onCanvasFocus);
    canvas.addEventListener("mousedown", text.onCanvasMouseDown);
    editor.addEventListener("blur", text.onEditorBlur);
    editor.addEventListener("keydown", text.onKeyDown);
    editor.addEventListener("compositionstart", text.onCompositionStart);
    editor.addEventListener("compositionupdate", text.onCompositionUpdate);
    editor.addEventListener("compositionend", text.onCompositionEnd);
    editor.addEventListener("beforeinput", text.onBeforeInput);
    editor.addEventListener("input", text.onInput);
    document.body.appendChild(editor);
    _textInputs.set(canvas, text);
    const handle = _nextTextInputHandle++;
    _textInputHandles.set(handle, text);
    return handle;
}

export function setTextKeyboardOptions(canvas, key, automatic, action) {
    const text = _textInputs.get(canvas); if (!text) return;
    text.returnKey = key; text.action = action;
    text.editor.enterKeyHint = ["enter", "enter", "next", "previous", "done", "go", "search", "send"][key] ?? "enter";
    text.automatic = automatic;
    text.editor.inputMode = automatic ? (text.contentMode ?? "text") : "none";
    text.editor.virtualKeyboardPolicy = automatic ? "auto" : "manual";
}
// Standard TextInputContentType as inputmode; an automatic-keyboard opt-out ("none") still wins.
export function setTextContentType(canvas, mode) {
    const text = _textInputs.get(canvas); if (!text) return;
    text.contentMode = mode;
    if (text.automatic !== false) text.editor.inputMode = mode;
}
// Standard InputMethod.IsInputMethodEnabled: CSS ime-mode (honoured by Firefox; other browsers expose no way to turn the IME off).
export function setTextInputMethodEnabled(canvas, enabled) {
    const text = _textInputs.get(canvas); if (!text) return;
    text.editor.style.imeMode = enabled ? "" : "disabled";
}
// the first caret geometry arrives at paint. Keep the existing path
// for an active caret and never steal focus from a native peer or popup.
export function focusPressedEditor(canvas) {
    const text = _textInputs.get(canvas);
    if (text && !text.active && text.automatic !== false && canvas.tabIndex !== -1 &&
        document.activeElement === canvas) focusTextInput(text);
}

export function setTextCaret(canvas, active, x, y, width, height) {
    const text = _textInputs.get(canvas);
    if (!text) return;
    if (active && (![x, y, width, height].every(Number.isFinite) || width < 0 || height < 0))
        throw new RangeError("Invalid text caret");
    text.active = active;
    text.caret = active ? { x, y, width, height } : null;
    if (active) {
        positionTextCaret(canvas);
        if (document.activeElement === canvas) focusTextInput(text);
    } else if (document.activeElement === text.editor) {
        text.transfer = true;
        try { canvas.focus({ preventScroll: true }); }
        catch { try { canvas.focus(); } catch { /* Detached canvas. */ } }
        finally { text.transfer = false; }
    }
}
export function setTextPassword(canvas, password) { _textInputs.get(canvas)?.setPassword(password); }

export function isSurfaceTextFocusTransfer(canvas) {
    const semantic = _semanticHosts.get(canvas);
    const text = _textInputs.get(canvas);
    return text?.transfer === true || text?.imeCommit != null || semantic?.nativeFocusTransfer === true || activeSemanticText(semantic);
}

export function detachTextInput(handle) {
    const text = _textInputHandles.get(handle);
    if (!text) return;
    _textInputHandles.delete(handle);
    _textInputs.delete(text.canvas);
    clearTimeout(text.ignoreTimer);
    clearTimeout(text.imeCommit); text.imeCommit = null; text.sessionCommitted = "";
    text.canvas.removeEventListener("focus", text.onCanvasFocus);
    text.canvas.removeEventListener("mousedown", text.onCanvasMouseDown);
    text.editor.removeEventListener("blur", text.onEditorBlur);
    text.editor.removeEventListener("keydown", text.onKeyDown);
    text.editor.removeEventListener("compositionstart", text.onCompositionStart);
    text.editor.removeEventListener("compositionupdate", text.onCompositionUpdate);
    text.editor.removeEventListener("compositionend", text.onCompositionEnd);
    text.editor.removeEventListener("beforeinput", text.onBeforeInput);
    text.editor.removeEventListener("input", text.onInput);
    text.editor.remove();
}

const trackedSurfaces = new Map();
let nextSurfaceId = 1;
export function trackSurface(s) {
    s.surfaceId = nextSurfaceId++;
    trackedSurfaces.set(s.surfaceId, s);
    return s.surfaceId;
}

// Only for abandoned hosts. Explicit disposal detaches input via its bindings.
export function retireSurface(id) {
    const s = trackedSurfaces.get(id);
    if (!s) return;
    for (const [handle, listener] of _inputListeners)
        if (listener.el === s.canvas) detachListener(handle);
    for (const [handle, text] of _textInputHandles)
        if (text.canvas === s.canvas) detachTextInput(handle);
    dispose(s);
}

export function dispose(s) {
    trackedSurfaces.delete(s.surfaceId);
    if (s.disposed) return;
    // Block reentrant disposal and new work before invoking managed detach callbacks.
    s.disposed = true;
    const nativeInput = nativeScrollInputs.get(s.canvas);
    nativeInput?.viewports.clear(); nativeInput?.touches.clear(); nativeScrollInputs.delete(s.canvas);
    s.available = s.visible = false;
    let failed = false, firstError;
    const attempt = action => {
        try { action(); }
        catch (error) { if (!failed) { failed = true; firstError = error; } }
    };
    attempt(() => cancelFrame(s));
    attempt(() => { for (const layer of [...s.independentLayers ?? []]) disposeIndependentLayer(layer); });
        attempt(() => { for (const entry of s.semanticNodes?.values() ?? []) releaseSemanticEntry(entry);
        s.semanticNodes?.clear(); s.semanticTextboxes?.clear(); s.semanticPosition = null; clearTimeout(s.announcementTimer); s.announcement?.remove(); s.announcement = null; _semanticHosts.delete(s.canvas);
        s.nativeControls?.clear(); s.nativeControls = null; s.semanticRows = null;
        s.semanticInvoke = s.semanticSetText = s.semanticSetSelection = s.semanticFocus = s.semanticPattern = s.semanticQuery = null; });
    attempt(() => s.changed()); // DOM element and managed proxy are still usable here.
    attempt(() => { s.resize.disconnect(); diagnostics.activeObservers--; });
    attempt(() => { s.mutations.disconnect(); diagnostics.activeObservers--; });
    const unlisten = (target, name, callback, options) => attempt(() => {
        target.removeEventListener(name, callback, options);
        diagnostics.activeEventListeners--;
    });
    unlisten(s.media, "change", s.onDpr);
    unlisten(document, "visibilitychange", s.onVisibility);
    unlisten(window, "resize", s.onResize);
    unlisten(document, "scroll", s.onScroll, true);
unlisten(window, "scroll", s.onScroll);
    if (s.onNativeViewportKey) unlisten(s.canvas, "keydown", s.onNativeViewportKey, true);
    if (s.onNativeViewportPress) unlisten(s.canvas, "pointerdown", s.onNativeViewportPress, true);
    for (const name of ["webglcontextlost", "contextlost"]) unlisten(s.canvas, name, s.onLost);
    for (const name of ["webglcontextrestored", "contextrestored"]) unlisten(s.canvas, name, s.onRestored);
    attempt(() => externalBackingStores.delete(s.canvas));
    attempt(() => { for (const slot of [...s.nativeSlots ?? []]) nativeOverlayDisposeSlot(slot); });
    attempt(() => s.canvas.remove());
    s.changed = s.frame = null;
    s.independentPresentationObservers?.clear();
    if (s.independentPresentationRaf != null) { cancelAnimationFrame(s.independentPresentationRaf); s.independentPresentationRaf = null; }
    diagnostics.activeHosts--;
    if (failed) throw firstError;
}


// Optional decorative layers: pixels published once, transform/opacity sampled by WAAPI.
// WAAPI drives playback; decorative-only layers need no RAF or per-frame interop.
// Input observers may sample metadata without driving animation. Browsers decide GPU promotion.
// Presentation sampling is opt-in for interactive publications. WAAPI remains the
// animation driver; this RAF only records the browser's resolved matrices and image version.
function queueIndependentPresentation(s) {
    if (!s.independentPresentationEnabled || s.independentPresentationRaf != null || s.disposed || !s.available || !s.visible || !s.independentLayers?.size) return;
    s.independentPresentationRaf = requestAnimationFrame(() => {
        s.independentPresentationRaf = null;
        if (s.disposed || !s.available || !s.visible) return;
        const frame = (s.independentPresentationFrame ?? 0) + 1;
        s.independentPresentationFrame = frame;
        // Scroll content is a child of the clipped viewport. Sample each ancestor
        // once in this RAF, independent of layer creation order.
        const matrices = new Map();
        function affine(layer) {
            if (matrices.has(layer)) return matrices.get(layer);
            if (layer.projection.used) throw new Error("Projected parent cannot provide affine input geometry");
            const x = parseFloat(layer.anchor.style.left || "0"), y = parseFloat(layer.anchor.style.top || "0");
            let matrix = new DOMMatrixReadOnly(`matrix(1,0,0,1,${x},${y})`);
            for (const name of ["OffsetX","OffsetY","RotationAngle","ScaleX","ScaleY"]) {
                const transform = getComputedStyle(layer.nodes[name]).transform;
                const value = new DOMMatrixReadOnly(transform === "none" || !transform ? undefined : transform);
                if (!value.is2D) throw new Error("A perspective layer cannot provide affine input geometry");
                matrix = matrix.multiply(value);
            }
            if (layer.parent) matrix = affine(layer.parent).multiply(matrix);
            matrices.set(layer, matrix);
            return matrix;
        }
        let active = false;
        for (const layer of [...s.independentLayers]) {
            if (layer.disposed || !layer.canvas || layer.generation !== s.generation) continue;
            try {
                if (layer.parent && layer.projection.used) throw new Error("Nested projected geometry is not affine");
                if (!layer.container.isConnected || !layer.canvas.isConnected) throw new Error("Native input layer was detached");
                if (layer.projection.used) {
                    // [frame, generation, inner rotation·scale (a, b, c, d), outer offset + anchor (e, f), version,
                    //  angleX, angleY, depth, centerX, centerY]: the computed (animated) rotateX / rotateY give the angles.
                    const read = name => { const t = getComputedStyle(layer.nodes[name]).transform; return new DOMMatrixReadOnly(t === "none" || !t ? undefined : t); };
                    let outer = new DOMMatrixReadOnly(), inner = new DOMMatrixReadOnly();
                    for (const name of ["OffsetX","OffsetY"]) outer = outer.multiply(read(name));
                    for (const name of ["RotationAngle","ScaleX","ScaleY"]) inner = inner.multiply(read(name));
                    const ry = read("RotationAngleY"), rx = read("RotationAngleX"), p = layer.projection;
                    const values = [inner.a, inner.b, inner.c, inner.d, outer.e + parseFloat(layer.anchor.style.left || "0"), outer.f + parseFloat(layer.anchor.style.top || "0"),
                        Math.atan2(rx.m23, rx.m22) * 180 / Math.PI, Math.atan2(-ry.m13, ry.m11) * 180 / Math.PI, p.depth, p["CenterPoint.X"], p["CenterPoint.Y"]];
                    if (!values.every(Number.isFinite)) throw new Error("Non-finite native projected geometry");
                    layer.presentation = [frame, s.generation, ...values.slice(0, 6), layer.contentVersion, ...values.slice(6)];
                    layer.presentationError = null; layer.presentationDirty = false;
                } else {
                    const matrix = affine(layer);
                    const values = [matrix.a,matrix.b,matrix.c,matrix.d,matrix.e,matrix.f];
                    if (!values.every(Number.isFinite)) throw new Error("Non-finite native input geometry");
                    layer.presentation = [frame,s.generation,...values,layer.contentVersion];
                    layer.presentationError = null; layer.presentationDirty = false;
                }
            } catch (error) { layer.presentationError = error; }
            const group = layer.group;
            active ||= !!group && !group.disposed && !group.paused && groupPosition(group) < group.total;
            active ||= [...layer.animations].some(handle => !handle.disposed && handle.native.playState === "running");
        }
        for (const callback of [...s.independentPresentationObservers ?? []])
            try { callback(); } catch (error) { s.independentPresentationCallbackError = error; }
        if (active) queueIndependentPresentation(s);
    });
}
export function observeIndependentPresentation(s, changed) {
    if (s.disposed) throw new Error("Host disposed");
    s.independentPresentationEnabled = true;
    const token = {s,changed,disposed:false};
    (s.independentPresentationObservers ??= new Set()).add(changed);
    queueIndependentPresentation(s); return token;
}
export function disposeIndependentPresentationObserver(token) {
    if (token.disposed) return; token.disposed = true;
    token.s.independentPresentationObservers?.delete(token.changed); token.changed = null;
}
export function getIndependentPresentation(layer) {
    if (layer.disposed || layer.generation !== layer.host.generation) throw new Error("Stale layer");
    layer.host.independentPresentationEnabled = true; if (!layer.presentation || layer.presentationDirty) queueIndependentPresentation(layer.host);
    if (layer.presentationError) throw layer.presentationError;
    return layer.presentation ?? [];
}
export function getIndependentContentVersion(layer) { return layer.contentVersion ?? 0; }
function independentContentChanged(layer) {
    layer.imageVersions ??= new WeakMap();
    let version = layer.imageVersions.get(layer.canvas);
    if (version == null) { version = (layer.lastContentVersion ?? 0) + 1; layer.lastContentVersion = version; layer.imageVersions.set(layer.canvas, version); }
    layer.contentVersion = version; layer.presentationDirty = true;
    queueIndependentPresentation(layer.host);
}
export function canAnimateLayers(s) {
    return !s.disposed && typeof s.canvas.animate === "function";
}
export function createIndependentLayer(s) {
    if (!canAnimateLayers(s) || !s.available || !s.visible || !s.canvas.parentElement)
        throw new Error("Browser independent composition is unavailable");
    const container = document.createElement("div");
    Object.assign(container.style, { position:"absolute", pointerEvents:"none", overflow:"hidden",
        left:s.canvas.style.left, top:s.canvas.style.top, width:s.width+"px", height:s.height+"px" });
    container.setAttribute("aria-hidden", "true");
    const anchor = document.createElement("div");
    Object.assign(anchor.style, { position:"absolute", pointerEvents:"none", transformOrigin:"0 0" });
    container.appendChild(anchor);
    const nodes = {};
    let parent = anchor;
    // Perspective, RotationAngleY and RotationAngleX carry the 3D projection (inner rotateX applies first, as in
    // Rotate3DTransform); they stay transform-free until the layer projects.
    for (const name of ["Opacity","OffsetX","OffsetY","Perspective","RotationAngleY","RotationAngleX","RotationAngle","ScaleX","ScaleY"]) {
        const node = document.createElement("div");
        Object.assign(node.style, { position:"absolute", inset:"0", pointerEvents:"none", transformOrigin:"0 0" });
        nodes[name] = node; parent.appendChild(node); parent = node;
    }
    const layer = { host:s, container, anchor, nodes, leaf:parent, canvas:null, projection:{depth:0,"CenterPoint.X":0,"CenterPoint.Y":0,used:false},
        animations:new Set(), group:null, disposed:false, generation:s.generation, parent:null, localClip:null };
    (s.independentLayers ??= new Set()).add(layer);
    try { s.canvas.parentElement.appendChild(container); if(s.independentTree) s.independentTree.push({layer,parent:null,clip:null}); }
    catch (error) { s.independentLayers.delete(layer); container.remove(); throw error; }
    return layer;
}
export function createIndependentPixels(layer, width, height) {
    if (layer.disposed) throw new Error("Layer disposed");
    const canvas = document.createElement("canvas"); canvas.width=width; canvas.height=height;
    Object.assign(canvas.style, { display:"block", width:"100%", height:"100%", pointerEvents:"none" });
    return canvas;
}
export function publishIndependentPixels(layer, canvas, x, y, width, height) {
    if (layer.disposed || layer.generation !== layer.host.generation) throw new Error("Stale layer");
    if (layer.group) throw new Error("An active group snapshot is immutable");
    layer.leaf.appendChild(canvas);
    layer.canvas?.remove(); layer.canvas=canvas;
    Object.assign(layer.anchor.style, { left:x+"px", top:y+"px", width:width+"px", height:height+"px" });
    refreshIndependentLayer(layer); independentContentChanged(layer);
}
export function replaceIndependentPixels(layer, canvas, densityChange=false) {
    if (layer.disposed || layer.generation !== layer.host.generation) throw new Error("Stale layer");
    if (!layer.canvas || !Number.isInteger(canvas.width) || !Number.isInteger(canvas.height) || canvas.width<=0 || canvas.height<=0 || (!densityChange && (canvas.width !== layer.canvas.width || canvas.height !== layer.canvas.height)))
        throw new Error("Content replacement must preserve capture dimensions");
    // WAAPI targets the transform chain, not the canvas. One DOM replacement keeps
    // every active/paused/held animation and its startTime on those same elements.
    layer.canvas.replaceWith(canvas); layer.canvas = canvas; independentContentChanged(layer);
}
export function getIndependentPixels(layer) {
    if (layer.disposed || layer.generation !== layer.host.generation || !layer.canvas) throw new Error("Stale layer");
    return layer.canvas;
}
export function replaceIndependentPixelsBatch(layers, canvases) {
    if (!Array.isArray(layers) || !Array.isArray(canvases) || layers.length<1 || layers.length>16 || layers.length!==canvases.length)
        throw new Error("Invalid content batch");
    const host=layers[0]?.host, seen=new Set(), images=new Set(), previous=[];
    for(let i=0;i<layers.length;i++) {
        const layer=layers[i], canvas=canvases[i];
        if(!layer || layer.host!==host || layer.disposed || layer.generation!==host.generation || seen.has(layer) || !layer.canvas ||
            !canvas || images.has(canvas) || (canvas.parentNode && canvas!==layer.canvas) || !Number.isInteger(canvas.width) || !Number.isInteger(canvas.height) || canvas.width<1 || canvas.height<1 ||
            canvas.width>16384 || canvas.height>16384) throw new Error("Invalid or stale content participant");
        seen.add(layer); images.add(canvas); previous.push(layer.canvas);
    }
    let touched=0;
    try {
        for(let i=0;i<layers.length;i++) { touched=i+1; layers[i].canvas.replaceWith(canvases[i]); layers[i].canvas=canvases[i]; }
    } catch(error) {
        let rollbackError;
        for(let i=touched-1;i>=0;i--) {
            try {
                if(canvases[i].parentNode) canvases[i].replaceWith(previous[i]);
                layers[i].canvas=previous[i];
            } catch(failure) { rollbackError ??= failure; }
        }
        if(rollbackError) {
            for(const layer of layers) try { disposeIndependentLayer(layer); } catch { }
            throw new AggregateError([error,rollbackError],"Content rollback failed; layers retired");
        }
        throw error;
    }
    for (const layer of layers) independentContentChanged(layer);
    // One synchronous DOM task; transform targets and all WAAPI time origins survive.
}
export function refreshIndependentLayer(layer) {
    const s=layer.host;
    Object.assign(layer.container.style, layer.parent ? {left:"0px",top:"0px",width:layer.parent.anchor.style.width,height:layer.parent.anchor.style.height,overflow:"visible"}
        : { left:s.canvas.style.left, top:s.canvas.style.top, width:s.width+"px", height:s.height+"px",overflow:"hidden" });
    const r=layer.localClip;
    // clip-path applies before this leaf's transform and also clips descendants. CSS
    // compositing isolates the opacity node as one group, rather than multiplying leaves.
    layer.leaf.style.clipPath=r ? `inset(${r[1]}px calc(100% - ${r[0]+r[2]}px) calc(100% - ${r[1]+r[3]}px) ${r[0]}px)` : "none";
}
export function setIndependentTree(s,layers,parents,clips) {
    if(s.disposed || !s.available || !s.visible || !Array.isArray(layers) || layers.length!==s.independentLayers?.size || layers.length>16 || parents.length!==layers.length || clips.length!==layers.length*5)
        throw new Error("A complete live native tree is required");
    const seen=new Set(),next=[];
    for(let i=0;i<layers.length;i++) {
        const layer=layers[i],p=parents[i],r=clips.slice(i*5,(i+1)*5);
        if(!s.independentLayers.has(layer) || layer.host!==s || layer.disposed || layer.generation!==s.generation || seen.has(layer) || !Number.isInteger(p) || p < -1 || p>=i ||
            r.some(v=>!Number.isFinite(v)) || (r[0]!==0 && r[0]!==1) || r[3]<0 || r[4]<0)
            throw new Error("Invalid native tree node, parent or clip");
        seen.add(layer); next.push({layer,parent:p<0?null:layers[p],clip:r[0]===1?r.slice(1):null});
    }
    const previous=s.independentTree ?? [...s.independentLayers].map(layer=>({layer,parent:layer.parent,clip:layer.localClip}));
    const apply=nodes=>{
        for(const {layer,parent,clip} of nodes) {
            (parent?.leaf ?? s.canvas.parentElement).appendChild(layer.container);
            layer.parent=parent; layer.localClip=clip; refreshIndependentLayer(layer);
        }
    };
    try { apply(next); s.independentTree=next; }
    catch(error) {
        try { apply(previous); }
        catch(rollback) { for(const layer of [...s.independentLayers]) try { disposeIndependentLayer(layer); } catch {} throw new AggregateError([error,rollback],"Native tree rollback failed; layers retired"); }
        throw error;
    }
}
function independentStyle(name, value) {
    switch(name) {
        case "Opacity": return {opacity:String(value)};
        case "OffsetX": return {transform:`translateX(${value}px)`};
        case "OffsetY": return {transform:`translateY(${value}px)`};
        case "RotationAngle": return {transform:`rotate(${value}rad)`};
        case "ScaleX": return {transform:`scaleX(${value})`};
        case "ScaleY": return {transform:`scaleY(${value})`};
        case "RotationAngleX": return {transform:`rotateX(${value}deg)`};
        case "RotationAngleY": return {transform:`rotateY(${value}deg)`};
        default: throw new Error("Unsupported independent property");
    }
}
// Fixed projection parameters: written as styles, never animated (perspective about the center, rotation origins).
const fixedProjection=new Set(["PerspectiveDepth","CenterPoint.X","CenterPoint.Y"]);
function setProjectionParameter(layer, name, value) {
    const p=layer.projection; p[name==="PerspectiveDepth"?"depth":name]=value;
    if (!p.used && (value===0 || !Number.isFinite(value))) return; // A 2D layer keeps no 3D context.
    p.used=true;
    const cx=p["CenterPoint.X"], cy=p["CenterPoint.Y"], nodes=layer.nodes;
    // translate(c) perspective(d) translate(-c), preserved through the rotateY / rotateX children.
    Object.assign(nodes.Perspective.style, { transformStyle:"preserve-3d",
        transform: p.depth>0 ? `translate(${cx}px,${cy}px) perspective(${p.depth}px) translate(${-cx}px,${-cy}px)` : "none" });
    Object.assign(nodes.RotationAngleY.style, { transformStyle:"preserve-3d", transformOrigin:`${cx}px ${cy}px` });
    nodes.RotationAngleX.style.transformOrigin=`${cx}px ${cy}px`;
}
export function setIndependentValue(layer, name, value) {
    if (layer.disposed) throw new Error("Layer disposed");
    if (layer.group) disposeIndependentAnimationGroup(layer.group, true);
    if (fixedProjection.has(name)) { setProjectionParameter(layer,name,value); queueIndependentPresentation(layer.host); return; }
    if (name==="RotationAngleX" || name==="RotationAngleY") layer.projection.used=true;
    Object.assign(layer.nodes[name].style, independentStyle(name,value)); queueIndependentPresentation(layer.host);
}
function independentFrames(name, from, to, frames) {
    return frames ? frames.map(([offset,value]) => ({...independentStyle(name,value),offset}))
        : [independentStyle(name,from),independentStyle(name,to)];
}
export function startIndependentAnimation(layer, name, from, to, duration, delay, count, reverse, easing, finished, position=0, frames=null) {
    if (layer.disposed) throw new Error("Layer disposed");
    if (layer.group) disposeIndependentAnimationGroup(layer.group, true);
    const node=layer.nodes[name];
    const native=node.animate(independentFrames(name,from,to,frames ? JSON.parse(frames) : null),
        {duration,delay,iterations:count*(reverse?2:1),direction:reverse?"alternate":"normal",easing,fill:"both"});
    if (position) native.currentTime=position;
    const handle={layer,native,finished,disposed:false}; layer.animations.add(handle);
    native.onfinish=()=>{ if(!handle.disposed&&!layer.disposed) { const callback=handle.finished; handle.finished=null; callback?.(); } };
    queueIndependentPresentation(layer.host); return handle;
}
export function pauseIndependentAnimation(handle) { if(!handle.disposed) { handle.native.pause(); queueIndependentPresentation(handle.layer.host); } }
export function resumeIndependentAnimation(handle) { if(!handle.disposed) { handle.native.play(); queueIndependentPresentation(handle.layer.host); } }
export function disposeIndependentAnimation(handle) {
    if(handle.disposed) return; handle.disposed=true; handle.finished=null;
    let failure,failed=false;
    const attempt=action=>{ try { action(); } catch(error) { if(!failed) failure=error; failed=true; } };
    attempt(()=>{ handle.native.onfinish=null; handle.native.oncancel=null; });
    attempt(()=>handle.native.cancel());
    attempt(()=>{ handle.native.effect=null; });
    handle.layer.animations.delete(handle);
    if(failed) throw failure;
}
function groupTimelineTime(group) {
    if (group.layer.disposed || group.layer.host.disposed || group.layer.generation!==group.layer.host.generation)
        throw new Error("Stale layer");
    const now=group.timeline.currentTime;
    if (!Number.isFinite(now)) throw new Error("An active document timeline is required");
    return now;
}
function groupPosition(group) {
    return group.paused ? group.position : Math.min(group.total, Math.max(0, groupTimelineTime(group)-group.origin));
}
function notifyIndependentGroup(group) {
    if (group.disposed || group.layer.disposed || group.layer.host.disposed ||
        group.layer.generation!==group.layer.host.generation || group.paused || group.notified || groupPosition(group)<group.total) return;
    group.notified=true;
    const callback=group.finished; group.finished=null;
    callback?.(); // Notification only: fill/baseline is already handled by native WAAPI.
}
function retireFailedIndependentLayer(layer) {
    try { disposeIndependentLayer(layer); } catch { /* Preserve the original operation failure. */ }
}
export function startIndependentAnimationGroup(layer, payload, paused, finished, position=0) {
    if (layer.disposed || layer.generation!==layer.host.generation) throw new Error("Stale layer");
    if (layer.group || layer.animations.size) throw new Error("A group requires an idle layer");
    const rows=JSON.parse(payload), names=new Set();
    if (!Array.isArray(rows) || rows.length<1 || rows.length>11) throw new Error("Invalid bounded group");
    for (const row of rows) {
        const known=row && (fixedProjection.has(row.name) ? row.from===row.to : Object.hasOwn(layer.nodes,row.name) && row.name!=="Perspective");
        if (!known || names.has(row.name) ||
            ![row.from,row.to,row.baseline,row.duration,row.delay].every(Number.isFinite) ||
            row.duration<=0 || row.delay<0 || !Number.isInteger(row.count) || row.count<1 ||
            typeof row.reverse!=="boolean" || typeof row.hold!=="boolean" ||
            !["linear","cubic-bezier(.55,.085,.68,.53)","cubic-bezier(.25,.46,.45,.94)","cubic-bezier(.455,.03,.515,.955)"].includes(row.easing))
            throw new Error("Invalid group member");
        names.add(row.name);
    }
    const timeline=(layer.container.ownerDocument ?? document).timeline;
    const group={layer,timeline,members:[],fixed:[],origin:null,position,total:0,paused:true,disposed:false,notified:false,finished};
    groupTimelineTime(group); // Fail before changing the old model if the timeline is inactive.
    const previous=rows.map(row=>fixedProjection.has(row.name)
        ? {fixed:row.name,value:layer.projection[row.name==="PerspectiveDepth"?"depth":row.name],used:layer.projection.used}
        : {node:layer.nodes[row.name],key:row.name==="Opacity"?"opacity":"transform",
            value:layer.nodes[row.name].style[row.name==="Opacity"?"opacity":"transform"] ?? ""});
    try {
        // Construct idle, detached clocks first. No animate()/play() asynchronous pending tasks.
        for (const row of rows) {
            group.total=Math.max(group.total,row.delay+row.duration*row.count*(row.reverse?2:1));
            if (fixedProjection.has(row.name)) { group.fixed.push(row); continue; } // Constant: a style, not a clock.
            const node=layer.nodes[row.name];
            const effect=new KeyframeEffect(node,independentFrames(row.name,row.from,row.to,row.frames),
                {duration:row.duration,delay:row.delay,iterations:row.count*(row.reverse?2:1),
                    direction:row.reverse?"alternate":"normal",easing:row.easing,fill:row.hold?"both":"backwards"});
            const native=new Animation(effect,timeline);
            group.members.push({native,row});
        }
        if (!Number.isFinite(group.total) || !group.members.length) throw new Error("Invalid group duration");
        // The underlying style is the explicit baseline. Backwards fill covers the delay but
        // disappears natively at the end; no managed/JS finish callback restores short members.
        for (const row of group.fixed) setProjectionParameter(layer,row.name,row.from);
        if (group.members.some(({row})=>row.name==="RotationAngleX" || row.name==="RotationAngleY")) layer.projection.used=true;
        for (const {row} of group.members) Object.assign(layer.nodes[row.name].style,independentStyle(row.name,row.baseline));
        for (const {native} of group.members) native.currentTime=position;
        const longest=group.members.reduce((a,b)=>b.row.delay+b.row.duration*b.row.count*(b.row.reverse?2:1) >
            a.row.delay+a.row.duration*a.row.count*(a.row.reverse?2:1) ? b : a);
        longest.native.onfinish=()=>notifyIndependentGroup(group);
        layer.group=group;
        if (!paused) startGroupClock(group);
        queueIndependentPresentation(layer.host); return group;
    } catch (error) {
        try {
            // Initial rollback keeps prior hidden opacity, not the new cancellation baseline.
            for (const old of previous)
                if (old.fixed) { setProjectionParameter(layer,old.fixed,old.value); layer.projection.used=old.used; }
                else old.node.style[old.key]=old.value;
            disposeIndependentAnimationGroup(group,false);
        } catch { retireFailedIndependentLayer(layer); }
        throw error;
    }
}
export function pauseIndependentAnimationGroup(group) {
    if (group.disposed || group.paused) return;
    try {
        const position=groupPosition(group); // One shared phase, including completed members.
        for (const {native} of group.members) { native.startTime=null; native.currentTime=position; }
        group.position=position; group.paused=true; queueIndependentPresentation(group.layer.host);
    } catch (error) { retireFailedIndependentLayer(group.layer); throw error; }
}
// Initial installation can roll back to its captured styles. Only a failure
// while resuming an already published clock must retire the live layer.
function startGroupClock(group) {
    const origin=groupTimelineTime(group)-group.position;
    // Setting startTime synchronously resolves the common origin and clears the hold time.
    // A completed member keeps its native fill/no-fill; do not clamp it to its own duration.
    for (const {native} of group.members) native.startTime=origin;
    group.origin=origin; group.paused=false; queueIndependentPresentation(group.layer.host);
    notifyIndependentGroup(group);
}
export function resumeIndependentAnimationGroup(group) {
    if (group.disposed || !group.paused) return;
    try { startGroupClock(group); }
    catch (error) { retireFailedIndependentLayer(group.layer); throw error; }
}
export function disposeIndependentAnimationGroup(group, restore) {
    if (group.disposed) return;
    group.disposed=true; group.finished=null;
    if (group.layer.group===group) group.layer.group=null;
    let failure,failed=false;
    const attempt=action=>{ try { action(); } catch(error) { if(!failed) failure=error; failed=true; } };
    if (restore && !group.layer.disposed)
    {
        for (const {row} of group.members) attempt(()=>Object.assign(group.layer.nodes[row.name].style,independentStyle(row.name,row.baseline)));
        for (const row of group.fixed ?? []) attempt(()=>setProjectionParameter(group.layer,row.name,row.baseline));
    }
    for (const {native} of group.members) {
        attempt(()=>{ native.onfinish=null; native.oncancel=null; });
        attempt(()=>native.cancel());
        attempt(()=>{ native.effect=null; });
    }
    group.members=[];
    if (failed) { retireFailedIndependentLayer(group.layer); throw failure; }
}
export function disposeIndependentLayer(layer) {
    if(layer.disposed) return; layer.disposed=true;
    let failure,failed=false;
    const attempt=action=>{ try { action(); } catch(error) { if(!failed) failure=error; failed=true; } };
    for(const child of [...layer.host.independentLayers ?? []]) if(child.parent===layer) attempt(()=>disposeIndependentLayer(child));
    if(layer.group) attempt(()=>disposeIndependentAnimationGroup(layer.group,false));
    for(const animation of [...layer.animations]) attempt(()=>disposeIndependentAnimation(animation));
    layer.canvas=null; layer.host.independentLayers?.delete(layer); attempt(()=>layer.container.remove());
    if(layer.host.independentTree) layer.host.independentTree=layer.host.independentTree.filter(node=>!node.layer.disposed);
    if(failed) throw failure;
}
export function softKeyboardCapabilities() {
    return globalThis.isSecureContext && globalThis.navigator?.virtualKeyboard ? 7 : 0;
}
export function setSoftKeyboardVisible(canvas, visible) {
    if (!softKeyboardCapabilities()) return 0;
    const text = _textInputs.get(canvas);
    if (!text?.active || (document.activeElement !== text.editor && !activeSemanticText(_semanticHosts.get(canvas)))) return 1;
    const editor = document.activeElement;
    if (visible && (editor.readOnly || editor.disabled || editor.inputMode === 'none' || editor.isContentEditable && editor.virtualKeyboardPolicy !== 'manual')) return 2;
    if (visible && !navigator.userActivation?.hasBeenActive) return 2;
    try { if (visible) navigator.virtualKeyboard.show(); else navigator.virtualKeyboard.hide(); return 3; }
    catch { return 2; }
}

// Native overlay (DrawingNativeViewHost): DOM elements layered above the surface.
// Each slot is an absolutely positioned clip div inserted next to the surface element in the same
// parent, holding an inner div at the full bounds that holds the mounted element. Hosted Mxui native
// views keep their own absolute frame inside the inner div. Mounted elements are detached, never
// destroyed, when a slot is unmounted or disposed.
export function nativeOverlayCreateSlot(s) {
    if (s.disposed) throw new Error("Surface disposed");
    const clip = document.createElement("div");
    clip.setAttribute("data-mxui-native-slot", "");
    Object.assign(clip.style, { position: "absolute", overflow: "hidden", display: "none", left: "0px", top: "0px", width: "0px", height: "0px" });
    const inner = document.createElement("div");
    Object.assign(inner.style, { position: "absolute", left: "0px", top: "0px" });
    clip.appendChild(inner);
    const slot = { surface: s, clip, inner, element: null, fill: false, order: 0, disposed: false };
    (s.nativeSlots ??= new Set()).add(slot);
    return slot;
}
export function nativeOverlayMount(slot, element, fill) {
    if (slot.disposed || !(element instanceof HTMLElement)) return false;
    if (element.parentElement && element.parentElement !== slot.inner) return false;
    nativeOverlayUnmount(slot);
    slot.element = element; slot.fill = !!fill;
    if (slot.fill) { element.style.position = "absolute"; element.style.left = "0px"; element.style.top = "0px"; }
    slot.inner.appendChild(element);
    return true;
}
export function nativeOverlayUnmount(slot) {
    slot.clip.style.display = "none";
    const element = slot.element;
    slot.element = null;
    if (element && element.parentElement === slot.inner) slot.inner.removeChild(element);
}
export function nativeOverlayUpdate(slot, bx, by, bw, bh, cx, cy, cw, ch, visible) {
    if (slot.disposed) return;
    const surface = slot.surface.canvas, parent = surface.parentElement;
    if (!parent) { slot.clip.style.display = "none"; return; }
    // Same parent as the surface: offsetLeft/Top share one offset parent. Stacking uses z-index.
    if (slot.clip.parentElement !== parent) parent.insertBefore(slot.clip, surface.nextSibling);
    const z = Number.parseInt(getComputedStyle(surface).zIndex, 10);
    const style = slot.clip.style, inner = slot.inner.style;
    style.left = `${surface.offsetLeft + cx}px`; style.top = `${surface.offsetTop + cy}px`;
    style.width = `${Math.max(0, cw)}px`; style.height = `${Math.max(0, ch)}px`;
    style.zIndex = String((Number.isFinite(z) ? z : 0) + 1 + slot.order);
    inner.left = `${bx - cx}px`; inner.top = `${by - cy}px`;
    inner.width = `${Math.max(0, bw)}px`; inner.height = `${Math.max(0, bh)}px`;
    if (slot.fill && slot.element) { slot.element.style.width = inner.width; slot.element.style.height = inner.height; }
    style.display = visible ? "block" : "none";
}
export function nativeOverlaySetOrder(slot, order) { if (!slot.disposed) slot.order = Math.max(0, order | 0); }
export function nativeOverlayDisposeSlot(slot) {
    if (slot.disposed) return;
    nativeOverlayUnmount(slot);
    slot.disposed = true;
    slot.surface.nativeSlots?.delete(slot);
    slot.clip.remove();
}
