// mxui-dom.js — WASM DOM 互操作桥接层
// 通过 JSImport 从 C# 调用这些函数
//
// 类型契约（供 C# 端 [JSImport] 声明参考）：
//   - 所有 el 形参声明为 JSObject（DOM 元素代理）
//   - createElement / getBody 返回 DOM 元素 -> JSObject
//   - getDevicePixelRatio 返回 number -> double
//   - 其余 getter 返回 string；getProperty 已强制为 string

// ---- 句柄表：用于可靠地添加/移除事件监听器 ----
// 问题：C# 经 JSImport 传入的 callback 是封送代理函数，多次调用可能拿到不同引用，
//       导致 removeEventListener 无法真正移除监听器。
// 方案：推荐改用 on() 返回句柄 + off(handle) 移除；原 addEventListener/removeEventListener 保留兼容。
const _listeners = new Map(); // handle -> { el, type, handler }
let _nextHandle = 1;
let _nextFieldId = 1;

export function createElement(tag) {
    const element = document.createElement(tag);
    if (/^(input|textarea|select)$/i.test(tag)) {
        do { element.id = `mxui-field-${_nextFieldId++}`; }
        while (document.getElementById?.(element.id));
    }
    return element;
}

// CanvasText must be resolved again inside the area: inherited color is already
// computed in the parent's scheme. Inline application brushes still take priority.
const scopedDocuments = new WeakSet();
const nativeScopes = new WeakMap();
export function setNativeThemeScope(element, scheme) {
    if (!scheme) {
        if (!nativeScopes.has(element)) return;
        element.style.colorScheme = nativeScopes.get(element);
        element.classList.remove("mxui-theme-scope");
        nativeScopes.delete(element);
        return;
    }
    const doc = element.ownerDocument;
    if (!scopedDocuments.has(doc)) {
        const style = doc.createElement("style");
        style.textContent = ":where(.mxui-theme-scope:not(input, textarea, button, select)) { color: CanvasText; }";
        doc.head.appendChild(style);
        scopedDocuments.add(doc);
    }
    if (!nativeScopes.has(element)) {
        nativeScopes.set(element, element.style.colorScheme);
        element.classList.add("mxui-theme-scope");
    }
    if (element.style.colorScheme !== scheme) element.style.colorScheme = scheme;
}

export function notifyApplicationReady() {
    document.dispatchEvent(new Event('mxui:application-ready'));
}

export function setStyle(el, prop, val) {
    if (!el) return;
    el.style[prop] = val;
}

export function getStyle(el, prop) {
    if (!el) return "";
    return el.style[prop] || "";
}

// Native DOM appearance is independent of Canvas2D/WebGL/CanvasKit. Default
// supports both schemes so the browser handles live OS changes and forced colors.
const _applicationColorSchemes = new Map();
let _nextColorSchemeLease = 1;
function validateColorScheme(scheme) {
    if (scheme !== "light dark" && scheme !== "light" && scheme !== "dark")
        throw new TypeError("Unsupported application color scheme.");
}
export function beginApplicationColorScheme(scheme) {
    validateColorScheme(scheme);
    const root = document.documentElement;
    const lease = {root, value: root.style.getPropertyValue("color-scheme"),
        priority: root.style.getPropertyPriority("color-scheme"), applied: scheme};
    root.style.setProperty("color-scheme", scheme);
    const handle = _nextColorSchemeLease++;
    _applicationColorSchemes.set(handle, lease);
    return handle;
}
export function setApplicationColorScheme(handle, scheme) {
    const lease = _applicationColorSchemes.get(handle);
    if (!lease) return;
    validateColorScheme(scheme);
    lease.root.style.setProperty("color-scheme", scheme);
    lease.applied = scheme;
}
export function endApplicationColorScheme(handle) {
    const lease = _applicationColorSchemes.get(handle);
    if (!lease) return;
    _applicationColorSchemes.delete(handle);
    const style = lease.root.style;
    // Preserve subsequent external ownership of the root declaration.
    if (style.getPropertyValue("color-scheme") !== lease.applied || style.getPropertyPriority("color-scheme") !== "") return;
    if (lease.value) style.setProperty("color-scheme", lease.value, lease.priority);
    else style.removeProperty("color-scheme");
}

export function setText(el, text) {
    if (!el) return;
    el.textContent = text;
}

export function getText(el) {
    if (!el) return "";
    return el.textContent || "";
}

export function appendChild(parent, child) {
    if (!parent || !child) return;
    parent.appendChild(child);
}

/**
 * 把 child 插到 reference 之前。
 *
 * reference 为 null 时等价于 appendChild —— 这是 DOM 的原生语义，
 * 也是 Core "index < 0 = 追加到末尾" 那条约定的天然落地方式：
 * 调用方查不到"第 index+1 个兄弟"时传 null 即可。
 *
 * 用 insertBefore 而不是"先 append 再挪"：DOM 节点是有序的，
 * 而顺序同时决定 z-index 语境下的绘制层次（同为 position:absolute 时后者在上）。
 * 详见 C# 侧 LayoutCommands.Insert 的契约说明。
 */
export function insertBefore(parent, child, reference) {
    if (!parent || !child) return;
    parent.insertBefore(child, reference || null);
}

export function removeChild(parent, child) {
    if (!parent || !child) return;
    // 只摘自己的直属子节点：ClearChildren 那种整棵清空的语义不能混进来。
    if (child.parentNode === parent) parent.removeChild(child);
}

export function clearChildren(el) {
    if (!el) return;
    // replaceChildren() 比 innerHTML="" 更规范，避免解析开销与残留脚本风险
    el.replaceChildren();
}

export function setAttribute(el, name, val) {
    if (!el) return;
    el.setAttribute(name, val);
}

export function getAttribute(el, name) {
    if (!el) return "";
    return el.getAttribute(name) || "";
}

/**
 * 属性是否存在（对应 DOM 的 el.hasAttribute）。
 *
 * 为什么必须与 getAttribute 分开：本文件对 getter 的统一约定是"永远返回字符串"
 * （缺失时给空串），那条约定让 C# 侧<b>无法</b>用 `== null` 区分
 * "属性不存在"与"属性值为空串" —— 而这两件事在 DOM 里是两回事：
 * 布尔属性（disabled / hidden / checked …）的"存在即为真"，
 * `disabled=""` 是禁用，属性整个不存在才是启用。
 *
 * 判"属性在不在"一律用本函数；getAttribute 只用来取值。
 */
export function hasAttribute(el, name) {
    if (!el) return false;
    return el.hasAttribute(name);
}

export function removeAttribute(el, name) {
    if (!el) return;
    el.removeAttribute(name);
}

export function getBody() {
    return document.body;
}

export function getDocumentTitle() {
    return document.title;
}

export function setDocumentTitle(title) {
    document.title = title;
}

export function getDevicePixelRatio() {
    return window.devicePixelRatio;
}

// ---- 屏幕信息（window.screen）----
// WASM 只报得出"本进程所在的这一块屏" —— 浏览器不给多屏信息
// （window.getScreenDetails 是实验性 API 且要权限，不能当基线）。
// screen.width/height 是 **CSS px** = Core 的逻辑像素，所以**不需要**换算，
// 与 iOS / macOS 同族（物理像素 = CSS px × devicePixelRatio）。
// avail* 是"整块屏减掉 OS 常驻 UI（任务栏 / Dock）"，正好是 WorkArea 的语义。
export function getScreenMetrics() {
    if (typeof window === "undefined" || !window.screen) return [0, 0, 0, 0];
    const s = window.screen;
    return [s.width || 0, s.height || 0, s.availWidth || 0, s.availHeight || 0];
}

// ---- 屏幕变化：只能观测"密度 / 分辨率变了" ----
// 浏览器没有"屏幕集合变了"的事件。matchMedia 的 resolution 查询能捕捉
// devicePixelRatio 变化（把窗口拖到另一块屏 / 改系统缩放 / 改浏览器缩放）——
// dpr 一变，查询就从"匹配"翻成"不匹配"，于是触发 change。
// 每次触发后必须用**新的 dpr 重新武装**，否则只能收到第一次。
// 屏幕**数量**变化观测不到 —— 而 WASM 本来就只报一块屏，所以这不是功能缺口。
let _screenWatchHandler = null;
let _screenWatchMql = null;

export function watchScreenChanges(callback) {
    if (typeof window === "undefined" || typeof window.matchMedia !== "function") return;
    stopScreenChanges();
    const arm = () => {
        const dpr = window.devicePixelRatio || 1;
        const mql = window.matchMedia(`(resolution: ${dpr}dppx)`);
        const handler = () => {
            mql.removeEventListener("change", handler);
            callback();
            arm();
        };
        mql.addEventListener("change", handler);
        _screenWatchMql = mql;
        _screenWatchHandler = handler;
    };
    arm();
}

export function stopScreenChanges() {
    if (_screenWatchMql && _screenWatchHandler) {
        _screenWatchMql.removeEventListener("change", _screenWatchHandler);
    }
    _screenWatchMql = null;
    _screenWatchHandler = null;
}

// ---- 系统主题（prefers-color-scheme）----
// 读：一条固定的媒体查询，"匹配"即深色。
// 返回 "dark" / "light"；matchMedia 不存在（很老的运行时）时返回 "" = **读不出**，
// 由 C# 侧映射成 null。"" 不表示浅色 —— 这条 getter 的返回值区分"没设置"与"读不出来"，
// 与 mxui.js 顶部"getter 缺失给空串"的类型契约一致。
export function getSystemTheme() {
    if (typeof window === "undefined" || typeof window.matchMedia !== "function") return "";
    return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
}

// 通知：与屏幕变化的**关键差异** —— resolution 查询在 dpr 变化后值就过期了，
// 每次触发都必须用新的 dpr 重新武装（见上面 watchScreenChanges 的 arm()）；
// 而 prefers-color-scheme 的查询是**长期有效**的，同一实例可以一直持有，
// 所以这里只挂一次，不需要重新武装，也就没有 arm 那一层。
// 回调不传值：变化后的主题由 C# 侧回头调 getSystemTheme() 现读 —— 唯一的事实来源，
// 也免得"JS 报的值"与"读出来的值"两个来源打架。
let _themeWatchMql = null;
let _themeWatchHandler = null;

export function watchThemeChanges(callback) {
    if (typeof window === "undefined" || typeof window.matchMedia !== "function") return;
    stopThemeChanges();
    const mql = window.matchMedia("(prefers-color-scheme: dark)");
    const handler = () => callback();
    mql.addEventListener("change", handler);
    _themeWatchMql = mql;
    _themeWatchHandler = handler;
}

export function stopThemeChanges() {
    if (_themeWatchMql && _themeWatchHandler) {
        _themeWatchMql.removeEventListener("change", _themeWatchHandler);
    }
    _themeWatchMql = null;
    _themeWatchHandler = null;
}

// ---- 视口尺寸：WASM 的"窗口客户区"就是浏览器视口 ----
// 取自 documentElement 而不是 body：body 是 mxui 的内容宿主，它的尺寸是布局的**输出**，
// 拿它当输入会形成自反馈（内容变大 → 客户区变大 → 内容再变大）。
// documentElement.clientWidth/Height 只由视口决定，且已扣除滚动条。
export function getViewportWidth() {
    return document.documentElement.clientWidth;
}

export function getViewportHeight() {
    return document.documentElement.clientHeight;
}

export function requestFullscreen(el) {
    if (!el || !el.requestFullscreen) return;
    // 返回 Promise：捕获 reject，避免权限拒绝/缺用户手势等失败被静默吞掉
    const p = el.requestFullscreen();
    if (p && typeof p.catch === "function") {
        p.catch(e => console.error("requestFullscreen:", e));
    }
}

export function exitFullscreen() {
    if (!document.fullscreenElement || !document.exitFullscreen) return;
    const p = document.exitFullscreen();
    if (p && typeof p.catch === "function") {
        p.catch(e => console.error("exitFullscreen:", e));
    }
}

export function setDisplay(el, val) {
    if (!el) return;
    el.style.display = val;
}

export function getDisplay(el) {
    if (!el) return "";
    return el.style.display || "";
}

export function focusElement(el) {
    if (!el) return;
    el.focus();
}

// 保留原签名以兼容现有 C# 绑定：仅当 add/remove 传入同一 callback 代理引用时可正常工作。
// 如需可靠移除，请改用下方的 on() / off() 句柄式 API。
export function addEventListener(el, type, callback) {
    if (!el) return;
    el.addEventListener(type, callback);
}

export function removeEventListener(el, type, callback) {
    if (!el) return;
    el.removeEventListener(type, callback);
}

