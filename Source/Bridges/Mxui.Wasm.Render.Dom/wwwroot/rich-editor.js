export function richRunStyle(family, size, weight, style, color, decoration, align) {
    const lines = decoration.split(' ');
    const raised = lines.includes('baseline');
    return {fontFamily:family,fontSize:size,fontWeight:weight,fontStyle:style,color,
        textDecorationLine:raised ? lines.map(line => line === 'baseline' ? 'underline' : line).join(' ') : decoration,
        textUnderlineOffset:raised ? '-0.1em' : '',verticalAlign:align || ''};
}

function fontTypography([stretch, spacing, features]) {
    return {fontStretch:stretch || '',letterSpacing:spacing || '',fontFeatureSettings:features || ''};
}

export function richInlineStyle(width, height, descent, align) {
    return {display:'inline-block',position:'relative',overflow:'hidden',width:width+'px',
        height:height+'px',fontSize:'0',color:'transparent',verticalAlign:align || descent+'px'};
}

// Keep discretionary breaks in the same text node as the word. WebKit
// does not draw a soft hyphen at a break when it is in a separate span.
function projectBreaks(text, markers) {
    if (!markers) return {text, offsets:[]};
    const offsets = [];
    let after = 0, visible = '';
    for (const marker of markers.split(',')) {
        const at = Number(marker.slice(0,-1));
        visible += text.slice(after,at);
        offsets.push(visible.length);
        visible += marker.endsWith('h') ? '\u00AD' : '\u200B';
        after = at;
    }
    return {text:visible+text.slice(after), offsets};
}

function sourceOffset(raw, offsets) {
    let result = raw;
    for (const marker of offsets) {
        if (marker >= raw) break;
        result--;
    }
    return result;
}

function projectedOffset(offset, markers) {
    for (const marker of markers) {
        if (marker > offset) break;
        offset++;
    }
    return offset;
}

const graphemes = typeof Intl.Segmenter === 'function' ? new Intl.Segmenter() : null;

// Use the native line geometry at grapheme boundaries. A first-line probe
// uses normal wrapping, so it cannot create a break inside an unbreakable word.
function lineBoundary(node, finalLine) {
    if (!graphemes || !node?.length) return 0;
    const segments = graphemes.segment(node.data);
    const range = node.ownerDocument.createRange();
    const rectAt = offset => {
        const {index, segment} = segments.containing(offset);
        range.setStart(node, index);
        range.setEnd(node, index + segment.length);
        return [index, segment.length, range.getClientRects()[0]];
    };
    const [last,, end] = rectAt(node.length - 1);
    const [,, start] = rectAt(0);
    if (!start?.height || !end?.height) return 0;
    const above = (a, b) => b.y + b.height / 2 - a.y - a.height / 2 > Math.min(a.height, b.height) / 2;
    if (!above(start,end)) return finalLine ? 0 : node.length;
    const beforeBoundary = rect => finalLine ? above(rect,end) : !above(start,rect);
    let low = 0, high = last;
    while (low < high) {
        const [index, length, rect] = rectAt((low + high) >> 1);
        if (!rect?.height) return 0;
        if (beforeBoundary(rect)) low = index + length;
        else high = index;
    }
    return low;
}

const openingPunctuation = /^[\p{Ps}\p{Pi}]/u;
const closingPunctuation = /^[\p{Pe}\p{Pf}、。，．！？：；｡､.,!?;:]/u;
const hardBreak = /[\r\n\t]/;
const joinsPunctuation = (left, right) => !hardBreak.test(left) && !hardBreak.test(right) &&
    (openingPunctuation.test(left) || closingPunctuation.test(right));

