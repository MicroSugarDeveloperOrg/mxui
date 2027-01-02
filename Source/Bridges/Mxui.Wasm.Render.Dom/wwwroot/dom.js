// Optional retained DOM presenter. The existing module is used only for measured
// layout/geometry; a presented DOM surface never acquires a Canvas or GL context.
import { createMeasuredTextLayout, writeTextLayoutMetrics, getTextGeometryJson,
    disposeTextLayout, notifyFirstFrame, readDoublePacket } from '../Mxui.Wasm.Render/drawing.js';
export { writeTextLayoutMetrics, getTextGeometryJson, disposeTextLayout };
import { templateLayoutNode, disposeTemplateLayouts } from './template-layout.js';
import { bindRichEditor, richRunStyle, richInlineStyle } from './rich-editor.js';
import { bindRichTextBlock } from './rich-text-block.js';
export { createTemplateLayout, updateTemplateLayout, updateTemplateLayoutPaint, measureTemplateLayout, disposeTemplateLayout } from './template-layout.js';

const NS = 'http://www.w3.org/2000/svg';
const hosts = new WeakMap();
const surfaceBridges = new WeakMap();
const axisScrollHandlers = new WeakMap();
const editorScrollHandlers = new WeakMap();
// Only live presentation records, keyed by weak managed popup identities. Hosts
// remove their registrations on disposal; semantic IDs remain surface-local.
const comboHosts = new Map();
// One browser focus can cross a retiring picker surface. Keep the lease only
// until the owner's fresh semantics decides where focus belongs.
let pickerFocusReturn=null;
const insidePicker=(panel,active)=>active===panel.element||!!panel.element.contains?.(active);
function rememberPickerFocus(panel,active=panel?.element.ownerDocument.activeElement) {
    const doc=panel?.element.ownerDocument;
    if(doc&&doc.hasFocus?.()!==false&&insidePicker(panel,active))pickerFocusReturn={panel,doc};
}
const selectComboMode = mode => mode === 'select' || mode === 'multiple-select' || mode === 'tree-select';
const buttonPickerMode = mode => mode === 'color-picker' || mode === 'toolbar-overflow' ||
    mode === 'button-menu' || mode === 'button-flyout';
const pickerTriggerMode = mode => buttonPickerMode(mode) || mode === 'tree-select';
const pickerComboMode = mode => mode === 'date-picker' || mode === 'time-picker' || mode === 'date-range-picker' || pickerTriggerMode(mode);
const diagnostics = { activeSessions: 0, frames: 0, liveNodes: 0, createdNodes: 0,
    removedNodes: 0, changedProperties: 0, submittedPrimitives: 0, lastCommitMs: 0, lastNodes: 0, nativeScrollEvents: 0 };
let nextHost = 0,nextContentEpoch=0;
export function getDiagnostics() { return { ...diagnostics }; }
const base = { position: 'absolute', left: '0px', top: '0px', margin: '0', padding: '0',
    border: '0', boxSizing: 'border-box', pointerEvents: 'none', transformOrigin: '0 0' };
const px = n => `${n}px`;
const matrix = (a,b,c,d,e,f) => `matrix(${a},${b},${c},${d},${e},${f})`;
function alive(s) { if (!s || s.ended) throw new Error('DOM session is closed.'); }
function vnode(tag, style = {}, attrs = {}, text = null, ns = null) {
    return { tag, style: { ...base, ...style }, attrs, text, ns, children: [] };
}
function append(s, node) { alive(s); s.current.children.push(node); return node; }
function group(s, style) {
    const node=append(s,vnode(s.coverage?'g':'div',s.coverage?style:{width:px(s.width),height:px(s.height),...style},{},null,s.coverage?NS:null));
    node.group=true;s.current=node;return node;
}
function hostFor(root) {
    let host = hosts.get(root);
    if (!host) {
        const measure = root.ownerDocument.createElement('canvas');
        // Keep a measurement-only context. No bitmap frame is painted.
        measure.width=measure.height=1;
        const ctx = measure.getContext('2d');
        if (!ctx) throw new Error('Browser font measurement is unavailable.');
        host = { ctx, nodes: [], id: ++nextHost, disposed: false, sessions: 0,
            content:new Map(),contentRecords:0,contentReplays:0,contentEpoch:++nextContentEpoch,contentFrame:0,
            projections:[],projectionRecords:0,projectionReplays:0,richInline:new Map() };
        hosts.set(root, host);
        const fonts=root.ownerDocument.fonts;
        if(fonts?.addEventListener){
            const changed=()=>{host.content.clear();host.contentEpoch=++nextContentEpoch;};
            for(const type of ['loading','loadingdone','loadingerror'])fonts.addEventListener(type,changed);
            host.releaseFonts=()=>{for(const type of ['loading','loadingdone','loadingerror'])fonts.removeEventListener(type,changed);};
        }
        // This subtree still uses Drawing geometry. `hidden` is a scroll
        // container: browser focus/AT scrollIntoView could silently scroll the
        // entire surface, desynchronizing hit tests and the fixed editor peers.
        // `clip` supplies the same viewport clip without a second scroll owner.
        root.style.overflow = 'clip';
    }
    return host;
}
export function begin(root, scaleX, scaleY, width, height, damage) {
    const host = hostFor(root);
    if (host.disposed || host.sessions) throw new Error('DOM host disposed or already drawing.');
    // A font load may enter loading before its queued event is delivered.
    // Invalidate before managed code reads the frame's cache epoch.
    if(root.ownerDocument.fonts?.status==='loading'){host.content.clear();host.contentEpoch=++nextContentEpoch;}
    host.sessions++; diagnostics.activeSessions++;
    const tree = vnode('div');
    return { root, host, ctx: host.ctx, width, height, scaleX,scaleY,tree,current:tree,stack:[],layers:[],controls:[],scrolls:[],ended:false,resource:0,richInline:new Map(),
        usedContent:new Set(),pendingContent:new Map(),contentRecords:0,contentReplays:0,
        contentEpoch:host.contentEpoch,contentFrame:host.contentFrame,
        projections:[],projectionCursor:0,projectionRecords:0,projectionReplays:0 };
}

// Own-ink records are separate from subtree/bitmap caches. They retain no model
// objects and are published/pruned with the successful host frame.
export function beginRetainedContent(s,id,token) {
    alive(s);
    if(!Number.isSafeInteger(id)||id<=0||!Number.isInteger(token))throw new RangeError('Invalid retained content identity.');
    if(s.coverage||s.root.ownerDocument.fonts?.status==='loading')return 0;
    const button=s.controls.at(-1)?.button===true,entry=s.host.content.get(id);
    if(!entry&&s.host.content.size+s.pendingContent.size>=4096)return 0;
    s.usedContent.add(id);
    if(entry&&entry.token===token&&entry.width===s.width&&entry.height===s.height&&
        entry.scaleX===s.scaleX&&entry.scaleY===s.scaleY&&entry.button===button) {
        for(const node of entry.nodes)append(s,node);s.contentReplays++;return 1;
    }
    // Record into a detached virtual container. Its children are inserted directly
    // into the existing projection wrapper, without another DOM element.
    const parent=s.current,node=vnode('div');s.current=node;
    s.layers.push({kind:'content',parent,node,id,token,button,resource:s.resource});s.contentRecords++;
    return 2;
}
function replayRetainedContent(s,id,token) {
    const entry=s.host.content.get(id);
    if(!Number.isSafeInteger(id)||id<=0||!Number.isInteger(token)||!entry||entry.token!==token||
        entry.width!==s.width||entry.height!==s.height||entry.scaleX!==s.scaleX||entry.scaleY!==s.scaleY||
        entry.button!==(s.controls.at(-1)?.button===true)||s.coverage||s.contentEpoch!==s.host.contentEpoch||s.root.ownerDocument.fonts?.status==='loading')
        throw new Error('Invalid DOM retained content reference.');
    s.usedContent.add(id);for(const node of entry.nodes)append(s,node);s.contentReplays++;
}
export function endRetainedContent(s,retain) {
    alive(s);const layer=s.layers.pop();if(layer?.kind!=='content')throw new Error('Unbalanced retained content.');
    s.current=layer.parent;
    if(!layer.node.children.length) {
        return retain&&layer.resource===s.resource?1:0;
    }
    const safe=node=>!node.controlId&&!node.editorSlotId&&!node.tabPanelId&&!node.expanderPanelId&&!node.pickerPanel&&!node.menu&&!node.popupRegion&&!node.currentRoute&&!node.scroll&&!node.externalNode&&!node.templateLayout&&
        node.attrs.id===undefined&&node.attrs.href===undefined&&node.tag!=='img'&&node.tag!=='image'&&
        !String(node.style.backgroundImage??node.style.background??'').includes('url(')&&
        node.style.mixBlendMode===undefined&&node.style.filter===undefined&&node.children.every(safe);
    for(const node of layer.node.children)append(s,node);
    if(retain&&layer.resource===s.resource&&safe(layer.node)) {
        for(const node of layer.node.children)node.retainedContent=true;
        s.pendingContent.set(layer.id,{nodes:layer.node.children,token:layer.token,button:layer.button,
            width:s.width,height:s.height,scaleX:s.scaleX,scaleY:s.scaleY});
        return 2;
    } else s.pendingContent.delete(layer.id);
    return 0;
}
// Drawing still lays out and virtualizes the content. Compensate its already
// applied offset inside a real browser scroll range, without another scrollbar
// or tab stop. Only proven passive input subtrees delegate wheel/pan to the browser.
export function beginNativeScroll(s,id,width,height,extent,offset,ownsInput=false,paintBuffer=0,listBox=false,tree=false) {
    alive(s);
    if (!Number.isSafeInteger(id) || id <= 0 || ![width,height,extent,offset].every(Number.isFinite) ||
        width <= 0 || height <= 0 || extent <= height || extent > 1000000 || offset < 0 || offset > extent-height+.001 ||
        !Number.isFinite(paintBuffer) || paintBuffer < 0 || paintBuffer > Math.min(512,height) || paintBuffer > 0 && !ownsInput)
        throw new RangeError('Invalid DOM native scroll viewport.');
    if(s.controls.some(control=>!control.composite))throw new Error('A scroll viewport cannot be nested inside a native button.');
    const parent=s.current;
    const paintStart=Math.max(0,offset-paintBuffer),paintEnd=Math.min(extent,offset+height+paintBuffer);
    const node=append(s,vnode('div',{width:px(width),height:px(height),overflowX:'hidden',overflowY:'scroll',
        scrollbarWidth:'none',pointerEvents:'auto',touchAction:ownsInput?'pan-y pinch-zoom':'none',overflowAnchor:'none',
        overscrollBehaviorY:listBox||tree?'contain':'auto'},
        {'data-mxui-dom-scroll':String(id),'data-mxui-dom-scroll-input':ownsInput?'browser':'drawing',
            'data-mxui-dom-scroll-kind':tree?'tree':listBox?'listbox':'scrollviewer',
            'data-mxui-dom-scroll-paint-start':String(paintStart),
            'data-mxui-dom-scroll-paint-end':String(paintEnd),tabindex:'-1'}));
    node.key=`scroll:${id}`;node.scroll={root:s.root,id,offset,maximum:extent-height,ownsInput,listBox:listBox||tree};
    node.children.push(vnode('div',{width:px(width),height:px(extent)}));
    const ink=vnode('div',{top:px(offset),width:px(width),height:px(height),overflow:paintBuffer>0?'visible':'clip'});
    node.children.push(ink);
    let content=ink;
    if(paintBuffer>0) {
        // Bound actual source overflow to the logical extent. Generic drawing
        // wrappers can be taller than this viewport; letting those overflow the
        // range would create dead space at the bottom of native scrolling.
        const sourceClip=vnode('div',{top:px(paintStart-offset),width:px(width),height:px(paintEnd-paintStart),overflow:'clip'});
        content=vnode('div',{top:px(offset-paintStart),width:px(width),height:px(height)});
        sourceClip.children.push(content);ink.children.push(sourceClip);
    }
    s.scrolls.push({parent,depth:s.stack.length,layers:s.layers.length,controls:s.controls.length});s.current=content;
}
export function attachAxisScroll(state, submit) {
    axisScrollHandlers.set(state.canvas, submit);
    surfaceBridges.set(state.canvas, state.nativeControlBridge);
}

const maxCssScrollExtent=1_000_000;
function fitsAxis(size, maximum, segmented) {
    return size>0 && maximum>=0 && (size+maximum<=maxCssScrollExtent ||
        segmented && size<=maxCssScrollExtent-1 && size+maximum<=Number.MAX_SAFE_INTEGER);
}

export function beginAxisScroll(s,id,generation,accepted,width,height,maxX,maxY,x,y,ownsInput,rightToLeft,semanticId=0,kind=0) {
    alive(s);
    const spatial=kind===4;
    const virtualized=kind!==1;
    if (![id,generation,accepted,semanticId,kind].every(Number.isSafeInteger) || id <= 0 || generation <= 0 ||
        accepted < 0 || semanticId < 0 || kind < 0 || kind > 9 ||
        ![width,height,maxX,maxY,x,y].every(Number.isFinite) ||
        !fitsAxis(width,maxX,virtualized) || !fitsAxis(height,maxY,virtualized) || maxX+maxY<=0 ||
        x < 0 || y < 0 || x > maxX+.001 || y > maxY+.001)
        throw new RangeError('Invalid DOM two-axis scroll viewport.');
    if (s.controls.some(control=>!control.composite)) throw new Error('A two-axis viewport cannot be nested inside a native button.');
    const horizontalItems=kind===2||kind===3,verticalItems=kind>=5;
    const listBox=kind===3||kind===6||kind===9,tree=kind===7||kind===8,popupViewport=kind===8||kind===9;
    const virtualOrientation=horizontalItems?'horizontal':verticalItems?'vertical':spatial?'spatial':null;
    const windowX=width+maxX>maxCssScrollExtent?maxCssScrollExtent-width:maxX;
    const windowY=height+maxY>maxCssScrollExtent?maxCssScrollExtent-height:maxY;
    const segmentedX=windowX<maxX,segmentedY=windowY<maxY;
    const parent=s.current;
    const node=append(s,vnode('div',{width:px(width),height:px(height),direction:rightToLeft?'rtl':'ltr',
        overflowX:ownsInput&&maxX>0?'scroll':'hidden',overflowY:ownsInput&&maxY>0?'scroll':'hidden',
        scrollbarWidth:'none',pointerEvents:'auto',touchAction:'none',overflowAnchor:'none',overscrollBehavior:'contain'},
        {'data-mxui-dom-scroll':String(id),'data-mxui-dom-scroll-input':ownsInput?'browser':'drawing',
            'data-mxui-dom-scroll-kind':kind===0?'table':tree?'tree':listBox?'listbox':'scrollviewer',
            ...(virtualOrientation?{'data-mxui-dom-virtual-scroll':virtualOrientation}:{}),
            ...(segmentedX||segmentedY?{'data-mxui-dom-segmented-scroll':segmentedX?(segmentedY?'both':'horizontal'):'vertical'}:{}),
            'data-mxui-dom-scroll-axes':maxX>0?(maxY>0?'both':'horizontal'):'vertical',tabindex:'-1',
            ...(semanticId?{role:'region','data-mxui-dom-control':String(semanticId),'data-mxui-dom-control-kind':'scrollviewer'}:{})}));
    node.key='axis-scroll:'+id;
    node.scroll={root:s.root,id,generation,accepted,x,y,maxX,maxY,windowX,windowY,ownsInput,rightToLeft,horizontalItems,popupViewport,axes:true};
    if(semanticId){node.controlId=semanticId;node.controlComposite=true;}
    const extent=vnode('div',{position:'relative',width:px(width+windowX),height:px(height+windowY)});
    // The spacer follows the scroll direction. Its painted children already use physical Drawing coordinates.
    const ink=vnode('div',{position:'sticky',direction:'ltr',width:px(width),height:px(height),overflow:'clip',
        ...(rightToLeft?{left:'auto',right:'0px'}:{})});
    node.children.push(extent);
    extent.children.push(ink);
    s.scrolls.push({parent,depth:s.stack.length,layers:s.layers.length,controls:s.controls.length});
    s.current=ink;
}