// ---- 句柄式事件 API（推荐）----
// on() 返回数字句柄；off(handle) 按句柄精确移除，不依赖代理引用一致性。
// C# 端可新增绑定：[JSImport("on","mxui")] static partial int On(JSObject el, string type, Func<int> cb);
//                 [JSImport("off","mxui")] static partial void Off(int handle);
export function on(el, type, callback) {
    if (!el) return 0;
    const handler = callback;
    el.addEventListener(type, handler);
    const handle = _nextHandle++;
    _listeners.set(handle, { el, type, handler });
    return handle;
}

// ---- 指针事件订阅（句柄式）----
// 与 on() 同模式，但回调会收到一个 JSON 字符串，包含指针事件的关键字段。
// 拆成 JSON 字符串而不是多参数是因为 JSImport 的 Action 回调参数数量有限制，
// 且事件字段会随平台/设备增减 —— JSON 让字段集合可扩展，不破坏 C# 签名。
// 最近一次指针事件的数据（JSON 字符串）。JS 单线程保证回调内同步读取是安全的。
let _lastPointerData = "";

export function onPointerEvent(el, type, callback) {
    if (!el) return 0;
    const handler = (ev) => {
        const data = {
            x: ev.offsetX, y: ev.offsetY,
            button: ev.button, buttons: ev.buttons,
            ctrlKey: ev.ctrlKey, shiftKey: ev.shiftKey, altKey: ev.altKey, metaKey: ev.metaKey,
            movementX: ev.movementX, movementY: ev.movementY,
            deltaX: ev.deltaX * (ev.deltaMode === 1 ? 40 : ev.deltaMode === 2 ? el.clientWidth : 1),
            deltaY: ev.deltaY * (ev.deltaMode === 1 ? 40 : ev.deltaMode === 2 ? el.clientHeight : 1),
            isPreciseWheel: type === "wheel" && (ev.deltaMode === 0 || ev.deltaMode === 2),
            pointerType: ev.pointerType ?? "mouse", pointerId: ev.pointerId ?? 0,
            pressure: ev.pressure, tiltX: ev.tiltX, tiltY: ev.tiltY,
            twist: ev.twist, width: ev.width, height: ev.height,
        };
        _lastPointerData = JSON.stringify(data);
        callback();
    };
    el.addEventListener(type, handler);
    const handle = _nextHandle++;
    _listeners.set(handle, { el, type, handler });
    return handle;
}

// C# 回调里调用：取最近一次指针事件的 JSON 数据。
export function getLastPointerData() { return _lastPointerData; }

// ---- 全局鼠标监听（PointerMonitorProvider 的 Wasm 落地）----
// 与 onPointerEvent 不同：这是 document 级的全局监听，不绑定到任何元素。
// 浏览器没有"读当前鼠标位置/按键"的同步 API —— MouseEvent 只在事件回调里存在，
// 出了回调即被回收。所以只能挂 document 级监听持续缓存最新值，
// C# 侧的 Poll() 回头读这份缓存。
//
// 监听三类事件：mousemove（位置，rAF 节流）+ pointerdown/pointerup（按钮态，同步）。
// 只挂 mousemove 会漏掉"点击但未移动"——按钮态停在旧值，读数不更新。
//
// 起停由 PointerMonitorProvider.StartWatching / StopWatching 驱动 ——
// 不是"页面一加载就常开"：没人订阅全局指针状态时不占监听资源。
//
// 事件字段取舍遵循 PointerState 契约：clientX/Y 是视口坐标（CSS px = 逻辑像素），
// buttons 是位域（bit0=Left, bit1=Right, bit2=Middle, bit3=X1, bit4=X2），
// 与 onPointerEvent 里的 ev.button（单值，按下时才非 -1）是两个不同的字段。
let _polledMouse = null;
let _globalMousePollingStarted = false;
let _polledMouseCallback = null;
let _rafScheduled = false;

// 缓存一次鼠标状态并（按需）通知 C#。
//
// immediate=true 用于**按钮按下/抬起**：按钮态是离散变化、频率极低，必须同步上报。
// 若也走 rAF，则"点一下但鼠标没移动"时 —— 本轮 pointerdown 触发的 C# 回调里同步读
// getPolledPointerState()，读到的还是上一次 mousemove 缓存的旧按钮态（通常 buttons=0），
// 表现为"点了左键但按键读数不更新"（Sample.Wasm 的 SystemInfoWindow 探测区即此症状）。
// 位置（mousemove）仍走 rAF 节流：每帧最多通知一次（~60fps，足够实时且不过载）。
function _recordPolledMouse(ev, immediate) {
    _polledMouse = {
        clientX: ev.clientX, clientY: ev.clientY,
        buttons: ev.buttons,
        ctrlKey: ev.ctrlKey, shiftKey: ev.shiftKey, altKey: ev.altKey, metaKey: ev.metaKey,
    };
    if (!_polledMouseCallback) return;
    if (immediate) {
        try { _polledMouseCallback(); } catch (e) {}
        return;
    }
    if (!_rafScheduled) {
        _rafScheduled = true;
        requestAnimationFrame(() => {
            _rafScheduled = false;
            try { if (_polledMouseCallback) _polledMouseCallback(); } catch (e) {}
        });
    }
}

function _onGlobalMouseMove(ev) { _recordPolledMouse(ev, false); }

// 按钮按下/抬起。只认鼠标（pointerType === "mouse"）—— 与 mousemove 同口径，
// 且 C# 侧把轮询状态一律标成 PointerDeviceType.Mouse；若不筛，触摸/笔的 pointerdown
// 会被误报成鼠标按键并顶掉事件缓存。
function _onGlobalButtonChange(ev) {
    if (ev.pointerType && ev.pointerType !== "mouse") return;
    _recordPolledMouse(ev, true);
}

// 启动全局鼠标监听。幂等 —— 重复调用只更新 callback。
//
// capture 阶段监听有两个作用：① 不被元素的 stopPropagation 拦掉；
// ② document 的捕获回调先于元素自身的 pointerdown/pointerup 触发 —— 于是"按钮态落库"
// 一定发生在元素事件（及其内部的 Poll()）之前，读数才拿到新值。
export function startGlobalMousePolling(callback) {
    if (typeof document === "undefined") return;
    _polledMouseCallback = callback || null;
    if (_globalMousePollingStarted) return;
    document.addEventListener("mousemove", _onGlobalMouseMove, true);
    document.addEventListener("pointerdown", _onGlobalButtonChange, true);
    document.addEventListener("pointerup", _onGlobalButtonChange, true);
    _globalMousePollingStarted = true;
}

// 停止全局鼠标轮询。幂等。
export function stopGlobalMousePolling() {
    if (typeof document === "undefined") return;
    if (!_globalMousePollingStarted) return;
    document.removeEventListener("mousemove", _onGlobalMouseMove, true);
    document.removeEventListener("pointerdown", _onGlobalButtonChange, true);
    document.removeEventListener("pointerup", _onGlobalButtonChange, true);
    _globalMousePollingStarted = false;
    _polledMouse = null;
    _polledMouseCallback = null;
    _rafScheduled = false;
}

// 取最近一次鼠标事件缓存的数据（JSON 字符串）。未启动或尚未收到事件时返回空串。
export function getPolledPointerState() {
    return _polledMouse ? JSON.stringify(_polledMouse) : "";
}

// ---- 鼠标光标 ----
export function setCursor(el, shape) {
    if (!el) return;
    el.style.cursor = shape || "";
}

// ---- window 级事件订阅（句柄式）----
// resize / beforeunload 这类事件只能挂在 window 上，挂在 body 上不会触发。
// 与 on() 共用同一张句柄表，因此同样用 off(handle) 移除。
export function onWindow(type, callback) {
    if (typeof window === "undefined") return 0;
    const handler = ['dragenter','dragover','drop'].includes(type) ? event => {
        const previous = _dropEffect;
        _dropEffect = 0;
        try { callback(); }
        finally {
            const result = _dropEffect;
            _dropEffect = previous;
            // Protected data cannot be read until drop. Keep the target eligible.
            if (event.dataTransfer) event.dataTransfer.dropEffect =
                result & 1 ? 'copy' : result & 2 ? 'move' : result & 4 ? 'link' : type === 'drop' ? 'none' : 'copy';
        }
    } : callback;
    window.addEventListener(type, handler);
    const handle = _nextHandle++;
    _listeners.set(handle, { el: window, type, handler });
    return handle;
}

// Final document disposal, not a cancelable beforeunload attempt. A persisted
// pagehide suspends the document in the back/forward cache and keeps it alive.
export function onDocumentDiscard(callback) {
    let handle = 0, discarded = false;
    handle = onWindow('pagehide', event => {
        if (discarded || event.persisted) return;
        discarded = true;
        off(handle); // Release the callback even if shutdown throws or reenters.
        callback();
    });
    return handle;
}

// All values are layout-viewport CSS pixels; visualViewport shrink may be zoom,
// pan, or an input pane. It is deliberately NOT reported as keyboard visibility.
export function getWindowEnvironment() {
    if (typeof document === 'undefined') return [];
    const width = document.documentElement?.clientWidth;
    const height = document.documentElement?.clientHeight;
    if (!Number.isFinite(width) || !Number.isFinite(height) || width < 0 || height < 0) return [];
    const values = [width, height];
    const viewport = typeof window === 'undefined' ? null : window.visualViewport;
    if (viewport) {
        const visible = [viewport.offsetLeft, viewport.offsetTop, viewport.width, viewport.height];
        if (visible.every(Number.isFinite) && visible[2] >= 0 && visible[3] >= 0) values.push(...visible);
    }
    return values;
}

// Layout viewport coordinates, matching the window environment bounds.
// Handle a single full-span division between two browser-reported segments.
export function getWindowViewportDivision() {
    const segments = typeof window === 'undefined' ? null : window.viewport?.segments;
    if (segments?.length === 1) return [0];
    if (segments?.length !== 2) return [];
    let [a, b] = segments;
    if (![a, b].every(r => [r.left, r.top, r.right, r.bottom].every(Number.isFinite) &&
        r.right > r.left && r.bottom > r.top)) return [];
    const posture = window.navigator?.devicePosture?.type;
    const state = posture === 'folded' ? 2 : posture === 'continuous' ? 1 : 0;
    if (a.top === b.top && a.bottom === b.bottom) {
        if (a.left > b.left) [a, b] = [b, a];
        if (a.right <= b.left) return [1, a.right, a.top, b.left - a.right, a.bottom - a.top, state];
    } else if (a.left === b.left && a.right === b.right) {
        if (a.top > b.top) [a, b] = [b, a];
        if (a.bottom <= b.top) return [2, a.left, a.bottom, a.right - a.left, b.top - a.bottom, state];
    }
    return [];
}
export function getWindowInputPane() {
    const rect = typeof window === 'undefined' ? null : window.navigator?.virtualKeyboard?.boundingRect;
    if (!rect || rect.width <= 0 || rect.height <= 0) return [];
    const values = [rect.x, rect.y, rect.width, rect.height];
    return values.every(Number.isFinite) ? values : [];
}
const _windowEnvironmentWatches = new Map();
export function watchWindowEnvironment(callback) {
    if (typeof window === 'undefined') return 0;
    const id = _nextHandle++;
    const sources = [];
    let active = true;
    const notify = () => { if (active) callback(); };
    const stop = () => {
        active = false;
        _windowEnvironmentWatches.delete(id);
        let error;
        for (const [source, type] of sources) {
            try { source.removeEventListener(type, notify); } catch (failure) { error ??= failure; }
        }
        sources.length = 0;
        if (error) throw error;
    };
    try {
        for (const [source, type] of [[window, 'resize'], [window, 'scroll'],
            [window.visualViewport, 'resize'], [window.visualViewport, 'scroll'],
            [window.navigator?.devicePosture, 'change'], [window.navigator?.virtualKeyboard, 'geometrychange'],
            [window.matchMedia?.('(horizontal-viewport-segments: 2)'), 'change'],
            [window.matchMedia?.('(vertical-viewport-segments: 2)'), 'change']]) {
            if (!source?.addEventListener) continue;
            sources.push([source, type]);
            source.addEventListener(type, notify);
        }
        _windowEnvironmentWatches.set(id, stop);
        return id;
    } catch (error) { try { stop(); } catch {} throw error; }
}
export function unwatchWindowEnvironment(id) { _windowEnvironmentWatches.get(id)?.(); }

