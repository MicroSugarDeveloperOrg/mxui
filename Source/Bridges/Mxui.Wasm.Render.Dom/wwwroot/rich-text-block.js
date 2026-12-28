// Browser positions refer to visible lines. Clipboard and commands use source
// offsets, including skipped hard breaks and the portion hidden by ellipsis.
export function bindRichTextBlock(entry, submit) {
    const {element} = entry, document = element.ownerDocument;
    const browser = document.defaultView;
    const disposers = [];
    let selection, projected, submitted, mouseAnchor = null;
    const listen = (target,type,callback) => {
        target.addEventListener(type,callback);
        disposers.push(() => target.removeEventListener(type,callback));
    };
    const start = line => Number(line.getAttribute('data-mxui-rich-line'));
    const length = line => Number(line.getAttribute('data-mxui-rich-length'));
    const end = line => start(line)+length(line);
    const runs = line => line.querySelectorAll('[data-mxui-rich-run]');
    const offsetOf = (node,index) => {
        if(index>(node.length??node.childNodes.length))return null;
        if(node===element) {
            const next=element.children[index],prior=element.children[index-1];
            return next?start(next):prior?end(prior):0;
        }
        const line=(node.nodeType===1?node:node.parentElement)?.closest('[data-mxui-rich-line]');
        if(line?.parentElement!==element)return null;
        const range=document.createRange();
        range.selectNodeContents(line);
        range.setEnd(node,index);
        return start(line)+Math.min(length(line),range.toString().length);
    };
    const measure = () => {
        const current=document.getSelection();
        if(!current?.anchorNode||!current.focusNode||
            !element.contains(current.anchorNode)||!element.contains(current.focusNode))return null;
        const anchor=offsetOf(current.anchorNode,current.anchorOffset),caret=offsetOf(current.focusNode,current.focusOffset);
        return anchor===null||caret===null?null:[anchor,caret];
    };
    const same = (a,b) => !!a&&!!b&&a[0]===b[0]&&a[1]===b[1];
    const showAtoms = offsets => {
        const first=offsets?Math.min(...offsets):-1,last=offsets?Math.max(...offsets):-1;
        for(const line of element.children) {
            let offset=start(line);
            for(const run of runs(line)) {
                if(run.hasAttribute('data-mxui-dom-rich-inline'))
                    run.toggleAttribute('data-selected',first<=offset&&offset<last);
                offset+=run.textContent.length;
            }
        }
    };
    const pointAt = position => {
        for(const line of element.children) {
            if(position>end(line)&&line.nextElementSibling)continue;
            let index=Math.max(0,Math.min(length(line),position-start(line)));
            for(const run of runs(line)) {
                const count=run.textContent.length;
                if(index<=count) {
                    if(!run.hasAttribute('data-mxui-dom-rich-inline'))return [run.firstChild,index];
                    const parent=run.parentNode;
                    return [parent,Array.prototype.indexOf.call(parent.childNodes,run)+index];
                }
                index-=count;
            }
            return [line,0];
        }
        return [element,0];
    };
    const restoreSelection = () => {
        if(!selection||element.disabled||document.activeElement!==element)return;
        const [anchor,caret]=selection.offsets;
        document.getSelection().setBaseAndExtent(...pointAt(anchor),...pointAt(caret));
        projected=measure();
        showAtoms(projected);
    };
    const publish = () => {
        if(element.disabled||document.activeElement!==element)return;
        const offsets=measure();
        showAtoms(offsets);
        if(!offsets||same(offsets,projected)||same(offsets,submitted??selection?.offsets))return;
        projected=null;
        submitted=offsets;
        submit('selection','',...offsets);
    };
    listen(document,'selectionchange',publish);
    listen(element,'focus',restoreSelection);
    listen(element,'blur',()=>{projected=submitted=mouseAnchor=null;showAtoms(null);});
    // Gecko's default drag across absolutely positioned text boxes can move
    // the anchor to the line boundary. Resolve both endpoints with its DOM
    // caret hit test and retain an ordinary browser Selection for highlighting.
    if(browser?.navigator.userAgent.includes('Firefox/')&&document.caretPositionFromPoint) {
        const mouseOffset = event => {
            const hit=document.caretPositionFromPoint(event.clientX,event.clientY);
            return hit&&element.contains(hit.offsetNode)?offsetOf(hit.offsetNode,hit.offset):null;
        };
        const extendMouseSelection = caret => {
            document.getSelection().setBaseAndExtent(...pointAt(mouseAnchor),...pointAt(caret));
            publish();
        };
        listen(element,'mousedown',event=>{
            if(element.disabled||event.button!==0||event.detail>1||!event.target.closest('[data-mxui-rich-piece]'))return;
            const offset=mouseOffset(event);
            if(offset===null)return;
            const before=event.shiftKey?measure():null;
            event.preventDefault();
            element.focus({preventScroll:true});
            mouseAnchor=before?.[0]??offset;
            extendMouseSelection(offset);
        });
        listen(document,'mousemove',event=>{
            if(mouseAnchor===null)return;
            if(!(event.buttons&1)){mouseAnchor=null;return;}
            const offset=mouseOffset(event);
            if(offset!==null)extendMouseSelection(offset);
        });
        listen(document,'mouseup',event=>{if(event.button===0)mouseAnchor=null;});
    }
    listen(element,'keydown',event=>{
        if(element.disabled||event.isComposing||event.altKey||(!!event.ctrlKey===!!event.metaKey))return;
        const key=event.key.toLowerCase();
        if(key==='a'&&selection) {
            event.preventDefault();
            event.stopPropagation();
            const offsets=[0,selection.value.length];
            selection={value:selection.value,offsets};
            submitted=offsets;
            restoreSelection();
            submit('selection','',...offsets);
        }
        if(key==='c')event.stopPropagation();
    });
    listen(element,'copy',event=>{
        event.preventDefault();
        if(element.disabled)return;
        publish();
        const transfer=event.isTrusted?event.clipboardData:null;
        const nativeClipboard=browser?.navigator.platform==='Win32'&&browser.navigator.vendor==='Apple Computer, Inc.';
        const item=browser?.ClipboardItem;
        const portable=transfer&&!nativeClipboard&&(!browser.navigator.clipboard?.write||!item||
            (item.supports&&(!item.supports('web text/rtf')||!item.supports('web application/vnd.mxui.richtext+xml'))));
        if(portable)submit('portable-copy','',0,0,transfer);
        else submit('copy');
    });
    for(const action of ['cut','paste'])listen(element,action,event=>event.preventDefault());

    return {
        sync(value,anchor,caret) {
            const offsets=[anchor,caret];
            const changed=value!==selection?.value||!same(offsets,selection?.offsets);
            const ack=value===selection?.value&&same(offsets,submitted);
            if(changed||ack)submitted=null;
            selection={value,offsets};
            element.setAttribute('aria-disabled',String(element.disabled));
            element.style.setProperty('--mxui-selection',element.getAttribute('data-mxui-selection')||'Highlight');
            const foreground=element.getAttribute('data-mxui-selection-foreground');
            if(foreground)element.style.setProperty('--mxui-selection-foreground',foreground);
            else element.style.removeProperty('--mxui-selection-foreground');
            const actual=document.activeElement===element?measure():null;
            if(!ack&&(changed||!actual)&&!same(actual,offsets))restoreSelection();
        },
        restoreSelection,
        dispose() { for(const remove of disposers)remove(); }
    };
}