export function endNativeScroll(s) {
    alive(s);const scroll=s.scrolls.pop();
    if(!scroll||scroll.depth!==s.stack.length||scroll.layers!==s.layers.length||scroll.controls!==s.controls.length)
        throw new Error('Unbalanced DOM native scroll viewport.');
    s.current=scroll.parent;
}
// Use CSS tracks for the ordinary, realized children of a DrawingUserControl page.
export function beginDisclosureLayout(s,width,height,horizontal,tracks) {
    return beginPageStack(s,width,height,0,horizontal,tracks,true);
}
export function beginPageStack(s,width,height,gap,horizontal,tracks,disclosure=false,interactiveTemplate=false) {
    alive(s);
    if (s.coverage || s.controls.some(control=>control.button) ||
        ![width,height,gap].every(value=>Number.isFinite(value)&&value>=0) ||
        !tracks?.length || tracks.length%6!==0) return false;
    const axis=horizontal?'horizontal':'vertical';
    const node=vnode('div',{width:px(width),height:px(height),display:'flex',
        flexDirection:horizontal?'row':'column',direction:'ltr',gap:px(gap)},
        disclosure?{'data-mxui-dom-disclosure-layout':axis}:interactiveTemplate?
            {'data-mxui-dom-interactive-template':'stack','data-mxui-dom-stack-axis':axis}:{'data-mxui-dom-page-stack':axis});
    const slots=[];
    for(let index=0;index<tracks.length;index+=6) {
        const id=tracks[index],extent=tracks[index+1],x=tracks[index+2],y=tracks[index+3],
            childWidth=tracks[index+4],childHeight=tracks[index+5];
        if(!Number.isSafeInteger(id)||id<=0||![extent,x,y,childWidth,childHeight].every(Number.isFinite)||
            extent<0||childWidth<0||childHeight<0) return false;
        const track=vnode('div',{position:'relative',width:horizontal?px(extent):'100%',
            height:horizontal?'100%':px(extent),flex:'none'}, {'data-mxui-dom-page-track':String(id)});
        track.key='page-track:'+id;
        const slot=vnode('div',{left:px(x),top:px(y),width:px(childWidth),height:px(childHeight)});
        track.children.push(slot);
        node.children.push(track);
        slots.push(slot);
    }
    append(s,node);
    s.layers.push({kind:'interactiveTemplate',node,slots,parent:s.current,depth:s.stack.length});
    return true;
}
export function beginPageWrap(s,width,height,itemGap,lineGap,horizontal,rightToLeft,alignment,items,interactiveTemplate=false) {
    alive(s);
    const nonnegative=value=>Number.isFinite(value)&&value>=0;
    const justification=['flex-start','safe center','safe flex-end'][alignment];
    if (s.coverage||s.controls.some(control=>control.button)||!justification||
        ![width,height,itemGap,lineGap].every(nonnegative)||!items?.length||items.length%7!==0) return false;
    const axis=horizontal?'horizontal':'vertical';
    const node=vnode('div',{width:px(width),height:px(height),display:'flex',flexWrap:'wrap',
        flexDirection:horizontal?'row':'column',direction:rightToLeft?'rtl':'ltr',
        alignItems:'flex-start',alignContent:'flex-start',justifyContent:justification,
        columnGap:px(horizontal?itemGap:lineGap),rowGap:px(horizontal?lineGap:itemGap)},
        interactiveTemplate?{'data-mxui-dom-interactive-template':'wrap'}:{'data-mxui-dom-page-wrap':axis});
    const slots=[];
    for(let index=0;index<items.length;index+=7) {
        const id=items[index],width=items[index+1],height=items[index+2],x=items[index+3],y=items[index+4],
            childWidth=items[index+5],childHeight=items[index+6];
        if(!Number.isSafeInteger(id)||id<=0||!Number.isFinite(x)||!Number.isFinite(y)||
            ![width,height,childWidth,childHeight].every(nonnegative)) return false;
        const item=vnode('div',{position:'relative',width:px(width),height:px(height),flex:'none'},
            {'data-mxui-dom-wrap-item':String(id)});
        item.key='wrap-item:'+id;
        const slot=vnode('div',{left:px(x),top:px(y),width:px(childWidth),height:px(childHeight)});
        item.children.push(slot);node.children.push(item);slots.push(slot);
    }
    append(s,node);
    s.layers.push({kind:'interactiveTemplate',node,slots,parent:s.current,depth:s.stack.length});
    return true;
}
export function beginPageGrid(s,width,height,columnGap,rowGap,rightToLeft,columns,rows,cells,interactiveTemplate=false) {
    const attributes=interactiveTemplate ? {'data-mxui-dom-interactive-template':'grid'} : {'data-mxui-dom-page-grid':''};
    if(!columns?.length||!rows?.length||!columns.every(Number.isFinite)||!rows.every(Number.isFinite))return false;
    const track=value=>value<0?'minmax(0, '+(-value)+'fr)':px(value);
    if(columns.some(value=>value<0)||rows.some(value=>value<0)) attributes['data-mxui-dom-flexible-tracks']='';
    return beginGridLayout(s,width,height,columnGap,rowGap,rightToLeft,columns.length,rows.length,
        Array.from(columns,track).join(' '),Array.from(rows,track).join(' '),cells,attributes);
}
export function beginTableTracks(s,width,height,columns,rows,cells,vertical) {
    return beginResolvedGrid(s,width,height,0,0,false,columns,rows,cells,
        {'data-mxui-dom-table-tracks':vertical?'rows':'columns'});
}
export function beginPageDock(s,width,height,columns,rows,cells) {
    return beginResolvedGrid(s,width,height,0,0,false,columns,rows,cells,{'data-mxui-dom-page-dock':''});
}
export function beginPageRelative(s,width,height,columns,rows,cells) {
    return beginResolvedGrid(s,width,height,0,0,false,columns,rows,cells,{'data-mxui-dom-page-relative':''});
}
export function beginPageUniformGrid(s,width,height,columnGap,rowGap,rightToLeft,columns,rows,cells) {
    // Limit native tracks to a count supported across browser engines. The
    // managed panel can still place larger grids through ordinary drawing.
    const trackLimit=1000;
    if(![columns,rows].every(value=>Number.isInteger(value)&&value>0&&value<=trackLimit)) return false;
    const columnsCss='repeat('+columns+', minmax(0, 1fr))';
    const rowsCss='repeat('+rows+', minmax(0, 1fr))';
    // An explicit row count can be smaller than the visible item count.
    const autoRows=px(Math.max(0,height-rowGap*(rows-1))/rows);
    return beginGridLayout(s,width,height,columnGap,rowGap,rightToLeft,columns,trackLimit,columnsCss,rowsCss,cells,
        {'data-mxui-dom-page-uniform-grid':''},autoRows);
}
export function beginCalendarGrid(s,width,height,columnGap,rowGap,rightToLeft,columns,rows,cells,states,headers,name,mode,multiple) {
    if(!['month','year','decade'].includes(mode)||states?.length!==cells?.length/9)return false;
    const attributes={role:'grid','aria-label':name,'aria-rowcount':String(rows.length),'aria-colcount':String(columns.length),
        'aria-multiselectable':multiple?'true':'false','data-mxui-dom-calendar-grid':mode};
    return beginResolvedGrid(s,width,height,columnGap,rowGap,rightToLeft,columns,rows,cells,attributes,
        {states,headers:headers.split('\t')});
}
function beginResolvedGrid(s,width,height,columnGap,rowGap,rightToLeft,columns,rows,cells,attributes,calendar) {
    const nonnegative=value=>Number.isFinite(value)&&value>=0;
    if(!columns?.length||!rows?.length||!columns.every(nonnegative)||!rows.every(nonnegative)) return false;
    return beginGridLayout(s,width,height,columnGap,rowGap,rightToLeft,columns.length,rows.length,
        Array.from(columns,px).join(' '),Array.from(rows,px).join(' '),cells,attributes,undefined,calendar);
}
function beginGridLayout(s,width,height,columnGap,rowGap,rightToLeft,columnCount,rowLimit,columnsCss,rowsCss,cells,attributes,autoRows,calendar) {
    alive(s);
    const nonnegative=value=>Number.isFinite(value)&&value>=0;
    if(s.coverage||s.controls.some(control=>control.button)||
        ![width,height,columnGap,rowGap].every(nonnegative)||!cells?.length||cells.length%9!==0) return false;
    const node=vnode('div',{width:px(width),height:px(height),display:'grid',
        direction:rightToLeft?'rtl':'ltr',alignContent:'start',justifyContent:'start',
        gridTemplateColumns:columnsCss,gridTemplateRows:rowsCss,columnGap:px(columnGap),rowGap:px(rowGap),
        ...(autoRows===undefined?{}:{gridAutoRows:autoRows})},attributes);
    const slots=[],calendarRows=calendar?new Map():null;
    if(calendar)node.templateLayout=true;
    for(let index=0;index<cells.length;index+=9) {
        const id=cells[index],column=cells[index+1],row=cells[index+2],columnSpan=cells[index+3],rowSpan=cells[index+4],
            x=cells[index+5],y=cells[index+6],childWidth=cells[index+7],childHeight=cells[index+8];
        if (!([id,column,row,columnSpan,rowSpan].every(value=>Number.isSafeInteger(value)&&value>0)) ||
            column+columnSpan-1>columnCount||row+rowSpan-1>rowLimit||
            !Number.isFinite(x)||!Number.isFinite(y)||!nonnegative(childWidth)||!nonnegative(childHeight)) return false;
        const cell=vnode('div',{position:'relative',gridColumn:`${column} / span ${columnSpan}`,gridRow:`${row} / span ${rowSpan}`},
            {'data-mxui-dom-page-cell':String(id)});
        cell.key='page-cell:'+id;
        const slot=vnode('div',{left:px(x),top:px(y),width:px(childWidth),height:px(childHeight)});
        cell.children.push(slot);slots.push(slot);
        if(calendarRows) {
            let rowNode=calendarRows.get(row);
            if(!rowNode) {
                rowNode=vnode('div',{display:'contents'},{role:'row','aria-rowindex':String(row)});
                rowNode.key='calendar-row:'+row;calendarRows.set(row,rowNode);node.children.push(rowNode);
            }
            const state=calendar.states[index/9];
            cell.attrs['aria-colindex']=String(column);
            if(state&16) {
                cell.attrs.role='columnheader';cell.attrs['aria-label']=calendar.headers[column-1];
            } else {
                cell.attrs.role='gridcell';
                cell.attrs['aria-selected']=state&1?'true':'false';
                if(state&2)cell.attrs['aria-current']='date';
                if(state&4)cell.attrs['aria-disabled']='true';
                if(state&8)cell.attrs['data-mxui-dom-outside-month']='';
            }
            rowNode.templateLayout=true;cell.templateLayout=true;rowNode.children.push(cell);
        } else node.children.push(cell);
    }
    append(s,node);
    s.layers.push({kind:'interactiveTemplate',node,slots,parent:s.current,depth:s.stack.length});
    return true;
}
export function beginPageCanvas(s,width,height,positions) {
    alive(s);
    const nonnegative=value=>Number.isFinite(value)&&value>=0;
    if(s.coverage||s.controls.some(control=>control.button)||![width,height].every(nonnegative)||
        !positions?.length||positions.length%6!==0) return false;
    const node=vnode('div',{width:px(width),height:px(height)}, {'data-mxui-dom-page-canvas':''});
    const slots=[];
    for(let index=0;index<positions.length;index+=6) {
        const id=positions[index],x=positions[index+1],y=positions[index+2],childWidth=positions[index+3],
            childHeight=positions[index+4],edges=positions[index+5];
        if(!Number.isSafeInteger(id)||id<=0||!Number.isFinite(x)||!Number.isFinite(y)||
            ![childWidth,childHeight].every(nonnegative)||!Number.isInteger(edges)||edges<0||edges>3) return false;
        const right=(edges&1)!==0,bottom=(edges&2)!==0;
        const slot=vnode('div',{left:right?'auto':px(x),right:right?px(x):'auto',
            top:bottom?'auto':px(y),bottom:bottom?px(y):'auto',width:px(childWidth),height:px(childHeight)},
            {'data-mxui-dom-canvas-item':String(id)});
        slot.key='canvas-item:'+id;
        node.children.push(slot);slots.push(slot);
    }
    append(s,node);
    s.layers.push({kind:'interactiveTemplate',node,slots,parent:s.current,depth:s.stack.length});
    return true;
}
export function beginInteractiveTemplateChild(s,index) {
    alive(s);const layout=s.layers.at(-1);
    const slot=(layout?.slots??layout?.node?.children)?.[index];
    if(layout?.kind!=='interactiveTemplate'||layout.depth!==s.stack.length||!slot)
        throw new Error('Invalid interactive template child.');
    s.layers.push({kind:'interactiveTemplateChild',parent:s.current,depth:s.stack.length});
    s.current=slot;
}
export function endInteractiveTemplateChild(s) {
    alive(s);const child=s.layers.pop();
    if(child?.kind!=='interactiveTemplateChild'||child.depth!==s.stack.length)throw new Error('Unbalanced interactive template child.');
    s.current=child.parent;
}
export function endInteractiveTemplate(s) {
    alive(s);const layout=s.layers.pop();
    if(layout?.kind!=='interactiveTemplate'||layout.depth!==s.stack.length||layout.parent!==s.current)
        throw new Error('Unbalanced interactive template.');
}