// App/document state is separate from final document disposal. Hidden is NOT
// frozen; pagehide with persisted=true is a BFCache suspension, not shutdown.
const _applicationStateWatches = new Map();
export function watchApplicationState(callback) {
    if (typeof window === 'undefined' || typeof document === 'undefined') return 0;
    const handle = _nextHandle++;
    const bindings = [];
    let live = true, suspended = false;
    const read = focus => suspended ? '222' :
        (document.visibilityState === 'hidden' ? '221' :
            (focus ?? document.hasFocus()) ? '111' : '121');
    const rec = { state: read(), stop() {
        if (!live) return;
        live = false;
        let error;
        for (const [target, type, fn] of bindings) {
            try { target.removeEventListener(type, fn); } catch (failure) { error ??= failure; }
        }
        bindings.length = 0;
        if (error) throw error;
    }};
    const update = focus => {
        if (!live) return;
        const state = read(focus);
        if (state === rec.state) return;
        rec.state = state;
        callback();
    };
    const on = (target, type, fn) => {
        target.addEventListener(type, fn);
        bindings.push([target, type, fn]);
    };
    try {
        on(document, 'visibilitychange', () => update());
        on(window, 'focus', () => update(true));
        on(window, 'blur', () => update(false));
        on(window, 'pagehide', event => {
            if (event.persisted) { suspended = true; update(); }
            // Non-persisted pagehide is handled by onDocumentDiscard, not this lease.
        });
        on(window, 'pageshow', event => { if (event.persisted) { suspended = false; update(); } });
        // These events are an additional Chromium capability; BFCache works without them.
        if ('onfreeze' in document) {
            on(document, 'freeze', () => { suspended = true; update(); });
            on(document, 'resume', () => { suspended = false; update(); });
        }
        _applicationStateWatches.set(handle, rec);
        return handle;
    } catch (error) { try { rec.stop(); } catch {} throw error; }
}
export function getApplicationState(handle) {
    return _applicationStateWatches.get(handle)?.state ?? '000';
}
export function unwatchApplicationState(handle) {
    const rec = _applicationStateWatches.get(handle);
    _applicationStateWatches.delete(handle);
    rec?.stop();
}

// Browser/OS media preferences, not devicePixelRatio, page zoom or CSS body font size.
const _uiPreferenceWatches = new Map();
export function watchSystemUiPreferences(callback) {
    if (typeof window === 'undefined') return 0;
    const handle = _nextHandle++;
    const query = value => typeof window.matchMedia === 'function' ? window.matchMedia(value) : null;
    const contrast = ['no-preference', 'more', 'less', 'custom'].map(value => query(`(prefers-contrast: ${value})`));
    const motion = ['no-preference', 'reduce'].map(value => query(`(prefers-reduced-motion: ${value})`));
    const colors = ['none', 'active'].map(value => query(`(forced-colors: ${value})`));
    // An unsupported media feature does not match ANY of its explicit values.
    // A lone false 'reduce' query must not be interpreted as an explicit false preference.
    const groups = [[1, contrast], [2, motion], [16, colors]];
    const supported = groups.filter(([, list]) => list.some(item => item?.matches));
    const capabilities = supported.reduce((bits, [bit]) => bits | bit, 0);
    let notifications = 0, live = true;
    const bindings = [];
    const read = () => `${capabilities}|${notifications}|${capabilities & 1 ? contrast.findIndex(item => item?.matches) + 1 : 0}|` +
        `${capabilities & 2 ? (motion[1].matches ? 1 : 0) : 'u'}|${capabilities & 16 ? (colors[1].matches ? 1 : 0) : 'u'}`;
    const rec = {state: '', read, stop() {
        if (!live) return;
        live = false; let failure;
        for (const [item, legacy, handler] of bindings) {
            try { if (legacy) item.removeListener(handler); else item.removeEventListener('change', handler); }
            catch (error) { failure ??= error; }
        }
        bindings.length = 0;
        if (failure) throw failure;
    }};
    const update = () => {
        if (!live) return;
        const next = read();
        if (next === rec.state) return;
        rec.state = next; callback();
    };
    try {
        for (const [bit, items] of supported) {
            // Advertise notification support only if the complete field can be watched and removed.
            if (!items.every(item => item && (typeof item.addEventListener === 'function' && typeof item.removeEventListener === 'function' ||
                typeof item.addListener === 'function' && typeof item.removeListener === 'function'))) continue;
            for (const item of items) {
                const legacy = !(typeof item.addEventListener === 'function' && typeof item.removeEventListener === 'function');
                bindings.push([item, legacy, update]); // Also revoke a native add that throws after acquiring its listener.
                if (legacy) item.addListener(update); else item.addEventListener('change', update);
            }
            notifications |= bit;
        }
        rec.state = read(); _uiPreferenceWatches.set(handle, rec);
        return handle;
    } catch (error) { try { rec.stop(); } catch {} throw error; }
}
export function getSystemUiPreferences(handle) {
    return _uiPreferenceWatches.get(handle)?.read() ?? '0|0|0|u|u';
}
export function unwatchSystemUiPreferences(handle) {
    const rec = _uiPreferenceWatches.get(handle); _uiPreferenceWatches.delete(handle); rec?.stop();
}

// Primary-pointer preference differs from any-pointer/maxTouchPoints capabilities.
// Touch-capable laptops do not acquire a Phone/Tablet idiom.
const _adaptiveInteractionWatches = new Map();
export function watchAdaptiveInteraction(callback) {
    if (typeof window === 'undefined') return 0;
    const handle = _nextHandle++;
    const query = value => typeof window.matchMedia === 'function' ? window.matchMedia(`(pointer: ${value})`) : null;
    const fine = query('fine'), coarse = query('coarse');
    const read = () => fine?.matches && !coarse?.matches ? 1 : coarse?.matches && !fine?.matches ? 2 : 0;
    const bindings = []; let live = true;
    const rec = { state: read(), read, stop() {
        if (!live) return;
        live = false; let failure;
        for (const [item, legacy, handler] of bindings) {
            try { if (legacy) item.removeListener(handler); else item.removeEventListener('change', handler); }
            catch (error) { failure ??= error; }
        }
        bindings.length = 0;
        if (failure) throw failure;
    }};
    const update = () => {
        if (!live) return;
        const next = read();
        if (next === rec.state) return;
        rec.state = next; callback();
    };
    try {
        for (const item of [fine, coarse]) {
            if (!item) continue;
            const modern = typeof item.addEventListener === 'function' && typeof item.removeEventListener === 'function';
            const legacy = typeof item.addListener === 'function' && typeof item.removeListener === 'function';
            if (!modern && !legacy) continue;
            bindings.push([item, !modern, update]);
            if (modern) item.addEventListener('change', update); else item.addListener(update);
        }
        _adaptiveInteractionWatches.set(handle, rec); return handle;
    } catch (error) { try { rec.stop(); } catch {} throw error; }
}
export function getAdaptiveInteraction(handle) { return _adaptiveInteractionWatches.get(handle)?.read() ?? 0; }
export function unwatchAdaptiveInteraction(handle) {
    const rec = _adaptiveInteractionWatches.get(handle); _adaptiveInteractionWatches.delete(handle); rec?.stop();
}

export function off(handle) {
    const rec = _listeners.get(handle);
    if (!rec) return;
    // 必须与 add 时的 capture 值一致，否则 removeEventListener 匹配不上、监听器会留下。
    if (rec.controller) { rec.controller.abort(); delete rec.el.mxuiCasingPreview; }
    rec.el.removeEventListener(rec.type, rec.handler, !!rec.capture);
    _listeners.delete(handle);
}

// ---- 浮层（Popup）专用 ----

/**
 * 读锚点元素的文档矩形：返回 [x, y, width, height]，单位 CSS px。
 *
 * 用 getBoundingClientRect + scrollX/scrollY 而不是 offsetLeft/offsetTop：
 * 后者要沿 offsetParent 链一路累加，且遇到 position:fixed 的祖先就失效。
 * getBoundingClientRect 给的是"视口坐标"，加上滚动量才是"文档坐标" ——
 * 而浮层是 position:absolute 挂在 body 下（无已定位祖先，包含块 = 初始包含块，
 * 原点就是文档原点），所以这里必须给文档坐标，两者才对得上。
 *
 * 元素还没上 DOM 时四个值都是 0，由 C# 侧判"没上屏"。
 */
export function getAnchorRect(el) {
    if (!el || typeof el.getBoundingClientRect !== "function") return [0, 0, 0, 0];
    const r = el.getBoundingClientRect();
    const sx = (typeof window !== "undefined" && window.scrollX) || 0;
    const sy = (typeof window !== "undefined" && window.scrollY) || 0;
    return [r.left + sx, r.top + sy, r.width, r.height];
}

// Popup divs are document-local; OS screen metrics cannot constrain them.
export function getPopupViewportRect() {
    const viewport=window.visualViewport;
    return [(window.scrollX||0)+(viewport?.offsetLeft||0),(window.scrollY||0)+(viewport?.offsetTop||0),
        viewport?.width??document.documentElement.clientWidth,viewport?.height??document.documentElement.clientHeight];
}

const _popupGeometryWatches = new Map();
export function watchPopupGeometry(popup, anchor, callback) {
    if (!popup || !anchor || typeof window === 'undefined') return 0;
    const handle = _nextHandle++;
    let frame = 0, live = true, previous = '';
    const schedule = () => {
        if (!live || frame) return;
        frame = requestAnimationFrame(() => {
            frame = 0;
            if (!live || !popup.isConnected || !anchor.isConnected) return;
            const p = popup.getBoundingClientRect(), a = anchor.getBoundingClientRect();
            const next = [p.x, p.y, p.width, p.height, a.x, a.y, a.width, a.height].join('|');
            if (p.width > 0 && p.height > 0 && next !== previous) { previous = next; callback(); }
        });
    };
    const observer = typeof ResizeObserver === 'function' ? new ResizeObserver(schedule) : null;
    const stop = () => {
        live = false; if (frame) cancelAnimationFrame(frame); observer?.disconnect();
        window.removeEventListener('resize', schedule); window.removeEventListener('scroll', schedule, true);
        window.visualViewport?.removeEventListener('resize',schedule);
        window.visualViewport?.removeEventListener('scroll',schedule);
    };
    try {
        observer?.observe(popup); observer?.observe(anchor);
        window.addEventListener('resize', schedule); window.addEventListener('scroll', schedule, true);
        window.visualViewport?.addEventListener('resize',schedule);
        window.visualViewport?.addEventListener('scroll',schedule);
        _popupGeometryWatches.set(handle, stop); schedule(); return handle;
    } catch (error) { _popupGeometryWatches.delete(handle); stop(); throw error; }
}
export function unwatchPopupGeometry(handle) {
    const stop = _popupGeometryWatches.get(handle); _popupGeometryWatches.delete(handle); stop?.();
}

/**
 * 读元素在**视口坐标**下的矩形：返回 [left, top, width, height]，单位 CSS px。
 *
 * 与 getAnchorRect 的唯一区别是原点：
 *   getAnchorRect  = 视口坐标 + scrollX/scrollY = **文档坐标**（浮层定位要的那一份）
 *   getViewportRect = 裸 getBoundingClientRect = **视口坐标**
 *
 * 为什么需要视口坐标这一份：全局指针监控缓存的 clientX/clientY 就是视口坐标
 * （见 startGlobalMousePolling 的注释："clientX/Y 是视口坐标（CSS px = 逻辑像素）"），
 * 而 IScreenCoordinateMapper 的契约是"入参坐标系 = Poll() 报出的那个坐标系"。
 * 两者混用会差一个滚动量 —— 而 body 被设成 overflow:hidden，滚动量通常是 0，
 * 于是这种错误在多数情况下**看不出来**，只在页面被外层滚动时冒出来。
 *
 * 元素不存在 / 拿不到 rect 时返回**空数组**，由 C# 侧判"拿不到"。
 * 刻意不用 [0,0,0,0] 表示失败：body 正好贴着视口左上角时那就是**合法答案**，
 * 两种情形必须分得开（与 Gtk3PointerInterop.TryGetWindowOrigin 注释里记的
 * "GDK 用 (0,0) 表示窗口没了"是同一类陷阱）。
 */
export function getViewportRect(el) {
    if (!el || typeof el.getBoundingClientRect !== "function") return [];
    const r = el.getBoundingClientRect();
    return [r.left, r.top, r.width, r.height];
}