// The browser owns caret motion and preedit. Managed rich text owns the document,
// clipboard formats and undo history.
export function bindRichEditor(entry, submit) {
    const element = entry.element, document = element.ownerDocument;
    const browser = document.defaultView;
    // The Windows WebKit port writes standard formats through the default copy/cut
    // action and exposes the parsed clipboard fragment on beforeinput.
    const nativeClipboard = browser?.navigator.platform === 'Win32' && browser.navigator.vendor === 'Apple Computer, Inc.';
    const listeners = [];
    const inlineRuns = new Map(), runBreaks = new Map(), scaledRuns = new Map(), punctuationGroups = new Map();
    const breaks = [];
    let packet, renderedSource, renderedProjection, selection, submittedSelection, draft, authorizedCut, wrapping, advancedTypography, dirty = true;
    let wrapWidth, reflowFrame = 0;
    const updateWrapWidth = width => {
        if (!Number.isFinite(width) || width <= 0 || Math.abs(width - wrapWidth) < .02) return false;
        wrapWidth = width;
        element.style.setProperty('--mxui-rich-wrap-width', width + 'px');
        return true;
    };
    const reflow = () => {
        if (reflowFrame || !wrapping || !scaledRuns.size) return;
        reflowFrame = browser.requestAnimationFrame(() => {
            reflowFrame = 0;
            if (!wrapping || !scaledRuns.size || entry.composing) return;
            const offsets = document.activeElement === element ? activeSelection() : null;
            const {scrollTop, scrollLeft} = element;
            dirty = true;
            render(packet, inlineInk, wrapping, offsets);
            element.scrollTop = scrollTop;
            element.scrollLeft = scrollLeft;
        });
    };
    const sizeRun = ({box, scale, fullWidth}, advance) => {
        if (!fullWidth && Number.isFinite(advance)) box.style.width = Math.max(0, advance * scale) + 'px';
    };
    // The inner box has the browser's natural advance, including OpenType features.
    // Give its outer box the scaled advance so adjacent text and caret positions agree.
    const resize = browser?.ResizeObserver ? new browser.ResizeObserver(entries => {
        for (const entry of entries) {
            if (entry.target === element) {
                if (updateWrapWidth(entry.contentRect.width)) reflow();
                continue;
            }
            const run = scaledRuns.get(entry.target.parentElement?.parentElement);
            if (run?.ink === entry.target) sizeRun(run, entry.contentRect.width);
        }
    }) : null;
    const listen = (target, name, handler) => {
        target.addEventListener(name, handler);
        listeners.push(() => target.removeEventListener(name, handler));
    };
    const offsetOf = (node, offset) => {
        // WebKit can retain an old child index during a synchronous edit.
        if (offset > (node.length ?? node.childNodes.length)) return null;
        const range = document.createRange();
        range.selectNodeContents(element);
        range.setEnd(node, offset);
        return sourceOffset(range.toString().length, breaks);
    };
    const activeSelection = () => {
        const current = document.getSelection();
        if (!current?.anchorNode || !current.focusNode ||
            !element.contains(current.anchorNode) || !element.contains(current.focusNode)) return null;
        const anchor = offsetOf(current.anchorNode, current.anchorOffset);
        const caret = offsetOf(current.focusNode, current.focusOffset);
        return anchor === null || caret === null ? null : [anchor, caret];
    };
    const paintSelection = offsets => {
        const start = offsets ? Math.min(...offsets) : -1;
        const end = offsets ? Math.max(...offsets) : -1;
        for (const {span, offset} of inlineRuns.values())
            span.toggleAttribute('data-selected', start <= offset && offset < end);
    };
    const publishSelection = () => {
        if (entry.composing || element.disabled || document.activeElement !== element) return;
        const offsets = activeSelection();
        paintSelection(offsets);
        const latest = submittedSelection ?? selection;
        if (!offsets || offsets[0] === latest?.anchor && offsets[1] === latest?.caret) return;
        submittedSelection = {value:selection?.value, anchor:offsets[0], caret:offsets[1]};
        submit('selection', '', ...offsets);
    };
    const pointAt = index => {
        if (index === selection.value.length && element.lastElementChild?.tagName === 'BR')
            return [element, element.childNodes.length - 1];
        let childIndex = 0;
        for (const child of element.children) {
            if (child.contentEditable === 'false') {
                if (index <= 1) return [element, childIndex + index];
                index--;
                childIndex++;
                continue;
            }
            childIndex++;
            const group = punctuationGroups.get(child);
            for (const span of group ? group.line.children : [child]) {
                const node = (scaledRuns.get(span)?.ink ?? span).firstChild;
                if (!node) continue;
                const markers=runBreaks.get(span);
                const length=node.length-(markers?.length??0);
                if(index<=length)return [node,markers?projectedOffset(index,markers):index];
                index-=length;
            }
        }
        return [element, element.childNodes.length];
    };
    const applySelection = (force, positions) => {
        if (!selection || entry.composing || document.activeElement !== element) return;
        const [anchor, caret] = positions ?? [selection.anchor, selection.caret];
        if (!force) {
            const offsets = activeSelection();
            if (offsets?.[0] === anchor && offsets[1] === caret) return;
        }
        document.getSelection().setBaseAndExtent(...pointAt(anchor), ...pointAt(caret));
        paintSelection([anchor, caret]);
    };
    const singleLine = ink => Object.assign(ink.style,{width:'max-content',maxWidth:'',whiteSpace:'pre',overflowWrap:''});
    const splitRun = (run, cut, direction, hyphenate = true) => {
        const {span} = run;
        const text = run.ink.textContent;
        const tail = span.cloneNode(false);
        const remainder = {span:tail,ink:tail,scale:run.scale};
        if (run.box) {
            // Both pieces use the direction resolved before splitting the native paragraph.
            tail.setAttribute('dir', direction);
            remainder.box = run.box.cloneNode(false);
            remainder.ink = run.ink.cloneNode(false);
            remainder.ink.style.unicodeBidi = 'normal';
            remainder.box.appendChild(remainder.ink);
            tail.appendChild(remainder.box);
            span.setAttribute('dir', direction);
            run.ink.style.unicodeBidi = 'normal';
            scaledRuns.set(tail,remainder);
        }
        remainder.ink.textContent = text.slice(cut);
        if (hyphenate && text[cut - 1] === '\u00AD') run.ink.setAttribute('data-mxui-rich-visible-hyphen','');
        run.ink.textContent = text.slice(0,cut);
        const markers = runBreaks.get(span);
        if (markers) {
            runBreaks.set(span,markers.filter(position => position < cut));
            runBreaks.set(tail,markers.filter(position => position >= cut).map(position => position - cut));
        }
        span.after(tail);
        return remainder;
    };
    const groupPunctuation = () => {
        if (!graphemes || !scaledRuns.size) return;
        const runs = [], ranges = [];
        let offset = 0;
        for (const span of element.children) {
            const run = scaledRuns.get(span) ?? {span,ink:span,scale:1};
            const text = run.ink.textContent;
            if (text) {
                runs.push({run,text,start:offset,end:offset+text.length,atomic:span.contentEditable==='false'});
                offset += text.length;
            }
        }

        let previousText;
        for (const right of runs) {
            if (/^[ \u3000]+$/u.test(right.text)) continue;
            const left = previousText;
            previousText = right;
            if (!left || left.atomic || right.atomic) continue;
            const leftEnd = left.text.replace(/[ \u3000]+$/u,'').length;
            const rightStart = right.text.length - right.text.replace(/^[ \u3000]+/u,'').length;
            if (!leftEnd || rightStart === right.text.length ||
                !/[\p{Ps}\p{Pi}\p{M}]$/u.test(left.text.slice(0,leftEnd)) &&
                !closingPunctuation.test(right.text.slice(rightStart))) continue;
            const a = graphemes.segment(left.text), b = graphemes.segment(right.text);
            let last = a.containing(leftEnd-1), first = b.containing(rightStart);
            if (!joinsPunctuation(last.segment,first.segment)) continue;
            while (last.index > 0) {
                let previous = a.containing(last.index-1);
                while (previous.index > 0 && /^[ \u3000]$/u.test(previous.segment)) previous = a.containing(previous.index-1);
                if (!joinsPunctuation(previous.segment,last.segment)) break;
                last = previous;
            }
            let end = first.index + first.segment.length;
            while (end < right.text.length) {
                let next = b.containing(end);
                while (/^[ \u3000]$/u.test(next.segment) && next.index+1 < right.text.length) next = b.containing(next.index+1);
                if (!joinsPunctuation(first.segment,next.segment)) break;
                first = next;
                end = next.index + next.segment.length;
            }
            const start = left.start + last.index, stop = right.start + end;
            const previous = ranges.at(-1);
            if (previous && start < previous.end) {
                previous.start = Math.min(previous.start,start);
                previous.end = stop;
            } else ranges.push({start,end:stop});
        }

        if (!ranges.length) return;
        // Isolate only the joined suffix/prefix. Their styles and logical
        // DOM order remain independent within one breakable inline box.
        const splitAt = (part, at) => {
            const direction = part.run.box ? browser.getComputedStyle(part.run.ink).direction : null;
            const tail = splitRun(part.run,at-part.start,direction,false);
            const end = part.end;
            part.end = at;
            return {run:tail,start:at,end};
        };
        let index = 0;
        for (const range of ranges) {
            while (runs[index].end <= range.start) index++;
            if (runs[index].start < range.start) runs[index] = splitAt(runs[index],range.start);
            const pieces = [];
            while (index < runs.length && runs[index].start < range.end) {
                const part = runs[index];
                if (part.end > range.end) runs[index] = splitAt(part,range.end);
                else index++;
                pieces.push(part.run);
            }
            const span = document.createElement('span'), line = document.createElement('span');
            span.setAttribute('dir','auto');
            span.textContent = pieces.map(run => run.ink.textContent).join('');
            pieces[0].span.before(span);
            // Resolve neutrals against the joined source, independently of
            // the individual styles' embedding spans.
            const direction = browser.getComputedStyle(span).direction;
            span.setAttribute('dir',direction);
            span.setAttribute('data-mxui-rich-punctuation','');
            span.style.unicodeBidi = 'embed';
            Object.assign(line.style,{display:'inline-block',width:'max-content',whiteSpace:'pre'});
            span.replaceChildren(line);
            for (const run of pieces) {
                if (run.box) {
                    if (!/[\p{L}\p{N}]/u.test(run.ink.textContent)) run.span.setAttribute('dir',direction);
                    singleLine(run.ink);
                }
                line.appendChild(run.span);
            }
            punctuationGroups.set(span,{line,pieces});
        }
    };
    const measureRun = (run, wrap) => {
        const style = browser.getComputedStyle(run.ink);
        const advance = parseFloat(style.width);
        const cut = wrap && advance * run.scale >= wrapWidth - .05 ? lineBoundary(run.ink.firstChild, true) : 0;
        return {advance,direction:style.direction,cut};
    };
    const presentRun = (run, advance, direction) => {
        run.ink.style.transformOrigin = direction === 'rtl' ? 'right center' : 'left center';
        sizeRun(run,advance);
        if (!run.fullWidth) resize?.observe(run.ink);
    };
    const fitFirstLine = (run, remaining, direction) => {
        const probe = run.ink.cloneNode(false);
        const text = run.ink.textContent;
        probe.textContent = text;
        Object.assign(probe.style,{position:'absolute',left:'0',top:'0',visibility:'hidden',pointerEvents:'none',
            width:remaining / run.scale + 'px',maxWidth:'none',whiteSpace:'pre-wrap',overflow:'hidden',
            overflowWrap:'normal',unicodeBidi:'normal',direction,transform:'none'});
        run.span.appendChild(probe);
        try {
            // Some fonts change advances when a wrapped prefix is shaped in
            // isolation. Ask the browser for an earlier legal break in that case.
            let width = remaining / run.scale;
            while (width > 0) {
                const cut = lineBoundary(probe.firstChild, false);
                if (!cut || cut === text.length) return null;
                probe.textContent = text.slice(0,cut);
                singleLine(probe);
                if (text[cut - 1] === '\u00AD') probe.setAttribute('data-mxui-rich-visible-hyphen','');
                const advance = parseFloat(browser.getComputedStyle(probe).width);
                if (advance * run.scale <= remaining) return {cut,advance};
                width -= Math.max(1,advance - remaining / run.scale);
                probe.removeAttribute('data-mxui-rich-visible-hyphen');
                probe.textContent = text;
                Object.assign(probe.style,{width:width+'px',maxWidth:'none',whiteSpace:'pre-wrap',overflowWrap:'normal'});
            }
            return null;
        } finally {
            probe.remove();
        }
    };
    const layoutScaledRuns = wrap => {
        if (!scaledRuns.size) return;
        const remainingBefore = span => {
            if (!wrap) return undefined;
            const previous = span.previousElementSibling;
            if (!previous || previous.textContent.endsWith('\n')) return wrapWidth;
            return (punctuationGroups.get(previous) ?? scaledRuns.get(previous))?.remaining;
        };
        const remainingAfter = (remaining, width) => Math.max(0,(width <= remaining ? remaining : wrapWidth) - width);
        // Read ordinary advances and full-width breaks together. Only a run
        // following a known final line needs a narrower native probe.
        const measured = [];
        for (const span of element.children) {
            const group = punctuationGroups.get(span), run = scaledRuns.get(span);
            if (group) measured.push({span,group,pieces:group.pieces.filter(piece=>piece.box).map(piece=>[piece,measureRun(piece,false)])});
            else if (run) measured.push({span,run,initial:measureRun(run,wrap)});
        }
        for (const item of measured) {
            let remaining = remainingBefore(item.span);
            if (item.group) {
                for (const [piece,{advance,direction}] of item.pieces) presentRun(piece,advance,direction);
                const {line} = item.group;
                const width = parseFloat(browser.getComputedStyle(line).width);
                if (width > wrapWidth) {
                    // An exceptionally narrow viewport still lets the pieces
                    // wrap when keeping the complete punctuation group is impossible.
                    Object.assign(line.style,{display:'inline',whiteSpace:'pre-wrap'});
                } else if (remaining !== undefined) item.group.remaining = remainingAfter(remaining,width);
                continue;
            }
            let run = item.run, {advance,direction,cut} = item.initial;
            if (remaining > 0 && advance * run.scale > remaining) {
                const first = fitFirstLine(run,remaining,direction);
                if (first) {
                    const rest = splitRun(run,first.cut,direction);
                    singleLine(run.ink);
                    presentRun(run,first.advance,direction);
                    remaining -= first.advance * run.scale;
                    run = rest;
                    ({advance,direction,cut} = measureRun(run,true));
                }
            }
            if (cut) {
                const tail = splitRun(run,cut,direction);
                // Force the preceding lines to retain the native viewport
                // width, then return the final line to ordinary inline flow.
                run.fullWidth = true;
                run.box.style.width = 'var(--mxui-rich-wrap-width)';
                run.ink.style.width = `calc(var(--mxui-rich-wrap-width) / ${run.scale})`;
                presentRun(run,advance,direction);
                run = tail;
                singleLine(run.ink);
                ({advance,direction} = measureRun(run,false));
                remaining = wrapWidth;
            }
            presentRun(run,advance,direction);
            if (remaining !== undefined) {
                run.remaining = remainingAfter(remaining,advance * run.scale);
            }
        }
    };
    let inlineInk;
    const render = (next, ink = inlineInk, wrap = wrapping, positions = null) => {
        inlineInk = ink;
        if (entry.composing) return;
        if (dirty || next !== packet || wrap !== wrapping) {
            const fragment = document.createDocumentFragment();
            inlineRuns.clear();
            runBreaks.clear();
            resize?.disconnect();
            scaledRuns.clear();
            punctuationGroups.clear();
            breaks.length=0;
            wrapping = wrap;
            let runIndex=0,offset=0,raw=0,language='',baseTypography=[];
            advancedTypography = false;
            const source=[];
            for (const row of next.split('\n')) {
                if (!row) continue;
                if (row.startsWith('@language\t')) { language=decodeURIComponent(row.slice(10)); continue; }
                if (row.startsWith('@font\t')) {
                    baseTypography = row.slice(6).split('\t').map(decodeURIComponent);
                    advancedTypography = true;
                    continue;
                }
                const [text,family,size,weight,style,color,decoration,align,width,height,descent,markers,caps,horizontal,...typography] =
                    row.split('\t').map(decodeURIComponent);
                const scale = Number(horizontal || 1);
                const projection = projectBreaks(text,markers);
                const styleProperties = {...richRunStyle(family,size,weight,style,color,decoration,align),
                    fontVariantCaps:caps||'', ...fontTypography(typography)};
                const [stretch, spacing, features] = typography;
                advancedTypography ||= scale !== 1 || !!(stretch && stretch !== 'normal' ||
                    spacing && spacing !== '0px' || features && features !== 'normal');
                const split = scale === 1 || width ? [projection.text] :
                    projection.text.match(wrap ? /[^ \t\n]+ *| +|[\t\n]/gu : /[^\t\n]+|[\t\n]/gu) ?? [];
                let from = 0, nextBreak = 0;
                for (const part of split) {
                    const span = document.createElement('span');
                    const to = from + part.length;
                    const partBreaks = [];
                    while (nextBreak < projection.offsets.length && projection.offsets[nextBreak] < to) {
                        const position = projection.offsets[nextBreak++];
                        partBreaks.push(position - from);
                        breaks.push(raw + position);
                    }
                    if (partBreaks.length) {
                        runBreaks.set(span,partBreaks);
                        span.setAttribute('data-mxui-rich-editor-breaks','');
                    }
                    if (width) {
                        span.textContent = part;
                        span.setAttribute('data-mxui-dom-rich-inline','');
                        span.contentEditable = 'false';
                        Object.assign(span.style,styleProperties,richInlineStyle(width,height,descent,align));
                        inlineRuns.set(runIndex,{span,offset});
                        const visual=ink?.get(runIndex)?.element;
                        if(visual)span.appendChild(visual);
                    } else if (scale !== 1 && part !== '\n' && part !== '\t') {
                        const box = document.createElement('span');
                        const textBox = document.createElement('span');
                        textBox.textContent = part;
                        // Give the scaled inline box the direction of its text.
                        // Otherwise bidi would order adjacent boxes as neutral objects.
                        span.setAttribute('dir','auto');
                        span.style.unicodeBidi = 'embed';
                        box.setAttribute('data-mxui-rich-editor-scale',String(scale));
                        Object.assign(box.style,{display:'inline-block',textAlign:'start',verticalAlign:align || '',overflow:'clip'});
                        Object.assign(textBox.style,styleProperties,{display:'inline-block',width:'max-content',
                            // Wrap against the unscaled equivalent of the editor's content width.
                            // Keep the whole word in one text node for shaping and grapheme-safe breaks.
                            maxWidth:wrap ? `calc(var(--mxui-rich-wrap-width, 100vw) / ${scale})` : '',
                            verticalAlign:'baseline',whiteSpace:wrap ? 'pre-wrap' : 'pre',
                            overflowWrap:wrap ? 'anywhere' : '',unicodeBidi:'plaintext',transform:`scaleX(${scale})`});
                        box.appendChild(textBox);
                        span.appendChild(box);
                        scaledRuns.set(span,{span,box,ink:textBox,scale});
                    } else {
                        span.textContent = part;
                        Object.assign(span.style,styleProperties);
                    }
                    fragment.appendChild(span);
                    from = to;
                }
                source.push(text);
                raw+=projection.text.length;
                runIndex++;
                offset += text.length;
            }
            // A final newline needs a layout-only break to keep the following
            // empty line available as a browser caret position.
            renderedSource=source.join('');
            renderedProjection=fragment.textContent;
            if (renderedSource.endsWith('\n')) {
                const breakElement = document.createElement('br');
                breakElement.setAttribute('aria-hidden','true');
                fragment.appendChild(breakElement);
            }
            Object.assign(element.style,fontTypography(baseTypography));
            element.replaceChildren(fragment);
            element.setAttribute('lang',language);
            if (wrap && scaledRuns.size) {
                // A classic vertical scrollbar takes space from the content box.
                if (wrapWidth === undefined) {
                    const {paddingLeft, paddingRight} = browser.getComputedStyle(element);
                    updateWrapWidth(element.clientWidth - parseFloat(paddingLeft) - parseFloat(paddingRight));
                }
                resize?.observe(element);
            } else if (wrapWidth !== undefined) {
                wrapWidth = undefined;
                element.style.removeProperty('--mxui-rich-wrap-width');
            }
            if (wrap) groupPunctuation();
            layoutScaledRuns(wrap);
            packet = next;
            dirty = false;
            applySelection(true, positions);
        } else {
            // A new frame can change an object's foreground or painting with
            // the same text, dimensions and selection.
            for(const [index,{span}] of inlineRuns) {
                const visual=ink?.get(index)?.element;
                if(visual && visual.parentNode!==span)span.appendChild(visual);
            }
        }
    };
    const replace = (text, anchor, caret) => {
        submit('replace', text, Math.min(anchor, caret), Math.max(anchor, caret));
    };

    listen(document, 'selectionchange', publishSelection);
    if (document.fonts) listen(document.fonts, 'loadingdone', reflow);
    listen(element, 'blur', () => paintSelection(null));
    listen(element, 'keydown', event => {
        if (entry.composing || event.isComposing || event.defaultPrevented) { event.stopPropagation(); return; }
        const commandKey = !!event.ctrlKey !== !!event.metaKey && !event.altKey;
        const key = event.key.toLowerCase();
        if (commandKey && (key === 'z' || key === 'y')) {
            event.preventDefault();
            if (!element.readOnly) submit(key === 'y' || event.shiftKey ? 'redo' : 'undo');
        }
        if (key !== 'tab' && key !== 'escape') event.stopPropagation();
    });
    for (const action of ['copy','cut','paste']) listen(element, action, event => {
        if (element.disabled || (element.readOnly && action !== 'copy') || entry.composing) {
            event.preventDefault();
            return;
        }
        publishSelection();
        if (nativeClipboard && event.isTrusted) {
            if (action === 'paste') return;
            authorizedCut = null;
            const offsets = activeSelection();
            const cut = action === 'cut';
            if (offsets && (advancedTypography || breaks.length || [...inlineRuns.values()].some(({offset}) =>
                Math.min(...offsets) <= offset && offset < Math.max(...offsets)))) {
                event.preventDefault();
                submit(action);
                return;
            }
            if (!offsets || offsets[0] === offsets[1] || !submit('native-' + action)) {
                event.preventDefault();
            } else if (cut) {
                const authorization = {offsets, value:selection?.value};
                authorizedCut = authorization;
                // A cut may copy without producing a deletion event.
                browser.setTimeout(() => { if (authorizedCut === authorization) authorizedCut = null; }, 0);
            }
            return;
        }
        event.preventDefault();
        const transfer = event.isTrusted ? event.clipboardData : null;
        const item = browser.ClipboardItem;
        // Some engines accept HTML and plain text in the clipboard event but reject
        // the custom formats in the asynchronous rich clipboard package.
        const portable = transfer && (!browser.navigator.clipboard?.write || !item ||
            (item.supports && (!item.supports('web text/rtf') ||
                !item.supports('web application/vnd.mxui.richtext+xml'))));
        if (portable) submit('portable-' + action, '', 0, 0, transfer);
        else submit(action);
    });
    listen(element, 'beforeinput', event => {
        if (entry.composing || event.isComposing) return;
        if (element.readOnly || element.disabled) { event.preventDefault(); return; }
        const type = event.inputType;
        if (nativeClipboard && event.isTrusted && type === 'insertFromPaste') {
            event.preventDefault();
            publishSelection();
            if (event.dataTransfer) submit('portable-paste', '', 0, 0, event.dataTransfer);
            return;
        }
        if (nativeClipboard && event.isTrusted && type === 'deleteByCut') {
            event.preventDefault();
            const cut = authorizedCut;
            authorizedCut = null;
            const current = activeSelection();
            if (cut && cut.value === selection?.value && current?.[0] === cut.offsets[0] && current[1] === cut.offsets[1])
                replace('', ...current);
            return;
        }
        const range = event.getTargetRanges?.()[0];
        let offsets = null;
        if (range && element.contains(range.startContainer) && element.contains(range.endContainer)) {
            const start = offsetOf(range.startContainer, range.startOffset);
            const end = offsetOf(range.endContainer, range.endOffset);
            if (start !== null && end !== null) offsets = [start, end];
        }
        if (type === 'insertParagraph' || type === 'insertLineBreak' || type === 'insertText' || type === 'insertReplacementText') {
            event.preventDefault();
            const insertion = type === 'insertReplacementText' ? offsets ?? activeSelection() : activeSelection() ?? offsets;
            if (insertion) replace(type === 'insertParagraph' || type === 'insertLineBreak' ? '\n' : event.data ?? '', ...insertion);
        } else if (type.startsWith('delete') && type !== 'deleteByCut' && type !== 'deleteByDrag') {
            // Older engines can omit the browser-calculated range for deletion.
            // Let them edit and let the input handler report the resulting text.
            if (!offsets || offsets[0] === offsets[1]) {
                if (!breaks.length || !graphemes) return;
                event.preventDefault();
                const current=activeSelection();
                if (!current||!selection) return;
                const [anchor,caret]=current;
                if (anchor!==caret) { replace('',anchor,caret); return; }
                const backward=type.endsWith('Backward');
                const segment=graphemes.segment(selection.value)
                    .containing(backward?caret-1:caret);
                if (segment) replace('',segment.index,segment.index+segment.segment.length);
                return;
            }
            event.preventDefault();
            replace('', ...offsets);
        } else {
            event.preventDefault();
            if (type === 'historyUndo' || type === 'historyRedo') submit(type === 'historyUndo' ? 'undo' : 'redo');
        }
    });
    listen(element, 'input', event => {
        if (entry.composing || event.isComposing || element.readOnly || element.disabled) return;
        if (!selection) return;
        const offsets = activeSelection();
        dirty = true;
        // All committed edits of projected runs went through beforeinput.
        // Recover an unexpected browser mutation without exporting marker text.
        if (breaks.length) { render(packet); return; }
        submit('text', element.textContent, offsets?.[1] ?? element.textContent.length);
    });
    listen(element, 'compositionstart', () => {
        if (element.disabled || element.readOnly) return;
        const offsets = activeSelection();
        draft = offsets && selection ? {value:selection.value, offsets} : null;
        entry.composing = true;
    });
    listen(element, 'compositionend', event => {
        entry.composing = false;
        dirty = true;
        if (event.data && draft && draft.value === selection?.value && !element.disabled && !element.readOnly)
            replace(event.data, ...draft.offsets);
        draft = null;
        if (packet !== undefined) render(packet, inlineInk);
    });

    return {
        sync(value, anchor, caret) {
            const changed = anchor !== selection?.anchor || caret !== selection?.caret || value !== selection?.value;
            const echo = submittedSelection && value === submittedSelection.value &&
                anchor === submittedSelection.anchor && caret === submittedSelection.caret;
            if (changed || echo) submittedSelection = null;
            selection = {value, anchor, caret};
            // A scene acknowledgement can arrive after the next browser drag or key.
            const coherent=breaks.length?renderedSource===value&&renderedProjection===element.textContent:element.textContent===value;
            if (changed && !echo && coherent) applySelection(false);
            const mode = element.disabled || element.readOnly ? 'false' : 'true';
            if (element.contentEditable !== mode) element.contentEditable = mode;
            element.setAttribute('aria-disabled', String(element.disabled));
            element.setAttribute('aria-readonly', String(element.readOnly));
        },
        render,
        restoreSelection() { applySelection(true); },
        dispose() {
            if (reflowFrame) browser.cancelAnimationFrame(reflowFrame);
            resize?.disconnect();
            for (const remove of listeners) remove();
        }
    };
}