export function beginNativeEditor(s,id,width,height,rich=false,left=0,top=0) {
    alive(s);
    if(!Number.isSafeInteger(id)||id<=0||![width,height,left,top].every(Number.isFinite)||width<0||height<0)
        throw new RangeError('Invalid DOM editor slot.');
    if(s.controls.some(control=>control.button))throw new Error('A native editor cannot be nested inside a button.');
    const parent=s.current,node=append(s,vnode('div',{left:px(left),top:px(top),width:px(width),height:px(height)},
        {'data-mxui-dom-editor-slot':String(id)}));
    node.key=`editor:${id}`;node.editorSlotId=id;node.richEditor=rich;
    s.layers.push({kind:'editor',parent,depth:s.stack.length,id});s.current=node;
}
export function endNativeEditor(s) {
    alive(s);const slot=s.layers.pop();
    if(slot?.kind!=='editor'||slot.depth!==s.stack.length)throw new Error('Unbalanced DOM editor slot.');
    s.current=slot.parent;
}
// The shared layout supplies the visible lines and their source offsets.
export function beginRichTextBlock(s,id,width,height,selectable,style,packet) {
    alive(s);
    // Replaying an ancestor's bitmap cache does not republish live block identities.
    if(s.coverage||s.layers.some(layer=>layer.kind==='cache')||s.controls.some(control=>control.button))return false;
    const [fontFamily,fontSize,fontWeight,fontStyle,color,lang,selection,selectionForeground,fontStretch='',letterSpacing='',fontFeatureSettings='']=style.split('\t').map(decodeURIComponent);
    const attrs={'data-mxui-dom-rich-text-block':'',lang};
    if(id>0)Object.assign(attrs,{role:'textbox','aria-readonly':'true','tabindex':'-1',
        'data-mxui-selection':selection,'data-mxui-selection-foreground':selectionForeground});
    const parent=s.current,node=append(s,vnode('div',{width:px(width),height:px(height),
        fontFamily,fontSize,fontWeight,fontStyle,fontStretch,letterSpacing,fontFeatureSettings,color,
        whiteSpace:'pre',userSelect:selectable?'text':'none',
        pointerEvents:selectable?'auto':'none',outline:'none',cursor:selectable?'text':''},attrs));
    if(id>0){node.key='rich-text-block:'+id;node.controlId=id;node.richTextBlock=true;}
    const inks=[];
    const pointerEvents=selectable?'auto':'none';
    let line,piece;
    for(const row of packet.split('\n')){
        if(!row)continue;
        const [kind,...fields]=row.split('\t');
        if(kind==='line'){
            const [start,length,left,top,dir,width,height]=fields;
            line=vnode('div',{left:px(left),top:px(top),width:width===undefined?'max-content':px(width),
                height:height===undefined?'':px(height),whiteSpace:'pre',pointerEvents},
                {'data-mxui-rich-line':start,'data-mxui-rich-length':length,dir});
            line.richTextSource=id>0;
            line.key='line:'+start;
            node.children.push(line);
            piece=null;
            continue;
        }
        if(kind==='piece'){
            const [left,top,width,height,dir,spacing,scale='1',textTransform='']=fields;
            piece=vnode('span',{left:px(left),top:px(top),width:px(Number(width)/Number(scale)),height:px(height),lineHeight:px(height),
                transform:scale==='1'?'':`scaleX(${scale})`,textTransform,
                letterSpacing:px(spacing),unicodeBidi:'isolate',textAlign:'left',pointerEvents},
                {'data-mxui-rich-piece':'',dir});
            piece.richTextSource=id>0;
            line.children.push(piece);
            continue;
        }
        const parent=piece??line;
        const [text,family,size,weight,slant,tint,decoration,align,w,h,descent,,,,stretch,spacing,features]=fields.map(decodeURIComponent);
        const runStyle={position:'static',pointerEvents,...richRunStyle(family,size,weight,slant,tint,decoration,piece?'':align),
            fontStretch:stretch||'',letterSpacing:piece?'':spacing||'',fontFeatureSettings:stretch?features||'normal':''};
        if(kind==='ellipsis'||kind==='hyphen'){
            parent.children.push(vnode('span',{...runStyle,display:'inline-block',userSelect:'none'},
                {['data-mxui-rich-'+kind]:'','aria-hidden':'true'},text));
        }else if(w){
            const atom=vnode('span',{...runStyle,...richInlineStyle(w,h,descent,align),
                ...(piece?{position:'absolute',verticalAlign:''}:{})},
                {'data-mxui-dom-rich-inline':'','data-mxui-rich-run':''});
            atom.richTextSource=id>0;
            atom.children.push(vnode('span',{position:'static'},{},text));
            if(kind==='widget')atom.attrs['data-mxui-rich-widget']='';
            else {
                const ink=vnode('span',{inset:'0'},{'aria-hidden':'true'});
                ink.shadow=true;
                atom.children.push(ink);
                inks.push(ink);
            }
            parent.children.push(atom);
        }else {
            const run=vnode('span',runStyle,{'data-mxui-rich-run':''},text);
            run.richTextSource=id>0;
            parent.children.push(run);
        }
    }
    s.layers.push({kind:'richTextBlock',parent,depth:s.stack.length,inks});
    s.current=node;
    return true;
}
export function endRichTextBlock(s) {
    alive(s);const block=s.layers.pop();
    if(block?.kind!=='richTextBlock'||block.depth!==s.stack.length)throw new Error('Unbalanced rich text block.');
    s.current=block.parent;
}
export function beginRichTextBlockInk(s,index) {
    alive(s);const block=s.layers.at(-1),slot=block?.inks?.[index];
    if(!slot||block.kind!=='richTextBlock')throw new Error('Invalid rich text block ink.');
    s.layers.push({kind:'richTextBlockInk',parent:s.current,depth:s.stack.length});
    s.current=slot;
}
export function endRichTextBlockInk(s) {
    alive(s);const ink=s.layers.pop();
    if(ink?.kind!=='richTextBlockInk'||ink.depth!==s.stack.length)throw new Error('Unbalanced rich text block ink.');
    s.current=ink.parent;
}

export function beginRichInline(s,id,runIndex) {
    alive(s);
    const editor=s.layers.findLast(layer=>layer.kind==='editor');
    if(editor?.id!==id)throw new Error('Inline ink must belong to the current DOM editor.');
    let runs=s.richInline.get(id);
    if(!runs)s.richInline.set(id,runs=new Map());
    const parent=s.current,node=vnode('span');
    runs.set(runIndex,node);
    s.layers.push({kind:'richInline',parent,depth:s.stack.length});s.current=node;
}
export function endRichInline(s) {
    alive(s);const ink=s.layers.pop();
    if(ink?.kind!=='richInline'||ink.depth!==s.stack.length)throw new Error('Unbalanced inline ink.');
    s.current=ink.parent;
}
export function beginTabPanel(s,ownerId,width,height) {
    alive(s);
    if(!Number.isSafeInteger(ownerId)||ownerId<=0||![width,height].every(Number.isFinite)||width<0||height<0)
        throw new RangeError('Invalid DOM tab panel.');
    if(s.controls.some(control=>!control.composite))throw new Error('A tab panel cannot be nested inside a native button.');
    const parent=s.current,node=append(s,vnode('div',{width:px(width),height:px(height)},
        {role:'tabpanel','data-mxui-dom-tab-panel':String(ownerId)}));
    node.key=`tab-panel:${ownerId}`;node.tabPanelId=ownerId;
    s.layers.push({kind:'tabpanel',parent,depth:s.stack.length});s.current=node;
}
export function endTabPanel(s) {
    alive(s);const panel=s.layers.pop();
    if(panel?.kind!=='tabpanel'||panel.depth!==s.stack.length)throw new Error('Unbalanced DOM tab panel.');
    s.current=panel.parent;
}
export function beginExpanderPanel(s,ownerId,width,height) {
    alive(s);
    if(!Number.isSafeInteger(ownerId)||ownerId<=0||![width,height].every(Number.isFinite)||width<0||height<0)
        throw new RangeError('Invalid DOM expander panel.');
    if(s.controls.some(control=>!control.composite))throw new Error('An expander panel cannot be nested inside a native button.');
    const parent=s.current,node=append(s,vnode('div',{width:px(width),height:px(height)},
        {role:'region','data-mxui-dom-expander-panel':String(ownerId)}));
    node.key=`expander-panel:${ownerId}`;node.expanderPanelId=ownerId;
    s.layers.push({kind:'expanderpanel',parent,depth:s.stack.length});s.current=node;
}
export function endExpanderPanel(s) {
    alive(s);const panel=s.layers.pop();
    if(panel?.kind!=='expanderpanel'||panel.depth!==s.stack.length)throw new Error('Unbalanced DOM expander panel.');
    s.current=panel.parent;
}
export function beginPickerPanel(s,popupId,name,width,height,focused=false,searchId=0) {
    alive(s);
    if(!Number.isSafeInteger(popupId)||popupId<=0||![width,height].every(Number.isFinite)||width<0||height<0)
        throw new RangeError('Invalid DOM picker panel.');
    if(s.controls.some(control=>!control.composite))throw new Error('A picker panel cannot be nested inside a native button.');
    const parent=s.current,node=append(s,vnode('div',{width:px(width),height:px(height),outline:'none'},
        {role:'dialog',tabindex:'-1','aria-label':name,id:`mxui-picker-panel-${popupId}`,'data-mxui-dom-picker-panel':String(popupId),
            ...(searchId>0?{'data-mxui-dom-picker-search':String(searchId)}:{})}));
    node.key=`picker-panel:${popupId}`;node.pickerPanel={popupId,focused};
    s.layers.push({kind:'pickerpanel',parent,depth:s.stack.length});s.current=node;
}
export function endPickerPanel(s) {
    alive(s);const panel=s.layers.pop();
    if(panel?.kind!=='pickerpanel'||panel.depth!==s.stack.length)throw new Error('Unbalanced DOM picker panel.');
    s.current=panel.parent;
}
export function beginLayoutRegion(s,kind,label,state,width,height) {
    alive(s);
    if(s.coverage||s.controls.some(control=>!control.composite)||!['slide','pane'].includes(kind)||
        ![width,height].every(value=>Number.isFinite(value)&&value>0))return false;
    const slide=kind==='slide';
    const parent=s.current,node=append(s,vnode(slide?'div':'aside',{width:px(width),height:px(height)},
        slide?{role:'group','aria-roledescription':'slide','aria-label':label,'data-mxui-dom-carousel-slide':''}:
            {role:'complementary','aria-label':label,'data-mxui-dom-split-pane':state}));
    node.templateLayout=true;
    s.layers.push({kind:'layout-region',parent,depth:s.stack.length});s.current=node;
    return true;
}
export function endLayoutRegion(s) {
    alive(s);const region=s.layers.pop();
    if(region?.kind!=='layout-region'||region.depth!==s.stack.length)throw new Error('Unbalanced DOM layout region.');
    s.current=region.parent;
}
export function beginFeedback(s,id,kind,title,text,anchor,urgent,blocked,width,height) {
    alive(s);
    if(s.coverage||s.controls.some(control=>!control.composite)||!Number.isSafeInteger(id)||id<=0||
        !['tooltip','message','notification'].includes(kind)||![width,height].every(value=>Number.isFinite(value)&&value>0))
        return false;

    const tooltip=kind==='tooltip',description=[title,text].filter(Boolean).join(' ');
    const domId='mxui-feedback-'+s.host.id+'-'+id;
    const parent=s.current,node=append(s,vnode('div',{width:px(width),height:px(height)},
        {'data-mxui-dom-feedback':kind,...(blocked?{'aria-hidden':'true'}:{}),
            ...(tooltip?{id:domId,role:'tooltip',...(description?{'aria-label':description}:{})}:
                kind==='notification'?{role:'group',...(title?{'aria-label':title}:{})}:{})}));
    node.key='feedback:'+id;node.templateLayout=true;
    if(tooltip&&anchor>0&&!blocked)node.tooltipAnchor=anchor;
    if(!tooltip&&description) {
        // Theme ink remains decorative. An independent description leaves
        // notification actions outside the live region.
        const announcement=vnode('span',{width:'1px',height:'1px',overflow:'hidden',clipPath:'inset(50%)'},
            {role:urgent?'alert':'status','aria-atomic':'true',...(title?{'aria-label':title}:{})},description);
        announcement.key='announcement';announcement.templateLayout=true;node.children.push(announcement);
    }
    s.layers.push({kind:'feedback',parent,depth:s.stack.length});s.current=node;
    return true;
}
export function endFeedback(s) {
    alive(s);const region=s.layers.pop();
    if(region?.kind!=='feedback'||region.depth!==s.stack.length)throw new Error('Unbalanced DOM feedback region.');
    s.current=region.parent;
}
export function beginCurrentRoute(s,name,width,height) {
    alive(s);
    if(s.coverage||s.controls.some(control=>!control.composite))return false;
    const parent=s.current,node=append(s,vnode('div',{width:px(width),height:px(height)},
        {role:'heading','aria-level':'2','aria-current':'page','aria-label':name}));
    node.key='current-route';node.currentRoute=true;
    s.layers.push({kind:'current-route',parent,depth:s.stack.length});s.current=node;
    return true;
}
export function endCurrentRoute(s) {
    alive(s);const route=s.layers.pop();
    if(route?.kind!=='current-route'||route.depth!==s.stack.length)throw new Error('Unbalanced current route.');
    s.current=route.parent;
}
export function beginPopupRegion(s,id,name,width,height,modal,blocked) {
    alive(s);
    if(s.coverage||s.controls.some(control=>control.button)||!Number.isSafeInteger(id)||id<=0||
        ![width,height].every(value=>Number.isFinite(value)&&value>=0)) return false;
    const activeModal=modal&&!blocked;
    const parent=s.current,node=append(s,vnode('div',{width:px(width),height:px(height),outline:'none',pointerEvents:'auto'},
        {role:'dialog','data-mxui-dom-popup-region':String(id),...(name?{'aria-label':name}:{}),
            ...(activeModal?{'aria-modal':'true',tabindex:'-1'}:{}),...(blocked?{inert:'','aria-hidden':'true'}:{})}));
    node.key='popup-region:'+id;node.popupRegion=true;node.activeModal=activeModal;
    s.layers.push({kind:'popup-region',parent,depth:s.stack.length});s.current=node;
    return true;
}
export function endPopupRegion(s) {
    alive(s);const popup=s.layers.pop();
    if(popup?.kind!=='popup-region'||popup.depth!==s.stack.length)throw new Error('Unbalanced DOM popup region.');
    s.current=popup.parent;
}