/**
 * "点浮层外"监听：document 上捕获阶段的 pointerdown，target 不在 el 子树内才回调。
 *
 * 为什么是 pointerdown 而不是 click：
 *   浮层是被按钮的 **click** 事件打开的（见 ButtonHandler 的 On(button,"click",…)）。
 *   click 的派发发生在 pointerdown / pointerup **之后**，所以此刻注册 pointerdown
 *   监听，绝不会收到"打开浮层的那一次交互" —— 浮层不会刚开就被自己关掉。
 *   反过来若监听 click，按 DOM 规范"派发途中新增的监听器仍会在本次派发中被调用"，
 *   那一次 click 会一路冒到 document，立刻命中"点在浮层外" → 开完秒关。
 *   这是这类手写浮层最经典的坑，不用 setTimeout 绕开、也就没有延迟与竞态。
 *
 * 为什么用捕获阶段：页面里任何元素 stopPropagation 都拦不住捕获阶段从 window 往下走，
 * 浮层不会被"某个控件吞掉事件"这种事坑到轻量关闭。
 */
export function onOutsidePointerDown(el, callback) {
    if (typeof document === "undefined" || !el) return 0;
    const handler = (ev) => {
        const t = ev.target;
        if (t && el.contains(t)) return; // 点在浮层内（含浮层自身）
        callback();
    };
    document.addEventListener("pointerdown", handler, true);
    const handle = _nextHandle++;
    _listeners.set(handle, { el: document, type: "pointerdown", handler, capture: true });
    return handle;
}

/**
 * 普通 native Popup 的 Esc 后备监听。Drawing Popup 由共享窗口路由取消。
 * 与窗口路由同处冒泡阶段，保留先前的 handled、IME 和持续按键归属。
 */
export function onEscapeKey(callback) {
    if (typeof window === "undefined") return 0;
    const handler = (ev) => {
        if (ev.key === "Escape" && !ev.defaultPrevented && !ev.isComposing &&
            ev.keyCode !== 229 && !ev.repeat && !ev.ctrlKey && !ev.altKey &&
            !ev.shiftKey && !ev.metaKey) callback();
    };
    window.addEventListener("keydown", handler);
    const handle = _nextHandle++;
    _listeners.set(handle, { el: window, type: "keydown", handler, capture: false });
    return handle;
}

export function setOpacity(el, val) {
    if (!el) return;
    el.style.opacity = val;
}

export function getOpacity(el) {
    if (!el) return "";
    return el.style.opacity || "";
}

export function setBackgroundColor(el, color) {
    if (!el) return;
    el.style.backgroundColor = color;
}

export function setProperty(el, prop, val) {
    if (!el) return;
    el[prop] = val;
}

export function getProperty(el, prop) {
    if (!el) return "";
    const v = el[prop];
    // 强制返回字符串，避免返回对象/函数/undefined 导致 JSImport 封送异常
    return typeof v === "string" ? v : String(v ?? "");
}
export function getTextSelection(el) { return [el?.selectionStart ?? 0, el?.selectionEnd ?? 0]; }
export function setTextSelection(el, start, end) { el?.setSelectionRange(start, end); }

// ---- 应用级通知（浏览器没有桌面系统托盘）----
let _trayNotification = null;

export function getNotificationPermission() {
    return typeof Notification === "undefined" ? "unsupported" : Notification.permission;
}

export function requestNotificationPermission(callback) {
    if (typeof Notification === "undefined") { callback(); return; }
    if (Notification.permission !== "default") { callback(); return; }
    Notification.requestPermission().finally(callback);
}

export function showTrayNotification(title, icon, callback) {
    if (typeof Notification === "undefined" || Notification.permission !== "granted") return;
    if (_trayNotification) _trayNotification.close();
    const options = { body: title, tag: "mxui-application-tray", renotify: false };
    if (icon) options.icon = icon;
    const notification = new Notification(title, options);
    notification.onclick = () => { window.focus(); callback(); notification.close(); };
    _trayNotification = notification;
}

export function closeTrayNotification() {
    if (_trayNotification) _trayNotification.close();
    _trayNotification = null;
}

// ---- 指针锁定（Pointer Lock API）----
// 浏览器原生 API。锁定到 document.body —— Wasm 应用整页就是宿主，
// 没有更小的"画布"概念。requestPointerLock 返回 Promise（部分实现），
// 失败时捕获 reject 避免未处理拒绝告警（与 requestFullscreen 同模式）。
export function requestPointerLock() {
    if (typeof document === "undefined" || !document.body || !document.body.requestPointerLock) return;
    const p = document.body.requestPointerLock();
    if (p && typeof p.catch === "function") {
        p.catch(e => console.error("requestPointerLock:", e));
    }
}

export function exitPointerLock() {
    if (typeof document === "undefined" || !document.exitPointerLock) return;
    if (!document.pointerLockElement) return;
    const p = document.exitPointerLock();
    if (p && typeof p.catch === "function") {
        p.catch(e => console.error("exitPointerLock:", e));
    }
}

export function isPointerLocked() {
    if (typeof document === "undefined") return false;
    return document.pointerLockElement !== null && document.pointerLockElement !== undefined;
}

// pointerlockchange 挂在 document 上（事件不冒泡，必须在 document 上订阅）。
// 与 on() 共用同一张句柄表，因此同样用 off(handle) 移除。
// 回调不带值：新状态由 C# 侧回头调 isPointerLocked() 现读 —— 唯一的事实来源，
// 也免得"JS 报的值"与"读出来的值"两个来源打架（与 watchThemeChanges 同立场）。
export function onPointerLockChange(callback) {
    if (typeof document === "undefined") return 0;
    const handler = () => callback();
    document.addEventListener("pointerlockchange", handler);
    const handle = _nextHandle++;
    _listeners.set(handle, { el: document, type: "pointerlockchange", handler, capture: false });
    return handle;
}

// ---- 手势事件（Safari trackpad 的 gesturestart/change/end）----
// Safari on macOS 对触控板双指 pinch/rotate 上报原生 gesture 事件：
//   event.scale —— 两指距离比（1.0 = 起始，>1 放大，<1 缩小）
//   event.rotation —— 旋转角度（度，0 = 起始）
// Chrome / Firefox / Windows 浏览器无此事件 —— 手势通道静默不报，
// 与 IGestureTarget "平台不支持就永不触发"契约一致。
// ⚠️ 不在 JS 侧从 touch 事件合成 pinch/rotate —— 那是"补全"，违反"转述不补全"。
// 与 onPointerEvent 同模式：句柄式订阅 + JS 侧缓存最近一次事件数据 + C# 回调内 JSON 现读。
let _lastGestureData = "";

export function onGestureEvent(el, type, callback) {
    if (!el) return 0;
    const handler = (ev) => {
        // 用 offsetX/Y 而非 clientX/Y —— 与 onPointerEvent 一致，给视图本地坐标（DIP）。
        // offsetX/Y 在 gesture 事件上 Safari 会给，值是相对目标元素的 CSS px。
        const data = {
            scale: ev.scale,        // 双指距离比，1.0 = 起始
            rotation: ev.rotation,  // 旋转角度（度），0 = 起始
            x: ev.offsetX, y: ev.offsetY,
            // 手势没有"按键 / 修饰键"概念 —— 这几个字段照抄，便于 C# 侧扩展。
            ctrlKey: ev.ctrlKey, shiftKey: ev.shiftKey, altKey: ev.altKey, metaKey: ev.metaKey,
            timeStamp: ev.timeStamp,
        };
        _lastGestureData = JSON.stringify(data);
        callback();
    };
    el.addEventListener(type, handler);
    const handle = _nextHandle++;
    _listeners.set(handle, { el, type, handler });
    return handle;
}

export function getLastGestureData() { return _lastGestureData; }

// ---- 消息框（window.alert / window.confirm）----
//
// 浏览器只有这两个原语，而且都是**同步阻塞**的 —— 阻塞的是**整个标签页**，
// 不只是我们的事件回调。这是浏览器的设计，"不阻塞调用方"在本平台做不到。
//
//   showAlert(message)   → window.alert：一个确定键，**没有返回值**
//   showConfirm(message) → window.confirm：确定/取消两键，返回 true / false
//
// ⚠️ 两个原语的文案、按钮上的字、图标**全部由浏览器自绘**，网页碰不到：
//   - 标题（C# 侧 IMessageBox.Title）无落地位；
//   - 四个按钮文案（OkText / CancelText / YesText / NoText）无落地位；
//   - Icon 无落地位；
//   - DefaultResult（默认聚焦哪个键）无落地位 —— confirm 的默认键由浏览器定。
// C# 侧这四处都是**空映射**，注释写明"这是预期，不是漏了"。
//
// ⚠️ 一条**无法规避**的平台局限（如实记下，不编启发式去猜）：
// 沙箱 iframe 若没给 allow-modals，浏览器会**静默忽略**这两个调用 ——
// confirm() 立刻返回 false、alert() 立刻返回，而**函数本身依然存在**
// （所以 typeof 检查也认不出来）。于是本桥会把它当成"用户点了取消 / 确定了"。
// 那是浏览器在撒谎，不是桥能分辨的；"用户勾了『阻止此页面创建更多对话框』"同理。
//
// 注意这里**刻意不加 typeof 守卫**：若 window.alert 真的不存在（被人改掉了），
// 调用会抛 TypeError，而 C# 侧的 try/catch 会把它翻成 null（"这次呈现起不来"）——
// 那正是正确的结果。加守卫反而会把"弹不出来"伪装成"用户点了确定"。

export function showAlert(message) {
    window.alert(message);
}

export function showConfirm(message) {
    return window.confirm(message);
}

// ---- 文件对话框（<input type="file">）----
//
// 浏览器没有"文件对话框对象"这个概念，它的等价物就是一个 <input type="file">：
//   打开文件   → 普通 input
//   选择文件夹 → 加 webkitdirectory（非标准属性，但所有主流浏览器都实现了）
//   保存文件   → 没有对话框（showSaveFilePicker 仅 Chromium 且需用户手势），降级成一次下载
//
// ★ 本模块只做"转述"：选中之后拿到的 File 对象登记在下面这张表里，
//   内容读取（readFileAsBase64）按 id 事后取。之所以不把 File 对象直接交给 C#，
//   是因为它没有可跨边界传递的表示；之所以不把内容立刻全读进内存，
//   是因为 C# 侧可能根本不读（应用只想拿文件名）。
//   登记表持有的是 File 对象本身 —— 与 <input> 元素在 DOM 里是否还在无关。

const _fileDialogFiles = new Map(); // id -> File
let _nextFileDialogId = 1;

// 建一个隐藏的 <input type="file"> 并挂到 body 上。
// 必须挂进文档：Safari 上对游离元素调 click() 不会弹出选择器。
export function createFileInput() {
    const input = createElement("input");
    input.type = "file";
    input.style.display = "none";
    document.body.appendChild(input);
    return input;
}

export function removeFileInput(input) {
    if (input && input.parentNode) input.parentNode.removeChild(input);
}

// 把登记表里某个 File 对象的全部内容按 base64 交回（失败交空串）。
// 用 base64 而不是 Uint8Array：字符串封送在 JSImport 上是最稳的一档，
// 而 Uint8Array/byte[] 的封送方式随 .NET 版本变过（见 TrayNotificationPlatform 里
// SYSLIB1072 那条注记，同一个坑）。
// 异步是必须的：FileReader 没有同步接口（FileReaderSync 只在 Worker 里可用）。
export function readFileAsBase64(id, callback) {
    const file = _fileDialogFiles.get(id);
    if (!file) { callback(""); return; }

    const reader = new FileReader();
    reader.onerror = () => callback("");
    reader.onload = () => {
        try {
            const bytes = new Uint8Array(reader.result);
            // 分块拼串：String.fromCharCode.apply 一次吃太多参数会爆栈。
            let binary = "";
            const chunk = 0x8000;
            for (let i = 0; i < bytes.length; i += chunk) {
                binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunk));
            }
            callback(btoa(binary));
        } catch (e) {
            callback("");
        }
    };
    reader.readAsArrayBuffer(file);
}