export function beginMenu(s,id,ownerId,name,width,height,role,popupId=0) {
    alive(s);
    if(s.coverage||s.controls.some(control=>control.button)||!Number.isSafeInteger(id)||id<=0||
        !Number.isSafeInteger(ownerId)||ownerId<0||![width,height].every(value=>Number.isFinite(value)&&value>=0)||
        !['menu','menubar'].includes(role)||!Number.isSafeInteger(popupId)||popupId<0) return false;
    const parent=s.current,node=append(s,vnode('div',{width:px(width),height:px(height)},
        {role,'data-mxui-dom-menu':'',...(name?{'aria-label':name}:{}),
            ...(ownerId||popupId?{id:'mxui-dom-menu-'+s.host.id+'-'+id}:{})}));
    node.key='menu:'+id;node.menu={ownerId};
    if(popupId)node.pickerPanel={popupId,focused:false};
    s.layers.push({kind:'menu',parent,depth:s.stack.length});s.current=node;
    return true;
}
export function endMenu(s) {
    alive(s);const menu=s.layers.pop();
    if(menu?.kind!=='menu'||menu.depth!==s.stack.length)throw new Error('Unbalanced DOM menu.');
    s.current=menu.parent;
}
export function beginStandaloneControl(s,id,name,enabled,width,height,kind,vertical) {
    if(s.coverage||s.controls.some(control=>!control.composite))return false;
    beginNativeControl(s,id,name,enabled,width,height,kind,'false',vertical);
    return true;
}
export function beginNativeControl(s,id,name,enabled,width,height,kind='button',check='false',vertical=false,popupId=0,comboMode='select',busy=false,rowOwner=0,interactiveRow=false,selectionIndex=-1,selectionCount=-1) {
    alive(s);
    if (!Number.isSafeInteger(id) || id <= 0 || ![width,height].every(Number.isFinite) || width < 0 || height < 0)
        throw new RangeError('Invalid DOM native control.');
    if(!['button','pagebutton','navigation','toolbar','togglebutton','repeatbutton','switch','expander','checkbox','radio','radiogroup','slider','scrollbar','image','timeline','timeline-item','color-spectrum','spinbutton','combobox','listbox','tablist','tab','tree','treeitem','grid','treegrid','row','gridcell','columnheader','token','tag','link','progressbar','option','active-option','step','splitter','carousel','carousel-dot','menuitem','menuitemcheckbox','menuitemradio'].includes(kind)||!['false','true','mixed'].includes(check)||
        !['select','search','editable','multiple-select','multiple-search','autocomplete','autocomplete-inline','date-picker','time-picker','date-range-picker','color-picker','tree-select','toolbar-overflow','button-menu','button-flyout','split-primary','steps','navigation-bar','horizontal-list'].includes(comboMode)||!Number.isSafeInteger(popupId)||popupId<0||
        buttonPickerMode(comboMode)&&(kind!=='button'||popupId===0)||comboMode==='tree-select'&&kind!=='combobox'||
        comboMode==='split-primary'&&!['button','togglebutton'].includes(kind)||
        kind==='combobox'&&popupId===0)
        throw new RangeError('Invalid DOM native control state.');
    if(s.controls.some(control=>!control.composite))throw new Error('Interactive controls cannot be nested inside a native control.');
    const table=['grid','treegrid','row','gridcell','columnheader'].includes(kind);
    const link=kind==='link';
    const standalone=['scrollbar','image','timeline','timeline-item'].includes(kind);
    const composite=standalone||interactiveRow||kind==='navigation'||kind==='toolbar'||kind==='carousel'||kind==='tag'||table||comboMode!=='tree-select'&&['spinbutton','combobox','listbox','radiogroup','tablist','tab','tree','treeitem','token'].includes(kind);
    const button=comboMode==='tree-select'||!standalone&&!table&&!['navigation','toolbar','slider','color-spectrum','spinbutton','combobox','listbox','radiogroup','tablist','tab','tree','treeitem','token','tag','link','progressbar','option','active-option','step','splitter','carousel'].includes(kind);
    const parent=s.current;
    // The trigger and the paint containing interactive header controls are siblings.
    // A real button cannot contain any of those focus targets.
    const menuHeader=interactiveRow&&kind.startsWith('menuitem');
    const header=menuHeader?append(s,vnode('div',{width:px(width),height:px(height)},{'data-mxui-dom-menu-header':''})):null;
    if(header)s.current=header;
    const standaloneRole={image:'img',timeline:'list','timeline-item':'listitem',scrollbar:'scrollbar'};
    const node=append(s,vnode(button?'button':link?'a':kind==='navigation'?'nav':'div',{width:px(width),height:px(height),display:'block',appearance:'none',
        background:'transparent',color:'inherit',font:'inherit',textAlign:'inherit',overflow:'visible',outline:'none',
        pointerEvents:['progressbar','timeline','timeline-item'].includes(kind)?'none':'auto',cursor:'inherit',
        ...(kind==='scrollbar'||table||!button&&!composite&&!['option','active-option','link','progressbar'].includes(kind)?{touchAction:'none'}:{})},
        {...(button?{type:'button'}:{}),'data-mxui-dom-control':String(id),'aria-label':name,
        'data-mxui-dom-control-kind':kind,...(['button','pagebutton','navigation','togglebutton','repeatbutton','expander','carousel-dot'].includes(kind)?{}:{role:standaloneRole[kind]??(kind==='carousel'?'region':kind==='splitter'?'separator':kind==='color-spectrum'||kind==='spinbutton'||kind==='token'||kind==='tag'||kind==='combobox'&&!selectComboMode(comboMode)?'group':['active-option','step'].includes(kind)?'option':kind)}),
        ...(kind==='color-spectrum'?{'aria-roledescription':'Color spectrum'}:{}),
        ...(['option','active-option'].includes(kind)?{'data-mxui-dom-option-active':kind==='active-option'?'true':'false'}:{}),
        ...(kind==='pagebutton'&&check==='true'?{'aria-current':'page'}:{}),
        ...(kind==='step'&&check==='true'?{'aria-current':'step'}:{}),
        ...(kind==='carousel-dot'&&check==='true'?{'aria-current':'true'}:{}),
        ...(kind==='carousel'?{'aria-roledescription':'carousel'}:{}),
        ...(kind==='expander'?{'aria-expanded':check==='true'?'true':'false'}:{}),
        ...(kind.startsWith('menuitem')&&popupId>0?{'aria-haspopup':'menu'}:{}),
        ...(kind==='togglebutton'?{'aria-pressed':check}:{}),
        ...(kind==='combobox'||buttonPickerMode(comboMode)||['split-primary','navigation-bar'].includes(comboMode)?{'data-mxui-dom-combo-mode':comboMode}:{}),
        ...(buttonPickerMode(comboMode)?{'data-mxui-dom-picker':comboMode}:{}),
        ...(['checkbox','radio','switch','menuitemcheckbox','menuitemradio'].includes(kind)?{'aria-checked':kind==='checkbox'?check:check==='true'?'true':'false'}:{}),
        ...(['switch','combobox'].includes(kind)?{'aria-busy':busy?'true':'false'}:{}),
        ...(['slider','scrollbar','tablist','toolbar','splitter'].includes(kind)||kind==='listbox'&&['steps','horizontal-list'].includes(comboMode)?
            {'aria-orientation':vertical?'vertical':'horizontal'}:{}),
        'aria-disabled':enabled?'false':'true',...(button&&!enabled?{disabled:''}:{})}));
    node.key=`control:${id}`;node.controlId=id;node.controlButton=button||link;node.controlComposite=composite;
    if(kind==='listbox'||kind==='tree')node.selectionOwner={kind,count:selectionCount};
    if(rowOwner>0)node.selectionRow={owner:rowOwner,interactive:interactiveRow,index:selectionIndex};
    if(kind.startsWith('menuitem'))node.menuTrigger=true;
    if(kind==='combobox'||kind==='listbox'&&popupId||buttonPickerMode(comboMode))node.combo={id,popupId,kind,mode:comboMode,expanded:check==='true'};
    s.controls.push({parent,button:button&&!menuHeader,composite,depth:s.stack.length,layers:s.layers.length});
    s.current=header??node;
}
export function endNativeControl(s) {
    alive(s);const control=s.controls.pop();
    if(!control||control.depth!==s.stack.length||control.layers!==s.layers.length)
        throw new Error('Unbalanced DOM native control.');
    s.current=control.parent;
}
export function presentTemplateLayout(s,handle,width,height) {
    alive(s);
    if (![width,height].every(Number.isFinite) || width < 0 || height < 0)
        throw new RangeError('Invalid DOM template presentation bounds.');
    const layout=templateLayoutNode(handle,s.root);
    const node=append(s,vnode('span',{display:'grid',width:px(width),height:px(height),maxWidth:'none',maxHeight:'none'}));
    node.key=layout.key;node.externalNode=layout.root;node.templateLayout=true;
}
export function save(s) { alive(s); s.stack.push(s.current); }
export function restore(s) { alive(s); if (!s.stack.length) throw new Error('Unbalanced DOM state.'); s.current = s.stack.pop(); }
export function transform(s,a,b,c,d,e,f) {
    if(s.coverage){group(s,{}).attrs.transform=matrix(a,b,c,d,e,f);return;}
    project(s,0,a,b,c,d,e,f);
}
// Reuse immutable local projection descriptions, never a subtree or a child
// list. Position changes, culling/reordering and button context are revalidated.
function project(s,kind,a,b,c,d,e=0,f=0) {
    alive(s);const index=s.projectionCursor++,button=s.controls.at(-1)?.button===true;
    let entry=s.host.projections[index];
    if(entry&&entry.kind===kind&&entry.a===a&&entry.b===b&&entry.c===c&&entry.d===d&&entry.e===e&&entry.f===f&&
        entry.width===s.width&&entry.height===s.height&&entry.button===button)s.projectionReplays++;
    else {
        const style=kind===0?{transform:matrix(a,b,c,d,e,f)}:
            {clipPath:`polygon(${a}px ${b}px,${a+c}px ${b}px,${a+c}px ${b+d}px,${a}px ${b+d}px)`};
        entry={kind,a,b,c,d,e,f,width:s.width,height:s.height,button,
            style:{...base,width:px(s.width),height:px(s.height),...style,...(button?{display:'block'}:{})}};
        s.projectionRecords++;
    }
    if(index<4096)s.projections.push(entry);
    const node=append(s,{tag:button?'span':'div',style:entry.style,attrs:{},text:null,ns:null,children:[],group:true});
    s.current=node;
}
function coverageClip(s,tag,attrs) {
    const id=`${s.coverage.id}-clip-${++s.coverage.clips}`;
    const clip=vnode('clipPath',{}, {id,clipPathUnits:'userSpaceOnUse'},null,NS);
    clip.children.push(vnode(tag,{},attrs,null,NS));s.coverage.defs.children.push(clip);
    const node=group(s,{});node.attrs['clip-path']=`url(#${id})`;return node;
}
export function clip(s,x,y,w,h) {
    if(s.coverage){coverageClip(s,'rect',{x:String(x),y:String(y),width:String(w),height:String(h)});return;}
    project(s,1,x,y,w,h);
}
function pathData(data) {
    let value = '';
    for (let i=0;i<data.length;i+=7) {
        if (i+7>data.length) throw new Error('Truncated DOM path.');
        const kind=data[i];
        if (kind===0) value+=`M${data[i+1]} ${data[i+2]}`;
        else if (kind===1) value+=`L${data[i+1]} ${data[i+2]}`;
        else if (kind===2) value+=`C${Array.from(data.subarray ? data.subarray(i+1,i+7) : data.slice(i+1,i+7)).join(' ')}`;
        else if (kind===3) value+='Z';
        else throw new Error('Unknown DOM path command.');
    }
    return value;
}
export function clipPath(s,data,evenOdd) {
    if(s.coverage){coverageClip(s,'path',{d:pathData(data),'clip-rule':evenOdd?'evenodd':'nonzero'});return;}
    group(s, { clipPath: `path(${evenOdd?'evenodd,':''}'${pathData(data)}')` });
}
export function fillRectangle(s,x,y,w,h,color) {
    if(s.coverage){append(s,vnode('rect',{}, {x:String(x),y:String(y),width:String(w),height:String(h),fill:color},null,NS));return;}
    append(s,vnode('div',{left:px(x),top:px(y),width:px(w),height:px(h),background:color}));
}
export function fillEllipse(s,x,y,w,h,color) {
    if(s.coverage){append(s,vnode('ellipse',{}, {cx:String(x+w/2),cy:String(y+h/2),rx:String(w/2),ry:String(h/2),fill:color},null,NS));return;}
    append(s,vnode('div',{left:px(x),top:px(y),width:px(w),height:px(h),background:color,borderRadius:'50%'}));
}
function rounded(s,x,y,w,h,r,color,line=0) {
    const d=line/2;
    append(s,vnode('div',{left:px(x-d),top:px(y-d),width:px(w+line),height:px(h+line),
        borderRadius:px(r+d), ...(line?{border:`${line}px solid ${color}`}:{background:color})}));
}
function svgPath(s,d,attrs) {
    const svg=append(s,vnode('svg',{width:px(s.width),height:px(s.height),overflow:'visible'},{'aria-hidden':'true'},null,NS));
    svg.children.push(vnode('path',{}, {d,...attrs},null,NS)); return svg;
}
export function drawPath(s,data,color,evenOdd,width,cap=0,join=0) {
    svgPath(s,pathData(data),width?{fill:'none',stroke:color,'stroke-width':String(width),'stroke-linecap':['butt','round','square'][cap],
        'stroke-linejoin':['round','bevel','miter'][join]}:{fill:color,'fill-rule':evenOdd?'evenodd':'nonzero'});
}
export function drawLine(s,x1,y1,x2,y2,color,width) { svgPath(s,`M${x1} ${y1}L${x2} ${y2}`,{fill:'none',stroke:color,'stroke-width':String(width)}); }
export function strokeDashedPath(s,data,color,width,join,dashes,offset) {
    svgPath(s,pathData(data),{fill:'none',stroke:color,'stroke-width':String(width),'stroke-linejoin':['round','bevel','miter'][join],
        'stroke-dasharray':Array.from(dashes).join(' '),'stroke-dashoffset':String(offset)});
}
export function pushOpacity(s) { alive(s); s.layers.push({ kind:'opacity', parent:s.current, node:group(s,{}) }); }
export function popOpacity(s,opacity) {
    const layer=s.layers.pop(); if(layer?.kind!=='opacity')throw new Error('Unbalanced DOM opacity.');
    layer.node.style.opacity=String(opacity); s.current=layer.parent;
}
export function pushRasterEffect(s,filter) { alive(s); s.layers.push({kind:'filter',parent:s.current,node:group(s,{filter})}); }
function pushSvgColorFilter(s,primitive,linear,bounded,x,y,width,height) {
    alive(s);
    if(bounded&&(![x,y,width,height].every(Number.isFinite)||width<0||height<0))
        throw new RangeError('Invalid DOM color filter bounds.');
    if(bounded&&(width===0||height===0)) {
        s.layers.push({kind:'filter',parent:s.current,node:group(s,{clipPath:'polygon(0 0,0 0,0 0)'})});
        return;
    }
    const cached=s.layers.some(layer=>layer.kind==='cache');
    const id=cached
        ? `mxui-dom-filter-${s.host.id}-c${s.host.svgFilters=(s.host.svgFilters??0)+1}`
        : `mxui-dom-filter-${s.host.id}-${++s.resource}`;
    const region=bounded
        ? {x:String(x),y:String(y),width:String(width),height:String(height)}
        : {x:'0',y:'0',width:String(s.width),height:String(s.height)};
    const filterNode=vnode('filter',{}, {id,filterUnits:'userSpaceOnUse',primitiveUnits:'userSpaceOnUse',
        ...region,'color-interpolation-filters':linear?'linearRGB':'sRGB'},null,NS);
    filterNode.children.push(primitive);
    const defs=vnode('defs',{}, {},null,NS);
    defs.children.push(filterNode);
    const svg=append(s,vnode('svg',{width:'0px',height:'0px',overflow:'hidden'},{'aria-hidden':'true'},null,NS));
    svg.children.push(defs);
    s.layers.push({kind:'filter',parent:s.current,node:group(s,{filter:`url(#${id})`})});
}
export function pushSvgColorMatrix(s,values,linear,bounded,x,y,width,height) {
    const primitive=vnode('feColorMatrix',{}, {type:'matrix',values},null,NS);
    pushSvgColorFilter(s,primitive,linear,bounded,x,y,width,height);
}
export function pushSvgComponentTransfer(s,channels,linear,bounded,x,y,width,height) {
    const tags=['feFuncR','feFuncG','feFuncB','feFuncA'];
    const lines=String(channels).split('\n');
    if(lines.length!==4)throw new Error('Invalid DOM component transfer channels.');
    const primitive=vnode('feComponentTransfer',{}, {},null,NS);
    for(let i=0;i<4;i++) {
        const parts=lines[i].split('\t');
        const type=parts[0];
        const attrs={type};
        if(type==='table'||type==='discrete')attrs.tableValues=parts[1]??'';
        else if(type==='linear'){attrs.slope=parts[1]??'1';attrs.intercept=parts[2]??'0';}
        else if(type==='gamma'){attrs.amplitude=parts[1]??'1';attrs.exponent=parts[2]??'1';attrs.offset=parts[3]??'0';}
        else if(type!=='identity')throw new Error('Unknown DOM transfer function: '+type);
        primitive.children.push(vnode(tags[i],{},attrs,null,NS));
    }
    pushSvgColorFilter(s,primitive,linear,bounded,x,y,width,height);
}
export function popRasterEffect(s) {
    const layer=s.layers.pop(); if(layer?.kind!=='filter')throw new Error('Unbalanced DOM filter.'); s.current=layer.parent;
}
export function pushTextMask(s,x,y,width,height) {
    alive(s);
    if(![x,y,width,height].every(Number.isFinite)||width<0||height<0)throw new Error('Invalid DOM text paint bounds.');
    // Live SVG definitions keep downloaded fonts available to browser shaping.
    // A monotonically unique mask identity also remains valid in cached subtrees.
    s.host.textMasks=(s.host.textMasks??0)+1;
    const id=`mxui-dom-text-${s.host.id}-${s.host.textMasks}`,parent=s.current;
    const svg=append(s,vnode('svg',{width:px(s.width),height:px(s.height),overflow:'visible'},{'aria-hidden':'true'},null,NS));
    const defs=vnode('defs',{}, {},null,NS),mask=vnode('mask',{maskType:'alpha'},
        {id,maskUnits:'userSpaceOnUse',maskContentUnits:'userSpaceOnUse',x:String(x),y:String(y),width:String(width),height:String(height)},null,NS);
    const glyphs=vnode('g',{}, {},null,NS);mask.children.push(glyphs);defs.children.push(mask);svg.children.push(defs);
    const node=group(s,{maskImage:`url(#${id})`,webkitMaskImage:`url(#${id})`,maskMode:'alpha',isolation:'isolate'});
    s.layers.push({kind:'text-mask',parent,node,glyphs,id,defs,depth:s.stack.length,previous:s.coverage,collecting:false});
}
function textMask(s,collecting) {
    alive(s);const layer=s.layers.at(-1);
    if(layer?.kind!=='text-mask'||layer.collecting!==collecting||layer.depth!==s.stack.length)
        throw new Error('Unbalanced DOM text paint mask.');
    return layer;
}
export function beginTextMask(s) {
    const layer=textMask(s,false);layer.collecting=true;layer.clips=0;s.coverage=layer;s.current=layer.glyphs;
}
export function popTextMask(s) {
    const layer=textMask(s,true);s.layers.pop();s.coverage=layer.previous;s.current=layer.parent;
}