// 点开选择器，回调收一个 JSON 串：
//   {"status":"picked","dir":"外层","files":[{"id":1,"name":"a.png","size":1234,"type":"image/png","rel":""}]}
//   {"status":"canceled"}
//   {"status":"blocked"}
// dir = 目录名（只有 webkitdirectory 形态、且浏览器给得出 webkitEntries 时才非空）
// rel = webkitRelativePath（只有 webkitdirectory 形态才有值，形如 "外层/内层/a.txt"）
export function pickFile(input, callback) {
    if (!input) { callback('{"status":"canceled"}'); return; }

    // ★★ 浏览器只允许在**用户手势仍然有效**时打开选择器，而这条限制是"静默"的：
    //    Chromium 的 transient activation 只活 5 秒，过期之后 input.click() 被直接丢弃 ——
    //    既没有 change 也没有 cancel，只在控制台留一句
    //      "File chooser dialog can only be shown with a user activation."
    //    调用方（C# 侧）等的是一个永远不会来的事件，于是那条 await **永远不返回**：
    //    呈现挂死、_isShowing 卡在 true、此后每一次呈现都返回 null。
    //
    //    典型触发场景：await 完一次呈现之后再调第二次（`连续呈现两次`）。
    //    用户在真对话框里挑文件花掉的时间远超 5 秒，于是第二次 click() 必然被丢弃。
    //
    //    所以这里**先问浏览器**再点，问不过就如实报告"打不开"（blocked），
    //    让 C# 侧立刻返回 null（"这次起不来"），而不是让调用方挂死。
    //
    //    navigator.userActivation.isActive 就是浏览器打开选择器时真正检查的那个前提
    //    （2026-09-22 实测：真对话框关掉之后它仍然是 false，而第二次 click() 确实被丢弃），
    //    所以这不是猜的判据。不实现该 API 的浏览器直接跳过，行为与从前完全一致。
    const activation = typeof navigator === "undefined" ? null : navigator.userActivation;
    if (activation && !activation.isActive) {
        callback('{"status":"blocked"}');
        return;
    }

    let settled = false;
    const finish = (payload) => {
        if (settled) return;
        settled = true;
        input.removeEventListener("change", onChange);
        input.removeEventListener("cancel", onCancel);
        window.removeEventListener("focus", onFocus);
        callback(payload);
    };

    const onChange = () => {
        const files = input.files || [];
        const picked = [];
        for (let i = 0; i < files.length; i++) {
            const file = files[i];
            const id = _nextFileDialogId++;
            _fileDialogFiles.set(id, file);
            picked.push({
                id: id,
                name: file.name,
                size: file.size,
                type: file.type,
                rel: file.webkitRelativePath || "",
            });
        }

        // 目录名：只有 webkitdirectory 形态才有意义，而且只有部分浏览器给得出
        // （Chrome / Edge / Safari 的 input.webkitEntries[0].name）。
        // ⚠️ webkitEntries 只在 change 事件里、且必须**同步**读 —— 出了这个回调它就是空的，
        //    所以这一段必须待在这里，不能挪到别处去补。
        // 拿不到就**不写 dir 这个字段**，由 C# 侧退到"从 webkitRelativePath 里切第一段"。
        const payload = { status: "picked", files: picked };
        try {
            const entries = input.webkitEntries;
            if (entries && entries.length > 0 && entries[0] && entries[0].name) {
                payload.dir = entries[0].name;
            }
        } catch (e) {
            // 浏览器不支持 webkitEntries（Firefox）—— 不写 dir，走上面那条退路。
        }

        finish(JSON.stringify(payload));
    };

    // 现代浏览器在用户取消时发 cancel —— 这是唯一能可靠区分"取消"与"还没选"的信号。
    const onCancel = () => finish('{"status":"canceled"}');

    // focus 兜底：选择器关掉之后窗口会拿回焦点，若随后一小段时间里 change 没到，
    // 就只能是取消了。只在浏览器不支持 cancel 时才启用 —— 它们两个的先后顺序
    // 在各浏览器上并不一致，能用 cancel 就不该用这个带竞态的判据。
    let focusTimer = 0;
    const onFocus = () => {
        if (focusTimer) return;
        focusTimer = setTimeout(() => finish('{"status":"canceled"}'), 300);
    };

    input.addEventListener("change", onChange);
    if ("oncancel" in input) input.addEventListener("cancel", onCancel);
    else window.addEventListener("focus", onFocus);

    input.click();
}

// 触发一次下载（Save 形态的降级路径），返回是否真的点了。
// ⚠️ 它<b>不是保存对话框</b>：浏览器不告诉调用方文件落到哪里，用户也可能根本不落盘。
// 之所以仍然发一次真实下载、而不是只把文件名还给调用方：
// "文件已经交给浏览器去存了"是个能观察到的动作，而"我说它保存了"不是。
export function triggerDownload(name, mimeType) {
    return downloadBlob(name, new Blob([new Uint8Array(0)], mimeType ? { type: mimeType } : undefined));
}

// Save 目标是惰性的：只有 commitDownload 才产生下载请求。
// 分块避免 base64/整份 managed 数组；浏览器 Blob 仍需保留完整内容，不能承诺恒定内存。
const _pendingDownloads = new Map();
let _nextDownloadId = 1;

export function beginDownload(name, mimeType) {
    const id = _nextDownloadId++;
    _pendingDownloads.set(id, { name, mimeType, chunks: [] });
    return id;
}

export function appendDownload(id, bytes, count) {
    const pending = _pendingDownloads.get(id);
    if (!pending) throw new Error("Unknown download target");
    if (!Number.isInteger(count) || count < 0 || count > bytes.length) throw new Error("Invalid download chunk");
    // 必须拷贝：C# 下一次读取会复用同一个缓冲区。
    pending.chunks.push(Uint8Array.from(bytes).slice(0, count));
}

export function abortDownload(id) {
    _pendingDownloads.delete(id);
}

export function commitDownload(id) {
    const pending = _pendingDownloads.get(id);
    if (!pending) return false;
    _pendingDownloads.delete(id);
    return downloadBlob(pending.name, new Blob(pending.chunks,
        pending.mimeType ? { type: pending.mimeType } : undefined));
}

function downloadBlob(name, blob) {
    let url;
    let anchor;
    try {
        url = URL.createObjectURL(blob);
        anchor = document.createElement("a");
        anchor.href = url;
        anchor.download = name;
        document.body.appendChild(anchor);
        anchor.click();
        return true;
    } catch (e) {
        return false;
    } finally {
        if (anchor?.parentNode) anchor.parentNode.removeChild(anchor);
        // 留出浏览器消费 Blob URL 的时间；失败路径同样释放 URL。
        if (url) setTimeout(() => URL.revokeObjectURL(url), 1000);
    }
}

// ---- iframe（WebView）专用操作已迁至 Mxui.Wasm.WebView 子桥的 mxui-webview.js（独立模块 mxui-webview） ----

// ---- 键盘（window 级 keydown/keyup；C# 侧的 KeyboardProvider / WindowHandler 消费） ----
// 与 onPointerEvent 同一模式：载荷 JSON.stringify 进缓存，零参回调，C# 在回调内同步取数。
// preventDefault 由 C# 决定（KeyEventArgs.Handled 语义）：C# 在回调返回前调
// preventLastKeyboardDefault()，这里对缓存的事件对象补一刀 —— 回调是同步的，事件对象还活着。
let _lastKeyboardData = null;
let _lastKeyboardEvent = null;

// Virtual/accessibility keyboards can omit the physical code. Preserve physical
// letter/number semantics, but keep unambiguous navigation/activation available.
function keyboardCode(ev) {
    if (ev.code && ev.code !== "Unidentified") return ev.code;
    if (ev.isComposing || ev.keyCode === 229) return "";
    if (/^F(?:[1-9]|1\d|2[0-4])$/.test(ev.key)) return ev.key;
    switch (ev.key) {
        case " ": case "Spacebar": return "Space";
        case "Enter": return "Enter";
        case "Tab": return "Tab";
        case "Escape": case "Esc": return "Escape";
        case "Backspace": case "Delete": case "Insert":
        case "Home": case "End": case "PageUp": case "PageDown":
        case "ArrowLeft": case "ArrowRight": case "ArrowUp": case "ArrowDown":
            return ev.key;
        default: return "";
    }
}

export function onKeyboardEvent(type, callback, capturePreedit = false) {
    if (typeof window === "undefined") return 0;
    const handler = (ev) => {
        // Pixel and DOM semantic editors own ordinary native edits. Only their
        // application preedit gets a capture opportunity before stopPropagation.
        if (capturePreedit && !ev.target?.hasAttribute?.("data-mxui-semantic-text")) return;
        const data = {
            code: keyboardCode(ev),   // physical code first; named-key fallback for virtual keyboards
            ctrlKey: ev.ctrlKey,
            shiftKey: ev.shiftKey,
            altKey: ev.altKey,
            metaKey: ev.metaKey,
            repeat: ev.repeat,
            isComposing: ev.isComposing || ev.keyCode === 229,
            defaultPrevented: ev.defaultPrevented,
        };
        _lastKeyboardData = JSON.stringify(data);
        _lastKeyboardEvent = ev;
        callback();
    };
    window.addEventListener(type, handler, capturePreedit);
    const handle = _nextHandle++;
    _listeners.set(handle, { el: window, type, handler, capture: capturePreedit });
    return handle;
}

export function getLastKeyboardData() {
    return _lastKeyboardData;
}

export function preventLastKeyboardDefault() {
    if (_lastKeyboardEvent) {
        _lastKeyboardEvent.preventDefault();
        _lastKeyboardEvent = null;
    }
}

export function clearKeyboardState() {
    // 页面失焦（window blur）时 C# 调：按住的键再收不到 keyup，不清零状态会卡死。
    _lastKeyboardData = null;
    _lastKeyboardEvent = null;
}

// ---- 文本测量（TextBlock 的自然尺寸通道） ----

/**
 * 量一段文字排版的实际尺寸：返回 [width, height]，单位 CSS px（= 逻辑像素）。
 *
 * 用**隐藏的真实 div** 量而不是 canvas.measureText：
 * TextBlockHandler 渲染的宿主就是一个 div —— 同一个排版引擎、同一套字体解析、
 * 同一条折行逻辑，"量出来的"和"画出来的"由构造保证同源；
 * canvas 只给单行度量，折行得自己抄浏览器的断行算法，两套实现必然漂移。
 * offsetWidth/offsetHeight 读取会强制同步排版（layout flush），所以这是同步的。
 *
 * 参数与 TextBlockHandler 的内联样式逐条对应：
 *   fontCss        完整 font 简写（如 `bold 14px 'Segoe UI'`）；空串 = 不设（浏览器默认字体，
 *                  与 handler 的"默认实例不写字体"同义）
 *   wrap           true = white-space:pre-wrap（折行），false = pre（单行）
 *   maxWidth       折行约束宽（CSS px）；非折行或无约束传 Infinity
 *   lineHeightCss  line-height 值（如 "20px"）；空串 = normal
 *
 * Trimming/MaxLines 不参与测量：渲染侧的省略/截断只影响"画进盒子里的样子"，
 * 不改变内容的自然尺寸（与 WinForms/GTK 侧"渲染不支持的属性测量同样忽略"同一条纪律）。
 *
 * 宿主 div 常驻（visibility:hidden，一次建好反复用），每次调用全量覆写相关样式，
 * 所以重复调用不残留上一次的字体或折行状态。
 */
let _measureHost = null;
export function measureTextBlock(text, fontCss, wrap, maxWidth, lineHeightCss) {
    // ⚠️ 复用条件是「存在【且仍挂在文档上】」—— 只判非空是不够的。
    //
    // 本桥的窗口原生元素**就是 document.body**（见 Wasm C# 侧
    // WindowHandler.CreatePlatformElement），而窗口换内容走的是
    // clearChildren(body) + appendChild —— 于是 body 的每一个直接子节点
    // （包括本宿主）都会被摘掉。摘掉之后模块变量仍然非 null，若只判非空就会
    // 走复用分支，而**游离元素的 offsetWidth / offsetHeight 恒为 0**：
    // 后果不是报错，而是"量什么都得 0"—— 文本/按钮的固有尺寸整片塌成 0×0，
    // 运行期新加进布局的子控件因为拿不到尺寸而看不见（实测：命令按钮点了没反应，
    // 就是命令里新加的 TextBlock 被摆成 0×0）。它还不报错，所以只能靠这条判断防住。
    if (!_measureHost || !_measureHost.isConnected) {
        _measureHost = document.createElement('div');
        _measureHost.style.position = 'absolute';
        _measureHost.style.visibility = 'hidden';
        _measureHost.style.left = '0';
        _measureHost.style.top = '0';
        _measureHost.style.margin = '0';
        _measureHost.style.padding = '0';
        _measureHost.style.border = 'none';
        document.body.appendChild(_measureHost);
    }
    const el = _measureHost;
    el.style.font = fontCss;
    el.style.whiteSpace = wrap ? 'pre-wrap' : 'pre';
    el.style.width = (wrap && isFinite(maxWidth)) ? maxWidth + 'px' : 'auto';
    el.style.lineHeight = lineHeightCss || 'normal';
    el.textContent = text;
    return [el.offsetWidth, el.offsetHeight];
}
/**
 * 量一个按钮的内容尺寸：在常驻隐藏宿主里复用一个【离场】<button>，
 * 复制传入元素的文本与【非几何】内联样式（font / padding / border / line-height 等会改变
 * 内容尺寸，照搬；left / top / width / height / position 是渲染侧写下去的框，必须剔除），
 * 然后读 offsetWidth/Height。
 *
 * 为什么量离场副本而不是元素自己：渲染侧把 left/top/width/height 直接写进元素内联样式
 * （见 ButtonHandler.MapSetFrame），所以活跃元素报的是"上一步布局给它的框"，
 * 而不是"内容想要多大" —— 复制那四个几何属性过来就是把"画"回声成了"量"。
 *
 * 返回数组而不是 out 参数：与 measureTextBlock 同一条约定。返回值是 CSS 像素
 * （即框架的逻辑像素；设备像素比由密度通道统一处理）。
 */