export function createTextMeasurementContext(root) {
    const host = hostFor(root);
    return {host, ctx: host.ctx, ended: false};
}
export function createTextLayout(s,...args) {
    alive(s);
    if(s.host.measureLocaleCanvas===undefined) {
        const canvas=s.ctx.canvas,body=canvas?.ownerDocument?.body;
        s.host.measureLocaleCanvas=null;
        // Gecko reads locale from the attached canvas element, and ignores
        // lang assigned to a detached element or to the 2D context.
        if(body&&!('lang' in s.ctx)) {
            canvas.hidden=true;
            canvas.setAttribute('aria-hidden','true');
            body.appendChild(canvas);
            s.host.measureLocaleCanvas=canvas;
        }
    }
    s.measureLocaleCanvas=s.host.measureLocaleCanvas;
    return createMeasuredTextLayout(s,...args);
}
export function drawTextLayout(s,layout,x,y,color) {
    alive(s); if(layout.disposed)throw new Error('Disposed text layout.');
    if(s.coverage) {
        const parent=s.current;coverageClip(s,'rect',{x:String(x),y:String(y),width:String(layout.width),height:String(layout.height)});
        for(const line of layout.lines)append(s,vnode('text',{font:layout.font,fontKerning:line.kerning||'normal',
            direction:line.direction,unicodeBidi:'plaintext',whiteSpace:'pre'},
            {x:String(x+line.left+(line.direction==='rtl'?line.width:0)),y:String(y+line.baseline),fill:color},line.nativeText??line.text,NS));
        s.current=parent;return;
    }
    const block=append(s,vnode('div',{left:px(x),top:px(y),width:px(layout.width),height:px(layout.height),overflow:'hidden'}));
    for(const line of layout.lines) block.children.push(vnode('span',{
        left:px(line.left),top:px(line.top),width:px(line.width),height:px(line.height),font:layout.font,
        color,whiteSpace:'pre',lineHeight:px(line.height),fontKerning:line.kerning||'normal',fontStretch:layout.fontStretch||'normal',letterSpacing:px(layout.letterSpacing||0),
        direction:line.direction,unicodeBidi:'plaintext',textAlign:'left'},
        {lang:layout.language||''}, line.nativeText??line.text));
}
export function drawText(s,text,x,y,color,family,size,bold,italic) {
    if(s.coverage){append(s,vnode('text',{font:`${italic?'italic ':''}${bold} ${size}px ${family||'sans-serif'}`,whiteSpace:'pre'},
        {x:String(x),y:String(y),fill:color,'dominant-baseline':'text-before-edge'},text,NS));return;}
    append(s,vnode('span',{left:px(x),top:px(y),font:`${italic?'italic ':''}${bold} ${size}px ${family||'sans-serif'}`,
        color,whiteSpace:'pre',lineHeight:'normal'}, {}, text));
}
export function strokeTextLayout(s,layout,x,y,color,width) {
    drawTextLayout(s,layout,x,y,'transparent');
    for(const node of s.current.children.at(-1).children) node.style.webkitTextStroke=`${width}px ${color}`;
}

function gradient(s,kind,attrs,stops,data,evenOdd=false) {
    const id=`mxui-dom-${s.host.id}-${++s.resource}`;
    const svg=append(s,vnode('svg',{width:px(s.width),height:px(s.height),overflow:'visible'},{'aria-hidden':'true'},null,NS));
    const defs=vnode('defs',{}, {},null,NS), paint=vnode(kind,{}, {id,gradientUnits:'userSpaceOnUse',...attrs},null,NS);
    for(const stop of stops.split(';')) { const comma=stop.indexOf(','); paint.children.push(vnode('stop',{},
        {offset:stop.slice(0,comma),'stop-color':stop.slice(comma+1)},null,NS)); }
    defs.children.push(paint);svg.children.push(defs);
    svg.children.push(vnode('path',{}, {d:data,fill:`url(#${id})`,'fill-rule':evenOdd?'evenodd':'nonzero'},null,NS));
}
const rectanglePath=(x,y,w,h)=>`M${x} ${y}h${w}v${h}h${-w}Z`;
export function fillLinearGradientRectangle(s,x,y,w,h,x1,y1,x2,y2,stops) {
    gradient(s,'linearGradient',{x1:String(x1),y1:String(y1),x2:String(x2),y2:String(y2)},stops,rectanglePath(x,y,w,h));
}
export function fillLinearGradientPath(s,data,evenOdd,x,y,w,h,x1,y1,x2,y2,stops) {
    gradient(s,'linearGradient',{x1:String(x1),y1:String(y1),x2:String(x2),y2:String(y2)},stops,pathData(data),evenOdd);
}
export function fillRadialGradientRectangle(s,x,y,w,h,cx,cy,fx,fy,rx,ry,stops) {
    gradient(s,'radialGradient',{cx:'0',cy:'0',r:'1',fx:String((fx-cx)/rx),fy:String((fy-cy)/ry),gradientTransform:`translate(${cx} ${cy}) scale(${rx} ${ry})`},stops,rectanglePath(x,y,w,h));
}
export function fillRadialGradientPath(s,data,evenOdd,x,y,w,h,cx,cy,fx,fy,rx,ry,stops) {
    gradient(s,'radialGradient',{cx:'0',cy:'0',r:'1',fx:String((fx-cx)/rx),fy:String((fy-cy)/ry),gradientTransform:`translate(${cx} ${cy}) scale(${rx} ${ry})`},stops,pathData(data),evenOdd);
}
export function createImageToken() { return {}; }
function imageSource(s,token,rgba,iw,ih) {
    alive(s);
    if(!token.url) {
        const bytes=rgba instanceof Uint8Array?rgba:new Uint8Array(rgba.byteLength);
        if(bytes!==rgba)rgba.copyTo(bytes);
        const staging=s.root.ownerDocument.createElement('canvas');staging.width=iw;staging.height=ih;
        staging.getContext('2d').putImageData(new ImageData(new Uint8ClampedArray(bytes),iw,ih),0,0);
        // Encodes supplied CPU image pixels once. No presented surface is read back.
        token.url=staging.toDataURL('image/png');staging.width=staging.height=0;
    }
    return token.url;
}
function imageTile(s,url,iw,ih,sx,sy,sw,sh,x,y,w,h,smoothing,flipX=false,flipY=false) {
    const viewport=append(s,vnode('div',{left:px(x),top:px(y),width:px(w),height:px(h),overflow:'hidden'}));
    if(flipX||flipY)viewport.style.transform=matrix(flipX?-1:1,0,0,flipY?-1:1,flipX?w:0,flipY?h:0);
    viewport.children.push(vnode('img',{left:px(-sx*w/sw),top:px(-sy*h/sh),width:px(iw*w/sw),height:px(ih*h/sh),
        imageRendering:smoothing?'auto':'pixelated'},{src:url,alt:''}));
}
export function drawImage(s,token,rgba,iw,ih,sx,sy,sw,sh,x,y,w,h,smoothing) {
    imageTile(s,imageSource(s,token,rgba,iw,ih),iw,ih,sx,sy,sw,sh,x,y,w,h,smoothing);
}
export function drawExternalImage() { throw new Error('DOM prototype does not import external GPU images.'); }
export function fillImageBrush(s,token,rgba,iw,ih,path,hasPath,evenOdd,x,y,w,h,tiles,smoothing) {
    alive(s);
    if(tiles.length%10)throw new Error('Invalid DOM image brush tiles.');
    // The shared projection has already resolved stretch, cropping, repetition
    // and mirrored tiles. Only supplied CPU image pixels are encoded, once per
    // resource token; the presented surface stays a native DOM/CSS tree.
    const data=hasPath?pathData(path):null,url=imageSource(s,token,rgba,iw,ih),parent=s.current;
    try {
        clip(s,x,y,w,h);
        if(hasPath)group(s,{clipPath:`path(${evenOdd?'evenodd,':''}'${data}')`});
        for(let i=0;i<tiles.length;i+=10)
            imageTile(s,url,iw,ih,...tiles.slice(i,i+8),smoothing,tiles[i+8]!==0,tiles[i+9]!==0);
    } finally { s.current=parent; }
}

const color=value=>'#'+(((value&255)<<24|(value&65280)<<8|(value>>>8&65280)|value>>>24)>>>0).toString(16).padStart(8,'0');
export function executeCommandsWithText(s,view,layouts) { executeCommands(s,view,layouts); }
export function executeCommands(s,view,layouts) {
    // Opcode 12 is a DOM-only extension; other backends never emit it.
    alive(s);const data=readDoublePacket(s,view),lengths=[0,0,6,4,5,5,6,null,null,4,6,7,2];
    for(let cursor=0;cursor<data.length;) {
        const op=data[cursor++],length=data[cursor++];
        if(!Number.isInteger(op)||op<0||op>12||!Number.isInteger(length)||length<0||cursor+length>data.length||
            lengths[op]!==null&&lengths[op]!==length||op===7&&(length<1||(length-1)%7)||op===8&&(length<5||(length-5)%7))
            throw new Error('Invalid DOM command packet.');
        const p=data.subarray(cursor,cursor+length);cursor+=length;
        switch(op) {
            case 0:save(s);break;case 1:restore(s);break;case 2:transform(s,...p);break;case 3:clip(s,...p);break;
            case 4:fillRectangle(s,p[0],p[1],p[2],p[3],color(p[4]));break;
            case 5:fillEllipse(s,p[0],p[1],p[2],p[3],color(p[4]));break;
            case 6:drawLine(s,p[0],p[1],p[2],p[3],color(p[4]),p[5]);break;
            case 7:clipPath(s,p.subarray(1),p[0]!==0);break;
            case 8:drawPath(s,p.subarray(5),color(p[0]),p[1]!==0,p[2],p[3],p[4]);break;
            case 9:if(!Number.isInteger(p[0])||!layouts?.[p[0]])throw new Error('Invalid DOM text resource.');
                drawTextLayout(s,layouts[p[0]],p[1],p[2],color(p[3]));break;
            case 10:rounded(s,p[0],p[1],p[2],p[3],p[4],color(p[5]));break;
            case 11:rounded(s,p[0],p[1],p[2],p[3],p[4],color(p[6]),p[5]);break;
            case 12:replayRetainedContent(s,p[0],p[1]);break;
        }
    }
}

function remove(entry,borrowedExternal) {
    entry.scrollCleanup?.();
    for(const child of entry.children)remove(child,borrowedExternal);
    // A retained template shell can move to a different cell/projection branch
    // before this old entry is retired. Its handle owns the shell; an obsolete
    // parent must not remove it from the new branch in the same commit.
    if(!entry.value?.externalNode||!borrowedExternal?.has(entry.el))entry.el.remove();
    diagnostics.removedNodes++;diagnostics.liveNodes--;
}
// CSS exposes integer scroll extents even when the Drawing range is fractional.
// Preserve exact endpoints and use the ordinary CSS coordinate elsewhere.
function scrollAxis(offset, browserMaximum, logicalMaximum) {
    if (logicalMaximum <= 0 || offset <= .01) return 0;
    if (Number.isFinite(browserMaximum) && browserMaximum > 0 && offset >= browserMaximum-.01)
        return logicalMaximum;
    return Math.min(logicalMaximum, offset);
}
function readAxisOffsets(element, scroll) {
    const left=element.scrollLeft ?? 0;
    return [scrollAxis(scroll.rightToLeft?-left:left, element.scrollWidth-element.clientWidth, scroll.windowX),
        scrollAxis(element.scrollTop ?? 0, element.scrollHeight-element.clientHeight, scroll.windowY)];
}
function axisWindowOrigin(offset, maximum, span, origin) {
    if (span===maximum) return 0;
    const end=maximum-span, local=offset-origin;
    // Leave room for wheel input in both directions. The first and last
    // windows can reach the corresponding real boundary.
    if (origin>=0 && origin<=end && local>=0 && local<=span &&
        (origin===0 || local>=span/4) && (origin===end || local<=span*3/4)) return origin;
    return Math.max(0,Math.min(end,Math.floor(offset-span/2)));
}
function logicalAxisOffset(local, previousLocal, previous, maximum, span, origin) {
    if (span===maximum) return local;
    if (local===0 && origin===0) return 0;
    if (local===span && origin===maximum-span) return maximum;
    // Apply movement to the exact model offset, including any fraction that
    // was rounded when that offset was installed in the browser.
    return Math.max(0,Math.min(maximum,previous+(local-previousLocal)));
}
function setAxisOffsets(entry, scroll, x=scroll.x, y=scroll.y, recenter=false) {
    const element=entry.el;
    const oldX=entry.axisOriginX??0, oldY=entry.axisOriginY??0;
    const originX=axisWindowOrigin(x,scroll.maxX,scroll.windowX,oldX);
    const originY=axisWindowOrigin(y,scroll.maxY,scroll.windowY,oldY);
    if (recenter && oldX===originX && oldY===originY) return;
    entry.axisOriginX=originX;
    entry.axisOriginY=originY;
    const currentLeft=element.scrollLeft??0, currentTop=element.scrollTop??0;
    const left=recenter&&oldX===originX?currentLeft:(scroll.rightToLeft?-1:1)*(x-originX);
    const top=recenter&&oldY===originY?currentTop:y-originY;
    if (Math.abs(currentLeft-left)>=.01 || Math.abs(currentTop-top)>=.01)
        element.scrollTo({left,top,behavior:'instant'});
    // Programmatic writes and rebases can produce rounded scroll echoes.
    [entry.axisBrowserX,entry.axisBrowserY]=readAxisOffsets(element,scroll);
}
function syncAxisScroll(entry, scroll) {
    const element=entry.el;
    if (!entry.scrollCleanup) {
        let active=true;
        const send=(state,phase,sequence,x,y)=>active && axisScrollHandlers.get(state.root)?.(
            {id:state.id,generation:state.generation,phase,sequence,x,y})===true;
        const setInput=enabled=>{
            const state=entry.value.scroll;
            const x=enabled&&state.maxX>0?'scroll':'hidden';
            const y=enabled&&state.maxY>0?'scroll':'hidden';
            if(element.style.overflowX!==x)element.style.overflowX=x;
            if(element.style.overflowY!==y)element.style.overflowY=y;
        };
        const report=flush=>{
            const state=entry.value.scroll;
            if (!active || !state) return;
            const [x,y]=readAxisOffsets(element,state);
            const changedX=Math.abs(x-entry.axisBrowserX) >= .01,changedY=Math.abs(y-entry.axisBrowserY) >= .01;
            const changed=changedX||changedY;
            if (!changed && (!flush || entry.axisSequence <= state.accepted)) return;
            if (changed) {
                entry.axisSequence++;
                if (changedX) entry.axisX=logicalAxisOffset(x,entry.axisBrowserX,entry.axisX,state.maxX,state.windowX,entry.axisOriginX);
                if (changedY) entry.axisY=logicalAxisOffset(y,entry.axisBrowserY,entry.axisY,state.maxY,state.windowY,entry.axisOriginY);
                entry.axisBrowserX=x;entry.axisBrowserY=y;
            }
            if (state.ownsInput && send(state,flush?2:1,entry.axisSequence,entry.axisX,entry.axisY)) {
                if (changed) {
                    diagnostics.nativeScrollEvents++;
                    if (active && entry.value.scroll===state && (state.windowX<state.maxX || state.windowY<state.maxY))
                        setAxisOffsets(entry,state,entry.axisX,entry.axisY,true);
                }
                return;
            }
            // The input was rejected by the live presenter. Retain its last
            // committed geometry until its next authoritative frame.
            entry.axisX=state.x;
            entry.axisY=state.y;
            setInput(false);
            setAxisOffsets(entry,state);
        };
        const changed=()=>report(false);
        const press=()=>report(true);
        element.addEventListener('scroll',changed);
        element.addEventListener('pointerdown',press,true);
        entry.scrollInput={
            axes:true,
            get horizontalItems(){return entry.value.scroll?.horizontalItems===true;},
            get popupViewport(){return entry.value.scroll?.popupViewport===true;},
            get segmentedX(){const state=entry.value.scroll;return state?.windowX<state?.maxX;},
            get segmentedY(){const state=entry.value.scroll;return state?.windowY<state?.maxY;},
            get ownsInput(){return entry.value.scroll?.ownsInput===true;},
            get rightToLeft(){return entry.value.scroll?.rightToLeft===true;},
            get maxX(){return entry.value.scroll?.maxX??0;},
            get maxY(){return entry.value.scroll?.maxY??0;},
            canScroll:()=>{
                const state=entry.value.scroll;
                return active&&state?.ownsInput===true&&send(state,0,0,0,0);
            },
            setInput,
            flush:press
        };
        entry.scrollCleanup=()=>{
            active=false;
            element.removeEventListener('scroll',changed);
            element.removeEventListener('pointerdown',press,true);
        };
    }
    if(entry.axisGeneration!==scroll.generation) {
        entry.axisGeneration=scroll.generation;
        entry.axisSequence=0;
    } else if(scroll.accepted<entry.axisSequence) return;
    const previousX=entry.axisX, previousY=entry.axisY;
    entry.axisX=scroll.x;
    entry.axisY=scroll.y;
    if(scroll.accepted===0 || Math.abs(previousX-scroll.x)>=.01 || Math.abs(previousY-scroll.y)>=.01)
        setAxisOffsets(entry,scroll);
    else if (scroll.windowX<scroll.maxX || scroll.windowY<scroll.maxY)
        setAxisOffsets(entry,scroll,scroll.x,scroll.y,true);
}
function syncNativeScroll(entry,next) {
    if(!next.scroll)return;
    if(next.scroll.axes) { syncAxisScroll(entry,next.scroll); return; }
    if(!entry.scrollCleanup) {
        let active=true;
        const changed=()=>{
            const scroll=entry.value.scroll;
            if(!active||!scroll||Math.abs(entry.el.scrollTop-scroll.offset)<.01||
                Math.abs(entry.el.scrollTop-(entry.reportedOffset??NaN))<.01)return;
            const offset=Math.max(0,Math.min(scroll.maximum,entry.el.scrollTop));
            if(surfaceBridges.get(scroll.root)?.scroll?.(scroll.id,offset/scroll.maximum*100)) {
                entry.reportedOffset=offset;diagnostics.nativeScrollEvents++;
            } else entry.el.scrollTop=scroll.offset;
        };
        entry.el.addEventListener('scroll',changed);
        // Flush browser reveal before Drawing's pointer hit test, including a
        // scroll event that has not yet reached the browser's next rendering step.
        entry.el.addEventListener('pointerdown',changed,true);
        entry.scrollInput={get ownsInput(){return entry.value.scroll?.ownsInput===true;},
            get listBox(){return entry.value.scroll?.listBox===true;},
            get maximum(){return entry.value.scroll?.maximum??0;},flush:changed,
            canScroll:()=>active&&surfaceBridges.get(entry.value.scroll.root)?.canScroll?.(entry.value.scroll.id)===true};
        entry.scrollCleanup=()=>{active=false;entry.el.removeEventListener('scroll',changed);entry.el.removeEventListener('pointerdown',changed,true);};
    }
    if(entry.scrollOffset!==next.scroll.offset||entry.scrollMaximum!==next.scroll.maximum) {
        // An acknowledgement must not assign scrollTop: even assigning the same
        // value cancels a browser's smooth keyboard/reveal animation. Its actual
        // offset can already be ahead of the most recently reported scroll event.
        const acknowledged=Math.abs((entry.reportedOffset??NaN)-next.scroll.offset)<.01;
        entry.scrollOffset=next.scroll.offset;entry.scrollMaximum=next.scroll.maximum;
        entry.reportedOffset=next.scroll.offset;
        if(!acknowledged&&Math.abs((entry.el.scrollTop??0)-next.scroll.offset)>=.01)
            entry.el.scrollTop=next.scroll.offset;
    }
}
function properties(entry,next) {
    // Keep the recorded vnode immutable with respect to its paint styles: cached layers can be replayed
    // below a different wrapper. The committed entry owns the resolved styles used for the previous diff.
    if(next.blendStyle)next={...next,style:next.blendStyle};
    const previous=entry.value;
    if(previous?.style!==next.style){
        for(const key of Object.keys(previous?.style||{}))if(!(key in next.style)) {entry.el.style[key]='';diagnostics.changedProperties++;}
        for(const [key,value] of Object.entries(next.style))if(previous?.style[key]!==value) {entry.el.style[key]=value;diagnostics.changedProperties++;}
    }
    for(const key of Object.keys(previous?.attrs||{}))if(!(key in next.attrs))entry.el.removeAttribute(key);
    for(const [key,value] of Object.entries(next.attrs))if(previous?.attrs[key]!==value)entry.el.setAttribute(key,value);
    if(next.text!==null&&previous?.text!==next.text)entry.el.textContent=next.text;
    if(next.text===null&&previous?.text!==null&&previous?.text!==undefined)entry.el.textContent='';
    entry.value=next;
}
function updateEntry(entry,next,doc,insideButton,commit) {
    commit.visited++;
    if(next.controlId)commit.peers.set(next.controlId,entry.el);
    if(next.richTextBlock)commit.richEditors.set(next.controlId,bindRichTextBlock);
    if(next.activeModal)commit.activeModal=entry.el;
    if(next.tooltipAnchor) {
        let ids=commit.tooltips.get(next.tooltipAnchor);
        if(!ids)commit.tooltips.set(next.tooltipAnchor,ids=[]);
        ids.push(next.attrs.id);
    }
    if(next.menu?.ownerId)commit.submenus.set(next.menu.ownerId,entry.el);
    if(next.menuTrigger)commit.menuTriggers.set(next.controlId,entry.el);
    if(next.editorSlotId) {
        commit.editorSlots.set(next.editorSlotId,entry.el);
        if(next.richEditor)commit.richEditors.set(next.editorSlotId,bindRichEditor);
    }
    if(next.tabPanelId)commit.tabPanels.set(next.tabPanelId,entry.el);
    if(next.expanderPanelId)commit.expanderPanels.set(next.expanderPanelId,entry.el);
    if(next.pickerPanel)commit.pickerPanels.set(next.pickerPanel.popupId,{...next.pickerPanel,element:entry.el});
    if(next.combo)commit.combos.set(next.controlId,{...next.combo,element:entry.el});
    if(entry.value===next&&next.retainedContent&&entry.nodeCount>0)commit.nodes+=entry.nodeCount;
    else {
        const before=commit.nodes;
        entry.nodeCount=0; // A partial reconciliation is not a reusable subtree.
        properties(entry,next);
        if(!next.externalNode) {
            const parent=next.shadow ? entry.el.shadowRoot??entry.el.attachShadow({mode:'open'}) : entry.el;
            reconcile(parent,entry.children,next.children,doc,insideButton||!!next.controlButton,commit);
        }
        commit.nodes++;entry.nodeCount=commit.nodes-before;
    }
    syncNativeScroll(entry,next);
    if(next.scroll){commit.scrolls++;commit.scrollInputs.set(entry.el,entry.scrollInput);if(next.scroll.ownsInput)commit.ownedScrolls++;}
}
function reconcile(parent,old,nodes,doc,insideButton,commit,firstChildIndex=0) {
    if(insideButton)for(const next of nodes)if(next.tag==='div'){next.tag='span';if(next.style.display!=='block')next.style={...next.style,display:'block'};}
    if(!nodes.some(node=>node.key)&&!old.some(entry=>entry.value.key)) {
        for(let i=0;i<nodes.length;i++) {
            const next=nodes[i];let entry=old[i];
            if(entry&&(entry.value.tag!==next.tag||entry.value.ns!==next.ns||entry.value.externalNode!==next.externalNode||entry.value.shadow!==next.shadow)){remove(entry,commit.borrowedExternal);entry=null;}
            if(!entry){
                const el=next.externalNode??(next.ns?doc.createElementNS(next.ns,next.tag):doc.createElement(next.tag));
                entry={el,children:[],value:null};old[i]=entry;
                parent.insertBefore(el,parent.children[firstChildIndex+i]||null);diagnostics.createdNodes++;diagnostics.liveNodes++;
            }
            updateEntry(entry,next,doc,insideButton,commit);
        }
        while(old.length>nodes.length)remove(old.pop(),commit.borrowedExternal);
        return;
    }
    const keyed=new Map(old.filter(entry=>entry.value.key).map(entry=>[entry.value.key,entry]));
    const retained=new Set(),result=[];
    for(let i=0;i<nodes.length;i++) {
        const next=nodes[i];
        // HTML button requires phrasing content. Drawing containers keep their
        // block/absolute CSS geometry, using span rather than invalid nested div.
        if(insideButton&&next.tag==='div') {next.tag='span';if(next.style.display!=='block')next.style={...next.style,display:'block'};}
        let entry=next.key?keyed.get(next.key):old[i];
        if(entry&&(retained.has(entry)||entry.value.key!==next.key||entry.value.tag!==next.tag||entry.value.ns!==next.ns||entry.value.externalNode!==next.externalNode||entry.value.shadow!==next.shadow))entry=null;
        if(!entry) {
            const el=next.externalNode??(next.ns?doc.createElementNS(next.ns,next.tag):doc.createElement(next.tag));
            entry={el,children:[],value:null};diagnostics.createdNodes++;diagnostics.liveNodes++;
        }
        retained.add(entry);result.push(entry);
        if(parent.children[firstChildIndex+i]!==entry.el)parent.insertBefore(entry.el,parent.children[firstChildIndex+i]||null);
        updateEntry(entry,next,doc,insideButton,commit);
    }
    for(const entry of old)if(!retained.has(entry))remove(entry,commit.borrowedExternal);
    old.splice(0,old.length,...result);
}
function syncToolTipDescriptions(host,getAnchor) {
    const previous=host.tooltipDescriptions;
    if(!host.tooltips?.size&&!previous?.size)return;
    const next=new Map();
    for(const [id,tooltips] of host.tooltips||[]) {
        const anchor=getAnchor(id);
        if(anchor)next.set(anchor,tooltips);
    }
    for(const anchor of new Set([...(previous?.keys()||[]),...next.keys()])) {
        const oldIds=previous?.get(anchor)||[],newIds=next.get(anchor)||[];
        if(oldIds.length===newIds.length&&oldIds.every((id,index)=>id===newIds[index]))continue;
        replaceDescriptions(anchor,oldIds,newIds);
    }
    host.tooltipDescriptions=next;
}
function replaceDescriptions(anchor,oldIds,newIds) {
    const existing=(anchor.getAttribute('aria-describedby')||'').split(/\s+/).filter(id=>id&&!oldIds.includes(id));
    comboAttribute(anchor,'aria-describedby',[...new Set([...existing,...newIds])].join(' ')||null);
}
function retireRichInline(host,id,keepRuns,commit) {
    const entries=host.richInline.get(id);
    if(!entries)return;
    for(const [index,entry] of entries)if(!keepRuns?.has(index)){
        for(const child of entry.children)remove(child,commit?.borrowedExternal);
        entry.element.remove();entries.delete(index);
    }
    if(!keepRuns)host.richInline.delete(id);
}
function commitRichInline(s,commit) {
    for(const id of s.host.richInline.keys())retireRichInline(s.host,id,s.richInline.get(id),commit);
    const doc=s.root.ownerDocument;
    for(const [id,runs] of s.richInline) {
        let entries=s.host.richInline.get(id);
        if(!entries)s.host.richInline.set(id,entries=new Map());
        for(const [index,ink] of runs) {
            let entry=entries.get(index);
            if(!entry) {
                const element=doc.createElement('span');
                element.setAttribute('aria-hidden','true');
                Object.assign(element.style,{...base,inset:'0'});
                // Shadow ink has no selectable text, even if the painter draws
                // glyphs. The enclosing editor exposes one replacement character.
                entry={element,root:element.attachShadow({mode:'open'}),children:[]};
                entries.set(index,entry);
            }
            reconcile(entry.root,entry.children,ink.children,doc,false,commit);
        }
    }
}
function finish(s) { s.ended=true;s.host.sessions--;diagnostics.activeSessions--;s.commandScratch=null;s.coverage=null;s.pendingContent.clear();s.usedContent.clear();s.projections=[];s.richInline.clear(); }
export function abort(s) { if(!s||s.ended)return;finish(s);s.tree=s.current=null;s.stack=[];s.layers=[];s.controls=[];s.scrolls=[]; }
export function end(s) {
    alive(s);
    try {
        if(s.stack.length||s.layers.length||s.controls.length||s.scrolls.length)throw new Error('Unbalanced DOM presentation frame.');
        const started=performance.now();
        // A real control participates in the existing semantic tree. Do not put
        // aria-hidden on its ancestors; its theme ink is separately decorative.
        const borrowedExternal=new Set();
        const selectionOwners=new Map(),selectionRows=[],interactiveOwners=new Set();
        const hideInk=node=>{
            if(node.retainedContent&&node.inkPrepared)return false;
            if(node.externalNode)borrowedExternal.add(node.externalNode);
            if(node.selectionOwner)selectionOwners.set(node.controlId,node);
            if(node.selectionRow){
                selectionRows.push(node);
                if(node.selectionRow.interactive)interactiveOwners.add(node.selectionRow.owner);
            }
            node.blendStyle=null;
            let native=!!node.controlId||!!node.editorSlotId||!!node.richTextSource||!!node.tabPanelId||!!node.expanderPanelId||!!node.pickerPanel||!!node.menu||!!node.popupRegion||!!node.currentRoute||!!node.templateLayout;
            for(const child of node.children)native=hideInk(child)||native;
            if(node.controlId&&!node.controlComposite&&!node.richTextBlock)
                for(const child of node.children)child.attrs['aria-hidden']='true';
            // CSS transforms and clip paths create stacking contexts. Move a sole child's blend to
            // their outer wrapper so it can see the same backdrop as the Drawing layer. Stop at ink
            // siblings and real compositing boundaries (opacity, filters, another blend or controls).
            if(node.group&&node.children.length===1&&node.style.opacity===undefined&&
                node.style.filter===undefined&&node.style.mixBlendMode===undefined&&node.style.isolation===undefined){
                const child=node.children[0],style=child.blendStyle??child.style;
                if(style.mixBlendMode&&style.mixBlendMode!=='normal'){
                    node.blendStyle={...node.style,mixBlendMode:style.mixBlendMode};
                    child.blendStyle={...style,mixBlendMode:'normal'};
                }
            }
            if(!native)node.attrs['aria-hidden']='true';if(node.retainedContent)node.inkPrepared=true;return native;
        };
        for(const node of s.tree.children)hideInk(node);
        for(const runs of s.richInline.values())for(const ink of runs.values())hideInk(ink);
        // A listbox option flattens its descendants in the accessibility tree.
        // Project a layout grid while the realized selection rows contain input.
        for(const id of interactiveOwners){
            const owner=selectionOwners.get(id);
            if(!owner)continue;
            owner.attrs.role=owner.attrs['data-mxui-dom-selection-role']=owner.selectionOwner.kind==='tree'?'treegrid':'grid';
            owner.attrs['aria-rowcount']=String(owner.selectionOwner.count);
            owner.attrs['aria-colcount']='1';
        }
        for(const row of selectionRows){
            const id=row.selectionRow.owner;
            if(!interactiveOwners.has(id)||!selectionOwners.has(id))continue;
            row.attrs.role=row.attrs['data-mxui-dom-selection-role']='row';
            row.attrs['aria-rowindex']=String(row.selectionRow.index+1);
            const cell=vnode('div',{inset:'0',width:'100%',height:'100%'},{role:'gridcell','aria-colindex':'1'});
            cell.key='selection-cell';
            cell.children=row.children;
            row.children=[cell];
        }
        const active=s.root.ownerDocument.activeElement;
        const activePicker=[...(s.host.pickerPanels?.values()||[])].find(panel=>insidePicker(panel,active));
        const focusId=active&&s.root.contains?.(active)?Number(active.getAttribute?.('data-mxui-dom-control'))||
            Number(active.closest?.('[data-mxui-dom-editor-slot]')?.getAttribute('data-mxui-dom-editor-slot'))||
            Number(active.getAttribute?.('data-mxui-dom-popup-region'))||0:0;
        // Count and collect while coordinating nodes; retained decorative ink has
        // a cached size and no peers. No post-commit whole-tree scans are needed.
        const commit={borrowedExternal,nodes:0,visited:0,peers:new Map(),combos:new Map(),editorSlots:new Map(),richEditors:new Map(),tabPanels:new Map(),expanderPanels:new Map(),pickerPanels:new Map(),submenus:new Map(),menuTriggers:new Map(),tooltips:new Map(),scrollInputs:new Map(),scrolls:0,ownedScrolls:0};
        const bridge=surfaceBridges.get(s.root);
        reconcile(s.root,s.host.nodes,s.tree.children,s.root.ownerDocument,false,commit,bridge?.firstRenderChildIndex);
        commitRichInline(s,commit);
        if(activePicker&&commit.pickerPanels.get(activePicker.popupId)?.element!==activePicker.element)rememberPickerFocus(activePicker,active);
        const {peers,scrollInputs,scrolls,ownedScrolls}=commit;
        for(const [id,trigger] of commit.menuTriggers)
            comboAttribute(trigger,'aria-controls',commit.submenus.get(id)?.getAttribute('id')??null);
        s.host.combos=commit.combos;
        s.host.editorSlots=commit.editorSlots;
        s.host.tabPanels=commit.tabPanels;
        s.host.expanderPanels=commit.expanderPanels;
        s.host.pickerPanels=commit.pickerPanels;
        s.host.activeModal=commit.activeModal??null;
        s.host.tooltips=commit.tooltips;
        syncToolTipDescriptions(s.host,id=>peers.get(id)??bridge?.peer?.(id));
        bridge?.publish(peers,focusId,commit.richEditors);
        // Geometry-only frames can replace an editor slot without publishing a fresh semantic packet.
        bridge?.rebindEditorSlots?.(commit.editorSlots);
        bridge?.publishScrolls?.(scrollInputs);
        s.root.setAttribute('data-mxui-dom-native-controls',String(peers.size));
        s.root.setAttribute('data-mxui-dom-native-scrolls',String(scrolls));
        s.root.setAttribute('data-mxui-dom-native-scroll-inputs',String(ownedScrolls));
        for(const id of s.host.content.keys())if(!s.usedContent.has(id))s.host.content.delete(id);
        for(const [id,entry]of s.pendingContent)s.host.content.set(id,entry);
        // Publication and its serial advance together. Later diagnostic/first-
        // frame notifications cannot leave managed metadata trusting retired ink.
        s.host.contentFrame++;
        s.host.contentRecords+=s.contentRecords;s.host.contentReplays+=s.contentReplays;
        s.host.projections=s.projections;
        s.host.projectionRecords+=s.projectionRecords;s.host.projectionReplays+=s.projectionReplays;
        s.root.setAttribute('data-mxui-dom-projection-records',String(s.host.projectionRecords));
        s.root.setAttribute('data-mxui-dom-projection-replays',String(s.host.projectionReplays));
        s.root.setAttribute('data-mxui-dom-projection-entries',String(s.host.projections.length));
        s.root.setAttribute('data-mxui-dom-visited',String(commit.visited));
        s.root.setAttribute('data-mxui-dom-content-records',String(s.host.contentRecords));
        s.root.setAttribute('data-mxui-dom-content-replays',String(s.host.contentReplays));
        s.root.setAttribute('data-mxui-dom-content-entries',String(s.host.content.size));
        s.root.setAttribute('data-mxui-cached-layers',String(cachedLayers.size));
        diagnostics.lastCommitMs=performance.now()-started;
        diagnostics.frames++;diagnostics.lastNodes=commit.nodes;
        diagnostics.submittedPrimitives+=diagnostics.lastNodes;
        s.root.setAttribute('data-mxui-dom-nodes',String(diagnostics.lastNodes));
        s.root.setAttribute('data-mxui-dom-commit-ms',String(diagnostics.lastCommitMs));
        notifyFirstFrame(s.root);
    } finally {finish(s);s.tree=s.current=null;}
}
export function disposeHost(root) {
    const host=hosts.get(root);if(host?.sessions)throw new Error('DOM host is drawing.');
    disposeTemplateLayouts(root);
    axisScrollHandlers.delete(root);
    editorScrollHandlers.delete(root);
    if(!host||host.disposed)return;
    for(const panel of host.pickerPanels?.values()||[])rememberPickerFocus(panel);
    comboHosts.delete(root);refreshComboRelations();
    host.tooltips=null;syncToolTipDescriptions(host,()=>null);
    for(const [id,entry] of cachedLayers)if(entry.host===host)cachedLayers.delete(id);
    surfaceBridges.get(root)?.publish(new Map());surfaceBridges.get(root)?.publishScrolls?.(new Map());surfaceBridges.delete(root);
    for(const id of host.richInline.keys())retireRichInline(host,id);
    for(const entry of host.nodes)remove(entry);host.nodes=[];host.content.clear();host.projections=[];host.releaseFonts?.();host.disposed=true;
    host.measureLocaleCanvas?.remove();
    host.ctx.canvas.width=host.ctx.canvas.height=0;hosts.delete(root);
}