let _buttonHost = null;
export function measureButton(source) {
    // 与 measureTextBlock 同一条判断，理由见那里的长注释：
    // 宿主被 clearChildren(body) 摘掉后模块变量仍非 null，复用游离元素只会量到 0。
    if (!_buttonHost || !_buttonHost.isConnected) {
        _buttonHost = document.createElement('div');
        _buttonHost.style.position = 'absolute';
        _buttonHost.style.visibility = 'hidden';
        _buttonHost.style.left = '0';
        _buttonHost.style.top = '0';
        _buttonHost.style.margin = '0';
        _buttonHost.style.padding = '0';
        _buttonHost.style.border = 'none';
        document.body.appendChild(_buttonHost);
    }

    let probe = _buttonHost.firstChild;
    if (!probe) {
        probe = document.createElement('button');
        _buttonHost.appendChild(probe);
    }

    const src = (source && source.getAttribute) ? (source.getAttribute('style') || '') : '';
    const keep = [];
    for (const decl of src.split(';')) {
        const i = decl.indexOf(':');
        if (i < 0) continue;
        const name = decl.slice(0, i).trim().toLowerCase();
        if (!name) continue;
        if (name === 'left' || name === 'top' || name === 'right' || name === 'bottom') continue;
        if (name === 'width' || name === 'height' || name === 'position') continue;
        keep.push(decl.trim());
    }
    probe.setAttribute('style', keep.length ? keep.join(';') + ';' : '');
    probe.textContent = (source && source.textContent != null) ? source.textContent : '';
    return [probe.offsetWidth, probe.offsetHeight];
}

// ---- 剪切板（异步 Promise → C# Task 桥）----
//
// navigator.clipboard 是 Promise 语义，且 readText / read 需要用户已授权
//（浏览器策略：非 HTTPS 或未授权直接 reject）。所有失败都收敛为
// { ok: false } / null，与 C# 侧"绝不抛"的契约一致。
//
// 图片的交换格式是 PNG：写端用离屏 canvas 把 RGBA 编成 PNG blob，
// 读端用 createImageBitmap + getImageData 解回 RGBA —— 浏览器没有
// "原始像素进剪贴板"的 API，PNG 是唯一两端都能处理的交换格式。

const clipboardTextFormats = ["text/plain", "text/html"];
const clipboardByteLimit = 16 * 1024 * 1024;

// Windows WebKit exports both formats through the native editing commands.
// Its asynchronous ClipboardItem bridge does not expose equivalent HTML support.
export function usesNativeTextClipboard() {
    return navigator.platform === "Win32" && navigator.vendor === "Apple Computer, Inc.";
}

function withClipboardTarget(tag, use) {
    if (!window.isSecureContext || !document.body) return null;
    const active = document.activeElement;
    const selection = document.getSelection();
    const previous = selection?.anchorNode && [selection.anchorNode, selection.anchorOffset, selection.focusNode, selection.focusOffset];
    const target = document.createElement(tag);
    target.style.cssText = "position:fixed;top:0;left:0;opacity:0;pointer-events:none;white-space:pre";
    target.setAttribute("aria-hidden", "true");
    target.tabIndex = -1;
    // Clipboard staging is synchronous and must not move the application's logical focus.
    const focusEvents = ["focus","blur","focusin","focusout","selectionchange"];
    const stageFocus = event => {
        if (event.type === "selectionchange" || event.target === target || event.target === active || event.relatedTarget === target)
            event.stopImmediatePropagation();
    };
    document.body.appendChild(target);
    for (const event of focusEvents) document.addEventListener(event, stageFocus, true);
    try {
        return use(target, selection);
    } finally {
        try {
            if (active?.isConnected && document.activeElement === target) active.focus?.({preventScroll:true});
            if (document.activeElement === active && previous?.[0].isConnected && previous[2]?.isConnected)
                selection.setBaseAndExtent(...previous);
        } finally {
            target.remove();
            for (const event of focusEvents) document.removeEventListener(event, stageFocus, true);
        }
    }
}

function stageClipboardHtml(target, html) {
    // The template is inert. Only text formatting and block boundaries can
    // move into the document. Strip handlers, URLs and resource-loading styles.
    const template = document.createElement("template");
    template.innerHTML = html;
    const tags = new Set(["div","p","span","br","pre","blockquote","strong","b","em","i","u","s","del","strike","sub","sup","small","big","ul","ol","li"]);
    const properties = ["fontFamily","fontSize","fontWeight","fontStyle","color","textDecorationLine","textDecorationColor","verticalAlign"];
    for (const element of template.content.querySelectorAll("*")) {
        if (!tags.has(element.localName) || element.namespaceURI !== "http://www.w3.org/1999/xhtml") return false;
        const styles = properties.map(property => element.style[property]);
        for (const name of element.getAttributeNames()) element.removeAttribute(name);
        for (const [index, property] of properties.entries()) element.style[property] = styles[index];
    }
    target.append(template.content);
    return true;
}

function writeNativeClipboard(text, html) {
    return withClipboardTarget(html === undefined ? "textarea" : "div", (target, selection) => {
        if (html === undefined) {
            target.value = text;
        } else {
            target.contentEditable = "true";
            if (!stageClipboardHtml(target, html) || !target.hasChildNodes()) return false;
            if (text !== undefined && target.innerText.replace(/\r\n?/g, "\n") !== text.replace(/\r\n?/g, "\n")) return false;
        }
        let copy;
        target.addEventListener("copy", event => { if (event.isTrusted) copy = event; event.stopPropagation(); });
        target.focus({preventScroll:true});
        if (html === undefined) target.select();
        else selection.selectAllChildren(target);
        return document.execCommand("copy") && !!copy && !copy.defaultPrevented;
    }) === true;
}

function readNativeClipboard() {
    return withClipboardTarget("div", target => {
        target.contentEditable = "true";
        let transfer = null;
        let clipboardText = "";
        target.addEventListener("paste", event => {
            event.stopPropagation();
            if (event.isTrusted) clipboardText = event.clipboardData?.getData("text/plain") || "";
        });
        target.addEventListener("beforeinput", event => {
            event.preventDefault();
            event.stopPropagation();
            if (!event.isTrusted || !event.defaultPrevented || event.inputType !== "insertFromPaste" || !event.dataTransfer) return;
            // WebKit's parsed fragment may omit line breaks in its text projection.
            transfer = [clipboardText || event.dataTransfer.getData("text/plain"), event.dataTransfer.getData("text/html")];
        });
        target.focus({preventScroll:true});
        return document.execCommand("paste") ? transfer : null;
    });
}

export async function clipboardWriteText(text) {
    try {
        if (usesNativeTextClipboard()) return writeNativeClipboard(text);
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        return false;
    }
}

export async function clipboardReadText() {
    try {
        const text = usesNativeTextClipboard() ? readNativeClipboard()?.[0] : await navigator.clipboard.readText();
        return text || null;
    } catch {
        return null;
    }
}

/**
 * 写位图：RGBA 字节 → 离屏 canvas → PNG blob → ClipboardItem → write()。
 * 返回 true/false 表示成败（权限拒绝、浏览器不支持 ClipboardItem 等都算失败）。
 */
export async function clipboardWriteImage(width, height, rgba) {
    try {
        if (!navigator.clipboard || typeof ClipboardItem === 'undefined') return false;
        const canvas = document.createElement('canvas');
        canvas.width = width;
        canvas.height = height;
        const context = canvas.getContext('2d');
        const imageData = context.createImageData(width, height);
        imageData.data.set(rgba);
        context.putImageData(imageData, 0, 0);
        const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
        if (!blob) return false;
        await navigator.clipboard.write([new ClipboardItem({ 'image/png': blob })]);
        return true;
    } catch {
        return false;
    }
}

/**
 * 读位图：read() → 找 image/png 项 → blob → createImageBitmap → getImageData。
 * 返回 JSON 字符串（"{"w":..,"h":..,"base64":".."}"）或 null —— 像素走 base64 是
 * 因为 Promise 封送只对单值类型友好,对象数组组合在 source generator 里不受支持。
 */
export async function clipboardReadImage(captured = null) {
    try {
        if (!navigator.clipboard || !navigator.clipboard.read) return null;
        const items = captured ?? await navigator.clipboard.read();
        for (const item of items) {
            if (!item.types.includes('image/png')) continue;
            const blob = await item.getType('image/png');
            const bitmap = await createImageBitmap(blob);
            try {
                const canvas = document.createElement('canvas');
                canvas.width = bitmap.width;
                canvas.height = bitmap.height;
                const context = canvas.getContext('2d');
                context.drawImage(bitmap, 0, 0);
                const imageData = context.getImageData(0, 0, bitmap.width, bitmap.height);
                let binary = '';
                const bytes = imageData.data;
                const chunk = 0x8000;
                for (let i = 0; i < bytes.length; i += chunk) {
                    binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunk));
                }
                const base64 = btoa(binary);
                return JSON.stringify({ w: bitmap.width, h: bitmap.height, base64 });
            } finally {
                bitmap.close();
            }
        }
        return null;
    } catch {
        return null;
    }
}

// ---- 拖放（接收侧；v1 = 文本，v1.1 = +文件） ----
// 浏览器是拖放会话的发起者与权威：dragover 必须 preventDefault（否则浏览器禁止投放），
// dataTransfer 在 dragenter/dragover 阶段处于"保护模式"（getData 返回空串），
// 文本只有在 drop 里才读得到 —— 与 GTK3 的异步数据形状一致。
// 坐标统一报 clientX/clientY（视口坐标）：C# 侧 WindowHandler.ScreenToLocal 负责
// 根元素换算，与指针监控通道的坐标基准一致。dropEffect 在同步路由结束时写回。
let _dropState = null;
let _dropEffect = 0;
export function setDropEffect(effect) { _dropEffect = effect; }

function dropInput(e) {
    const allowed = {none:0, copy:1, move:2, copyMove:3, link:4, copyLink:5, linkMove:6, all:7, uninitialized:7};
    return { x:e.clientX, y:e.clientY,
        modifiers:(e.ctrlKey?1:0)|(e.shiftKey?2:0)|(e.altKey?4:0)|(e.metaKey?8:0),
        allowed:allowed[e.dataTransfer?.effectAllowed] ?? 1 };
}

// 最近一次 drop 拖入的文件（File 对象）。dataTransfer 只在本轮事件里有效，但从它取出的
// File 是普通 Blob，可以留到之后再读 —— 而内容读取只有异步接口（FileReader 没有同步形态），
// 所以状态里先只放"有几个"，内容由 readDroppedFiles 事后取。
let _dropFiles = [];

export function startDropWatching() {
    if (typeof window === "undefined") return;
    window.addEventListener("dragenter", (e) => {
        e.preventDefault();
        _dropState = { ...dropInput(e), text: null };
    });
    window.addEventListener("dragover", (e) => {
        e.preventDefault();
        _dropState = { ...dropInput(e), text: null };
    });
    window.addEventListener("dragleave", (e) => {
        if (_dropState !== null) _dropState = { ...dropInput(e), text: null };
    });
    window.addEventListener("drop", (e) => {
        e.preventDefault();
        _dropFiles = e.dataTransfer.files ? Array.from(e.dataTransfer.files) : [];
        _dropState = {
            ...dropInput(e),
            text: e.dataTransfer.getData("text/plain") || null,
            fileCount: _dropFiles.length, data: dropTransferData(e.dataTransfer),
        };
    });
}

// 取最近一次拖放事件缓存的状态（JSON 字符串 { x, y, text, fileCount }）。未收到事件时返回空串。
export function getDropState() {
    return _dropState ? JSON.stringify(_dropState) : "";
}

// 把最近一次 drop 拖入的文件读出来，回调收一段 JSON：[{"name":"a.png","base64":"..."}]。
// 没有文件时回调 "[]"。
// 与 readFileAsBase64 同一条路（含分块拼串、以及用 base64 而不是 Uint8Array 的理由）——
// 差别只在于这里一次读整批：拖进来的文件在 drop 那一刻已经确定要交给应用，
// 不像文件选择那样 C# 侧可能只想拿个名字。
// 读失败交 base64: null（不是 ""）—— 空串是"文件本来就是空的"，两者不能混：
// C# 侧对 null 丢掉整个条目，对空串照收。
// 注意：内容是整份读进内存的，这是"浏览器给不了路径"的必然代价。
export function readDroppedFiles(callback) {
    const files = _dropFiles || [];
    _dropFiles = [];   // 取走即清，下一轮拖放不会复用到上一轮的残留
    if (files.length === 0) { callback("[]"); return; }

    Promise.all(files.map((file) => new Promise((resolve) => {
        const reader = new FileReader();
        reader.onerror = () => resolve({ name: file.name, base64: null });
        reader.onload = () => {
            try {
                const bytes = new Uint8Array(reader.result);
                let binary = "";
                const chunk = 0x8000;
                for (let i = 0; i < bytes.length; i += chunk) {
                    binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunk));
                }
                resolve({ name: file.name, base64: btoa(binary) });
            } catch (e) {
                resolve({ name: file.name, base64: null });
            }
        };
        reader.readAsArrayBuffer(file);
    }))).then((entries) => callback(JSON.stringify(entries)));
}
// A font is usable for synchronous measurement only after the browser reports it
// loaded. Never retain the synchronous .NET MemoryView or publish a pending face.
export function registerFont(alias, bytes, bold, italic) {
    if (typeof FontFace === 'undefined' || !globalThis.document?.fonts) return false;
    try {
        const length = bytes?.byteLength ?? (Array.isArray(bytes) ? bytes.length : 0);
        if (!Number.isSafeInteger(length) || length < 12 || length > 32 * 1024 * 1024) return false;
        let source;
        if (ArrayBuffer.isView(bytes) || bytes instanceof ArrayBuffer) {
            // Older byte[] imports already supply browser-owned typed bytes.
            // Keep a subrange as a BufferSource rather than passing its whole buffer.
            source = bytes;
        } else if (typeof bytes.copyTo === 'function') {
            source = new Uint8Array(length);
            bytes.copyTo(source);
        } else if (Array.isArray(bytes)) source = new Uint8Array(bytes);
        else return false;
        const font = new FontFace(alias, source,
            { weight: String(typeof bold === 'boolean' ? (bold ? 700 : 400) : bold), style: italic ? 'italic' : 'normal' });
        // Invalid binary fonts can reject loaded even when the constructor did
        // not throw. A rejected/pending face never enters the measured family list.
        font.loaded?.catch(() => {});
        if (font.status !== 'loaded') return false;
        document.fonts.add(font);
        return true;
    } catch { return false; }
}
// Keep the popup call synchronous: awaiting first loses browser transient user activation.
export function openExternalUri(target) {
    if (!globalThis.navigator?.userActivation?.isActive) return 5; // UserActionRequired
    try {
        const url = new URL(target);
        if (['javascript:', 'data:', 'vbscript:', 'file:'].includes(url.protocol)) return 3;
        const opened = globalThis.window.open(url.href, '_blank');
        if (!opened) return 5;
        opened.opener = null;
        return 0; // Accepted is not evidence a custom-protocol handler exists.
    } catch { return 6; }
}

// One lease per application; browser preference changes never touch document input language.
const systemLanguageWatches = new Map();
let nextSystemLanguageWatch = 1;
export function getSystemLanguage() { return navigator.languages?.[0] || navigator.language || ""; }
export function watchSystemLanguage(callback) {
    const id = nextSystemLanguageWatch++;
    const lease = { active: true };
    lease.refresh = () => { if (lease.active) callback(); };
    lease.visible = () => { if (document.visibilityState === "visible") lease.refresh(); };
    systemLanguageWatches.set(id, lease);
    try {
        window.addEventListener("languagechange", lease.refresh);
        window.addEventListener("pageshow", lease.refresh);
        document.addEventListener("visibilitychange", lease.visible);
        return id;
    } catch (error) { unwatchSystemLanguage(id); throw error; }
}
export function unwatchSystemLanguage(id) {
    const lease = systemLanguageWatches.get(id); if (!lease) return;
    lease.active = false; systemLanguageWatches.delete(id);
    try { window.removeEventListener("languagechange", lease.refresh); }
    finally { try { window.removeEventListener("pageshow", lease.refresh); }
        finally { document.removeEventListener("visibilitychange", lease.visible); } }
}

export function clipboardWriteNativeData(formats, values) {
    try {
        if (!usesNativeTextClipboard() || !formats.length || formats.length > 32 || formats.length !== values.length ||
            !formats.every(format => clipboardTextFormats.includes(format))) return false;
        const decoder = new TextDecoder("utf-8", {fatal:true, ignoreBOM:true});
        const contents = {};
        let total = 0;
        for (let i = 0; i < formats.length; i++) {
            const bytes = Uint8Array.from(atob(values[i]), character => character.charCodeAt(0));
            total += bytes.length;
            if (total > clipboardByteLimit) return false;
            contents[formats[i]] = decoder.decode(bytes);
        }
        return writeNativeClipboard(contents["text/plain"], contents["text/html"]);
    } catch { return false; }
}

// One ClipboardItem holds all representations. Custom formats use the browser's
// web-custom format namespace. Unsupported representations reject atomically.
export async function clipboardWriteData(formats, values, png = null) {
    try { return await publishClipboardData(formats, values, png); }
    catch { return false; }
}

async function publishClipboardData(formats, values, png) {
    if (!formats.length || formats.length > 32 || formats.length !== values.length) return false;
    if (!png && usesNativeTextClipboard() && formats.every(format => clipboardTextFormats.includes(format)))
        return clipboardWriteNativeData(formats, values);
    if (!navigator.clipboard?.write || typeof ClipboardItem === "undefined") return false;
    const item = {}; let total = 0;
    for (let i = 0; i < formats.length; i++) {
        const format = formats[i];
        const standard = ["text/plain", "text/html", "image/png"].includes(format);
        const native = standard ? format : "web " + format;
        if (ClipboardItem.supports && !ClipboardItem.supports(native)) return false;
        const bytes = Uint8Array.from(atob(values[i]), c => c.charCodeAt(0)); total += bytes.length;
        if (total > 16 * 1024 * 1024) return false;
        item[native] = new Blob([bytes], { type: format });
    }
    if (png) {
        if (item["image/png"]) return false;
        item["image/png"] = png;
    }
    await navigator.clipboard.write([new ClipboardItem(item)]); return true;
}
function transferBase64(bytes) {
    let text = "";
    for (let i = 0; i < bytes.length; i += 8192) text += String.fromCharCode(...bytes.subarray(i, i + 8192));
    return btoa(text);
}
export function clipboardReadNativeData(formats) {
    try {
        if (!usesNativeTextClipboard() || formats.length > 32 || !formats.some(format => clipboardTextFormats.includes(format))) return null;
        const transfer = readNativeClipboard();
        if (!transfer) return null;
        const result = {}, encoder = new TextEncoder();
        let total = 0;
        for (const [index, format] of clipboardTextFormats.entries()) {
            if (!transfer[index] || !formats.includes(format)) continue;
            const bytes = encoder.encode(transfer[index]);
            total += bytes.length;
            if (total > clipboardByteLimit) return null;
            result[format] = transferBase64(bytes);
        }
        return Object.keys(result).length > 0 ? JSON.stringify(result) : null;
    } catch { return null; }
}

export async function clipboardReadData(formats, captured = null) {
    try {
        if (formats.length > 32) return null;
        if (!captured && usesNativeTextClipboard() && formats.some(format => clipboardTextFormats.includes(format)))
            return clipboardReadNativeData(formats);
        if (!navigator.clipboard?.read) return null;
        const items = captured ?? await navigator.clipboard.read(); if (!items.length) return null;
        const item = items[0]; const result = {}; let total = 0;
        for (const format of formats) {
            const native = item.types.includes(format) ? format : item.types.includes("web " + format) ? "web " + format : null;
            if (!native) continue;
            const blob = await item.getType(native); total += blob.size;
            if (total > 16 * 1024 * 1024) return null;
            result[format] = transferBase64(new Uint8Array(await blob.arrayBuffer()));
        }
        return JSON.stringify(result);
    } catch { return null; }
}
function dropTransferData(transfer) {
    // HTML5 DataTransfer is string-only. The explicit envelope preserves binary
    // alternatives between Mxui windows; standard text/HTML remain interoperable.
    const envelope = transfer.getData("application/vnd.mxui.transfer+json");
    if (envelope && envelope.length <= 24 * 1024 * 1024) {
        try {
            const parsed = JSON.parse(envelope);
            if (parsed.version === 1 && parsed.formats && Object.keys(parsed.formats).length <= 32) {
                let bytes = 0;
                for (const value of Object.values(parsed.formats)) { if (typeof value !== "string") throw Error("Invalid transfer"); bytes += atob(value).length; }
                if (bytes <= 16 * 1024 * 1024) return parsed.formats;
            }
        } catch { /* Other available representations may still be imported. */ }
    }
    const result = {}; let total = 0;
    for (const format of Array.from(transfer.types).filter(f => f.includes("/") && f !== "application/vnd.mxui.transfer+json").slice(0, 32)) {
        const bytes = new TextEncoder().encode(transfer.getData(format)); total += bytes.length;
        if (total > 16 * 1024 * 1024) return {};
        result[format] = transferBase64(bytes);
    }
    return result;
}