let editorStylesInstalled=false;
function syncTabRelations(state) {
    const panels=hosts.get(state.canvas)?.tabPanels;
    for(const [id,panel] of panels||[]) {
        const owner=state.semanticNodes?.get(id),live=owner?.nativeControl&&owner.role==='tablist';
        comboAttribute(panel,'aria-hidden',live?null:'true');
        if(!live)for(const name of ['aria-labelledby','aria-owns'])comboAttribute(panel,name,null);
    }
    for(const [id,owner] of state.semanticNodes||[]) {
        if(!owner.nativeControl||owner.role!=='tablist')continue;
        const peers=[...state.semanticNodes.values()].filter(peer=>peer.parentId===id);
        const tabs=peers.filter(peer=>peer.role==='tab'),selected=tabs.find(peer=>peer.fields?.[19]==='true');
        const panel=panels?.get(id),panelId=panel?`mxui-tabpanel-${state.semanticHostId}-${id}`:null;
        comboAttribute(owner.element,'aria-multiselectable',null);
        comboAttribute(owner.element,'aria-owns',tabs.map(peer=>peer.element.id).filter(Boolean).join(' ')||null);
        for(const tab of tabs)if(tab.nativeControl)comboAttribute(tab.element,'aria-controls',panelId);
        if(panel) {
            panel.id=panelId;
            comboAttribute(panel,'aria-labelledby',selected?.element.id||null);
            // Body-level semantic fallbacks belong to the content panel rather
            // than being owned by tablist. Actual editors retain Drawing focus.
            comboAttribute(panel,'aria-owns',peers.filter(peer=>peer.role!=='tab').map(peer=>peer.element.id).filter(Boolean).join(' ')||null);
        }
    }
}
function syncExpanderRelations(state) {
    const panels=hosts.get(state.canvas)?.expanderPanels;
    for(const [id,panel] of panels||[]) {
        const owner=state.semanticNodes?.get(id),live=owner?.nativeControl&&owner.role==='expander'&&owner.fields?.[30]==='true';
        panel.inert=!live;comboAttribute(panel,'aria-hidden',live?null:'true');
        if(!live)for(const name of ['aria-labelledby','aria-owns'])comboAttribute(panel,name,null);
    }
    for(const [id,owner] of state.semanticNodes||[]) {
        if(!owner.nativeControl||owner.role!=='expander')continue;
        const panel=owner.fields?.[30]==='true'?panels?.get(id):null;
        const panelId=panel?`mxui-expander-panel-${state.semanticHostId}-${id}`:null;
        comboAttribute(owner.element,'aria-controls',panelId);
        // The disclosure button owns only passive header ink. Its body is a
        // sibling region, including real editors and independently focusable actions.
        comboAttribute(owner.element,'aria-owns',null);
        if(panel) {
            panel.id=panelId;comboAttribute(panel,'aria-labelledby',owner.element.id);
            const peers=[...state.semanticNodes.values()].filter(peer=>peer.parentId===id);
            comboAttribute(panel,'aria-owns',peers.map(peer=>peer.element.id).filter(Boolean).join(' ')||null);
        }
    }
}
function comboAttribute(el,name,value) {
    if(value==null){if(el.hasAttribute(name))el.removeAttribute(name);}
    else if(el.getAttribute(name)!==String(value))el.setAttribute(name,String(value));
}
function refreshComboRelations() {
    const lists=new Map(),panels=new Map(),pickers=new Map(),pickerLabels=new Map();
    for(const record of comboHosts.values())for(const list of record.lists)lists.set(list.popupId,list);
    for(const record of comboHosts.values())for(const panel of record.panels||[])panels.set(panel.popupId,panel);
    for(const record of comboHosts.values())for(const combo of record.controls) {
        if(pickerComboMode(combo.mode)) {
            const panel=combo.expanded?panels.get(combo.popupId):null;
            comboAttribute(combo.element,'aria-haspopup',combo.mode==='button-menu'?'menu':'dialog');
            comboAttribute(combo.element,'aria-expanded',combo.expanded?'true':'false');
            comboAttribute(combo.element,'aria-controls',panel?.element.id||null);
            comboAttribute(combo.element,'aria-activedescendant',null);
            if(!pickers.has(combo.popupId)||combo.editorFocused)pickers.set(combo.popupId,combo);
            const labels=pickerLabels.get(combo.popupId)||[];labels.push(combo.element.id);pickerLabels.set(combo.popupId,labels);continue;
        }
        const list=combo.expanded?lists.get(combo.popupId):null;
        comboAttribute(combo.element,'aria-haspopup','listbox');
        comboAttribute(combo.element,'aria-expanded',combo.expanded?'true':'false');
        comboAttribute(combo.element,'aria-controls',list?.element.id||null);
        comboAttribute(combo.element,'aria-activedescendant',list?.active||null);
    }
    for(const panel of panels.values()) {
        const owner=pickers.get(panel.popupId),live=owner?.expanded===true;
        if(!live)rememberPickerFocus(panel);
        panel.element.inert=!live;comboAttribute(panel.element,'aria-hidden',live?null:'true');
        comboAttribute(panel.element,'aria-labelledby',live?pickerLabels.get(panel.popupId).join(' '):null);
    }
    if(pickerFocusReturn) {
        const {panel,doc}=pickerFocusReturn,owner=pickers.get(panel.popupId),active=doc.activeElement;
        const owned=!active||active===doc.body||insidePicker(panel,active);
        if(!owner||!owned||doc.hasFocus?.()===false)pickerFocusReturn=null;
        else if(!owner.expanded) {
            pickerFocusReturn=null;
            if(owner.editorFocused&&!owner.element.disabled)owner.bridge.focus(owner.element);
        }
    }
}
function comboEditor(entry,owner) {
    const el=entry.element;
    if(owner?.nativeControl&&owner.role==='combobox'&&!selectComboMode(owner.element.getAttribute('data-mxui-dom-combo-mode'))) {
        entry.domComboOwner=owner;
        comboAttribute(el,'data-mxui-dom-combo',String(entry.parentId));
        comboAttribute(el,'data-mxui-dom-combo-search',['search','multiple-search'].includes(owner.element.getAttribute('data-mxui-dom-combo-mode'))?'':null);
        comboAttribute(el,'data-mxui-dom-combo-multiple',owner.element.getAttribute('data-mxui-dom-combo-mode').startsWith('multiple-')?'':null);
        const mode=owner.element.getAttribute('data-mxui-dom-combo-mode');
        comboAttribute(el,'data-mxui-dom-picker',pickerComboMode(mode)?mode:null);
        comboAttribute(el,'role','combobox');comboAttribute(el,'aria-autocomplete',pickerComboMode(mode)?'none':mode==='autocomplete-inline'?'both':'list');
        comboAttribute(el,'aria-busy',owner.element.getAttribute('aria-busy'));
        comboAttribute(el,'aria-label',decodeURIComponent(mode==='date-range-picker'?entry.fields?.[3]||'':owner.fields?.[3]||entry.fields?.[3]||''));
    } else if(entry.domComboOwner) {
        entry.domComboOwner=null;
        for(const name of ['data-mxui-dom-combo','data-mxui-dom-combo-search','data-mxui-dom-combo-multiple','data-mxui-dom-picker','role','aria-autocomplete','aria-busy','aria-haspopup','aria-expanded','aria-controls','aria-activedescendant'])el.removeAttribute(name);
        comboAttribute(el,'aria-label',decodeURIComponent(entry.fields?.[3]||''));
    }
}
function syncComboRelations(state,editors) {
    const host=hosts.get(state.canvas),controls=[],lists=[];
    for(const control of host?.combos?.values()||[]) {
        const entry=state.semanticNodes?.get(control.id);
        if(!entry?.nativeControl||entry.element!==control.element)continue;
        if(control.kind==='listbox') {
            const multiple=entry.fields?.[21]==='true';
            const active=[...state.semanticNodes.values()].find(peer=>peer.role==='option'&&peer.parentId===control.id&&
                (multiple?peer.element.getAttribute('data-mxui-dom-option-active')==='true':peer.isFocused||peer.fields?.[19]==='true'));
            lists.push({...control,active:active?.element.id});
        } else {
            const trigger=pickerTriggerMode(control.mode);
            const candidates=editors.get(control.id)||[],editor=candidates[0],element=selectComboMode(control.mode)||trigger?control.element:editor?.element;
            if(!selectComboMode(control.mode)&&!trigger)for(const name of ['aria-expanded','aria-controls','aria-activedescendant'])comboAttribute(control.element,name,null);
            const presented=control.mode==='date-range-picker'?candidates:[{element,focused:editor?.focused===true}];
            for(const candidate of presented)if(candidate.element)controls.push({...control,element:candidate.element,expanded:trigger?control.expanded:entry.fields?.[30]==='true',editorFocused:trigger?entry.isFocused===true:candidate.focused===true,bridge:state.nativeControlBridge});
        }
    }
    const panels=[...(host?.pickerPanels?.values()||[])];
    if(controls.length||lists.length||panels.length)comboHosts.set(state.canvas,{controls,lists,panels});else comboHosts.delete(state.canvas);
    refreshComboRelations();
}
function numberEditor(entry,owner) {
    const el=entry.element,f=owner?.fields;
    if(owner?.nativeControl&&owner.role==='spinbutton'&&f) {
        // A spinbutton is an atomic AT node. Put that role on the real text
        // input, never around its editor (which Chromium would then flatten).
        entry.domNumberOwner=owner;
        el.setAttribute('data-mxui-dom-number',String(f[0]));el.setAttribute('role','spinbutton');
        el.setAttribute('aria-label',decodeURIComponent(f[3]||entry.fields?.[3]||''));
        el.setAttribute('aria-valuemin',f[24]);el.setAttribute('aria-valuemax',f[25]);
        if(f[29]==='1')el.setAttribute('aria-valuenow',f[26]);else el.removeAttribute('aria-valuenow');
        if(el.value)el.setAttribute('aria-valuetext',el.value);else el.removeAttribute('aria-valuetext');
        el.setAttribute('aria-readonly',f[28]==='1'?'true':'false');
    } else if(entry.domNumberOwner) {
        entry.domNumberOwner=null;
        for(const name of ['data-mxui-dom-number','role','aria-valuemin','aria-valuemax','aria-valuenow','aria-valuetext','aria-readonly'])el.removeAttribute(name);
        el.setAttribute('aria-label',decodeURIComponent(entry.fields?.[3]||''));
    }
}
export function attachEditorScroll(state, submit) {
    editorScrollHandlers.set(state.canvas, submit);
}

function editorScrollAxes(element) {
    const sign = getComputedStyle(element).direction === 'rtl' ? -1 : 1;
    return [
        {offset: 'scrollLeft', sign, limit: Math.max(0, element.scrollWidth - element.clientWidth)},
        {offset: 'scrollTop', sign: 1, limit: Math.max(0, element.scrollHeight - element.clientHeight)}
    ];
}