const _dragSources = new Map();
// These are owned JS references held by the import batch. No file content is read
// at drop time, and a later drop cannot replace a retained batch's Blob references.
export function captureDroppedFileImports() {
    const files = _dropFiles; _dropFiles = [];
    if (files.length > 128) throw Error("Too many imported files");
    return files;
}
export async function clipboardReadFileImports() {
    try {
        const result = [];
        for (const item of await navigator.clipboard.read()) for (const type of item.types) {
            if (type === "text/uri-list" || type === "web text/uri-list") {
                const text = await (await item.getType(type)).text();
                result.uriList = (result.uriList || "") + text + "\r\n";
                if (result.uriList.length > 65536) return null;
                continue;
            }
            if (type.startsWith("text/") || type.startsWith("web ")) continue;
            if (result.length === 128) return null;
            const blob = await item.getType(type);
            result.push({ blob, type, size: blob.size, name: "clipboard-" + (result.length + 1) + (type === "image/png" ? ".png" : "") });
        }
        return result;
    } catch { return null; }
}
export async function readImportFileChunk(file, offset, length) {
    if (!Number.isSafeInteger(offset) || offset < 0 || !Number.isInteger(length) || length < 0 || length > 65536) throw Error("Invalid import read");
    const blob = file.blob || file;
    return transferBase64(new Uint8Array(await blob.slice(offset, offset + length).arrayBuffer()));
}
let _dragSourceId = 1;
export function bindDragSource(view, prepare, started, ended) {
    const id = _dragSourceId++; const wasDraggable = view.draggable;
    let ghost = null, active = false, armed = null;
    const clear = () => { ghost?.remove(); ghost = null; };
    const finish = copy => { clear(); if (active) { active = false; ended(copy); } };
    const arm = event => {
        if (active || event.button !== 0) return;
        const bounds = view.getBoundingClientRect();
        const modifiers = event.pointerType && event.pointerType !== "mouse" ? -1 :
            (event.ctrlKey ? 1 : 0) | (event.shiftKey ? 2 : 0) | (event.altKey ? 4 : 0) | (event.metaKey ? 8 : 0);
        try { armed = prepare(event.clientX - bounds.left, event.clientY - bounds.top, modifiers); } catch { armed = null; }
        view.draggable = !!armed;
    };
    const release = () => { if (!active) { const pending = armed; armed = null; view.draggable = false; if (pending) ended(false); } };
    const start = event => {
        try {
            const value = armed; armed = null;
            if (!value || !event.dataTransfer) { event.preventDefault(); if (value) ended(false); return; }
            const packet = JSON.parse(value); const formats = Object.entries(packet.formats || {});
            const files = packet.files || [];
            if ((!formats.length && !files.length) || formats.length > 32 || files.length > 128) throw Error("Invalid transfer");
            const decoder = new TextDecoder("utf-8", { fatal: true }); let total = 0;
            const representations = [];
            for (const [format, encoded] of formats) {
                const bytes = Uint8Array.from(atob(encoded), c => c.charCodeAt(0)); total += bytes.length;
                if (total > 16 * 1024 * 1024) throw Error("Transfer budget");
                try { representations.push([format, decoder.decode(bytes)]); } catch { /* Binary stays in the explicit envelope. */ }
            }
            event.dataTransfer.effectAllowed = "copy";
            event.dataTransfer.setData("application/vnd.mxui.transfer+json", JSON.stringify({ version: 1, formats: packet.formats }));
            for (const [format, text] of representations) event.dataTransfer.setData(format, text);
            for (const file of files) {
                if (typeof file.name !== "string" || !file.name.length || file.name.length > 4096 || /[\\/\x00-\x1f]/.test(file.name)) throw Error("Invalid file name");
                const bytes = Uint8Array.from(atob(file.bytes), c => c.charCodeAt(0)); total += bytes.length;
                if (total > 16 * 1024 * 1024) throw Error("Transfer budget");
                if (!event.dataTransfer.items?.add(new File([bytes], file.name, { type: file.type || "application/octet-stream" }))) throw Error("File drag unavailable");
            }
            const preview = packet.preview || {};
            if (preview.pixels) {
                if (!(preview.width > 0 && preview.width <= 1024 && preview.height > 0 && preview.height <= 1024)) throw Error("Preview budget");
                const bytes = Uint8ClampedArray.from(atob(preview.pixels), c => c.charCodeAt(0));
                if (bytes.length !== preview.width * preview.height * 4) throw Error("Invalid pixels");
                ghost = document.createElement("canvas"); ghost.width = preview.width; ghost.height = preview.height;
                ghost.getContext("2d").putImageData(new ImageData(bytes, preview.width, preview.height), 0, 0);
            } else {
                ghost = document.createElement("div"); ghost.textContent = preview.label || "Copy";
                Object.assign(ghost.style, { color: preview.foreground, background: preview.background, border: "1px solid " + preview.border,
                    padding: "8px 12px", borderRadius: "6px", maxWidth: "300px", whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis", font: "14px sans-serif" });
            }
            Object.assign(ghost.style, { position: "fixed", left: "0", top: "0", pointerEvents: "none", zIndex: "2147483647" });
            document.body.appendChild(ghost); event.dataTransfer.setDragImage(ghost, 0, 0);
            active = true; if (!started()) throw Error("Source retired");
            // setDragImage snapshots the element during this native event. Hide
            // its DOM copy on the following task; it is not an overlay at (0,0).
            setTimeout(() => { if (active && ghost) ghost.style.left = "-10000px"; }, 0);
        } catch { event.preventDefault(); if (!active) ended(false); finish(false); }
    };
    const end = event => { finish(event.dataTransfer?.dropEffect === "copy"); view.draggable = false; };
    view.draggable = false; view.addEventListener("pointerdown", arm, true); view.addEventListener("pointerup", release); view.addEventListener("pointercancel", release); view.addEventListener("dragstart", start); view.addEventListener("dragend", end);
    _dragSources.set(id, () => {
        view.removeEventListener("pointerdown", arm, true); view.removeEventListener("pointerup", release); view.removeEventListener("pointercancel", release);
        view.removeEventListener("dragstart", start); view.removeEventListener("dragend", end); view.draggable = wasDraggable; armed = null; finish(false);
    });
    return id;
}
export function unbindDragSource(id) { const dispose = _dragSources.get(id); _dragSources.delete(id); dispose?.(); }
// A submitted request is not a visibility observation. Keep editing focus intact.
export function softKeyboardCapabilities() {
    return globalThis.isSecureContext && globalThis.navigator?.virtualKeyboard ? 7 : 0;
}
export function setSoftKeyboardVisible(element, visible) {
    if (!softKeyboardCapabilities()) return 0;
    if (!element?.isConnected || document.activeElement !== element || !element.matches('input,textarea,[contenteditable]')) return 1;
    if (visible && (element.readOnly || element.disabled || element.inputMode === 'none' || element.isContentEditable && element.virtualKeyboardPolicy !== 'manual')) return 2;
    if (visible && !navigator.userActivation?.hasBeenActive) return 2;
    try { if (visible) navigator.virtualKeyboard.show(); else navigator.virtualKeyboard.hide(); return 3; }
    catch { return 2; }
}

// execCommand targets the document's current editor. Never redirect another editor's undo or clipboard.
export function selectTextRange(el, start, end, backward) {
    el.setSelectionRange(start, end, backward ? 'backward' : 'forward');
}
// Keep the browser's undo transaction. On input methods the composition range
// belongs to the IME until compositionend, even if intermediate input events fire.
export function onTextEdit(el, convert, commit) {
    const controller = new AbortController();
    const options = { signal: controller.signal };
    let composing = false, inserting = false, before = "";
    let nativeComposition = false, finishing = false;
    const doc = el.ownerDocument;
    const edit = (command, value) => {
        if (doc.activeElement !== el || !doc.execCommand) return false;
        try { return doc.execCommand(command, false, value); }
        catch { return false; }
    };
    el.addEventListener("compositionstart", e => {
        composing = true;
        nativeComposition = e.isTrusted;
        before = el.value;
    }, options);
    // A replacement range may differ from both the selection and the final event data.
    const projected = () => convert(before, el.value, el.selectionEnd ?? el.value.length);
    el.addEventListener("compositionend", () => {
        finishing = true;
        delete el.mxuiCasingPreview;
        const value = el.value;
        const converted = projected();
        if (converted !== value) {
            const caret = el.selectionEnd;
            let start = 0, tail = 0;
            while (start < before.length && before[start] === converted[start]) start++;
            while (tail < Math.min(before.length, converted.length) - start &&
                before[before.length - tail - 1] === converted[converted.length - tail - 1]) tail++;
            const replacement = converted.slice(start, converted.length - tail);
            // Replace the IME transaction so one undo restores the original text.
            if (nativeComposition && edit("undo")) {
                if (el.value === before) {
                    el.setSelectionRange(start, before.length - tail);
                    inserting = true;
                    try { edit("insertText", replacement); }
                    finally { inserting = false; }
                } else edit("redo");
            }
            if (el.value !== converted && (el.value === value || el.value === before))
                el.setRangeText(converted, 0, el.value.length, "end");
            if (el.value === converted) el.setSelectionRange(caret, caret);
        }
        before = "";
        nativeComposition = false;
        composing = finishing = false;
        if (el.value !== value) commit(el.value);
    }, options);
    el.addEventListener("beforeinput", e => {
        if (inserting || composing || e.isComposing || !e.cancelable || !e.inputType?.startsWith("insert")) return;
        const raw = e.data ?? e.dataTransfer?.getData("text/plain");
        if (!raw) return;
        const converted = convert("", raw, raw.length);
        if (converted === raw) return;
        inserting = true;
        try {
            // A paste is a distinct undo unit. End Chromium's typing group
            // without moving the selection or changing the value.
            const paste = e.inputType === "insertFromPaste" || e.inputType === "insertFromDrop";
            if (paste) el.setRangeText("", el.selectionStart, el.selectionStart, "preserve");
            if (edit("insertText", converted)) {
                e.preventDefault();
                if (paste) el.setRangeText("", el.selectionStart, el.selectionStart, "preserve");
            } else {
                const room = el.maxLength < 0 ? converted.length :
                    Math.max(0, el.maxLength - el.value.length + el.selectionEnd - el.selectionStart);
                const text = converted.slice(0, room).replace(/[\uD800-\uDBFF]$/, "");
                e.preventDefault();
                if (text) {
                    el.setRangeText(text, el.selectionStart, el.selectionEnd, "end");
                    commit(el.value);
                }
            }
        } finally { inserting = false; }
    }, options);
    const handler = e => {
        if (finishing) return;
        const value = el.value;
        if (composing) {
            // Report each native input, but leave the DOM and its marked range to the IME.
            el.mxuiCasingPreview = projected();
            commit(el.mxuiCasingPreview);
            return;
        }
        commit(value);
    };
    el.addEventListener("input", handler, options);
    const handle = _nextHandle++;
    _listeners.set(handle, { el, type: "input", handler, controller });
    return handle;
}

export function editText(el, command, value, query) {
    const doc = el.ownerDocument;
    if (doc.activeElement !== el || !doc.execCommand) return -1;
    try {
        if (query) return doc.queryCommandEnabled(command) ? 1 : 0;
        if (command === 'insertText') {
            const room = el.maxLength < 0 ? value.length :
                Math.max(0, el.maxLength - el.value.length + el.selectionEnd - el.selectionStart);
            if (room < value.length) value = value.slice(0, room).replace(/[\uD800-\uDBFF]$/, '');
            if (!value) {
                if (el.selectionStart === el.selectionEnd) return 1;
                command = 'delete';
            }
        }
        return doc.execCommand(command, false, value) ? 1 : -1;
    } catch { return -1; }
}

// A snapshot never combines multiple browser reads or different ClipboardItems.
export async function clipboardReadSnapshot(formats) {
    if (!navigator.clipboard?.read) return "Unsupported";
    try {
        const [item] = await navigator.clipboard.read();
        if (!item) return "NoMatch";
        const data = await clipboardReadData(formats, [item]);
        if (data === null) return "Failed";
        const image = await clipboardReadImage([item]);
        if (image === null && item.types.includes("image/png")) return "Failed";
        return JSON.stringify({data, image});
    } catch (e) {
        return e.name === "NotAllowedError" ? "AccessDenied" : "Failed";
    }
}

export async function clipboardWriteSnapshot(formats, values, width, height, rgba) {
    return await clipboardWriteSnapshotStatus(formats, values, width, height, rgba) === "Success";
}

export async function clipboardWriteSnapshotStatus(formats, values, width, height, rgba) {
    if (!navigator.clipboard?.write || typeof ClipboardItem === "undefined" || formats.includes("image/png"))
        return "Unsupported";
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const ctx = canvas.getContext("2d");
    const image = ctx.createImageData(width, height);
    image.data.set(rgba);
    ctx.putImageData(image, 0, 0);
    // Supply a promise so the write starts inside the original user gesture.
    const png = new Promise((resolve, reject) => canvas.toBlob(blob =>
        blob ? resolve(blob) : reject(new Error("PNG encoding failed")), "image/png"));
    png.catch(() => {});
    try {
        return await publishClipboardData(formats, values, png) ? "Success" : "Failed";
    } catch (error) {
        return error.name === "NotAllowedError" ? "AccessDenied" : "Failed";
    }
}

// Yield a browser task, not just a microtask. Leave normal dispatcher Post inline.
export function postBackground(callback) {
    if (globalThis.scheduler?.postTask) {
        globalThis.scheduler.postTask(() => callback(), { priority: "background" });
        return;
    }
    const channel = new MessageChannel();
    channel.port1.onmessage = () => {
        channel.port1.close();
        channel.port2.close();
        callback();
    };
    channel.port2.postMessage(null);
}

export function resolveImageUrl(url) { return new URL(url, document.baseURI).href; }

// Read the intrinsic dimensions before requesting a decoded bitmap or a canvas.
// The image retains its resource after the temporary URL is revoked.
export async function openEncodedImage(bytes) {
    const url = URL.createObjectURL(new Blob([bytes]));
    try { return await openNativeImage(url); }
    finally { URL.revokeObjectURL(url); }
}

export function openNativeImage(url) {
    return new Promise(resolve => {
        const image = new Image();
        function finish(result) {
            image.onload = image.onerror = null;
            resolve(result);
        }
        image.onload = () => finish(image);
        image.onerror = () => finish(null);
        image.src = url;
    });
}

export function showNativeImage(host, image) {
    if (!image) {
        host.replaceChildren();
        return;
    }
    image.style.cssText = "display:block;width:100%;height:100%;object-fit:inherit";
    host.replaceChildren(image);
}

export async function decodeImageBitmap(image) {
    try {
        return await createImageBitmap(image, { imageOrientation: "from-image", premultiplyAlpha: "none" });
    } catch (error) {
        // A truncated file can expose its dimensions but fail pixel decoding.
        if (error.name === "InvalidStateError") return null;
        throw error;
    }
}

export function readImageBitmap(bitmap, destination) {
    const { width, height } = bitmap;
    const canvas = typeof OffscreenCanvas === "function" ? new OffscreenCanvas(width, height) : document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext("2d", { willReadFrequently: true });
    context.drawImage(bitmap, 0, 0);
    destination.set(new Uint8Array(context.getImageData(0, 0, width, height).data.buffer));
}

export function closeImageBitmap(bitmap) { bitmap.close(); }