function syncEditorScroll(state, entry, id, percentages) {
    const element = entry.element;
    let scroll = entry.domEditorScroll;
    if (!scroll) {
        entry.domEditorScroll = scroll = {committed: [-1, -1], observed: [0, 0], limits: [0, 0]};
        const listener = () => {
            if (entry.domEditorScroll !== scroll || state.semanticNodes.get(id) !== entry || element.disabled) return;
            const axes = editorScrollAxes(element);
            const latest = axes.map(axis => axis.sign * element[axis.offset]);
            const changes = axes.map(({limit}, index) => limit > 0 && scroll.committed[index] >= 0 &&
                Math.abs(latest[index] - scroll.observed[index]) > .01 ? Math.max(0, Math.min(100, 100 * latest[index] / limit)) : -1);
            scroll.observed = latest;
            if (changes.some(value => value >= 0) && !editorScrollHandlers.get(state.canvas)?.(id, ...changes))
                scroll.committed = [NaN, NaN];
        };
        element.addEventListener('scroll', listener);
        scroll.dispose = () => element.removeEventListener('scroll', listener);
        entry.listeners.push(scroll.dispose);
    }
    const axes = editorScrollAxes(element);
    for (const [index, {offset, sign, limit}] of axes.entries()) {
        const percent = percentages[index];
        if (scroll.committed[index] !== percent || scroll.limits[index] !== limit) {
            scroll.committed[index] = percent;
            scroll.limits[index] = limit;
            const target = sign * limit * Math.max(0, percent) / 100;
            if (Math.abs(element[offset] - target) >= 1) element[offset] = target;
            scroll.observed[index] = sign * element[offset];
        }
    }
}

function retireEditorScroll(entry) {
    const scroll = entry.domEditorScroll;
    if (!scroll) return;
    scroll.dispose();
    const index = entry.listeners.indexOf(scroll.dispose);
    if (index >= 0) entry.listeners.splice(index, 1);
    entry.domEditorScroll = null;
    entry.element.removeAttribute('data-mxui-dom-editor-scroll');
    entry.element.removeAttribute('wrap');
}

export function attachRenderBridge(state) {
    const bridge=state.nativeControlBridge;
    if(!bridge)throw new Error('DOM control presentation requires the matching render surface module.');
    if(state.canvas)surfaceBridges.set(state.canvas,bridge);
    return bridge;
}

function syncEditorValidation(entry,error) {
    const el=entry.element;
    let validation=entry.domEditorValidation;
    if(!error) {
        if(!validation)return;
        validation.dispose();
        const index=entry.listeners.indexOf(validation.dispose);
        if(index>=0)entry.listeners.splice(index,1);
        return;
    }
    const [message,name]=error;
    if(name!==undefined&&!entry.domNumberOwner&&(!entry.domComboOwner||el.getAttribute('data-mxui-dom-picker')==='date-range-picker'))
        comboAttribute(el,'aria-label',name);
    if(!validation) {
        const doc=el.ownerDocument;
        const description=doc.createElement('span');
        description.id=`${el.id}-validation-error`;
        description.hidden=true;
        description.textContent=message;
        doc.body.appendChild(description);
        const dispose=()=>{
            entry.domEditorValidation=null;
            comboAttribute(el,'aria-invalid',null);
            replaceDescriptions(el,[description.id],[]);
            description.remove();
        };
        entry.domEditorValidation=validation={description,dispose};
        entry.listeners.push(dispose);
        replaceDescriptions(el,[],[description.id]);
    }
    if(validation.description.textContent!==message)validation.description.textContent=message;
    comboAttribute(el,'aria-invalid','true');
}

export function syncEditors(state,rows,errors='') {
    const bridge=attachRenderBridge(state);
    const ownedFocusBefore=bridge.ownsFocus();
    if(!editorStylesInstalled) {
        const style=document.createElement('style');
        style.textContent='[data-mxui-dom-editor]::placeholder{color:var(--mxui-placeholder)}' +
            '[data-mxui-dom-editor]::selection,[data-mxui-dom-rich-editor] *::selection{background:var(--mxui-selection)}' +
            '[data-mxui-dom-rich-inline][data-selected]{background:var(--mxui-selection)}' +
            '[data-mxui-dom-rich-text-block] span::selection{background:var(--mxui-selection);color:var(--mxui-selection-foreground,currentColor)}' +
            '[data-mxui-dom-rich-editor]:empty::before{content:attr(data-placeholder);color:var(--mxui-placeholder);pointer-events:none}' +
            '[data-mxui-dom-rich-editor] [data-mxui-rich-visible-hyphen]::after{content:"-"}';
        document.head.appendChild(style);editorStylesInstalled=true;
    }
    const validationErrors=new Map();
    for(const row of errors.split('\n')) {
        if(!row)continue;
        const [id,...error]=row.split('\t').map(decodeURIComponent);
        validationErrors.set(Number(id),error);
    }
    const seen=new Set(),comboEditors=new Map(),scrollingEditors=[];let focused=null,focusedRich=null,editorsMoved=false;
    for(const row of rows.split('\n')) {
        if(!row)continue;const fields=row.split('\t'),values=fields.map(decodeURIComponent),id=Number(values[0]);
        const entry=state.semanticNodes?.get(id);if(!entry||entry.role!=='textbox')continue;
        const rich=values[21]==='rich';
        if(rich!==!!entry.richView)continue;
        seen.add(id);const el=entry.element;
        numberEditor(entry,state.semanticNodes.get(entry.parentId));
        comboEditor(entry,state.semanticNodes.get(entry.parentId));
        syncEditorValidation(entry,validationErrors.get(id));
        if(entry.domComboOwner) {
            const candidates=comboEditors.get(entry.parentId)||[];candidates.push({element:el,focused:entry.isFocused});comboEditors.set(entry.parentId,candidates);
        }
        if(entry.isFocused){focused=el;focusedRich=entry.richView;}
        const slot=hosts.get(state.canvas)?.editorSlots?.get(id)??null,slotChanged=entry.domEditorSlot!==slot;
        entry.domEditorSlot=slot;
        const scrollField = rich ? 24 : 22;
        const viewport = !!slot && values.length >= scrollField + 2;
        const styleFieldCount = rich ? 23 : 22;
        const styleRow = fields.length > styleFieldCount ? fields.slice(0, styleFieldCount).join('\t') : row;
        const viewportChanged = entry.domEditorViewport !== viewport;
        if (viewportChanged) {
            entry.domEditorViewport = viewport;
            entry.positionDirty = true;
            editorsMoved = true;
        }
        if(entry.domEditorRow!==styleRow||slotChanged||viewportChanged) {
            entry.domEditorRow=styleRow;
            editorsMoved=bridge.presentEditor(entry,true)||editorsMoved;
            const [,family,size,weight,fontStyle,foreground,caret,selection,placeholder,placeholderColor,left,top,right,bottom,align,direction,lineHeight='normal',clipLeft='0',clipTop='0',clipRight='0',clipBottom='0']=values;
            const [baseAlignment,paragraphAlign]=align.split('|');
            el.setAttribute('data-mxui-dom-editor','');el.setAttribute('dir',direction);
            if(!rich)el.placeholder=placeholder;
            Object.assign(el.style,{opacity:'1',pointerEvents:'auto',background:'transparent',color:foreground,
                caretColor:caret,fontFamily:family,fontSize:px(Number(size)),fontWeight:weight,fontStyle,
                boxSizing:'border-box',padding:`${top}px ${right}px ${bottom}px ${left}px`,
                textAlign:paragraphAlign||baseAlignment,textAlignLast:paragraphAlign?baseAlignment:'',
                lineHeight,outline:'none',resize:'none',
                // Template viewport excludes adorners before the owner's padding
                // is applied. Include that padding at occupied edges: otherwise
                // half of a clear/reveal button remains covered by the input.
                clipPath:`inset(${Number(clipTop)>0?top:0}px ${Number(clipRight)>0?right:0}px ${Number(clipBottom)>0?bottom:0}px ${Number(clipLeft)>0?left:0}px)`});
            el.style.setProperty('--mxui-selection',selection);el.style.setProperty('--mxui-placeholder',placeholderColor);
            if (rich) {
                el.setAttribute('data-mxui-dom-rich-editor', '');
                el.setAttribute('data-placeholder', placeholder);
                Object.assign(el.style,{whiteSpace:values[22]==='wrap'?'pre-wrap':'pre',overflow:'auto',userSelect:'text',
                    unicodeBidi:direction==='auto'?'plaintext':'',hyphens:'manual',webkitHyphens:'manual',
                    overflowWrap:values[22]==='wrap'?'break-word':''});
            }
            if (viewport) {
                if (!rich) el.setAttribute('wrap', values[21]);
                el.setAttribute('data-mxui-dom-editor-scroll', '');
                el.style.scrollbarWidth = 'none';
            } else {
                retireEditorScroll(entry);
                el.style.scrollbarWidth = '';
            }
        }
        if (rich) entry.richView.render(values[23]??'',hosts.get(state.canvas)?.richInline.get(id),values[22]==='wrap');
        if (viewport) scrollingEditors.push([entry,id,[Number(values[scrollField]),Number(values[scrollField+1])]]);
    }
    for(const [id,entry] of state.semanticNodes||[])if(entry.domEditorRow&&!seen.has(id)) {
        numberEditor(entry,null);
        comboEditor(entry,null);
        syncEditorValidation(entry,null);
        retireEditorScroll(entry);
        entry.domEditorViewport=false;
        entry.domEditorSlot=null;
        entry.element.style.scrollbarWidth='';
        entry.domEditorRow=null;editorsMoved=bridge.presentEditor(entry,false)||editorsMoved;entry.element.removeAttribute('data-mxui-dom-editor');
        entry.element.style.opacity='0';entry.element.style.pointerEvents='none';
    }
    syncComboRelations(state,comboEditors);
    syncTabRelations(state);
    syncExpanderRelations(state);
    const host=hosts.get(state.canvas);
    if(host)syncToolTipDescriptions(host,id=>state.semanticNodes?.get(id)?.element);
    if(editorsMoved)bridge.positionEditors();
    for (const [entry,id,percentages] of scrollingEditors) syncEditorScroll(state, entry, id, percentages);
    // Drawing owns Tab order; move browser focus when that logical focus changes.
    // Never reclaim focus after the user leaves this surface for another window.
    const nativeFocused=bridge.focusedPeer ? bridge.focusedPeer() :
        [...(state.semanticNodes?.values()||[])].find(entry=>entry.nativeControl&&entry.isFocused)?.element;
    // Calendar's shared focus is on its non-semantic body. The visible dialog is
    // that body's DOM focus target; semantic child focus always takes precedence.
    const pickerFocused=[...(hosts.get(state.canvas)?.pickerPanels?.values()||[])].find(panel=>panel.focused&&!panel.element.inert)?.element;
    const ownsFocus=bridge.ownsFocus();
    // A modal without a visible focused peer still owns browser focus.
    const modal=hosts.get(state.canvas)?.activeModal??null;
    state.nativePopupFocus=modal;
    const target=focused??nativeFocused??pickerFocused??modal??state.canvas;
    const focusedId=target.id||target.getAttribute("data-mxui-dom-popup-region")||null;
    if(state.domFocusedEditor!==focusedId||target&&document.activeElement!==target&&ownsFocus) {
        state.domFocusedEditor=focusedId;
        // A browser pointer press can already have focused the peer and placed its caret.
        if((ownsFocus||ownedFocusBefore)&&document.activeElement!==target) {
            bridge.focus(target);
            focusedRich?.restoreSelection();
        }
    }
}
// 3D projection: a CSS matrix3d group (the homography with z passed through); the browser composites it natively.
export function pushProjection(s,m) {
    alive(s); if(m?.length!==9||!Array.from(m).every(Number.isFinite))throw new Error('Invalid DOM projection.');
    const [a,b,c,d,e,f,g,h,i]=m;
    s.layers.push({kind:'projection',parent:s.current,node:group(s,{transform:`matrix3d(${a},${b},0,${c},${d},${e},0,${f},0,0,1,0,${g},${h},0,${i})`})});
}
export function popProjection(s) {
    const layer=s.layers.pop(); if(layer?.kind!=='projection')throw new Error('Unbalanced DOM projection.'); s.current=layer.parent;
}
// Blend layers: an isolated group with CSS mix-blend-mode (the browser composites natively). CSS has no Porter-Duff
// compositing, so only source-over, plus-lighter and the separable / HSL modes exist here; masks (DestinationIn) are
// reported unsupported by the C# session. Modes are DrawingBlendMode ordinals.
const mixBlendModes=['normal',null,null,null,null,null,null,null,null,null,null,'plus-lighter','screen','overlay','darken','lighten',
    'color-dodge','color-burn','hard-light','soft-light','difference','exclusion','multiply','hue','saturation','color','luminosity'];
export function pushBlendLayer(s,opacity,mode) {
    alive(s); const blend=mixBlendModes[mode];
    if(!(opacity>=0&&opacity<=1)||!blend)throw new Error('Unsupported DOM blend layer.');
    s.layers.push({kind:'blend',parent:s.current,opacity,node:group(s,blend==='normal'?{}:{isolation:'isolate',mixBlendMode:blend})});
}
export function popBlendLayer(s) {
    const layer=s.layers.pop(); if(layer?.kind!=='blend')throw new Error('Unbalanced DOM blend layer.');
    if(layer.opacity<1)layer.node.style.opacity=String(layer.opacity); s.current=layer.parent;
}
// A brush mask is an alpha SVG image applied to the isolated content group, then blended into its backdrop.
// This is a native CSS/SVG composition path; it does not advertise arbitrary Porter-Duff operations.
export function pushBrushMask(s,image,mode,x,y,width,height) {
    alive(s); const blend=mixBlendModes[mode];
    if(!blend||![x,y,width,height].every(Number.isFinite)||width<=0||height<=0||
        typeof image!=='string'||!image.startsWith('url("data:image/svg+xml,'))throw new Error('Invalid DOM brush mask.');
    const position=`${x}px ${y}px`,size=`${width}px ${height}px`;
    s.layers.push({kind:'brush-mask',parent:s.current,node:group(s,{isolation:'isolate',mixBlendMode:blend,
        maskImage:image,maskMode:'alpha',maskRepeat:'no-repeat',maskPosition:position,maskSize:size,
        webkitMaskImage:image,webkitMaskRepeat:'no-repeat',webkitMaskPosition:position,webkitMaskSize:size})});
}
export function popBrushMask(s) {
    const layer=s.layers.pop(); if(layer?.kind!=='brush-mask')throw new Error('Unbalanced DOM brush mask.'); s.current=layer.parent;
}
// Retained subtree layers (CacheMode / BitmapCache): the vnodes recorded for the subtree are kept and appended again while
// its content epoch is unchanged, so the retained DOM diff sees no change and the subtree is not regenerated.
const cachedLayers=new Map();
export function tryDrawCachedLayer(s,id,epoch,slot) {
    return tryDrawCachedLayerWithReason(s,id,epoch,slot)===0;
}
// Shared diagnostic protocol: 0 replayed, 1 missing, 2 epoch, 3 slot, 4 raster scale, 5 host.
export function tryDrawCachedLayerWithReason(s,id,epoch,slot) {
    alive(s); const entry=cachedLayers.get(id);
    if(!entry)return 1;
    if(entry.host!==s.host)return 5;
    if(entry.epoch!==epoch)return 2;
    if(entry.slot!==slot)return 3;
    append(s,entry.node); return 0;
}
export function pushCachedLayer(s,id,epoch,slot) { alive(s); s.layers.push({kind:'cache',parent:s.current,id,epoch,slot,node:group(s,{})}); }
export function popCachedLayer(s,retain=true) {
    const layer=s.layers.pop(); if(layer?.kind!=='cache')throw new Error('Unbalanced DOM cached layer.');
    if(retain)cachedLayers.set(layer.id,{host:s.host,epoch:layer.epoch,slot:layer.slot,node:layer.node}); s.current=layer.parent;
}
export function releaseCachedLayer(id) { cachedLayers.delete(id); }
export function getCachedLayerCount() { return cachedLayers.size; }
