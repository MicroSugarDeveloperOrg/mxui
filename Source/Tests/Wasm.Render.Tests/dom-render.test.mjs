import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const shared = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js', import.meta.url),'utf8');
const sharedUrl = `data:text/javascript;base64,${Buffer.from(shared).toString('base64')}`;
const renderSource = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/render.js', import.meta.url),'utf8');
const renderUrl = `data:text/javascript;base64,${Buffer.from(renderSource).toString('base64')}`;
const renderApi = await import(renderUrl);
const templateSource=await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Dom/wwwroot/template-layout.js',import.meta.url),'utf8');
const templateUrl=`data:text/javascript;base64,${Buffer.from(templateSource).toString('base64')}`;
const richSource=await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Dom/wwwroot/rich-editor.js',import.meta.url),'utf8');
const richUrl=`data:text/javascript;base64,${Buffer.from(richSource).toString('base64')}`;
const richBlockSource=await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Dom/wwwroot/rich-text-block.js',import.meta.url),'utf8');
const richBlockUrl=`data:text/javascript;base64,${Buffer.from(richBlockSource).toString('base64')}`;
const source = (await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Dom/wwwroot/dom.js',import.meta.url),'utf8'))
    .replace('../Mxui.Wasm.Render/drawing.js',sharedUrl).replace('../Mxui.Wasm.Render/render.js',renderUrl).replaceAll('./template-layout.js',templateUrl).replace('./rich-editor.js',richUrl).replace('./rich-text-block.js',richBlockUrl);
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);
function nativeState(state) {
    for(const entry of state.semanticNodes.values())entry.bounds??=[0,0,80,30];
    state.nativeControlBridge ??= {ownsFocus:()=>renderApi.ownsSemanticFocus(state),
        focus:element=>renderApi.focusSemanticPeer(state,element),presentEditor:(entry,visible)=>renderApi.setNativeEditorPresentation(state,entry,visible),positionEditors:()=>renderApi.positionSemantics(state),publish(){}};
    return state;
}

test('a live empty modal receives DOM focus and a covered dialog is inert',()=>{
    const f=fixture();let focus=null;
    const state=nativeState({canvas:f.root,semanticNodes:new Map(),nativeControlBridge:{
        ownsFocus:()=>true,focus:target=>{focus=target;},publish(){}}});
    const paint=(nested)=>{
        const s=api.begin(f.root,1,1,420,300,[]);
        assert(api.beginPopupRegion(s,1,'Outer',200,200,true,nested));api.endPopupRegion(s);
        if(nested){assert(api.beginPopupRegion(s,2,'Inner',160,100,true,false));api.endPopupRegion(s);}
        api.end(s);api.syncEditors(state,'');
    };
    paint(false);const outer=f.root.children[0];
    assert.equal(focus,outer);assert.equal(outer.getAttribute('aria-modal'),'true');
    paint(true);const inner=f.root.children[1];
    assert.equal(focus,inner);assert.equal(inner.getAttribute('role'),'dialog');
    assert.equal(outer.hasAttribute('inert'),true);assert.equal(outer.hasAttribute('aria-modal'),false);
    paint(false);assert.equal(focus,outer);assert.equal(outer.hasAttribute('inert'),false);
    api.disposeHost(f.root);
});

test('menu shells expose native items and retire the submenu relation', () => {
    const f=fixture();
    const paint=(open,branch=true)=>{
        const s=api.begin(f.root,1,1,420,300,[]);
        assert(api.beginMenu(s,10,0,'Commands',220,32,'menubar'));
        api.beginNativeControl(s,4,'File',true,80,32,'menuitem','false',false,branch?4:0);
        api.endNativeControl(s);api.endMenu(s);
        if(open) {
            assert(api.beginMenu(s,11,4,'File',120,32,'menu'));
            api.beginNativeControl(s,5,'Mark',true,120,32,'menuitemcheckbox','true');api.endNativeControl(s);
            api.endMenu(s);
        }
        api.end(s);
        return f.root.children[0].children[0];
    };
    const trigger=paint(true), popup=f.root.children[1];
    assert.equal(f.root.children[0].getAttribute('role'),'menubar');
    assert.equal(trigger.getAttribute('role'),'menuitem');
    assert.equal(trigger.getAttribute('aria-haspopup'),'menu');
    assert.equal(trigger.getAttribute('aria-controls'),popup.getAttribute('id'));
    assert.equal(popup.children[0].getAttribute('role'),'menuitemcheckbox');
    assert.equal(popup.children[0].getAttribute('aria-checked'),'true');
    assert.equal(paint(false,false),trigger);
    assert.equal(trigger.hasAttribute('aria-haspopup'),false);
    assert.equal(trigger.hasAttribute('aria-controls'),false);
    api.disposeHost(f.root);
});

test('feedback removes its own tooltip description and leaves notification actions outside the live region', () => {
    const f=fixture();
    const paint=(tooltip,urgent=false)=>{
        const s=api.begin(f.root,1,1,420,300,[]);
        api.beginNativeControl(s,1,'Open',true,80,32);api.endNativeControl(s);
        if(tooltip) {
            assert(api.beginFeedback(s,5,'tooltip','','Description',1,false,false,120,30));
            api.endFeedback(s);
        }
        assert(api.beginFeedback(s,6,'notification','Task','Complete',0,urgent,false,140,60));
        api.beginNativeControl(s,2,'Close',true,20,20);api.endNativeControl(s);
        api.endFeedback(s);api.end(s);
    };
    paint(false);
    const [anchor,card]=f.root.children;
    anchor.setAttribute('aria-describedby','external-description');
    paint(true);
    const tooltip=f.root.children[1];
    assert.equal(tooltip.attrs.role,'tooltip');
    assert.equal(anchor.attrs['aria-describedby'],'external-description '+tooltip.attrs.id);
    assert.equal(card.children[0].attrs.role,'status');
    assert.equal(card.children[1].tagName,'BUTTON');

    paint(false,true);
    assert.equal(f.root.children[0],anchor);
    assert.equal(f.root.children[1],card);
    assert.equal(anchor.attrs['aria-describedby'],'external-description');
    assert.equal(card.children[0].attrs.role,'alert');
    assert.equal(card.children[0].text,'Task Complete');
    api.disposeHost(f.root);
});

test('exports match the shared statically generated interop contract',async()=>{
    const contract=await readFile(new URL('../../Shared/ProjectWasmRenderShared/WasmDrawingInterop.cs',import.meta.url),'utf8');
    const domColorFilters=await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Dom/DomColorFilters.cs',import.meta.url),'utf8');
    const imports = source => Array.from(source.matchAll(/\[JSImport\("([^"]+)"/g), match => match[1]);
    const importBlock = guard => {
        const blocks = Array.from(contract.matchAll(new RegExp(`^#if ${guard}\\r?\\n[\\s\\S]*?^#endif`, 'gm')), match => match[0])
            .filter(section => section.includes('[JSImport('));
        assert.equal(blocks.length, 1, `Expected one #if ${guard} [JSImport] block in WasmDrawingInterop.cs`);
        return blocks[0];
    };
    // Check the actual guards before comparing the DOM build's imports with its exports.
    const skiaBlock = importBlock('MXUI_WASM_SKIA');
    assert.deepEqual(imports(skiaBlock), ['pushGpuRasterEffect']);
    const webgl2Block = importBlock('MXUI_WEBGL2');
    assert.deepEqual(imports(webgl2Block), ['prepareShader', 'pushShader', 'setShaderImage', 'setShaderData', 'pushColorFilter']);
    const pixelBlock = importBlock('!MXUI_WASM_DOM');
    assert.deepEqual(imports(pixelBlock), ['pushPixelLayer', 'readPixelLayer', 'popPixelLayer']);
    let shared = contract;
    for (const excluded of [skiaBlock, webgl2Block, pixelBlock]) shared = shared.replace(excluded, '');
    for (const name of [...imports(shared), ...imports(domColorFilters)])
        assert.equal(typeof api[name], 'function', name);
});
globalThis.requestAnimationFrame = callback => { callback(0); return 1; };

function fixture() {
    let contexts=0,uploads=0;
    class Element extends EventTarget {
        constructor(tag,doc,ns=null) { super();this.tagName=tag.toUpperCase();this.ownerDocument=doc;this.ns=ns;this.children=[];
            this.style={setProperty(name,value){this[name]=value;}};this.attrs={};this.isConnected=true;this.parentNode=null;this.scrollWrites=0;this._scrollTop=0; }
        get scrollTop(){return this._scrollTop;}
        set scrollTop(value){this._scrollTop=value;this.scrollWrites++;}
        setAttribute(name,value){this.attrs[name]=value;}
        getAttribute(name){return this.attrs[name]??null;}
        hasAttribute(name){return name in this.attrs;}
        removeAttribute(name){delete this.attrs[name];}
        focus(){this.ownerDocument.activeElement=this;}
        getBoundingClientRect(){return {left:100,top:200,width:800,height:600};}
        insertBefore(el,next){if(el.parentNode)el.remove();const at=next?this.children.indexOf(next):this.children.length;
            this.children.splice(at,0,el);el.parentNode=this;}
        appendChild(el){this.insertBefore(el,null);}
        attachShadow(){return this.shadowRoot=new Element('shadow-root',this.ownerDocument);}
        remove(){if(this.parentNode){const p=this.parentNode;p.children.splice(p.children.indexOf(this),1);this.parentNode=null;}}
        set textContent(value){this.text=value;for(const child of this.children)child.parentNode=null;this.children=[];}
        getContext(kind) {assert.equal(this.tagName,'CANVAS','Only detached font/image encoding canvases may acquire a context.');assert.equal(kind,'2d');contexts++;
            return {canvas:this,save(){},restore(){},putImageData(){uploads++;},measureText(text){return {width:text.length*7,actualBoundingBoxAscent:11,actualBoundingBoxDescent:3};}};}
        toDataURL(){return 'data:image/png;base64,source-pixels';}
    }
    const doc={createElement(tag){return new Element(tag,doc);},createElementNS(ns,tag){return new Element(tag,doc,ns);},dispatchEvent(){}};
    doc.head=new Element('head',doc);doc.body=new Element('body',doc);globalThis.document=doc;
    const root=new Element('div',doc);root.width=800;root.height=600;
    return {root,doc,get contexts(){return contexts;},get uploads(){return uploads;}};
}

test('rich text blocks retain visible lines and keep custom drawing outside the selected text',()=>{
    const f=fixture(),row=(...fields)=>fields.map(encodeURIComponent).join('\t');
    const style=row('Arial','14px','400','normal','black','en','blue','','semi-condensed','1px','"liga" 0');
    const cached=api.begin(f.root,1,1,800,600,[]);
    api.pushCachedLayer(cached,88,0,0);
    assert.equal(api.beginRichTextBlock(cached,10,240,60,true,style,''),false);
    api.popCachedLayer(cached,false);
    api.abort(cached);
    const text=(value,...geometry)=>row(value,'','','','','','','',...geometry);
    const paint=(trim)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        const packet=['line\t0\t3\t0\t0\tltr','run\t'+text('A'),'run\t'+text('\uFFFC','20','12','-4'),
            'run\t'+row('B','Arial','14px','400','normal','','','','','','','','','1','normal','0px','"liga" 1'),trim?'ellipsis\t'+text('…'):'line\t4\t1\t0\t20\tltr',
            ...(trim?[]:['run\t'+text('C')])].join('\n');
        assert.equal(api.beginRichTextBlock(s,10,240,60,true,style,packet),true);
        api.beginRichTextBlockInk(s,0);
        api.fillRectangle(s,0,0,20,12,'red');
        api.endRichTextBlockInk(s);api.endRichTextBlock(s);api.end(s);
    };
    paint(false);
    const block=f.root.children[0],line=block.children[0],atom=line.children[1],host=atom.children[1];
    assert.equal(block.getAttribute('aria-readonly'),'true');
    assert.equal(block.style.fontStretch,'semi-condensed');
    assert.equal(block.style.letterSpacing,'1px');
    assert.equal(block.style.fontFeatureSettings,'"liga" 0');
    assert.equal(line.children[2].style.fontFeatureSettings,'"liga" 1');
    assert.equal(line.children[2].style.letterSpacing,'0px');
    assert.equal(line.getAttribute('aria-hidden'),null);
    assert.equal(atom.children[0].text,'\uFFFC');
    assert.equal(host.shadowRoot.children[0].style.background,'red');
    assert.equal(block.children[1].getAttribute('data-mxui-rich-line'),'4');
    paint(true);
    assert.equal(f.root.children[0],block);
    assert.equal(block.children.length,1);
    assert.equal(line.children[3].getAttribute('aria-hidden'),'true');
    assert.equal(line.children[3].text,'…');
    assert.equal(line.children[1].children[1],host);
    api.disposeHost(f.root);
    assert.equal(f.root.children.length,0);
});

test('custom rich paragraphs keep visual positions and logical source order',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    const row=(...fields)=>fields.map(encodeURIComponent).join('\t');
    const style=row('Arial','14px','400','normal','black','en','blue','');
    const text=value=>row(value,'','','','','','','');
    const packet=['line\t0\t4\t10\t0\trtl\t120\t24',
        'piece\t80\t0\t40\t24\trtl\t0','run\t'+text('אב'),
        'piece\t55\t0\t25\t24\trtl\t20','run\t'+text(' '),
        'piece\t15\t0\t40\t24\trtl\t0','run\t'+text('ג'),
        'piece\t0\t0\t15\t24\trtl\t0','hyphen\t'+text('-')].join('\n');
    assert.equal(api.beginRichTextBlock(s,10,130,24,true,style,packet),true);
    api.endRichTextBlock(s);api.end(s);
    const line=f.root.children[0].children[0];
    assert.equal(line.style.width,'120px');assert.equal(line.getAttribute('dir'),'rtl');
    assert.deepEqual(line.children.map(piece=>piece.style.left),['80px','55px','15px','0px']);
    assert.equal(line.children[1].style.letterSpacing,'20px');
    assert.deepEqual(line.children.slice(0,3).map(piece=>piece.children[0].text),['אב',' ','ג']);
    assert.equal(line.children[0].children[0].getAttribute('aria-hidden'),null);
    const marker=line.children[3].children[0];
    assert.equal(marker.getAttribute('data-mxui-rich-hyphen'),'');
    assert.equal(marker.getAttribute('aria-hidden'),'true');
    assert.equal(marker.hasAttribute('data-mxui-rich-run'),false);
    api.disposeHost(f.root);
});

test('DOM measurement applies and restores an element locale and retires the hidden canvas',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    const observed=[],measure=s.ctx.measureText;
    s.ctx.measureText=text=>{observed.push(s.ctx.canvas.getAttribute('lang'));return measure(text);};
    assert.equal(f.doc.body.children.length,0);
    const layout=api.createTextLayout(s,'中文 Hello','sans-serif',14,false,false,300,100,0,0,0,1,0,14,'zh-CN');
    assert(observed.length>0&&observed.every(language=>language==='zh-CN'));
    assert.equal(layout.language,'zh-CN');
    assert.equal(s.ctx.canvas.getAttribute('lang'),null);
    assert.equal(s.ctx.canvas.hidden,true);assert.equal(s.ctx.canvas.parentNode,f.doc.body);
    assert.equal(s.ctx.canvas.getAttribute('aria-hidden'),'true');
    const other=api.createTextLayout(s,'مرحبا','sans-serif',14,false,false,300,100,0,0,0,2,0,14,'ar');
    assert.equal(observed.at(-1),'ar');
    assert.equal(f.doc.body.children.length,1);
    api.disposeTextLayout(layout);api.disposeTextLayout(other);api.end(s);api.disposeHost(f.root);
    assert.equal(f.doc.body.children.length,0);
});

test('image brushes crop, mirror and clip projected tiles without repainting a canvas',()=>{
    const f=fixture(),token=api.createImageToken(),previousImageData=globalThis.ImageData;
    globalThis.ImageData=class {constructor(data,width,height){Object.assign(this,{data,width,height});}};
    try {
        const path=[0,2,3,0,0,0,0,1,30,3,0,0,0,0,1,30,20,0,0,0,0,3,0,0,0,0,0,0];
        const paint=rgba=>{const s=api.begin(f.root,1,1,800,600,[]);
            api.fillImageBrush(s,token,rgba,16,8,path,true,true,2,3,28,17,
                [4,2,8,4,-6,3,16,8,1,0, 4,2,8,4,10,11,16,8,0,1],false);
            api.fillRectangle(s,500,400,10,10,'red');api.end(s);};
        paint(new Uint8Array(16*8*4));
        const bounds=f.root.children[0],shape=bounds.children[0],first=shape.children[0],second=shape.children[1];
        assert.equal(bounds.style.clipPath,'polygon(2px 3px,30px 3px,30px 20px,2px 20px)');
        assert.match(shape.style.clipPath,/^path\(evenodd,/);
        assert.equal(first.style.left,'-6px');assert.equal(first.style.transform,'matrix(-1,0,0,1,16,0)');
        assert.equal(second.style.transform,'matrix(1,0,0,-1,0,8)');
        assert.equal(first.children[0].style.left,'-8px');assert.equal(first.children[0].style.top,'-4px');
        assert.equal(first.children[0].style.width,'32px');assert.equal(first.children[0].style.height,'16px');
        assert.equal(first.children[0].style.imageRendering,'pixelated');
        assert.equal(f.root.children[1].style.left,'500px','Brush clipping must not leak into following ink.');
        assert.equal(f.uploads,1);assert.equal(f.contexts,2,'One font context and one source-pixel encoding context.');
        paint(new Uint8Array());assert.equal(f.uploads,1);assert.equal(f.contexts,2);
        assert.equal(f.root.children[0],bounds,'Retained image brush nodes must be reused.');
        const created=api.getDiagnostics().createdNodes,clock=performance.now();
        for(let i=0;i<30;i++)paint(new Uint8Array());
        console.log(`DOM tiled image retention: 30 frames, ${(performance.now()-clock).toFixed(2)} ms, one pixel encoding.`);
        assert.equal(api.getDiagnostics().createdNodes,created);assert.equal(f.uploads,1);
        const bad=api.begin(f.root,1,1,800,600,[]);
        assert.throws(()=>api.fillImageBrush(bad,token,[],16,8,[],false,false,0,0,10,10,[1],true),/Invalid DOM image brush/);
        api.abort(bad);assert.equal(f.root.children[0],bounds);
        api.disposeHost(f.root);
    } finally {globalThis.ImageData=previousImageData;}
});
test('own-ink reuse preserves nodes, invalidates tokens and retires absent content',()=>{
    const f=fixture();
    const paint=(token=1,scale=1)=>{const s=api.begin(f.root,scale,scale,800,600,[]);
        api.save(s);api.transform(s,1,0,0,1,10,20);const result=api.beginRetainedContent(s,1,token);
        if(result===2){api.fillRectangle(s,0,0,20,20,token===1?'red':'blue');api.endRetainedContent(s,true);}
        api.restore(s);api.end(s);return result;};
    assert.equal(paint(),2);const outer=f.root.children[0],primitive=outer.children[0];
    assert.equal(outer.children.length,1,'Reuse must not add a DOM container around own ink.');
    assert.equal(paint(),1);assert.equal(f.root.children[0],outer);assert.equal(outer.children[0],primitive);
    assert.equal(f.root.attrs['data-mxui-dom-content-entries'],'1');assert.equal(f.root.attrs['data-mxui-dom-content-replays'],'1');
    assert.equal(paint(2),2);assert.equal(outer.children[0].style.background,'blue');assert.equal(paint(2,2),2);
    const empty=api.begin(f.root,1,1,800,600,[]);api.end(empty);
    assert.equal(f.root.attrs['data-mxui-dom-content-entries'],'0');assert.equal(paint(2),2);
    api.disposeHost(f.root);
});

test('own-ink reuse follows culled sibling positions without adding keyed DOM churn',()=>{
    const f=fixture();
    const paint=ids=>{const s=api.begin(f.root,1,1,800,600,[]);let hits=0;
        for(const [index,id]of ids.entries()){
            api.save(s);api.transform(s,1,0,0,1,0,index*20);
            const result=api.beginRetainedContent(s,id,1);
            if(result===1)hits++;
            else{api.fillRectangle(s,0,0,20,20,`color-${id}`);api.endRetainedContent(s,true);}
            api.restore(s);
        }api.end(s);return hits;};
    paint([1,2]);const first=f.root.children[0],second=f.root.children[1];
    assert.equal(paint([2,3]),1);
    assert.equal(f.root.children[0],first);assert.equal(f.root.children[1],second);
    assert.deepEqual(f.root.children.map(e=>e.children[0].style.background),['color-2','color-3']);
    assert.equal(paint([1,2]),1);
    assert.deepEqual(f.root.children.map(e=>e.children[0].style.background),['color-1','color-2']);
    assert.equal(f.root.attrs['data-mxui-dom-content-entries'],'2');api.disposeHost(f.root);
});

test('own-ink recordings do not publish failed frames, scoped resources or stale fonts',()=>{
    const f=fixture();f.doc.fonts=Object.assign(new EventTarget(),{status:'loaded'});
    const paint=(id,retain=true)=>{const s=api.begin(f.root,1,1,800,600,[]);const result=api.beginRetainedContent(s,id,1);
        if(result===2){api.fillRectangle(s,0,0,20,20,'red');api.endRetainedContent(s,retain);}return {s,result};};
    let step=paint(1);api.abort(step.s);assert.equal(step.s.pendingContent.size,0);
    step=paint(1);assert.equal(step.result,2);api.end(step.s);
    f.doc.fonts.dispatchEvent(new Event('loadingdone'));step=paint(1);assert.equal(step.result,2);api.end(step.s);
    f.doc.fonts.status='loading';step=paint(1);assert.equal(step.result,0);api.end(step.s);f.doc.fonts.status='loaded';
    step=paint(1,false);api.end(step.s);step=paint(1);assert.equal(step.result,2);api.end(step.s);
    const s=api.begin(f.root,1,1,800,600,[]);assert.equal(api.beginRetainedContent(s,2,1),2);
    api.pushOpacity(s);api.fillRectangle(s,0,0,20,20,'red');api.popOpacity(s,.5);api.endRetainedContent(s,false);api.end(s);
    assert.equal(f.root.attrs['data-mxui-dom-content-entries'],'0');
    const record=api.begin(f.root,1,1,800,600,[]);assert.equal(api.beginRetainedContent(record,3,1),2);
    api.pushTextMask(record,0,0,100,20);api.beginTextMask(record);
    api.drawText(record,'mask',0,0,'white','sans-serif',14,400,false);api.popTextMask(record);
    api.endRetainedContent(record,true);api.end(record);
    assert.equal(f.root.attrs['data-mxui-dom-content-entries'],'0');api.disposeHost(f.root);
});

test('stable projection descriptions reuse styles, revalidate geometry and do not publish aborted slots',()=>{
    const f=fixture();let style;
    const paint=(offset=20,width=800,abort=false)=>{const s=api.begin(f.root,1,1,width,600,[]);
        api.save(s);api.transform(s,1,0,0,1,10,offset);api.clip(s,0,0,100,80);
        api.fillRectangle(s,0,0,20,20,'red');api.restore(s);
        const current=s.tree.children[0].style;
        if(abort)api.abort(s);else api.end(s);return current;};
    style=paint();assert.equal(paint(),style);
    assert.equal(f.root.attrs['data-mxui-dom-projection-records'],'2');
    assert.equal(f.root.attrs['data-mxui-dom-projection-replays'],'2');
    assert.notEqual(paint(40,800,true),style);assert.equal(paint(),style);
    assert.notEqual(paint(40),style);assert.equal(f.root.children[0].style.transform,'matrix(1,0,0,1,10,40)');
    const resized=paint(40,900);assert.equal(resized.width,'900px');assert.equal(f.root.attrs['data-mxui-dom-projection-entries'],'2');
    // Reordering changes the ordinal, so every local description is compared.
    const s=api.begin(f.root,1,1,900,600,[]);api.save(s);api.clip(s,0,0,80,50);api.transform(s,1,0,0,1,3,4);
    api.fillRectangle(s,0,0,10,10,'blue');api.restore(s);api.end(s);
    assert.match(f.root.children[0].style.clipPath,/80px 50px/);api.disposeHost(f.root);
});

test('DOM reference packets preserve projection order and cached descendant counts',()=>{
    const f=fixture();
    let s=api.begin(f.root,1,1,800,600,[]);assert.equal(s.contentFrame,0);
    api.save(s);api.transform(s,1,0,0,1,10,20);
    assert.equal(api.beginRetainedContent(s,1,5),2);
    api.pushOpacity(s);api.fillRectangle(s,0,0,20,20,'red');api.drawLine(s,0,0,20,20,'blue',1);api.popOpacity(s,.5);
    assert.equal(api.endRetainedContent(s,true),2);api.restore(s);api.end(s);
    s=api.begin(f.root,1,1,800,600,[]);assert.equal(s.contentFrame,1);
    api.executeCommands(s,Float64Array.from([0,0,2,6,1,0,0,1,10,20,12,2,1,5,1,0]));api.end(s);
    const count=node=>1+node.children.reduce((n,c)=>n+count(c),0);
    assert.equal(+f.root.attrs['data-mxui-dom-nodes'],f.root.children.reduce((n,c)=>n+count(c),0));
    assert.ok(+f.root.attrs['data-mxui-dom-visited']<+f.root.attrs['data-mxui-dom-nodes']);
    assert.equal(f.root.children[0].style.transform,'matrix(1,0,0,1,10,20)');
    assert.equal(f.root.attrs['data-mxui-dom-content-replays'],'1');
    for(const packet of [[12,2,1,6],[12,2,99,5],[12,1,1]]){
        s=api.begin(f.root,1,1,800,600,[]);assert.throws(()=>api.executeCommands(s,Float64Array.from(packet)),/Invalid DOM/);api.abort(s);
    }
    s=api.begin(f.root,1,1,800,600,[]);assert.equal(s.contentFrame,2,'Aborts never advance the publication serial.');api.abort(s);
    api.disposeHost(f.root);
});

test('host and font epochs prevent stale batched references before queued font events',()=>{
    const f=fixture();f.doc.fonts=Object.assign(new EventTarget(),{status:'loaded'});
    let s=api.begin(f.root,1,1,800,600,[]);const epoch=s.contentEpoch;
    api.beginRetainedContent(s,1,1);api.fillRectangle(s,0,0,20,20,'red');api.endRetainedContent(s,true);api.end(s);
    f.doc.fonts.status='loading';s=api.begin(f.root,1,1,800,600,[]);
    assert.notEqual(s.contentEpoch,epoch);assert.equal(api.beginRetainedContent(s,1,1),0);api.abort(s);
    f.doc.fonts.status='loaded';s=api.begin(f.root,1,1,800,600,[]);
    assert.throws(()=>api.executeCommands(s,Float64Array.from([12,2,1,1])),/Invalid DOM retained/);api.abort(s);
    api.disposeHost(f.root);s=api.begin(f.root,1,1,800,600,[]);assert.notEqual(s.contentEpoch,epoch);api.abort(s);api.disposeHost(f.root);
});

test('a partially reconciled retained subtree is repaired after a DOM failure',()=>{
    const f=fixture();let s=api.begin(f.root,1,1,800,600,[]);
    api.beginRetainedContent(s,1,1);api.pushOpacity(s);api.fillRectangle(s,0,0,20,20,'red');
    api.fillRectangle(s,30,0,20,20,'blue');api.popOpacity(s,.5);api.endRetainedContent(s,true);api.end(s);
    const paint=()=>{const s=api.begin(f.root,1,1,800,600,[]);api.save(s);api.transform(s,1,0,0,1,10,20);
        api.executeCommands(s,Float64Array.from([12,2,1,1]));api.restore(s);api.end(s);};
    const create=f.doc.createElement;let fail=true;
    f.doc.createElement=tag=>{if(fail){fail=false;throw Error('DOM create failure');}return create(tag);};
    assert.throws(paint,/DOM create failure/);f.doc.createElement=create;
    paint();const ink=f.root.children[0].children[0];
    assert.equal(ink.children.length,2);assert.equal(ink.children[1].style.background,'blue');
    assert.equal(f.root.attrs['data-mxui-dom-nodes'],'4');api.disposeHost(f.root);
});

test('cache publication serial advances even if a later diagnostic attribute fails',()=>{
    const f=fixture();let s=api.begin(f.root,1,1,800,600,[]);
    api.beginRetainedContent(s,1,1);api.fillRectangle(s,0,0,20,20,'red');api.endRetainedContent(s,true);api.end(s);
    const set=f.root.setAttribute;
    f.root.setAttribute=function(name,value){if(name==='data-mxui-dom-content-records')throw Error('diagnostic failure');set.call(this,name,value);};
    s=api.begin(f.root,1,1,800,600,[]);assert.throws(()=>api.end(s),/diagnostic failure/);f.root.setAttribute=set;
    s=api.begin(f.root,1,1,800,600,[]);assert.equal(s.contentFrame,2,'Retired content must not retain its old publication proof.');
    assert.equal(api.beginRetainedContent(s,1,1),2);api.endRetainedContent(s,false);api.end(s);api.disposeHost(f.root);
});

test('ListBox viewports contain browser chaining, expose their kind and never buffer unrealized rows',()=>{
    const f=fixture(),calls=[];let inputs;
    const state=nativeState({canvas:f.root,semanticNodes:new Map()});
    state.nativeControlBridge.scroll=(id,percent)=>{calls.push([id,percent]);return true;};
    state.nativeControlBridge.publishScrolls=value=>{inputs=value;};api.syncEditors(state,'');
    const paint=(offset=0,listBox=true)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        api.beginNativeScroll(s,9,300,160,64000,offset,true,0,listBox);
        api.fillRectangle(s,0,0,300,32,'red');api.endNativeScroll(s);api.end(s);
    };
    paint();const scroll=f.root.children[0],range=inputs.get(scroll);
    assert.equal(scroll.attrs['data-mxui-dom-scroll-kind'],'listbox');
    assert.equal(scroll.style.overscrollBehaviorY,'contain');assert.equal(range.listBox,true);
    assert.equal(scroll.attrs['data-mxui-dom-scroll-paint-start'],'0');
    assert.equal(scroll.attrs['data-mxui-dom-scroll-paint-end'],'160');
    scroll.scrollTop=31920;range.flush();assert.deepEqual(calls,[[9,50]]);
    paint(31920);assert.equal(f.root.children[0],scroll);assert.equal(scroll.scrollTop,31920);
    assert.equal(scroll.attrs['data-mxui-dom-scroll-paint-end'],'32080');
    paint(31920,false);assert.equal(range.listBox,false);assert.equal(scroll.style.overscrollBehaviorY,'auto');
    const s=api.begin(f.root,1,1,800,600,[]);api.end(s);
    scroll.scrollTop=200;range.flush();assert.equal(calls.length,1);assert.equal(inputs.size,0);
    api.disposeHost(f.root);
});

test('native scroll ranges retain identity, synchronize offsets and retire callbacks',()=>{
    const f=fixture(),calls=[];
    const state=nativeState({canvas:f.root,semanticNodes:new Map()});
    state.nativeControlBridge.scroll=(id,percent)=>{calls.push([id,percent]);return true;};
    api.syncEditors(state,'');
    const paint=(offset=0,extent=1200)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        api.beginNativeScroll(s,9,300,200,extent,offset);
        api.beginNativeControl(s,10,'Row',true,100,30);api.drawText(s,'Row',0,0,'black','sans-serif',14,400,false);api.endNativeControl(s);
        api.endNativeScroll(s);api.end(s);
    };
    paint();const scroll=f.root.children[0];
    assert.equal(scroll.style.overflowY,'scroll');assert.equal(scroll.style.scrollbarWidth,'none');
    assert.equal(scroll.attrs.tabindex,'-1');assert.equal(scroll.children[0].style.height,'1200px');
    assert.equal(f.root.attrs['data-mxui-dom-native-scrolls'],'1');
    assert.equal(scroll.attrs['aria-hidden'],undefined,'A native button inside the viewport must remain exposed.');
    scroll.scrollTop=250;scroll.dispatchEvent(new Event('scroll'));
    assert.deepEqual(calls,[[9,25]]);
    paint();assert.equal(f.root.children[0],scroll);assert.equal(scroll.scrollTop,250,'An unchanged old frame must not rewind a pending browser scroll.');
    scroll.dispatchEvent(new Event('scroll'));assert.equal(calls.length,1,'Do not resubmit an unacknowledged offset.');
    scroll.scrollTop=300; // The compositor advances before delivering another scroll event.
    const writes=scroll.scrollWrites;paint(250);assert.equal(scroll.children[1].style.top,'250px');
    assert.equal(scroll.scrollWrites,writes,'Acknowledging browser movement must not cancel its smooth animation with a scrollTop assignment.');
    assert.equal(scroll.scrollTop,300,'An acknowledgement must preserve even a newer, not-yet-reported browser position.');
    scroll.scrollTop=250;
    scroll.dispatchEvent(new Event('scroll'));assert.equal(calls.length,1,'Managed offset updates must not feed back.');
    scroll.scrollTop=300;paint(250);assert.equal(scroll.scrollTop,300,'A browser animation may already be ahead of its last reported offset.');
    paint(100,400);assert.equal(scroll.scrollTop,100);assert.equal(scroll.children[0].style.height,'400px');
    scroll.scrollTop=150;scroll.dispatchEvent(new Event('pointerdown'));assert.deepEqual(calls.at(-1),[9,75]);
    const empty=api.begin(f.root,1,1,800,600,[]);api.end(empty);
    assert.equal(f.root.attrs['data-mxui-dom-native-scrolls'],'0');
    scroll.scrollTop=180;scroll.dispatchEvent(new Event('scroll'));assert.equal(calls.length,2,'A removed viewport must release callbacks before host disposal.');
    paint();assert.notEqual(f.root.children[0],scroll);
    api.disposeHost(f.root);scroll.dispatchEvent(new Event('scroll'));assert.equal(calls.length,2);
});

for (const rtl of [false,true]) test(`${rtl?'RTL':'LTR'} table viewport reports logical offsets and honors acknowledgements and retirement`,()=>{
    const f=fixture(), calls=[];
    let ranges;
    const state=nativeState({canvas:f.root,semanticNodes:new Map()});
    state.nativeControlBridge.publishScrolls=value=>ranges=value;
    api.attachAxisScroll(state,report=>{calls.push(report);return true;});
    const toCssX=x=>rtl?-x:x;
    const paint=(generation=1,accepted=0,x=0,y=0,maxX=200.25,maxY=500.4,enabled=true,rightToLeft=rtl)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        api.beginAxisScroll(s,4,generation,accepted,300,200,maxX,maxY,x,y,enabled,rightToLeft);
        api.beginNativeControl(s,10,'Row',true,100,30);
        api.endNativeControl(s);api.endNativeScroll(s);api.end(s);
    };
    paint();
    const scroll=f.root.children[0], range=ranges.get(scroll);
    const writes=[];
    Object.assign(scroll,{scrollLeft:0,scrollWidth:500,clientWidth:300,scrollHeight:700,clientHeight:200,
        scrollTo({left,top}){writes.push([left,top]);this.scrollLeft=left;this.scrollTop=top;}});
    const ink=scroll.children[0].children[0];
    assert.equal(scroll.style.direction,rtl?'rtl':'ltr');
    assert.equal(ink.style.direction,'ltr');
    assert.equal(ink.style.left,rtl?'auto':'0px');
    assert.equal(ink.style.right,rtl?'0px':undefined);
    assert.equal(ink.style.position,'sticky');
    assert.equal(scroll.children[0].children[0].style.overflow,'clip');
    assert.equal(scroll.attrs['aria-hidden'],undefined);
    scroll.scrollLeft=toCssX(40);scroll.scrollTop=50;scroll.dispatchEvent(new Event('scroll'));
    assert.deepEqual(calls.at(-1),{id:4,generation:1,phase:1,sequence:1,x:40,y:50});
    scroll.scrollLeft=toCssX(80);scroll.scrollTop=90;scroll.dispatchEvent(new Event('scroll'));
    paint(1,1,40,50);
    assert.equal(f.root.children[0],scroll);
    assert.deepEqual(writes,[],'A stale acknowledgment cannot rewind newer browser input.');
    range.flush();
    assert.deepEqual(calls.at(-1),{id:4,generation:1,phase:2,sequence:2,x:80,y:90});
    paint(1,2,80,90);
    assert.deepEqual(writes,[],'The acknowledged position needs no DOM write.');
    scroll.scrollLeft=toCssX(200);scroll.scrollTop=500;scroll.dispatchEvent(new Event('scroll'));
    assert.deepEqual(calls.at(-1),{id:4,generation:1,phase:1,sequence:3,x:200.25,y:500.4});
    paint(2,0,10,20,150,400,false);
    assert.deepEqual(writes,[[toCssX(10),20]],'A new range authoritatively sets the two axes together.');
    assert.equal(range.ownsInput,false);
    assert.equal(scroll.style.overflowY,'hidden');
    const count=calls.length;
    scroll.dispatchEvent(new Event('scroll'));assert.equal(calls.length,count);
    paint(3,0,10,20,150,400,true,!rtl);
    assert.equal(f.root.children[0],scroll);
    assert.equal(range.rightToLeft,!rtl);
    assert.equal(scroll.scrollLeft,-toCssX(10),'Changing direction rewrites the accepted logical offset with the new sign.');
    scroll.dispatchEvent(new Event('scroll'));assert.equal(calls.length,count,'The direction change must not report user input.');
    const s=api.begin(f.root,1,1,800,600,[]);api.end(s);
    scroll.scrollLeft=33;scroll.dispatchEvent(new Event('scroll'));range.flush();
    assert.equal(calls.length,count);assert.equal(ranges.size,0);
    api.disposeHost(f.root);
});

for (const [kind,mode] of [[1,'ordinary'],[4,'spatial']]) test(`${mode} axis viewport publishes its region and preserves fractional managed positions`,()=>{
    const f=fixture(),reports=[];
    const state=nativeState({canvas:f.root,semanticNodes:new Map()});
    let peers;
    state.nativeControlBridge.publish=value=>peers=value;
    api.attachAxisScroll(state,report=>{reports.push(report);return true;});
    const paint=(generation,x,y,maxY,maxX=400)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        api.beginAxisScroll(s,4,generation,0,300,200,maxX,maxY,x,y,true,true,8,kind);
        api.endNativeScroll(s);api.end(s);
    };
    paint(1,0,0,0);
    const scroll=f.root.children[0];
    assert.equal(peers.get(8),scroll);
    assert.equal(scroll.attrs['data-mxui-dom-virtual-scroll'],kind===4?'spatial':undefined);
    assert.equal(scroll.attrs.role,'region');
    assert.equal(scroll.attrs['data-mxui-dom-scroll-kind'],'scrollviewer');
    assert.equal(scroll.attrs['data-mxui-dom-scroll-axes'],'horizontal');
    assert.equal(scroll.style.overflowY,'hidden');

    Object.assign(scroll,{scrollLeft:0,scrollTop:0,scrollWidth:700,clientWidth:300,scrollHeight:520,clientHeight:200,
        scrollTo({left,top}){this.scrollLeft=-Math.round(-left)||0;this.scrollTop=Math.round(top);}});
    paint(2,170.5,120.5,320);
    assert.equal(scroll.attrs['data-mxui-dom-scroll-axes'],'both');
    assert.equal(scroll.style.overflowY,'scroll');
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.length,0,'A rounded browser echo does not replace a managed request.');
    scroll.scrollTop=200;scroll.dispatchEvent(new Event('scroll'));
    assert.deepEqual(reports,[{id:4,generation:2,phase:1,sequence:1,x:170.5,y:200}]);
    if(kind===4){
        scroll.scrollWidth=300;
        paint(3,0,120.5,320,0);
        assert.equal(f.root.children[0],scroll);
        assert.equal(scroll.attrs['data-mxui-dom-scroll-axes'],'vertical');
        assert.equal(scroll.style.overflowX,'hidden');
        assert.equal(scroll.scrollLeft,0);
        scroll.dispatchEvent(new Event('scroll'));
        assert.equal(reports.length,1);
    }
    api.disposeHost(f.root);
});

for (const [kind,mode] of [[0,'table'],[4,'spatial']])
for (const rtl of [false,true]) test(`${rtl?'RTL':'LTR'} segmented ${mode} offsets rebase, preserve fractions and retire old windows`,()=>{
    const f=fixture(),reports=[];
    api.attachAxisScroll(nativeState({canvas:f.root,semanticNodes:new Map()}),report=>{reports.push(report);return true;});
    const maxX=4_799_700,maxY=1_799_800,spanX=999_700,spanY=999_800;
    const sign=rtl?-1:1;
    const paint=(generation,accepted,x,y,extentX=maxX,extentY=maxY)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        api.beginAxisScroll(s,4,generation,accepted,300,200,extentX,extentY,x,y,true,rtl,kind===0?0:8,kind);
        api.endNativeScroll(s);api.end(s);
    };
    paint(1,0,0,0);
    const scroll=f.root.children[0];
    const extent=scroll.children[0];
    assert.equal(extent.style.width,'1000000px');
    assert.equal(extent.style.height,'1000000px');
    assert.equal(scroll.attrs['data-mxui-dom-segmented-scroll'],'both');
    Object.assign(scroll,{scrollLeft:0,scrollTop:0,scrollWidth:1_000_000,clientWidth:300,
        scrollHeight:1_000_000,clientHeight:200,scrollTo({left,top}) {
            this.scrollLeft=Math.sign(left)*Math.round(Math.abs(left))||0;
            this.scrollTop=Math.round(top);
        }});

    const startX=749_700.25,startY=749_800.5;
    paint(2,0,startX,startY);
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.length,0);
    scroll.scrollLeft=sign*749_860;
    scroll.scrollTop=749_921;
    scroll.dispatchEvent(new Event('scroll'));
    const x=749_860.25,y=749_920.5;
    assert.deepEqual(reports.at(-1),{id:4,generation:2,phase:1,sequence:1,x,y});
    const localX=sign*scroll.scrollLeft,localY=scroll.scrollTop;
    assert(localX>400_000&&localX<600_000&&localY>400_000&&localY<600_000);
    paint(2,0,startX,startY);
    assert.equal(sign*scroll.scrollLeft,localX,'An old frame must not rewind a rebased browser window.');
    paint(2,1,x,y);
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.length,1,'Acknowledgement and rebase echoes must not submit offsets.');

    scroll.scrollLeft=0;
    scroll.dispatchEvent(new Event('scroll'));
    assert.deepEqual(reports.at(-1),{id:4,generation:2,phase:1,sequence:2,x:x-localX,y});
    assert(sign*scroll.scrollLeft>0,'An artificial leading edge must open space for reverse wheel movement.');
    assert.equal(scroll.scrollTop,localY,'Rebasing X must leave the physical Y position in place.');
    scroll.scrollLeft=0;
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.at(-1).x,0);

    paint(3,0,maxX,maxY);
    assert.equal(sign*scroll.scrollLeft,spanX);
    assert.equal(scroll.scrollTop,spanY);
    scroll.scrollTop-=36;
    scroll.dispatchEvent(new Event('scroll'));
    assert.deepEqual(reports.at(-1),{id:4,generation:3,phase:1,sequence:1,x:maxX,y:maxY-36});
    scroll.scrollTop=spanY;
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.at(-1).y,maxY);

    scroll.scrollWidth=700;scroll.scrollHeight=800;
    paint(4,0,42.25,83.5,400,600);
    assert.equal(scroll.attrs['data-mxui-dom-segmented-scroll'],undefined);
    assert.equal(sign*scroll.scrollLeft,42);
    assert.equal(scroll.scrollTop,84);
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.length,5);
    const empty=api.begin(f.root,1,1,800,600,[]);api.end(empty);
    scroll.scrollTop=100;scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.length,5);
    api.disposeHost(f.root);
});

for (const kind of [2,3]) test(`${kind===2?'items':'ListBox'} horizontal projection rebases a long programmatic request`,()=>{
    const f=fixture(),reports=[];
    api.attachAxisScroll(nativeState({canvas:f.root,semanticNodes:new Map()}),report=>{reports.push(report);return true;});
    const paint=(generation,x)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        api.beginAxisScroll(s,4,generation,0,300,200,1_599_700,0,x,0,true,true,8,kind);
        api.endNativeScroll(s);api.end(s);
    };
    paint(1,0);
    const scroll=f.root.children[0];
    assert.equal(scroll.children[0].style.width,'1000000px');
    assert.equal(scroll.attrs['data-mxui-dom-segmented-scroll'],'horizontal');
    Object.assign(scroll,{scrollLeft:0,scrollWidth:1_000_000,clientWidth:300,scrollTop:0,scrollHeight:200,clientHeight:200,
        scrollTo({left,top}) {this.scrollLeft=-Math.round(-left)||0;this.scrollTop=top;}});
    paint(2,1_400_000.25);
    assert(scroll.scrollLeft<0&&scroll.scrollLeft>-999_700);
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.length,0);
    scroll.scrollLeft-=80;
    scroll.dispatchEvent(new Event('scroll'));
    assert.deepEqual(reports,[{id:4,generation:2,phase:1,sequence:1,x:1_400_080.25,y:0}]);
    api.disposeHost(f.root);
});

for (const [kind,role] of [[5,'scrollviewer'],[6,'listbox'],[7,'tree'],[8,'tree'],[9,'listbox']])
for (const rtl of [false,true]) test(`${rtl?'RTL':'LTR'} long vertical ${role}${kind===9?' in a popup':''} rebases and releases its viewport`,()=>{
    const f=fixture(),reports=[];
    api.attachAxisScroll(nativeState({canvas:f.root,semanticNodes:new Map()}),report=>{reports.push(report);return true;});
    const paint=(generation,accepted,y)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        api.beginAxisScroll(s,4,generation,accepted,300,200,0,1_919_800,0,y,true,rtl,kind>=7?0:8,kind);
        api.endNativeScroll(s);api.end(s);
    };
    paint(1,0,0);
    const scroll=f.root.children[0];
    assert.equal(scroll.children[0].style.width,'300px');
    assert.equal(scroll.children[0].style.height,'1000000px');
    assert.equal(scroll.attrs['data-mxui-dom-virtual-scroll'],'vertical');
    assert.equal(scroll.attrs['data-mxui-dom-segmented-scroll'],'vertical');
    assert.equal(scroll.attrs['data-mxui-dom-scroll-kind'],role);
    if(kind>=7)assert.equal(scroll.attrs.role,undefined,'The owning control retains its semantic role.');
    assert.equal(scroll.style.overflowX,'hidden');
    Object.assign(scroll,{scrollLeft:0,scrollWidth:300,clientWidth:300,scrollTop:0,scrollHeight:1_000_000,clientHeight:200,
        scrollTo({left,top}) {this.scrollLeft=left;this.scrollTop=Math.round(top);}});
    paint(2,0,749_800.25);
    scroll.scrollTop+=96;
    scroll.dispatchEvent(new Event('scroll'));
    assert.deepEqual(reports,[{id:4,generation:2,phase:1,sequence:1,x:0,y:749_896.25}]);
    const local=scroll.scrollTop;
    assert(local>400_000&&local<600_000);
    paint(2,0,749_800.25);
    assert.equal(scroll.scrollTop,local);
    paint(2,1,749_896.25);
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.length,1);

    const s=api.begin(f.root,1,1,800,600,[]);
    api.beginNativeScroll(s,8,300,200,3840,3640,true,0,role==='listbox',role==='tree');
    api.endNativeScroll(s);api.end(s);
    assert.notEqual(f.root.children[0],scroll);
    assert.equal(f.root.children[0].attrs['data-mxui-dom-segmented-scroll'],undefined);
    scroll.scrollTop+=96;
    scroll.dispatchEvent(new Event('scroll'));
    assert.equal(reports.length,1);
    api.disposeHost(f.root);
});

test('ordinary axis projections keep the unsegmented range limit',()=>{
    const f=fixture();
    const s=api.begin(f.root,1,1,800,600,[]);
    assert.throws(()=>api.beginAxisScroll(s,4,1,0,300,200,1_000_001,0,0,0,true,false,0,1),RangeError);
    api.end(s);
    api.disposeHost(f.root);
});

test('native paint buffering keeps real source ink around the viewport with bounded coverage',()=>{
    const f=fixture();
    const paint=(offset,buffer)=>{const s=api.begin(f.root,1,1,800,600,[]);
        api.beginNativeScroll(s,9,300,200,1200,offset,true,buffer);
        api.fillRectangle(s,0,-100,300,500,'red');api.endNativeScroll(s);api.end(s);};
    paint(0,200);const scroll=f.root.children[0];
    assert.equal(scroll.children[1].style.overflow,'visible');
    assert.equal(scroll.attrs['data-mxui-dom-scroll-paint-start'],'0');assert.equal(scroll.attrs['data-mxui-dom-scroll-paint-end'],'400');
    paint(250,200);assert.equal(f.root.children[0],scroll);assert.equal(scroll.children[1].style.top,'250px');
    assert.equal(scroll.attrs['data-mxui-dom-scroll-paint-start'],'50');assert.equal(scroll.attrs['data-mxui-dom-scroll-paint-end'],'650');
    assert.equal(scroll.children[1].children[0].style.top,'-200px');
    assert.equal(scroll.children[1].children[0].style.height,'600px');
    assert.equal(scroll.children[1].children[0].style.overflow,'clip');
    assert.equal(scroll.children[1].children[0].children[0].style.top,'200px');
    paint(1000,200);assert.equal(scroll.attrs['data-mxui-dom-scroll-paint-end'],'1200');
    paint(1000,0);assert.equal(scroll.children[1].style.overflow,'clip');
    const s=api.begin(f.root,1,1,800,600,[]);
    for(const buffer of [-1,201,NaN,Infinity])assert.throws(()=>api.beginNativeScroll(s,9,300,200,1200,0,true,buffer),/Invalid/);
    assert.throws(()=>api.beginNativeScroll(s,9,300,900,1200,0,true,513),/Invalid/,'The cap also applies to a tall viewport.');
    assert.throws(()=>api.beginNativeScroll(s,9,300,200,1200,0,false,100),/Invalid/);
    api.abort(s);api.disposeHost(f.root);
});

test('native input publication follows committed range policy and retires removed viewports',()=>{
    const f=fixture(),state=nativeState({canvas:f.root,semanticNodes:new Map()});let published,enabled=true;
    state.nativeControlBridge.canScroll=()=>enabled;
    state.nativeControlBridge.publishScrolls=value=>published=value;
    api.syncEditors(state,'');
    const paint=owned=>{const s=api.begin(f.root,1,1,800,600,[]);
        api.beginNativeScroll(s,9,300,200,1200,0,owned);api.drawText(s,'Row',0,0,'black','sans-serif',14,400,false);
        api.endNativeScroll(s);api.end(s);};
    paint(true);const scroll=f.root.children[0],input=published.get(scroll);
    assert.equal(scroll.style.touchAction,'pan-y pinch-zoom');assert.equal(input.ownsInput,true);
    assert.equal(input.canScroll(),true);enabled=false;assert.equal(input.canScroll(),false);enabled=true;
    paint(false);assert.equal(f.root.children[0],scroll);assert.equal(input.ownsInput,false);
    assert.equal(scroll.style.touchAction,'none');assert.equal(f.root.attrs['data-mxui-dom-native-scroll-inputs'],'0');
    const empty=api.begin(f.root,1,1,800,600,[]);api.end(empty);
    assert.equal(published.size,0);assert.equal(input.canScroll(),false);
    api.disposeHost(f.root);assert.equal(published.size,0);
});

test('text paint masks use retained SVG glyph baselines, bidi and local clips',()=>{
    const f=fixture(),before=api.getDiagnostics();
    const layout={font:'italic 600 14px TestFont',width:100,height:60,lines:[
        {left:5,width:40,baseline:13,direction:'ltr',nativeText:'A < B',kerning:'none'},
        {left:8,width:30,baseline:43,direction:'rtl',text:'אבג'}]};
    const paint=()=>{const s=api.begin(f.root,2,2,800,600,[]);
        api.pushTextMask(s,10,20,100,60);api.fillLinearGradientRectangle(s,10,20,100,60,10,20,110,20,'0,red;1,blue');
        api.beginTextMask(s);api.save(s);api.transform(s,1.5,0,0,1,2,3);
        api.clipPath(s,[0,0,0,0,0,0,0,1,110,0,0,0,0,0,1,110,80,0,0,0,0,3,0,0,0,0,0,0],true);
        api.drawTextLayout(s,layout,10,20,'white');api.restore(s);api.popTextMask(s);
        api.drawText(s,'after',0,100,'green','sans-serif',14,400,false);api.end(s);};
    paint();const defs=f.root.children[0].children[0],mask=defs.children[0],ink=f.root.children[1];
    assert.equal(mask.tagName,'MASK');assert.equal(mask.attrs.maskUnits,'userSpaceOnUse');
    assert.equal(mask.attrs.x,'10');assert.equal(mask.attrs.y,'20');assert.equal(mask.style.maskType,'alpha');
    assert.equal(ink.style.maskImage,`url(#${mask.attrs.id})`);assert.equal(ink.style.isolation,'isolate');
    const transform=mask.children[0].children[0],clip=transform.children[0],block=clip.children[0];
    assert.equal(transform.attrs.transform,'matrix(1.5,0,0,1,2,3)');
    assert.equal(defs.children[1].children[0].attrs['clip-rule'],'evenodd');
    assert.equal(block.children[0].text,'A < B');assert.equal(block.children[0].attrs.x,'15');
    assert.equal(block.children[0].attrs.y,'33');assert.equal(block.children[0].style.font,layout.font);
    assert.equal(block.children[1].attrs.x,'48');assert.equal(block.children[1].attrs.y,'63');
    assert.equal(block.children[1].style.direction,'rtl');assert.equal(block.children[1].text,'אבג');
    assert.equal(f.root.children[2].text,'after','Coverage must not capture subsequent ordinary text.');
    const created=api.getDiagnostics().createdNodes,clock=performance.now();
    for(let i=0;i<30;i++)paint();
    console.log(`DOM text mask retention: 30 frames, ${(performance.now()-clock).toFixed(2)} ms, no new nodes or raster contexts.`);
    assert.equal(api.getDiagnostics().createdNodes,created);assert.equal(f.contexts,1);
    api.disposeHost(f.root);assert.equal(api.getDiagnostics().liveNodes,before.liveNodes);
});

test('text mask failures abort cleanly and cached mask IDs never alias later frames',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    assert.throws(()=>api.beginTextMask(s),/Unbalanced/);
    assert.throws(()=>api.pushTextMask(s,0,0,NaN,10),/Invalid/);
    api.pushCachedLayer(s,701,1,1);api.pushTextMask(s,0,0,80,20);api.fillRectangle(s,0,0,80,20,'red');
    assert.throws(()=>api.popTextMask(s),/Unbalanced/);
    api.beginTextMask(s);api.drawText(s,'cached',0,0,'white','sans-serif',14,400,false);api.popTextMask(s);api.popCachedLayer(s);api.end(s);
    const cached=f.root.children[0],firstId=cached.children[0].children[0].children[0].attrs.id;
    const next=api.begin(f.root,1,1,800,600,[]);assert.equal(api.tryDrawCachedLayer(next,701,1,1),true);
    api.pushTextMask(next,0,30,80,20);api.fillRectangle(next,0,30,80,20,'blue');api.beginTextMask(next);
    api.drawText(next,'new',0,30,'white','sans-serif',14,400,false);api.popTextMask(next);api.end(next);
    assert.notEqual(f.root.children[1].children[0].children[0].attrs.id,firstId);
    const bad=api.begin(f.root,1,1,800,600,[]);api.pushTextMask(bad,0,0,80,20);api.beginTextMask(bad);api.abort(bad);
    assert.equal(bad.coverage,null);assert.equal(f.root.children[0],cached);
    const broken=api.begin(f.root,1,1,800,600,[]);api.pushTextMask(broken,0,0,80,20);
    assert.throws(()=>api.end(broken),/Unbalanced/);assert.equal(api.getDiagnostics().activeSessions,0);
    api.disposeHost(f.root);
});
test('native scroll validates balanced frames and rejects unavailable surface callbacks',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    assert.throws(()=>api.beginNativeScroll(s,1,300,200,100,0),/Invalid/);
    assert.throws(()=>api.beginNativeScroll(s,1,300,200,200,0),/Invalid/);
    assert.throws(()=>api.beginNativeScroll(s,1,300,200,2000000,0),/Invalid/);
    assert.throws(()=>api.beginNativeScroll(s,1,300,200,1200,1001),/Invalid/);
    api.beginNativeScroll(s,1,300,200,1200,50);
    assert.throws(()=>api.end(s),/Unbalanced/);
    const next=api.begin(f.root,1,1,800,600,[]);api.beginNativeScroll(next,1,300,200,1200,50);api.endNativeScroll(next);api.end(next);
    const scroll=f.root.children[0];scroll.scrollTop=100;scroll.dispatchEvent(new Event('scroll'));assert.equal(scroll.scrollTop,50);
    const previous=f.root.children[0],aborted=api.begin(f.root,1,1,800,600,[]);
    api.beginNativeScroll(aborted,2,300,200,1200,0);api.abort(aborted);assert.equal(f.root.children[0],previous);
    api.disposeHost(f.root);
});
function frame(root,label='safe <script>') {
    const s=api.begin(root,1.75,1.75,800,600,[]);
    api.save(s);api.transform(s,1,0,0,1,12,20);api.clip(s,0,0,200,80);
    api.fillRectangle(s,0,0,200,80,'#112233');
    api.drawText(s,label,10,10,'#abcdef','sans-serif',14,400,false);
    api.restore(s);api.end(s);
}
test('retains DOM identity and writes no unchanged visual properties',()=>{
    const f=fixture(),before=api.getDiagnostics();frame(f.root);
    const first=f.root.children[0],after=api.getDiagnostics();frame(f.root);
    assert.equal(f.root.children[0],first);
    assert.equal(api.getDiagnostics().createdNodes,after.createdNodes);
    assert.equal(api.getDiagnostics().changedProperties,after.changedProperties);
    assert.equal(f.contexts,1,'Measurement resource is per host, not per frame.');
    const text=first.children[0].children.at(-1);assert.equal(text.text,'safe <script>');
    api.disposeHost(f.root);assert.equal(api.getDiagnostics().liveNodes,before.liveNodes);
});
test('abort preserves the previously committed tree after malformed packets',()=>{
    const f=fixture();frame(f.root);const previous=f.root.children[0];
    const s=api.begin(f.root,1,1,800,600,[]);api.fillRectangle(s,0,0,10,10,'red');
    assert.throws(()=>api.executeCommands(s,new Float64Array([4,5,0,0])),/packet/);
    api.abort(s);assert.equal(f.root.children[0],previous);assert.equal(api.getDiagnostics().activeSessions,0);
    api.disposeHost(f.root);
});

test('real native buttons retain theme ink, stable identity and valid phrasing content',()=>{
    const f=fixture();
    const paint=ids=>{
        const s=api.begin(f.root,1.75,1.75,1280,720,[]);
        for(const id of ids){
            api.beginNativeControl(s,id,'Button '+id,true,120,40);
            api.fillRectangle(s,0,0,120,40,'#1677ff');
            api.drawText(s,'Button '+id,10,12,'white','sans-serif',14,400,false);
            api.endNativeControl(s);
        }
        api.end(s);
    };
    paint([1,2]);const one=f.root.children[0],two=f.root.children[1];
    assert.equal(f.root.style.overflow,'clip','Drawing geometry must not become independently browser-scrollable.');
    assert.equal(one.tagName,'BUTTON');assert.equal(one.attrs.type,'button');
    assert.equal(one.style.pointerEvents,'auto');assert.equal(one.children[0].tagName,'SPAN');
    assert.equal(one.children[0].style.background,'#1677ff');
    assert.equal(one.attrs['aria-hidden'],undefined,'Native controls are not hidden with their ink.');
    paint([2,1]);assert.equal(f.root.children[0],two);assert.equal(f.root.children[1],one);
    const before=api.getDiagnostics().createdNodes;paint([2,1]);assert.equal(api.getDiagnostics().createdNodes,before);
    paint([2]);assert.equal(f.root.children[0],two);assert.equal(one.parentNode,null);
    api.disposeHost(f.root);
});

test('native control frames are balanced and aborted scopes never replace committed controls',()=>{
    const f=fixture();frame(f.root);const first=f.root.children[0];
    const s=api.begin(f.root,1,1,800,600,[]);
    assert.throws(()=>api.beginNativeControl(s,0,'invalid',true,20,20),RangeError);
    api.beginNativeControl(s,1,'safe',true,20,20);
    assert.throws(()=>api.beginNativeControl(s,2,'nested',true,20,20),/nested/);
    api.abort(s);assert.equal(f.root.children[0],first);
    const next=api.begin(f.root,1,1,800,600,[]);api.beginNativeControl(next,3,'disabled',false,20,20);
    api.endNativeControl(next);api.end(next);
    assert.equal(f.root.children[0].attrs.disabled,'');api.disposeHost(f.root);
});

test('visible checkable controls retain theme ink and identity while reflecting mixed, selected and disabled state',()=>{
    const f=fixture();
    const paint=(check,selected,enabled=true)=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        for(const [id,kind,state] of [[1,'checkbox',check],[2,'radio',selected]]) {
            api.beginNativeControl(s,id,kind,enabled,180,44,kind,state);
            api.fillRectangle(s,0,0,16,16,state==='true'?'blue':'white');
            api.drawText(s,kind,24,10,'black','sans-serif',14,400,false);api.endNativeControl(s);
        }
        api.end(s);
    };
    paint('mixed','false');const check=f.root.children[0],radio=f.root.children[1];
    assert.equal(check.tagName,'BUTTON');assert.equal(check.attrs.role,'checkbox');
    assert.equal(check.attrs['aria-checked'],'mixed');assert.equal(check.attrs['data-mxui-dom-control-kind'],'checkbox');
    assert.equal(check.style.opacity,undefined);assert.equal(check.style.pointerEvents,'auto');
    assert.ok(check.children.length>0);assert.equal(check.attrs['aria-hidden'],undefined);
    const created=api.getDiagnostics().createdNodes;
    paint('true','true',false);
    assert.equal(f.root.children[0],check);assert.equal(f.root.children[1],radio);
    assert.equal(api.getDiagnostics().createdNodes,created);assert.equal(check.attrs['aria-checked'],'true');
    assert.equal(check.attrs.disabled,'');assert.equal(radio.attrs.role,'radio');assert.equal(radio.attrs['aria-checked'],'true');
    paint('false','mixed');assert.equal(radio.attrs['aria-checked'],'false','A radio never exposes mixed state.');
    assert.equal(check.attrs.disabled,undefined);api.disposeHost(f.root);
});
test('standalone calendar grid groups real dates, weekday labels and selection',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,300,124,[]);
    const cells=[
        11,1,1,1,1,0,0,150,24, 12,2,1,1,1,0,0,150,24,
        13,1,2,1,1,0,0,150,100, 14,2,2,1,1,0,0,150,100,
    ];
    assert.equal(api.beginCalendarGrid(s,300,124,0,0,false,[150,150],[24,100],cells,
        [16,16,3,12],'Mon\tTue','November 2026','month',true),true);
    api.beginInteractiveTemplateChild(s,2);
    api.beginNativeControl(s,13,'November 2',true,150,100);api.endNativeControl(s);
    api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
    const grid=f.root.children[0],[week,days]=grid.children;
    assert.equal(grid.attrs.role,'grid');assert.equal(grid.attrs['aria-hidden'],undefined);
    assert.equal(grid.attrs['aria-multiselectable'],'true');
    assert.equal(week.attrs.role,'row');assert.equal(week.children[1].attrs['aria-label'],'Tue');
    assert.equal(days.children[0].attrs.role,'gridcell');
    assert.equal(days.children[0].attrs['aria-selected'],'true');
    assert.equal(days.children[0].attrs['aria-current'],'date');
    assert.equal(days.children[0].children[0].children[0].tagName,'BUTTON');
    assert.equal(days.children[1].attrs['aria-disabled'],'true');
    assert.equal(days.children[1].attrs['data-mxui-dom-outside-month'],'');
    api.disposeHost(f.root);
});

test('navigation heading and workflow step expose distinct current values',()=>{
    const f=fixture(),draw=current=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Routes',true,240,40,'navigation');
        assert.equal(api.beginCurrentRoute(s,'Order details',160,34),true);
        api.endCurrentRoute(s);api.endNativeControl(s);
        api.beginNativeControl(s,2,'Workflow',true,420,80,'listbox','false',false,0,'steps');
        api.beginNativeControl(s,3,'Review',true,100,40,'step',current?'true':'false');api.endNativeControl(s);
        api.endNativeControl(s);api.end(s);
    };
    draw(true);
    const [route,workflow]=f.root.children;
    assert.equal(route.children[0].attrs.role,'heading');
    assert.equal(route.children[0].attrs['aria-hidden'],undefined);
    assert.equal(route.children[0].attrs['aria-current'],'page');
    assert.equal(route.children[0].attrs['aria-label'],'Order details');
    assert.equal(workflow.attrs['aria-orientation'],'horizontal');
    assert.equal(workflow.children[0].attrs.role,'option');
    assert.equal(workflow.children[0].attrs['aria-current'],'step');
    draw(false);
    assert.equal(workflow.children[0].attrs['aria-current'],undefined);api.disposeHost(f.root);
});

test('split primary and menu button retain separate peers and only the trigger links to the menu',()=>{
    const f=fixture(),draw=open=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Pin',false,96,32,'togglebutton','true',false,0,'split-primary');api.endNativeControl(s);
        api.beginNativeControl(s,2,'More',true,32,32,'button',open?'true':'false',false,702,'button-menu');api.endNativeControl(s);
        if(open){api.beginMenu(s,1,0,'More',170,50,'menu',702);
            api.beginNativeControl(s,3,'Unpin',true,96,32,'menuitem');api.endNativeControl(s);api.endMenu(s);}
        api.end(s);
    };
    draw(true);
    const [primary,trigger,menu]=f.root.children;
    primary.id='pin';trigger.id='more';menu.id=menu.attrs.id;
    const peers=new Map([[2,{element:trigger,role:'button',nativeControl:true,fields:new Array(41).fill('')}]]);
    const state=nativeState({canvas:f.root,semanticNodes:peers});
    api.syncEditors(state,'');
    assert.equal(primary.attrs.disabled,'');
    assert.equal(primary.attrs['aria-pressed'],'true');
    assert.equal(primary.attrs['aria-haspopup'],undefined);
    assert.equal(trigger.attrs['aria-haspopup'],'menu');
    assert.equal(trigger.attrs['aria-controls'],menu.attrs.id);
    assert.equal(menu.attrs.role,'menu');
    assert.equal(menu.attrs['aria-labelledby'],trigger.id);
    draw(false);api.syncEditors(state,'');
    assert.equal(f.root.children[1],trigger);
    assert.equal(trigger.attrs['aria-expanded'],'false');
    assert.equal(trigger.attrs['aria-controls'],undefined);
    assert.equal(menu.parentNode,null);api.disposeHost(f.root);
});

test('native toolbar keeps ordinary command buttons and links only its open overflow dialog',()=>{
    const f=fixture(),draw=open=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Actions',true,510,40,'toolbar','false',true);
        api.beginNativeControl(s,2,'Run',true,96,32);api.endNativeControl(s);
        api.beginNativeControl(s,3,'More commands',true,32,32,'button',open?'true':'false',false,701,'toolbar-overflow');
        api.endNativeControl(s);api.endNativeControl(s);
        if(open){api.beginPickerPanel(s,701,'More commands',170,40,false);
            api.beginNativeControl(s,4,'Archive',false,96,32);api.endNativeControl(s);api.endPickerPanel(s);}
        api.end(s);
    };
    draw(true);
    const [toolbar,panel]=f.root.children,[command,trigger]=toolbar.children;
    toolbar.id='commands';trigger.id='more';panel.id='overflow';
    const peers=new Map([[3,{element:trigger,role:'button',nativeControl:true,fields:new Array(41).fill('')}]]);
    const state=nativeState({canvas:f.root,semanticNodes:peers});
    api.syncEditors(state,'');
    assert.equal(toolbar.attrs.role,'toolbar');assert.equal(toolbar.attrs['aria-orientation'],'vertical');
    assert.equal(command.tagName,'BUTTON');assert.equal(trigger.tagName,'BUTTON');
    assert.equal(trigger.attrs['aria-haspopup'],'dialog');assert.equal(trigger.attrs['aria-expanded'],'true');
    assert.equal(trigger.attrs['aria-controls'],panel.id);assert.equal(panel.attrs['aria-labelledby'],trigger.id);
    assert.equal(panel.children[0].attrs.disabled,'');
    draw(false);api.syncEditors(state,'');
    assert.equal(f.root.children[0],toolbar);assert.equal(toolbar.children[1],trigger);
    assert.equal(trigger.attrs['aria-expanded'],'false');assert.equal(trigger.attrs['aria-controls'],undefined);
    assert.equal(panel.parentNode,null);api.disposeHost(f.root);
});

test('native pagination landmark keeps its buttons and moves aria-current with reused page slots',()=>{
    const f=fixture();
    const paint=current=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Results pages',true,240,40,'navigation');
        for(const [id,label] of [[2,'Page 1'],[3,'Page 2']]){
            api.beginNativeControl(s,id,label,true,36,32,'pagebutton',current===id?'true':'false');
            api.endNativeControl(s);
        }
        api.endNativeControl(s);api.end(s);
    };
    paint(2);
    const nav=f.root.children[0],first=nav.children[0],second=nav.children[1];
    assert.equal(nav.tagName,'NAV');assert.equal(first.tagName,'BUTTON');assert.equal(second.tagName,'BUTTON');
    assert.equal(first.attrs['aria-current'],'page');assert.equal(second.attrs['aria-current'],undefined);
    paint(3);
    assert.equal(f.root.children[0],nav);assert.equal(nav.children[0],first);
    assert.equal(first.attrs['aria-current'],undefined);assert.equal(second.attrs['aria-current'],'page');
    api.disposeHost(f.root);
});

test('visible toggle and repeat buttons keep implicit button semantics, stable theme ink and guarded disabled state',()=>{
    const f=fixture();
    const paint=(checked,enabled=true)=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        for(const [id,kind] of [[1,'togglebutton'],[2,'repeatbutton']]) {
            api.beginNativeControl(s,id,kind,enabled,180,44,kind,checked);
            api.fillRectangle(s,0,0,180,44,'blue');api.drawText(s,kind,4,10,'black','sans-serif',14,400,false);
            api.endNativeControl(s);
        }
        api.end(s);
    };
    paint('mixed');const [toggle,repeat]=f.root.children;
    for(const button of [toggle,repeat]) {
        assert.equal(button.tagName,'BUTTON');assert.equal(button.attrs.type,'button');
        assert.equal(button.attrs.role,undefined);assert.equal(button.attrs['aria-hidden'],undefined);
        assert.equal(button.style.pointerEvents,'auto');assert.ok(button.children.length>0);
    }
    assert.equal(toggle.attrs['aria-pressed'],'mixed');assert.equal(repeat.attrs['aria-pressed'],undefined);
    const created=api.getDiagnostics().createdNodes;
    paint('true',false);assert.equal(f.root.children[0],toggle);assert.equal(f.root.children[1],repeat);
    assert.equal(api.getDiagnostics().createdNodes,created);assert.equal(toggle.attrs['aria-pressed'],'true');
    assert.equal(toggle.attrs.disabled,'');assert.equal(repeat.attrs.disabled,'');
    paint('false');assert.equal(toggle.attrs['aria-pressed'],'false');assert.equal(toggle.attrs.disabled,undefined);
    assert.equal(repeat.attrs.disabled,undefined);api.disposeHost(f.root);
});

test('visible switches keep two-state checked and busy semantics on stable themed buttons',()=>{
    const f=fixture();
    const paint=(checked,enabled=true,busy=false)=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Notifications',enabled,100,22,'switch',checked,false,0,'select',busy);
        api.fillRectangle(s,0,0,44,22,'blue');api.drawText(s,'Label',52,10,'black','sans-serif',14,400,false);
        api.endNativeControl(s);api.end(s);
    };
    paint('true');const peer=f.root.children[0];
    assert.equal(peer.tagName,'BUTTON');assert.equal(peer.attrs.role,'switch');assert.equal(peer.attrs['aria-checked'],'true');
    assert.equal(peer.attrs['aria-pressed'],undefined);assert.equal(peer.attrs['aria-busy'],'false');assert.ok(peer.children.length>0);
    const created=api.getDiagnostics().createdNodes;
    paint('mixed',false,true);assert.equal(f.root.children[0],peer);assert.equal(api.getDiagnostics().createdNodes,created);
    assert.equal(peer.attrs['aria-checked'],'false');assert.equal(peer.attrs['aria-busy'],'true');assert.equal(peer.attrs.disabled,'');
    paint('false');assert.equal(peer.attrs.disabled,undefined);assert.equal(peer.attrs['aria-busy'],'false');
    api.disposeHost(f.root);
});

test('visible trees retain real row ink and an incomplete selector viewport without a second listbox',()=>{
    const f=fixture();
    const paint=enabled=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Projects',enabled,600,320,'tree');
        api.beginNativeScroll(s,2,580,300,64000,32000,true,0,false,true);
        api.beginNativeControl(s,3,'Item 1000',enabled,560,32,'treeitem');
        api.drawText(s,'Item 1000',0,0,'black','sans-serif',14,400,false);
        api.endNativeControl(s);api.endNativeScroll(s);api.endNativeControl(s);api.end(s);
    };
    paint(true);const tree=f.root.children[0],scroll=tree.children[0];
    assert.equal(tree.tagName,'DIV');assert.equal(tree.attrs.role,'tree');
    assert.equal(scroll.attrs['data-mxui-dom-scroll-kind'],'tree');
    assert.equal(scroll.style.overscrollBehaviorY,'contain');assert.equal(scroll.style.touchAction,'pan-y pinch-zoom');
    const flatten=e=>[e,...e.children.flatMap(flatten)];const row=flatten(tree).find(e=>e.attrs?.role==='treeitem');
    assert.equal(row.tagName,'DIV');assert.ok(row.children.length>0);
    assert.equal(flatten(tree).some(e=>e.attrs?.role==='listbox'),false);
    paint(false);assert.equal(f.root.children[0],tree);assert.equal(row.attrs['aria-disabled'],'true');
    api.disposeHost(f.root);
});

test('visible virtual table parts are composite real containers and keep nested editor slots',()=>{
    const f=fixture();
    const paint=(kind='grid')=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Inventory',true,640,300,kind);
        api.beginNativeControl(s,2,'Headers',true,640,36,'row');
        api.beginNativeControl(s,3,'Name',true,180,36,'columnheader');api.fillRectangle(s,0,0,180,36,'red');api.endNativeControl(s);api.endNativeControl(s);
        api.beginNativeControl(s,4,'Row 20000',true,640,36,'row');
        api.beginNativeControl(s,5,'Name value',true,180,36,'gridcell');api.beginNativeEditor(s,6,180,36);api.endNativeEditor(s);api.endNativeControl(s);api.endNativeControl(s);
        api.endNativeControl(s);api.end(s);
    };
    paint();const grid=f.root.children[0];assert.equal(grid.tagName,'DIV');assert.equal(grid.attrs.role,'grid');
    assert.equal(grid.style.touchAction,'none');assert.equal(grid.children[0].attrs.role,'row');
    assert.equal(grid.children[0].children[0].attrs.role,'columnheader');assert.equal(grid.children[1].children[0].attrs.role,'gridcell');
    assert.equal(grid.children[1].children[0].children[0].attrs['data-mxui-dom-editor-slot'],'6');
    paint();assert.equal(f.root.children[0],grid);paint('treegrid');assert.equal(f.root.children[0].attrs.role,'treegrid');
    api.disposeHost(f.root);
});

test('visible two-axis color spectrum is a retained native group with passive theme ink',()=>{
    const f=fixture();
    const paint=enabled=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,7,'Color spectrum',enabled,280,160,'color-spectrum');
        api.fillRectangle(s,0,0,280,160,'red');api.endNativeControl(s);api.end(s);
    };
    paint(true);const group=f.root.children[0];
    assert.equal(group.tagName,'DIV');assert.equal(group.attrs.role,'group');
    assert.equal(group.attrs['data-mxui-dom-control-kind'],'color-spectrum');
    assert.equal(group.style.touchAction,'none');assert.equal(group.attrs['aria-orientation'],undefined);
    assert.equal(group.attrs['aria-valuenow'],undefined);assert.equal(group.children[0].attrs['aria-hidden'],'true');
    paint(false);assert.equal(f.root.children[0],group);assert.equal(group.attrs['aria-disabled'],'true');
    assert.equal(f.root.attrs['data-mxui-dom-native-controls'],'1');
    const s=api.begin(f.root,1,1,1280,840,[]);api.beginNativeControl(s,7,'Color spectrum',true,280,160,'color-spectrum');
    assert.throws(()=>api.beginNativeControl(s,8,'Interactive child',true,40,30,'button'),/nested/);
    api.endNativeControl(s);api.end(s);api.disposeHost(f.root);
});

test('visible range containers retain block theme geometry, orientation and one stable semantic identity',()=>{
    const f=fixture();
    const paint=(vertical,enabled=true)=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Volume',enabled,vertical?32:300,vertical?160:32,'slider','false',vertical);
        api.save(s);api.transform(s,1,0,0,1,4,4);api.fillRectangle(s,0,0,8,24,'blue');api.restore(s);api.endNativeControl(s);
        api.beginNativeControl(s,2,'Amount',enabled,160,32,'spinbutton');
        api.fillRectangle(s,0,0,160,32,'white');api.endNativeControl(s);api.end(s);
    };
    paint(false);const slider=f.root.children[0],number=f.root.children[1];
    assert.equal(slider.tagName,'DIV');assert.equal(number.tagName,'DIV');
    assert.equal(slider.attrs.role,'slider');assert.equal(number.attrs.role,'group');
    assert.equal(slider.attrs['aria-orientation'],'horizontal');assert.equal(slider.style.touchAction,'none');
    assert.equal(slider.children[0].tagName,'DIV','Range ink does not inherit HTML button phrasing constraints.');
    assert.equal(slider.attrs.type,undefined);assert.equal(number.attrs['aria-checked'],undefined);
    api.syncEditors(nativeState({canvas:f.root,semanticNodes:new Map([[2,{element:number,nativeControl:true,role:'spinbutton',fields:[]}]])}),'');
    for(const attr of ['aria-haspopup','aria-expanded','aria-controls','aria-activedescendant'])
        assert.equal(number.attrs[attr],undefined,'Numeric composites must not inherit ComboBox popup relationships.');
    assert.equal(slider.attrs['aria-hidden'],undefined);assert.equal(slider.children[0].attrs['aria-hidden'],'true');
    paint(true,false);assert.equal(f.root.children[0],slider);assert.equal(f.root.children[1],number);
    assert.equal(slider.attrs['aria-orientation'],'vertical');assert.equal(slider.attrs['aria-disabled'],'true');
    assert.equal(slider.attrs.disabled,undefined,'DIV disabled state is expressed through ARIA and shared input guards.');
    api.disposeHost(f.root);
});

test('range control content replay revalidates button phrasing and rejects nested interactive scopes',()=>{
    const f=fixture();
    const paint=kind=>{
        const s=api.begin(f.root,1,1,800,600,[]);api.beginNativeControl(s,1,'Control',true,160,32,kind);
        const result=api.beginRetainedContent(s,5,1);
        if(result===2){api.fillRectangle(s,0,0,160,32,'white');api.endRetainedContent(s,true);}
        assert.throws(()=>api.beginNativeControl(s,2,'Nested',true,20,20),/nested/);
        api.endNativeControl(s);api.end(s);return result;
    };
    assert.equal(paint('button'),2);assert.equal(paint('button'),1);
    assert.equal(paint('slider'),2,'A cached button span must not be reused as range block geometry.');
    assert.equal(paint('slider'),1);api.disposeHost(f.root);
});

test('Expander headers own passive ink while sibling regions own body actions and withdraw on collapse or modal exclusion',()=>{
    const f=fixture();
    const paint=(expanded=true,enabled=true)=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Details',enabled,900,46,'expander',expanded?'true':'false');
        api.drawText(s,'Details',16,12,'black','sans-serif',14,400,false);api.endNativeControl(s);
        if(expanded){api.beginExpanderPanel(s,1,900,160);api.beginNativeControl(s,2,'Body action',true,160,32);api.endNativeControl(s);api.endExpanderPanel(s);}
        api.end(s);
    };
    paint();const [header,panel]=f.root.children,action=panel.children[0];header.id='header';action.id='body-action';
    assert.equal(header.tagName,'BUTTON');assert.equal(header.attrs.role,undefined);assert.equal(header.attrs['aria-expanded'],'true');
    assert.equal(header.attrs['aria-pressed'],undefined);assert.equal(panel.attrs.role,'region');assert.equal(action.tagName,'BUTTON');
    const fields=new Array(41).fill('');fields[30]='true';
    const owner={role:'expander',nativeControl:true,element:header,fields};
    const state=nativeState({canvas:f.root,semanticHostId:16,semanticNodes:new Map([[1,owner],[2,{role:'button',nativeControl:true,parentId:1,element:action}]])});
    api.syncEditors(state,'');assert.equal(header.attrs['aria-controls'],'mxui-expander-panel-16-1');
    assert.equal(header.attrs['aria-owns'],undefined);assert.equal(panel.attrs['aria-labelledby'],'header');assert.equal(panel.attrs['aria-owns'],'body-action');
    state.semanticNodes=new Map();api.syncEditors(state,'');assert.equal(panel.inert,true);assert.equal(panel.attrs['aria-hidden'],'true');
    state.semanticNodes=new Map([[1,owner]]);paint(false,false);fields[30]='false';api.syncEditors(state,'');
    assert.equal(f.root.children.length,1);assert.equal(f.root.children[0],header);assert.equal(header.attrs['aria-expanded'],'false');
    assert.equal(header.attrs.disabled,'');assert.equal(header.attrs['aria-controls'],undefined);
    const s=api.begin(f.root,1,1,1280,840,[]);api.beginRetainedContent(s,100,1);api.beginExpanderPanel(s,1,20,20);api.endExpanderPanel(s);
    assert.equal(api.endRetainedContent(s,true),0);api.abort(s);api.disposeHost(f.root);
});

test('Tab strips and panels keep visible ink, close actions and selected-content ARIA in separate scopes',()=>{
    const f=fixture();
    const paint=(panel=true)=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        api.beginNativeControl(s,1,'Pages',true,900,46,'tablist','false',true);
        api.beginNativeControl(s,2,'Overview',true,100,46,'tab');api.fillRectangle(s,0,0,100,46,'white');
        api.beginNativeControl(s,4,'Close tab',true,24,24);api.endNativeControl(s);api.endNativeControl(s);
        api.beginNativeControl(s,3,'Projects',false,100,46,'tab');api.endNativeControl(s);api.endNativeControl(s);
        if(panel){api.beginTabPanel(s,1,900,174);api.beginNativeEditor(s,5,300,32);api.endNativeEditor(s);api.endTabPanel(s);}
        api.end(s);
    };
    paint();const list=f.root.children[0],first=list.children[0],second=list.children[1],close=first.children[1],panel=f.root.children[1];
    assert.equal(list.attrs.role,'tablist');assert.equal(list.attrs['aria-orientation'],'vertical');
    assert.equal(first.tagName,'DIV');assert.equal(close.tagName,'BUTTON');assert.equal(close.attrs['aria-hidden'],undefined);
    assert.equal(first.children[0].attrs['aria-hidden'],'true');assert.equal(panel.attrs['aria-hidden'],undefined);
    const a=new Array(41).fill(''),b=new Array(41).fill('');a[19]='true';b[19]='false';
    first.id='tab-a';second.id='tab-b';const editor=f.doc.createElement('input');editor.id='page-editor';
    const state=nativeState({canvas:f.root,semanticHostId:12,semanticNodes:new Map([
        [1,{role:'tablist',nativeControl:true,element:list}],
        [2,{role:'tab',nativeControl:true,element:first,parentId:1,fields:a}],
        [3,{role:'tab',nativeControl:true,element:second,parentId:1,fields:b}],
        [4,{role:'button',nativeControl:true,element:close,parentId:2}],
        [5,{role:'textbox',element:editor,parentId:1,fields:['5','1','textbox','Content']}]
    ])});
    const row=['5','sans-serif','14','400','normal','black','black','blue','','gray','0','0','0','0','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(state,row);
    assert.equal(list.attrs['aria-owns'],'tab-a tab-b','The header strip never owns the content editor.');
    assert.equal(first.attrs['aria-controls'],'mxui-tabpanel-12-1');assert.equal(panel.attrs['aria-labelledby'],'tab-a');
    assert.equal(panel.attrs['aria-owns'],'page-editor');assert.equal(editor.parentNode,panel.children[0]);
    a[19]='false';b[19]='true';api.syncEditors(state,row);assert.equal(panel.attrs['aria-labelledby'],'tab-b');
    const nodes=state.semanticNodes;state.semanticNodes=new Map();api.syncEditors(state,'');
    assert.equal(panel.attrs['aria-hidden'],'true','A retained background panel must leave the modal accessibility scope.');
    assert.equal(panel.attrs['aria-labelledby'],undefined);state.semanticNodes=nodes;api.syncEditors(state,row);
    assert.equal(panel.attrs['aria-hidden'],undefined);assert.equal(panel.attrs['aria-labelledby'],'tab-b');
    paint(false);api.syncEditors(state,'');assert.equal(first.attrs['aria-controls'],undefined,'Removing the panel withdraws the old relationship.');
    const s=api.begin(f.root,1,1,1280,840,[]);api.beginRetainedContent(s,100,1);api.beginTabPanel(s,1,20,20);api.endTabPanel(s);
    assert.equal(api.endRetainedContent(s,true),0,'A live panel cannot become retained decorative content.');api.abort(s);
    api.disposeHost(f.root);
});

test('Select composites preserve nested clear controls and listbox scrolling without invalid button content',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,1280,840,[]);
    api.beginNativeControl(s,1,'City',true,320,32,'combobox','false',false,101,'select');
    api.fillRectangle(s,0,0,320,32,'white');
    api.beginNativeControl(s,2,'Clear',true,14,14);api.fillRectangle(s,0,0,14,14,'gray');api.endNativeControl(s);
    api.endNativeControl(s);
    api.beginNativeControl(s,3,'Options',true,320,200,'listbox','false',false,101);
    api.beginNativeScroll(s,4,320,200,1000,0,true,0,true);api.fillRectangle(s,0,0,320,40,'white');
    api.endNativeScroll(s);api.endNativeControl(s);api.end(s);
    const combo=f.root.children[0],clear=combo.children[1],list=f.root.children[1];
    assert.equal(combo.tagName,'DIV');assert.equal(combo.attrs.role,'combobox');assert.equal(combo.attrs['data-mxui-dom-combo-mode'],'select');
    assert.equal(clear.tagName,'BUTTON');assert.equal(clear.attrs['aria-hidden'],undefined,'Clear keeps its independent semantic action.');
    assert.equal(combo.children[0].attrs['aria-hidden'],'true');assert.equal(list.attrs.role,'listbox');
    assert.equal(list.children[0].attrs['data-mxui-dom-scroll-kind'],'listbox');api.disposeHost(f.root);
});

test('Select popup relationships use presentation identity across surfaces and retire on close/disposal',()=>{
    const owner=fixture(),popup=fixture();
    let s=api.begin(owner.root,1,1,1280,840,[]);
    api.beginNativeControl(s,1,'City',true,320,32,'combobox','false',false,901);api.endNativeControl(s);api.end(s);
    const combo=owner.root.children[0],fields=new Array(41).fill('');fields[30]='true';
    const ownerState=nativeState({canvas:owner.root,semanticNodes:new Map([[1,{element:combo,nativeControl:true,role:'combobox',fields}]])});
    api.syncEditors(ownerState,'');assert.equal(combo.attrs['aria-controls'],undefined);
    s=api.begin(popup.root,1,1,400,300,[]);
    api.beginNativeControl(s,1,'Options',true,320,200,'listbox','false',false,901);api.endNativeControl(s);api.end(s);
    const list=popup.root.children[0];list.id='popup-list';const option=popup.doc.createElement('div');option.id='candidate';
    const selected=new Array(41).fill('');selected[19]='true';
    const popupState=nativeState({canvas:popup.root,semanticNodes:new Map([[1,{element:list,nativeControl:true,role:'listbox'}],
        [2,{element:option,role:'option',parentId:1,fields:selected}]])});
    api.syncEditors(popupState,'');assert.equal(combo.attrs['aria-controls'],'popup-list');
    assert.equal(combo.attrs['aria-activedescendant'],'candidate','Editable lists may highlight a candidate while focus stays in the editor.');
    fields[30]='false';api.syncEditors(ownerState,'');assert.equal(combo.attrs['aria-controls'],undefined);
    fields[30]='true';api.syncEditors(ownerState,'');assert.equal(combo.attrs['aria-controls'],'popup-list');
    api.disposeHost(popup.root);assert.equal(combo.attrs['aria-controls'],undefined);assert.equal(combo.attrs['aria-activedescendant'],undefined);
    api.disposeHost(owner.root);
});

test('editable Select promotes one real input and restores plain textbox semantics on fallback',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,1280,840,[]);
    api.beginNativeControl(s,6,'City',true,320,32,'combobox','false',false,902,'search');api.endNativeControl(s);api.end(s);
    const combo=f.root.children[0],el=f.doc.createElement('input'),fields=new Array(41).fill('');fields[3]='City';fields[30]='false';
    const owner={element:combo,nativeControl:true,role:'combobox',fields};
    const editor={role:'textbox',element:el,parentId:6,fields:['7','6','textbox','Editor']};
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[6,owner],[7,editor]])});
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(state,row);assert.equal(combo.attrs.role,'group');assert.equal(combo.attrs['aria-expanded'],undefined);
    assert.equal(el.attrs.role,'combobox');assert.equal(el.attrs['aria-expanded'],'false');
    assert.equal(el.attrs['data-mxui-dom-combo'],'6');assert.equal(el.attrs['data-mxui-dom-combo-search'],'');
    assert.equal(el.attrs['aria-autocomplete'],'list');assert.equal(el.style.opacity,'1');
    fields[30]='true';api.syncEditors(state,row);assert.equal(el.attrs['aria-expanded'],'true');
    owner.nativeControl=false;api.syncEditors(state,row);
    for(const attr of ['role','data-mxui-dom-combo','data-mxui-dom-combo-search','data-mxui-dom-combo-multiple','aria-expanded','aria-controls','aria-haspopup','aria-activedescendant','aria-autocomplete'])
        assert.equal(el.attrs[attr],undefined);
    assert.equal(el.attrs['aria-label'],'Editor');api.disposeHost(f.root);
});

for(const mode of ['date-picker','time-picker','date-range-picker'])test(`${mode} links a visible dialog across surfaces and retires its focus/attributes`,()=>{
    const f=fixture(),popup=fixture();let s=api.begin(f.root,1,1,1280,840,[]);
    api.beginNativeControl(s,6,'Date/time',true,320,32,'combobox','false',false,990,mode);api.endNativeControl(s);api.end(s);
    const combo=f.root.children[0],el=f.doc.createElement('input'),fields=new Array(41).fill('');fields[3]='Date/time';fields[30]='true';el.id='picker-editor';
    const owner={element:combo,nativeControl:true,role:'combobox',fields};
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[6,owner],[7,{role:'textbox',element:el,parentId:6,fields:['7','6','textbox','Editor']}]])});
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(state,row);assert.equal(el.attrs['data-mxui-dom-picker'],mode);assert.equal(el.attrs['aria-haspopup'],'dialog');assert.equal(el.attrs['aria-autocomplete'],'none');
    assert.equal(el.attrs['aria-controls'],undefined);
    s=api.begin(popup.root,1,1,400,400,[]);api.beginPickerPanel(s,990,'Panel',280,304,true);
    api.beginNativeControl(s,10,'Select date',true,30,30);api.endNativeControl(s);api.endPickerPanel(s);api.end(s);
    const panel=popup.root.children[0];panel.id='mxui-picker-panel-990';
    let focused=null;const popupState=nativeState({canvas:popup.root,semanticNodes:new Map(),nativeControlBridge:{ownsFocus:()=>true,focus:element=>focused=element,publish(){}}});
    api.syncEditors(popupState,'');assert.equal(panel.tagName,'DIV');assert.equal(panel.attrs.role,'dialog');assert.equal(panel.children[0].tagName,'BUTTON');
    assert.equal(el.attrs['aria-controls'],panel.id);assert.equal(el.attrs['aria-activedescendant'],undefined);assert.equal(panel.attrs['aria-labelledby'],'picker-editor');assert.equal(focused,panel);
    fields[30]='false';api.syncEditors(state,row);assert.equal(panel.inert,true);assert.equal(panel.attrs['aria-hidden'],'true');assert.equal(el.attrs['aria-controls'],undefined);
    fields[30]='true';api.syncEditors(state,row);assert.equal(panel.inert,false);api.disposeHost(popup.root);assert.equal(el.attrs['aria-controls'],undefined);
    owner.nativeControl=false;api.syncEditors(state,row);for(const name of ['data-mxui-dom-picker','aria-haspopup','aria-expanded','aria-autocomplete','role'])assert.equal(el.attrs[name],undefined);
    const retained=api.begin(f.root,1,1,100,100,[]);api.beginRetainedContent(retained,99,1);api.beginPickerPanel(retained,990,'Panel',40,40);api.endPickerPanel(retained);
    assert.equal(api.endRetainedContent(retained,true),0,'A live dialog cannot be cached as decorative content.');api.abort(retained);
    const bad=api.begin(f.root,1,1,100,100,[]);assert.throws(()=>api.beginPickerPanel(bad,0,'bad',20,20),/Invalid/);api.abort(bad);api.disposeHost(f.root);
});

for(const departure of ['none','other-control','window'])test(`color picker button links its independent dialog and respects ${departure} focus departure`,()=>{
    const f=fixture(),popup=f.doc.createElement('div');
    const draw=open=>{const s=api.begin(f.root,1,1,1280,840,[]);api.beginNativeControl(s,6,'Choose color',true,100,32,'button',open?'true':'false',false,993,'color-picker');api.endNativeControl(s);api.end(s);};
    draw(true);const trigger=f.root.children[0];trigger.id='color-trigger';
    const entry={nativeControl:true,role:'button',element:trigger,fields:new Array(41).fill(''),isFocused:false};
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[6,entry]])});api.syncEditors(state,'');
    const s=api.begin(popup,1,1,400,600,[]);api.beginPickerPanel(s,993,'Color editor',280,500,true);api.endPickerPanel(s);api.end(s);
    const popupState=nativeState({canvas:popup,semanticNodes:new Map(),nativeControlBridge:{ownsFocus:()=>true,focus:el=>el.focus(),publish(){}}});
    api.syncEditors(popupState,'');const panel=popup.children[0];panel.id='color-dialog';api.syncEditors(state,'');
    assert.equal(trigger.tagName,'BUTTON');assert.equal(trigger.attrs.role,undefined);assert.equal(trigger.attrs['aria-haspopup'],'dialog');
    assert.equal(trigger.attrs['aria-controls'],panel.id);assert.equal(panel.attrs['aria-labelledby'],trigger.id);assert.equal(trigger.attrs['aria-expanded'],'true');
    panel.focus();api.disposeHost(popup);f.doc.activeElement=departure==='other-control'?f.doc.createElement('input'):f.doc.body;
    f.doc.hasFocus=()=>departure!=='window';draw(false);entry.isFocused=true;api.syncEditors(state,'');
    assert.equal(trigger.attrs['aria-expanded'],'false');assert.equal(trigger.attrs['aria-controls'],undefined);
    assert.equal(f.doc.activeElement===trigger,departure==='none');api.disposeHost(f.root);
});

test('TreeSelect keeps a native combobox button and links its searchable dialog',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,520,480,[]);
    api.beginNativeControl(s,6,'Choose region',true,320,32,'combobox','true',false,994,'tree-select');
    api.endNativeControl(s);
    api.beginPickerPanel(s,994,'Regions',320,280,false,7);
    api.beginNativeControl(s,8,'Regions',true,320,240,'tree');api.endNativeControl(s);
    api.endPickerPanel(s);api.end(s);
    const [trigger,panel]=f.root.children;
    trigger.id='tree-select';panel.id='tree-results';
    const entry={nativeControl:true,role:'combobox',element:trigger,fields:new Array(41).fill('')};
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[6,entry]])});
    api.syncEditors(state,'');
    assert.equal(trigger.tagName,'BUTTON');assert.equal(trigger.attrs.role,'combobox');
    assert.equal(trigger.attrs['aria-haspopup'],'dialog');assert.equal(trigger.attrs['aria-controls'],panel.id);
    assert.equal(panel.attrs['aria-labelledby'],trigger.id);assert.equal(trigger.attrs['aria-activedescendant'],undefined);
    assert.equal(panel.attrs['data-mxui-dom-picker-search'],'7');
    assert.equal(panel.children[0].attrs.role,'tree');
    const closed=api.begin(f.root,1,1,520,480,[]);
    api.beginNativeControl(closed,6,'Choose region',false,320,32,'combobox','false',false,994,'tree-select');
    api.endNativeControl(closed);api.end(closed);api.syncEditors(state,'');
    assert.equal(f.root.children[0],trigger);assert.equal(trigger.attrs['aria-expanded'],'false');
    assert.equal(trigger.attrs['aria-disabled'],'true');assert.equal(trigger.attrs['aria-controls'],undefined);
    assert.equal(panel.parentNode,null);api.disposeHost(f.root);
});

for(const endFirst of [false,true])for(const fromEnd of [false,true])test(`range dialog links both editors and returns to ${fromEnd?'end':'start'} with ${endFirst?'end':'start'} serialized first`,()=>{
    const f=fixture(),popup=f.doc.createElement('div');let s=api.begin(f.root,1,1,1280,840,[]);
    api.beginNativeControl(s,6,'Range',true,460,32,'combobox','false',false,992,'date-range-picker');api.endNativeControl(s);api.end(s);
    const fields=new Array(41).fill('');fields[30]='true';
    const first=f.doc.createElement('input'),last=f.doc.createElement('input');first.id='range-start';last.id='range-end';
    const start={role:'textbox',element:first,parentId:6,fields:['7','6','textbox','Start date'],isFocused:false};
    const end={role:'textbox',element:last,parentId:6,fields:['8','6','textbox','End date'],isFocused:false};
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[6,{element:f.root.children[0],nativeControl:true,role:'combobox',fields}],[7,start],[8,end]])});
    const row=id=>[id,'sans-serif','14','400','normal','black','black','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    const rows=(endFirst?[8,7]:[7,8]).map(row).join('\n');api.syncEditors(state,rows);
    assert.equal(first.attrs['aria-label'],'Start date');assert.equal(last.attrs['aria-label'],'End date');
    s=api.begin(popup,1,1,400,400,[]);api.beginPickerPanel(s,992,'Range calendar',280,304,true);api.endPickerPanel(s);api.end(s);
    const popupState=nativeState({canvas:popup,semanticNodes:new Map(),nativeControlBridge:{ownsFocus:()=>true,focus:el=>el.focus(),publish(){}}});
    api.syncEditors(popupState,'');const panel=popup.children[0];panel.id='range-calendar';api.syncEditors(state,rows);
    assert.equal(first.attrs['aria-controls'],panel.id);assert.equal(last.attrs['aria-controls'],panel.id);
    assert.deepEqual(new Set(panel.attrs['aria-labelledby'].split(' ')),new Set([first.id,last.id]));
    panel.focus();api.disposeHost(popup);f.doc.activeElement=f.doc.body;
    fields[30]='false';(fromEnd?end:start).isFocused=true;api.syncEditors(state,rows);
    assert.equal(f.doc.activeElement,fromEnd?last:first);assert.equal(first.attrs['aria-expanded'],'false');assert.equal(last.attrs['aria-expanded'],'false');
    assert.equal(first.attrs['aria-controls'],undefined);assert.equal(last.attrs['aria-controls'],undefined);api.disposeHost(f.root);
});

for(const disposal of [false,true])for(const departure of ['none','other-control','window'])test(`picker focus survives ${disposal?'surface disposal':'panel removal'} and respects ${departure} departure`,()=>{
    const f=fixture(),popup=f.doc.createElement('div');let s=api.begin(f.root,1,1,1280,840,[]);
    api.beginNativeControl(s,6,'Date',true,320,32,'combobox','false',false,991,'date-picker');api.endNativeControl(s);api.end(s);
    const el=f.doc.createElement('input'),fields=new Array(41).fill('');fields[30]='true';el.id='return-editor';
    const editor={role:'textbox',element:el,parentId:6,fields:['7','6','textbox','Date'],isFocused:false};
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[6,{element:f.root.children[0],nativeControl:true,role:'combobox',fields}],[7,editor]])});
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(state,row);s=api.begin(popup,1,1,400,400,[]);api.beginPickerPanel(s,991,'Calendar',280,304,true);api.endPickerPanel(s);api.end(s);
    const popupState=nativeState({canvas:popup,semanticNodes:new Map(),nativeControlBridge:{ownsFocus:()=>true,focus:element=>element.focus(),publish(){}}});
    api.syncEditors(popupState,'');assert.equal(f.doc.activeElement,popup.children[0]);
    if(disposal)api.disposeHost(popup);else {s=api.begin(popup,1,1,400,400,[]);api.end(s);}
    // Browsers move focus to BODY when the focused dialog is detached.
    f.doc.activeElement=f.doc.body;const outside=f.doc.createElement('input');
    if(departure==='other-control')outside.focus();if(departure==='window')f.doc.hasFocus=()=>false;
    fields[30]='false';editor.isFocused=true;api.syncEditors(state,row);
    assert.equal(f.doc.activeElement,departure==='none'?el:departure==='other-control'?outside:f.doc.body);
    api.disposeHost(popup);api.disposeHost(f.root);
});

for(const mode of ['autocomplete','autocomplete-inline'])test(`${mode} promotes the real input, forwards busy state and clears attributes on fallback`,()=>{
    const f=fixture(),s=api.begin(f.root,1,1,1280,840,[]);
    api.beginNativeControl(s,6,'Suggestions',true,420,32,'combobox','false',false,905,mode,true);api.endNativeControl(s);api.end(s);
    const combo=f.root.children[0],el=f.doc.createElement('input'),fields=new Array(41).fill('');fields[3]='Suggestions';fields[30]='false';
    const owner={element:combo,nativeControl:true,role:'combobox',fields};
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[6,owner],[7,{role:'textbox',element:el,parentId:6,fields:['7','6','textbox','Editor']}]])});
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(state,row);assert.equal(combo.attrs.role,'group');assert.equal(el.attrs.role,'combobox');
    assert.equal(el.attrs['aria-autocomplete'],mode==='autocomplete-inline'?'both':'list');assert.equal(el.attrs['aria-busy'],'true');
    assert.equal(el.attrs['data-mxui-dom-combo-search'],undefined,'Free text must use the editable text route.');
    combo.setAttribute('aria-busy','false');api.syncEditors(state,row);assert.equal(el.attrs['aria-busy'],'false');
    owner.nativeControl=false;api.syncEditors(state,row);
    for(const name of ['role','aria-busy','aria-autocomplete','aria-controls','aria-activedescendant'])assert.equal(el.attrs[name],undefined);
    api.disposeHost(f.root);
});

test('MultiSelect tokens contain independent close actions and active candidates differ from selected values',()=>{
    const f=fixture(),popup=fixture();let s=api.begin(f.root,1,1,1280,840,[]);
    api.beginNativeControl(s,1,'Cities',true,520,32,'combobox','false',false,903,'multiple-select');
    api.beginNativeControl(s,2,'Alpha',true,80,24,'token');
    api.beginNativeControl(s,3,'Close',true,12,12);api.endNativeControl(s);api.endNativeControl(s);api.endNativeControl(s);api.end(s);
    const combo=f.root.children[0],token=combo.children[0],fields=new Array(41).fill('');fields[30]='true';
    assert.equal(combo.attrs.role,'combobox');assert.equal(token.tagName,'DIV');assert.equal(token.attrs.role,'group');
    assert.equal(token.children[0].tagName,'BUTTON');assert.equal(token.children[0].attrs['aria-hidden'],undefined);
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[1,{element:combo,nativeControl:true,role:'combobox',fields}]])});api.syncEditors(state,'');
    s=api.begin(popup.root,1,1,520,240,[]);api.beginNativeControl(s,4,'Candidates',true,520,240,'listbox','false',false,903);
    api.beginNativeControl(s,5,'Alpha',true,520,32,'option');api.endNativeControl(s);
    api.beginNativeControl(s,6,'Gamma',true,520,32,'active-option');api.endNativeControl(s);api.endNativeControl(s);api.end(s);
    const list=popup.root.children[0];list.id='multi-list';list.children[0].id='alpha';list.children[1].id='gamma';
    const listFields=new Array(41).fill('');listFields[21]='true';const selected=new Array(41).fill('');selected[19]='true';
    const pop=nativeState({canvas:popup.root,semanticNodes:new Map([[4,{element:list,nativeControl:true,role:'listbox',fields:listFields}],
        [5,{element:list.children[0],nativeControl:true,role:'option',parentId:4,fields:selected}],
        [6,{element:list.children[1],nativeControl:true,role:'option',parentId:4,fields:[]}]])});
    api.syncEditors(pop,'');assert.equal(combo.attrs['aria-controls'],'multi-list');assert.equal(combo.attrs['aria-activedescendant'],'gamma');
    assert.equal(list.children[1].attrs.role,'option');api.disposeHost(popup.root);api.disposeHost(f.root);
});

test('searchable MultiSelect promotes the input while preserving visible token actions',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,1280,840,[]);
    api.beginNativeControl(s,6,'Cities',false,520,32,'combobox','false',false,904,'multiple-search');api.endNativeControl(s);api.end(s);
    const combo=f.root.children[0],el=f.doc.createElement('input'),fields=new Array(41).fill('');fields[3]='Cities';fields[30]='true';
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[6,{element:combo,nativeControl:true,role:'combobox',fields}],
        [7,{role:'textbox',element:el,parentId:6,fields:['7','6','textbox','Editor']} ]])});
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(state,row);assert.equal(combo.attrs.role,'group');assert.equal(combo.attrs['aria-disabled'],'true');
    assert.equal(el.attrs.role,'combobox');assert.equal(el.attrs['data-mxui-dom-combo-search'],'');assert.equal(el.attrs['aria-expanded'],'true');
    assert.equal(el.attrs['data-mxui-dom-combo-multiple'],'');state.semanticNodes.get(6).nativeControl=false;api.syncEditors(state,row);
    assert.equal(el.attrs['data-mxui-dom-combo-multiple'],undefined);
    api.disposeHost(f.root);
});

test('native editors stay in their Drawing slot below later scene popups and rebind after wrapper replacement',()=>{
    const f=fixture(),el=f.doc.createElement('input');el.value='draft';
    const editor={role:'textbox',element:el,bounds:[322,797,420,32]};
    const state=nativeState({canvas:f.root,visible:true,width:1280,height:840,semanticNodes:new Map([[7,editor]])});
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    const paint=wrap=>{
        const s=api.begin(f.root,1,1,1280,840,[]);
        if(wrap){api.save(s);api.transform(s,1,0,0,1,322,797);}
        api.beginNativeEditor(s,7,420,32);api.fillRectangle(s,0,0,420,32,'white');api.endNativeEditor(s);
        if(wrap)api.restore(s);
        api.beginNativeControl(s,9,'Popup',true,320,200,'listbox','false',false,903);api.endNativeControl(s);api.end(s);
    };
    paint(false);api.syncEditors(state,row);const first=f.root.children[0];
    assert.equal(el.parentNode,first,'An editor cannot be appended above every scene popup at the surface root.');
    assert.equal(first.attrs['aria-hidden'],undefined);assert.equal(el.style.left,'0px');assert.equal(el.style.top,'0px');
    assert.equal(first.style.width,'420px');
    assert.equal(el.style.width,'100%','The editor fills the local slot before Drawing/CSS scaling.');assert.equal(el.value,'draft');
    paint(true);api.syncEditors(state,row);const replacement=f.root.children[0].children[0];
    assert.notEqual(first,replacement);assert.equal(el.parentNode,replacement);assert.equal(el.value,'draft');
    const s=api.begin(f.root,1,1,1280,840,[]);api.end(s);api.syncEditors(state,'');
    assert.equal(el.parentNode,f.doc.body);assert.equal(el.style.opacity,'0');assert.equal(el.hasAttribute('data-mxui-dom-editor'),false);
    api.disposeHost(f.root);
});

test('native editor error descriptions compose with existing descriptions and retire on correction or reuse',()=>{
    const f=fixture(),el=f.doc.createElement('input');
    el.id='editor-7';el.setAttribute('aria-describedby','hint');
    const entry={role:'textbox',element:el,listeners:[]};
    const state=nativeState({canvas:f.root,visible:true,width:800,height:600,semanticNodes:new Map([[7,entry]])});
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray','0','0','0','0','start','auto'].join('\t');
    const errors=(message)=>[7,message,'Age'].map(encodeURIComponent).join('\t');
    const s=api.begin(f.root,1,1,800,600,[]);
    api.beginNativeEditor(s,7,240,32);api.endNativeEditor(s);api.end(s);
    api.syncEditors(state,row,errors('Out of range\nTry again'));
    const description=f.doc.body.children.find(node=>node.id==='editor-7-validation-error');
    assert.equal(description.hidden,true);
    assert.equal(description.text,'Out of range\nTry again');
    assert.equal(el.getAttribute('aria-describedby'),'hint '+description.id);
    assert.equal(el.getAttribute('aria-invalid'),'true');
    assert.equal(el.getAttribute('aria-label'),'Age');
    api.syncEditors(state,row,errors('A different error'));
    assert.equal(description.text,'A different error');
    api.syncEditors(state,row);
    assert.equal(description.parentNode,null);
    assert.equal(el.getAttribute('aria-describedby'),'hint');
    assert.equal(el.getAttribute('aria-invalid'),null);
    assert.equal(entry.listeners.length,0);

    api.syncEditors(state,row,errors('Rejected'));
    api.syncEditors(state,'');
    assert.equal(el.getAttribute('aria-describedby'),'hint');
    assert.equal(el.getAttribute('aria-invalid'),null);
    assert.equal(f.doc.body.children.some(node=>node.id===description.id),false);
    api.syncEditors(state,row,errors('A new edit'));
    for(const dispose of entry.listeners)dispose();
    assert.equal(el.getAttribute('aria-describedby'),'hint');
    assert.equal(f.doc.body.children.some(node=>node.id===description.id),false);
    api.disposeHost(f.root);
});

test('selection layouts expose all realized rows and independent input in a grid only while a template is interactive',()=>{
    const f=fixture();
    const commit=interactive=>{
        const s=api.begin(f.root,1,1,600,320,[]);
        api.beginNativeControl(s,1,'Items',true,380,240,'listbox','false',false,0,'select',false,0,false,-1,2);
        api.beginNativeControl(s,2,'First',true,380,44,'option','false',false,0,'select',false,1,interactive,0);
        if(interactive) {
            api.beginNativeEditor(s,4,210,32);api.endNativeEditor(s);
            api.beginNativeControl(s,5,'Save',true,75,32);api.endNativeControl(s);
        }
        api.endNativeControl(s);
        api.beginNativeControl(s,3,'Second',true,380,44,'active-option','false',false,0,'select',false,1,false,1);
        api.endNativeControl(s);
        api.endNativeControl(s);
        api.end(s);
        return f.root.children[0];
    };
    const list=commit(true),[first,second]=list.children;
    assert.equal(list.getAttribute('role'),'grid');
    assert.equal(list.getAttribute('aria-rowcount'),'2');
    assert.equal(first.getAttribute('aria-rowindex'),'1');
    assert.equal(second.getAttribute('aria-rowindex'),'2');
    assert.equal(first.getAttribute('role'),'row');
    assert.equal(second.getAttribute('role'),'row');
    const cell=first.children[0];
    assert.equal(cell.getAttribute('role'),'gridcell');
    assert.equal(cell.children[0].getAttribute('data-mxui-dom-editor-slot'),'4');
    assert.equal(cell.children[0].getAttribute('aria-hidden'),null);
    assert.equal(cell.children[1].tagName,'BUTTON');
    assert.equal(cell.children[1].getAttribute('aria-hidden'),null);
    assert.equal(commit(false),list);
    assert.equal(list.getAttribute('role'),'listbox');
    assert.equal(list.getAttribute('aria-rowcount'),null);
    assert.equal(first.getAttribute('aria-rowindex'),null);
    assert.equal(first.getAttribute('role'),'option');
    assert.equal(first.children.length,0);
    assert.equal(second.getAttribute('role'),'option');
    api.disposeHost(f.root);
});

test('hosted editor fills its text viewport and exchanges scroll offsets without echo',()=> {
    const f=fixture(), el=f.doc.createElement('textarea');
    Object.assign(el,{scrollWidth:640,clientWidth:240,scrollLeft:0,scrollHeight:580,clientHeight:80});
    const entry={role:'textbox',element:el,bounds:[0,0,260,100],listeners:[]};
    const state=nativeState({canvas:f.root,visible:true,width:800,height:600,semanticNodes:new Map([[7,entry]])});
    const events=[];
    api.attachEditorScroll(state,(id,x,y)=>{events.push([id,x,y]);return true;});
    const session=api.begin(f.root,1,1,800,600,[]);
    api.beginNativeEditor(session,7,240,80);api.endNativeEditor(session);api.end(session);
    const row=(x,y)=>['7','sans-serif','14','400','normal','black','black','blue','','gray',
        '0','0','0','0','start','ltr','16px','0','0','0','0','off',x,y].map(encodeURIComponent).join('\t');
    const computed=globalThis.getComputedStyle;
    globalThis.getComputedStyle=()=>({direction:'ltr'});
    try {
        api.syncEditors(state,row(25,50));
        assert.equal(el.style.width,'100%');assert.equal(el.style.height,'100%');
        assert.equal(el.getAttribute('wrap'),'off');
        assert.equal(el.scrollLeft,100);assert.equal(el.scrollTop,250);
        el.dispatchEvent(new Event('scroll'));assert.deepEqual(events,[]);
        el.scrollLeft=200;el.scrollTop=400;
        el.dispatchEvent(new Event('scroll'));assert.deepEqual(events,[[7,50,80]]);
        api.syncEditors(state,row(50,80));
        el.dispatchEvent(new Event('scroll'));assert.equal(events.length,1);
        api.syncEditors(state,'');
        el.scrollTop=200;el.dispatchEvent(new Event('scroll'));assert.equal(events.length,1);
        assert.equal(el.hasAttribute('data-mxui-dom-editor-scroll'),false);
    } finally {
        globalThis.getComputedStyle=computed;
        api.disposeHost(f.root);
    }
});

test('hosted rich editor shares the two-axis viewport and retires it on template replacement',()=> {
    const f=fixture(), el=f.doc.createElement('div');
    Object.assign(el,{scrollWidth:640,clientWidth:240,scrollLeft:0,scrollHeight:580,clientHeight:80});
    const packets=[];
    const entry={role:'textbox',element:el,bounds:[0,0,260,100],listeners:[],richView:{render:packet=>packets.push(packet)}};
    const state=nativeState({canvas:f.root,visible:true,width:800,height:600,semanticNodes:new Map([[7,entry]])});
    const events=[];
    api.attachEditorScroll(state,(id,x,y)=>{events.push([id,x,y]);return true;});
    const session=api.begin(f.root,1,1,800,600,[]);
    api.beginNativeEditor(session,7,240,80,true,10,4);api.endNativeEditor(session);api.end(session);
    const slot=f.root.children[0];
    assert.equal(slot.style.left,'10px');assert.equal(slot.style.top,'4px');
    assert.equal(slot.style.width,'240px');assert.equal(slot.style.height,'80px');
    const row=(wrap,...position)=>['7','sans-serif','14','400','normal','black','black','blue','','gray',
        '0','0','0','0','start','rtl','16px','0','0','0','0','rich',wrap,'styled\\ntext',...position].map(encodeURIComponent).join('\t');
    const computed=globalThis.getComputedStyle;
    globalThis.getComputedStyle=()=>({direction:'rtl'});
    try {
        api.syncEditors(state,row('pre',25,50));
        assert.equal(el.style.whiteSpace,'pre');
        assert.equal(el.style.width,'100%');
        assert.equal(el.style.scrollbarWidth,'none');
        assert.equal(el.getAttribute('wrap'),null);
        assert.equal(packets.at(-1),'styled\\ntext');
        assert.equal(el.scrollLeft,-100);
        assert.equal(el.scrollTop,250);
        el.dispatchEvent(new Event('scroll'));assert.deepEqual(events,[]);
        el.scrollLeft=-200;el.scrollTop=400;
        el.dispatchEvent(new Event('scroll'));assert.deepEqual(events,[[7,50,80]]);
        api.syncEditors(state,row('wrap',50,80));
        assert.equal(el.style.whiteSpace,'pre-wrap');
        el.dispatchEvent(new Event('scroll'));assert.equal(events.length,1);
        api.syncEditors(state,row('wrap'));
        assert.equal(el.hasAttribute('data-mxui-dom-editor-scroll'),false);
        assert.equal(el.style.scrollbarWidth,'');
        el.scrollTop=200;el.dispatchEvent(new Event('scroll'));assert.equal(events.length,1);
    } finally {
        globalThis.getComputedStyle=computed;
        api.disposeHost(f.root);
    }
});

test('page flex tracks keep child geometry and mounted editor identity when siblings change',()=>{
    const f=fixture();
    const paint=(horizontal,showFirst)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        const first=[10,30,3,4,80,20],editor=[20,32,6,2,180,30];
        assert(api.beginPageStack(s,420,120,12,horizontal,showFirst?[...first,...editor]:editor));
        api.beginInteractiveTemplateChild(s,showFirst?1:0);
        api.beginNativeEditor(s,7,180,30);api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
        return f.root.children[0];
    };
    const initial=paint(false,true);
    assert.equal(initial.style.flexDirection,'column');assert.equal(initial.style.gap,'12px');
    assert.equal(initial.children[1].style.height,'32px');
    const slot=initial.children[1].children[0];
    assert.equal(slot.style.left,'6px');assert.equal(slot.style.top,'2px');
    const editor=slot.children[0];
    const updated=paint(true,false);
    assert.equal(updated.style.flexDirection,'row');
    assert.equal(updated.children[0].style.width,'32px');
    assert.equal(updated.children[0].children[0].children[0],editor);
    api.disposeHost(f.root);
});

test('page CSS Grid assigns resolved tracks and preserves a spanning child by identity',()=>{
    const f=fixture();
    const paint=(rightToLeft,sizes,span)=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        assert(api.beginPageGrid(s,420,160,8,6,rightToLeft,sizes,[36,42],
            [10,1,1,span,2,4,3,160,70]));
        api.beginInteractiveTemplateChild(s,0);
        api.beginNativeEditor(s,7,160,70);api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
        return f.root.children[0];
    };
    const first=paint(false,[120,180,60],2);
    const cell=first.children[0],slot=cell.children[0],editor=slot.children[0];
    assert.equal(first.style.display,'grid');assert.equal(first.style.gridTemplateColumns,'120px 180px 60px');
    assert.equal(first.style.gridTemplateRows,'36px 42px');assert.equal(first.style.columnGap,'8px');
    assert.equal(cell.style.gridColumn,'1 / span 2');assert.equal(cell.style.gridRow,'1 / span 2');
    assert.equal(slot.style.left,'4px');assert.equal(slot.style.top,'3px');
    const updated=paint(true,[160,180,60],3);
    assert.equal(updated.style.direction,'rtl');assert.equal(updated.style.gridTemplateColumns,'160px 180px 60px');
    assert.equal(updated.children[0],cell);assert.equal(cell.style.gridColumn,'1 / span 3');
    assert.equal(slot.children[0],editor);
    const flexible=paint(true,[80,-1,-2],2);
    assert.equal(flexible.style.gridTemplateColumns,'80px minmax(0, 1fr) minmax(0, 2fr)');
    assert(flexible.hasAttribute('data-mxui-dom-flexible-tracks'));
    assert.equal(flexible.children[0],cell);
    assert.equal(slot.children[0],editor);
    api.disposeHost(f.root);
});

test('table tracks retain clipped cell origins and native editors across column reordering',()=>{
    const f=fixture();
    const paint=reverse=>{
        const s=api.begin(f.root,1,1,500,300,[]);
        const cells=reverse
            ? [11,2,1,1,1,-12,0,120,30,12,1,1,1,1,-12,0,80,30]
            : [11,1,1,1,1,-12,0,120,30,12,2,1,1,1,-12,0,80,30];
        assert(api.beginTableTracks(s,200,30,reverse?[80,120]:[120,80],[30],cells,false));
        api.beginInteractiveTemplateChild(s,0);
        api.beginNativeEditor(s,7,120,30);api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
        return f.root.children[0];
    };
    const first=paint(false);
    const cell=first.children[0],slot=cell.children[0],editor=slot.children[0];
    assert.equal(first.getAttribute('data-mxui-dom-table-tracks'),'columns');
    assert.equal(slot.style.left,'-12px');assert.equal(cell.style.gridColumn,'1 / span 1');
    const updated=paint(true);
    assert.equal(updated.style.gridTemplateColumns,'80px 120px');
    assert.equal(cell.style.gridColumn,'2 / span 1');
    assert.equal(slot.children[0],editor);
    api.disposeHost(f.root);
});

test('page Dock creates independent grid regions in paint order',()=>{
    const f=fixture();
    const paint=columns=>{
        const s=api.begin(f.root,1,1,400,300,[]);
        const cells=[10,1,1,3,1,0,0,400,32,20,1,3,1,1,2,3,60,72,30,3,3,1,1,0,0,50,80];
        assert(api.beginPageDock(s,400,120,columns,[32,8,80],cells));
        api.beginInteractiveTemplateChild(s,1);
        api.beginNativeEditor(s,7,60,72);api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
        return f.root.children[0];
    };
    const first=paint([70,280,50]),left=first.children[1],editor=left.children[0].children[0];
    assert.equal(first.getAttribute('data-mxui-dom-page-dock'),'');
    assert.equal(first.children[0].style.gridColumn,'1 / span 3');
    assert.equal(left.style.gridRow,'3 / span 1');
    assert.equal(left.children[0].style.left,'2px');
    const second=paint([80,270,50]);
    assert.equal(second.style.gridTemplateColumns,'80px 270px 50px');
    assert.equal(second.children[1].children[0].children[0],editor);
    api.disposeHost(f.root);
});

test('page RelativePanel updates resolved regions without remounting its editor slot',()=>{
    const f=fixture();
    const paint=(columns,width)=>{
        const s=api.begin(f.root,1,1,400,300,[]);
        const cells=[10,1,1,1,1,0,0,columns[0],36,20,2,1,2,1,0,0,columns[1]+columns[2],36];
        assert(api.beginPageRelative(s,width,100,columns,[36,64],cells));
        api.beginInteractiveTemplateChild(s,1);
        api.beginNativeEditor(s,7,columns[1]+columns[2],36);api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
        return f.root.children[0];
    };
    const first=paint([60,110,90],260),editor=first.children[1].children[0].children[0];
    assert.equal(first.getAttribute('data-mxui-dom-page-relative'),'');
    assert.equal(first.children[1].style.gridColumn,'2 / span 2');
    const second=paint([100,110,60],270);
    assert.equal(second.style.gridTemplateColumns,'100px 110px 60px');
    assert.equal(second.children[1].children[0].children[0],editor);
    api.disposeHost(f.root);
});

test('page Canvas anchors children to physical edges and keeps keyed nodes in paint order',()=>{
    const f=fixture();
    const paint=(width,positions)=>{
        const s=api.begin(f.root,1,1,400,300,[]);
        assert(api.beginPageCanvas(s,width,120,positions));
        api.beginInteractiveTemplateChild(s,positions[0]===20?0:1);
        api.beginNativeEditor(s,7,70,35);api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
        return f.root.children[0];
    };
    const positioned=[10,-2,4,70,20,0],anchored=[20,12,9,70,35,3];
    const first=paint(400,[...positioned,...anchored]);
    const editor=first.children[1].children[0];
    assert.equal(first.getAttribute('data-mxui-dom-page-canvas'),'');
    assert.equal(first.children[0].style.left,'-2px');
    assert.equal(first.children[1].style.left,'auto');assert.equal(first.children[1].style.right,'12px');
    assert.equal(first.children[1].style.top,'auto');assert.equal(first.children[1].style.bottom,'9px');
    const second=paint(320,[...anchored,...positioned]);
    assert.equal(second.style.width,'320px');assert.equal(second.children[0].children[0],editor);
    api.disposeHost(f.root);
});

test('page UniformGrid uses equal tracks and reuses a child across rows and RTL',()=>{
    const f=fixture();
    const paint=(columns,rows,rtl,row)=>{
        const s=api.begin(f.root,1,1,400,300,[]);
        assert(api.beginPageUniformGrid(s,400,120,10,8,rtl,columns,rows,[12,2,row,1,1,2,3,80,32]));
        api.beginInteractiveTemplateChild(s,0);
        api.beginNativeEditor(s,7,80,32);api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
        return f.root.children[0];
    };
    const first=paint(3,2,false,1),cell=first.children[0],editor=cell.children[0].children[0];
    assert.equal(first.getAttribute('data-mxui-dom-page-uniform-grid'),'');
    assert.equal(first.style.gridTemplateColumns,'repeat(3, minmax(0, 1fr))');
    assert.equal(first.style.gridTemplateRows,'repeat(2, minmax(0, 1fr))');
    assert.equal(first.style.columnGap,'10px');assert.equal(first.style.rowGap,'8px');
    const second=paint(2,1,true,2);
    assert.equal(second.style.direction,'rtl');assert.equal(second.style.gridAutoRows,'120px');
    assert.equal(second.children[0].style.gridRow,'2 / span 1');
    assert.equal(second.children[0].children[0].children[0],editor);
    const s=api.begin(f.root,1,1,400,300,[]);
    assert.equal(api.beginPageUniformGrid(s,400,120,10,8,false,1001,1,[12,1,1,1,1,0,0,80,32]),false);
    api.end(s);api.disposeHost(f.root);
});

test('page Wrap uses flex lines and keeps a live slot when items disappear or direction changes',()=>{
    const f=fixture();
    const paint=(horizontal,rtl,alignment,items,index,interactive=false)=>{
        const s=api.begin(f.root,1,1,400,300,[]);
        assert(api.beginPageWrap(s,400,120,6,8,horizontal,rtl,alignment,items,interactive));
        api.beginInteractiveTemplateChild(s,index);
        api.beginNativeEditor(s,7,88,30);api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);api.endInteractiveTemplate(s);api.end(s);
        return f.root.children[0];
    };
    const item=[21,100,36,3,2,88,30];
    const first=paint(true,false,1,[11,100,36,0,0,100,36,...item],1);
    assert.equal(first.style.flexWrap,'wrap');assert.equal(first.style.columnGap,'6px');
    assert.equal(first.style.rowGap,'8px');assert.equal(first.style.justifyContent,'safe center');
    const slot=first.children[1].children[0],editor=slot.children[0];
    assert.equal(slot.style.left,'3px');assert.equal(slot.style.top,'2px');
    const second=paint(false,true,2,item,0,true);
    assert.equal(second.getAttribute('data-mxui-dom-interactive-template'),'wrap');
    assert.equal(second.style.flexDirection,'column');assert.equal(second.style.direction,'rtl');
    assert.equal(second.style.justifyContent,'safe flex-end');assert.equal(second.style.rowGap,'6px');
    assert.equal(second.children[0].children[0].children[0],editor);
    api.disposeHost(f.root);
});

test('interactive template reserves CSS tracks and embeds the existing editor slot',()=>{
    const f=fixture(),tracks=[1,20,0,0,420,20, 2,36,0,0,420,36];
    const begin=s=>api.beginPageStack(s,420,62,6,false,tracks,false,true);
    const paint=drawLabel=>{
        const s=api.begin(f.root,1,1,800,600,[]);
        assert(begin(s));
        if(drawLabel){
            api.beginInteractiveTemplateChild(s,0);
            api.fillRectangle(s,0,0,420,20,'white');
            api.endInteractiveTemplateChild(s);
        }
        api.beginInteractiveTemplateChild(s,1);
        api.beginNativeEditor(s,7,420,36);
        api.endNativeEditor(s);
        api.endInteractiveTemplateChild(s);
        api.endInteractiveTemplate(s);
        api.end(s);
    };
    paint(true);
    const layout=f.root.children[0], editor=layout.children[1].children[0].children[0];
    assert.equal(layout.attrs['data-mxui-dom-interactive-template'],'stack');
    assert.equal(layout.style.display,'flex');
    assert.equal(layout.style.gap,'6px');
    assert.equal(layout.children[0].style.height,'20px');
    assert.equal(editor.attrs['data-mxui-dom-editor-slot'],'7');
    paint(false);
    assert.equal(layout.children[0].children[0].children.length,0);
    assert.equal(layout.children[1].children[0].children[0],editor);
    const s=api.begin(f.root,1,1,800,600,[]);
    api.beginNativeControl(s,8,'Action',true,140,36);
    assert.equal(begin(s),false);
    api.endNativeControl(s);api.end(s);
    assert.equal(f.root.children[0].tagName,'BUTTON');
    api.disposeHost(f.root);
});

test('editor slots are transactional and cannot be captured as decorative retained content',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,1280,840,[]);
    assert.throws(()=>api.beginNativeEditor(s,0,100,32),RangeError);
    api.beginRetainedContent(s,91,1);api.beginNativeEditor(s,7,100,32);api.endNativeEditor(s);
    assert.equal(api.endRetainedContent(s,true),0);api.end(s);const slot=f.root.children[0];
    const aborted=api.begin(f.root,1,1,1280,840,[]);api.beginNativeEditor(aborted,8,100,32);api.save(aborted);
    assert.throws(()=>api.endNativeEditor(aborted),/Unbalanced/);api.abort(aborted);assert.equal(f.root.children[0],slot);
    api.disposeHost(f.root);
});

test('numeric packets produce rounded CSS primitives and release removed subtrees',()=>{
    const f=fixture();frame(f.root);const before=api.getDiagnostics();
    const s=api.begin(f.root,1,1,800,600,[]);
    api.executeCommands(s,new Float64Array([10,6,1,2,30,40,5,0xff0000ff]));api.end(s);
    assert.equal(f.root.children.length,1);assert.equal(f.root.children[0].style.borderRadius,'5px');
    assert.ok(api.getDiagnostics().removedNodes>before.removedNodes);
    api.disposeHost(f.root);
});
test('opacity, SVG paths and clips remain nested and transactional',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    api.save(s);api.transform(s,1,0,0,1,20,0);api.pushOpacity(s);
    api.drawPath(s,[0,0,0,0,0,0,0,1,20,30,0,0,0,0],'blue',false,1);
    api.popOpacity(s,.4);api.restore(s);api.end(s);
    const transform=f.root.children[0],opacity=transform.children[0];
    assert.equal(opacity.style.opacity,'0.4');assert.equal(opacity.children[0].ns,'http://www.w3.org/2000/svg');
    api.disposeHost(f.root);
});

test('gradient paths retain even-odd geometry and theme colors',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    api.fillLinearGradientPath(s,[0,0,0,0,0,0,0,1,10,10,0,0,0,0],true,0,0,10,10,0,0,10,10,'0,#123456;1,#aabbcc');
    api.end(s);
    const svg=f.root.children[0];assert.equal(svg.children.at(-1).attrs['fill-rule'],'evenodd');
    assert.equal(svg.children[0].children[0].children[0].attrs['stop-color'],'#123456');api.disposeHost(f.root);
});
test('real editor peers receive resolved theme values and reset on unsupported presentation',()=>{
    const f=fixture(),el=f.doc.createElement('input');
    const state={canvas:f.root,semanticNodes:new Map([[7,{role:'textbox',element:el}]])};
    const fields=['7','custom family','19','600','italic','#123456','white','#aabbcc','Hint','#888888','6','0','28','0','start','rtl'];
    api.syncEditors(nativeState(state),fields.map(encodeURIComponent).join('\t')+'\n');
    assert.equal(el.style.pointerEvents,'auto');assert.equal(el.style.fontFamily,'custom family');
    assert.equal(el.attrs.dir,'rtl');assert.equal(el.placeholder,'Hint');assert.equal(el.style.padding,'0px 28px 0px 6px');
    api.syncEditors(nativeState(state),'');assert.equal(el.style.pointerEvents,'none');assert.equal(el.style.opacity,'0');
});

test('NumericUpDown promotes its real text input to spinbutton and restores textbox semantics on fallback',()=>{
    const f=fixture(),el=f.doc.createElement('input');el.value='12.50';
    const fields=new Array(30).fill('');fields[0]='6';fields[3]='Amount';
    fields.splice(24,6,'0','100','12.5','.25','0','1');
    const owner={role:'spinbutton',nativeControl:true,fields,element:f.doc.createElement('div')};
    const editor={role:'textbox',element:el,parentId:6,fields:['7','6','textbox','Editor']};
    const state={canvas:f.root,semanticNodes:new Map([[6,owner],[7,editor]])};
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(nativeState(state),row);
    assert.equal(el.attrs.role,'spinbutton');assert.equal(el.attrs['data-mxui-dom-number'],'6');
    assert.equal(el.attrs['aria-label'],'Amount');assert.equal(el.attrs['aria-valuenow'],'12.5');
    assert.equal(el.attrs['aria-valuetext'],'12.50');assert.equal(el.style.opacity,'1');
    fields[29]='0';el.value='';api.syncEditors(nativeState(state),row);
    assert.equal(el.attrs['aria-valuenow'],undefined);assert.equal(el.attrs['aria-valuetext'],undefined);
    fields[28]='1';api.syncEditors(nativeState(state),row);assert.equal(el.attrs['aria-readonly'],'true');
    owner.nativeControl=false;api.syncEditors(nativeState(state),row);
    for(const key of ['role','data-mxui-dom-number','aria-valuenow','aria-valuetext','aria-readonly','aria-valuemin','aria-valuemax'])assert.equal(el.attrs[key],undefined);
    assert.equal(el.attrs['aria-label'],'Editor');owner.nativeControl=true;
    api.syncEditors(nativeState(state),row);api.syncEditors(nativeState(state),'');assert.equal(el.attrs.role,undefined);
});

test('logical Tab focus reaches native editors without reclaiming external focus',()=>{
    const f=fixture(),first=f.doc.createElement('input'),next=f.doc.createElement('input');
    first.id='first';next.id='next';
    const one={role:'textbox',element:first,isFocused:true},two={role:'textbox',element:next,isFocused:false};
    const state={canvas:f.root,semanticNodes:new Map([[1,one],[2,two]])};
    const row=id=>[String(id),'sans-serif','14','400','normal','white','white','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    const rows=row(1)+'\n'+row(2);f.doc.activeElement=f.root;
    api.syncEditors(nativeState(state),rows);assert.equal(f.doc.activeElement,first);
    one.isFocused=false;two.isFocused=true;api.syncEditors(nativeState(state),rows);assert.equal(f.doc.activeElement,next);
    f.doc.activeElement=f.doc.createElement('button');one.isFocused=true;two.isFocused=false;
    const external=f.doc.activeElement;api.syncEditors(nativeState(state),rows);assert.equal(f.doc.activeElement,external);
    f.doc.activeElement=first;one.isFocused=false;api.syncEditors(nativeState(state),rows);assert.equal(f.doc.activeElement,f.root);
    one.isFocused=true;api.syncEditors(nativeState(state),rows);assert.equal(f.doc.activeElement,first);
    api.syncEditors(nativeState(state),'');assert.equal(f.doc.activeElement,f.root,'Unsupported templates return focus to the drawing input bridge.');
});

test('a rich editor restores selection only when focus moves from the scene',()=> {
    const f=fixture(),editor=f.doc.createElement('div');
    editor.id='rich-editor';
    let restores=0;
    const richView={render:()=>{},restoreSelection:()=>restores++};
    const entry={role:'textbox',element:editor,richView,isFocused:true};
    const state=nativeState({canvas:f.root,semanticNodes:new Map([[7,entry]])});
    const row=['7','sans-serif','14','400','normal','black','black','blue','','gray',
        '0','0','0','0','start','ltr','16px','0','0','0','0','rich','pre','styled'].map(encodeURIComponent).join('\t');

    f.doc.activeElement=editor;
    api.syncEditors(state,row);
    assert.equal(restores,0,'A pointer-focused editor keeps the browser caret.');
    entry.isFocused=false;
    api.syncEditors(state,row);
    assert.equal(f.doc.activeElement,f.root);
    entry.isFocused=true;
    api.syncEditors(state,row);
    assert.equal(f.doc.activeElement,editor);
    assert.equal(restores,1,'Keyboard focus restores the managed selection.');
});

test('a native button focus lease transfers directly to the visible editor',()=>{
    const f=fixture(),button=f.doc.createElement('button'),editor=f.doc.createElement('input');
    button.setAttribute('data-mxui-dom-control','2');f.root.contains=el=>el===button;
    editor.id='editor';f.doc.activeElement=button;
    const state={canvas:f.root,semanticNodes:new Map([[7,{role:'textbox',element:editor,isFocused:true}],
        [2,{role:'button',element:button,nativeControl:true,isFocused:false}]])};
    const row=['7','sans-serif','14','400','normal','white','white','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(nativeState(state),row);assert.equal(f.doc.activeElement,editor);
    const buttonPeer={element:button,nativeControl:true,isFocused:true};button.id='button';
    state.semanticNodes.get(7).isFocused=false;state.semanticNodes.set(2,buttonPeer);
    api.syncEditors(nativeState(state),row);assert.equal(f.doc.activeElement,button,'Editor Tab returns directly to the focused native button.');
});

test('native input clip leaves template prefix and clear button hit regions uncovered',()=>{
    const f=fixture(),editor=f.doc.createElement('input');
    const state={canvas:f.root,semanticNodes:new Map([[7,{role:'textbox',element:editor}]])};
    const row=['7','sans-serif','14','400','normal','white','white','blue','','gray','36','4','32','4','start','auto','normal','28','0','24','0'].map(encodeURIComponent).join('\t');
    api.syncEditors(nativeState(state),row);assert.equal(editor.style.clipPath,'inset(0px 32px 0px 36px)');
    assert.equal(editor.style.padding,'4px 32px 4px 36px','Text geometry keeps its original owner-local padding.');
});
test('a different surface native editor never grants this surface a focus lease',()=>{
    const f=fixture(),external=f.doc.createElement('input'),button=f.doc.createElement('button');
    external.setAttribute('data-mxui-dom-editor','');f.doc.activeElement=external;button.id='titlebar';
    const state={canvas:f.root,semanticNodes:new Map([[2,{role:'button',element:button,nativeControl:true,isFocused:true}]])};
    api.syncEditors(nativeState(state),'');
    assert.equal(f.doc.activeElement,external,'A titlebar frame must not reclaim focus from the main surface editor.');
});

test('promoting multiple editors batches the surface geometry read',()=>{
    const f=fixture();let reads=0;f.root.getBoundingClientRect=()=>{reads++;return {left:0,top:0,width:800,height:600};};
    const state={canvas:f.root,width:800,height:600,visible:true,semanticNodes:new Map()};
    const rows=[];for(let id=1;id<=20;id++) {
        state.semanticNodes.set(id,{role:'textbox',element:f.doc.createElement('input'),bounds:[0,id*20,80,20]});
        rows.push([String(id),'sans-serif','14','400','normal','white','white','blue','','gray','2','0','2','0','start','auto'].map(encodeURIComponent).join('\t'));
    }
    api.syncEditors(nativeState(state),rows.join('\n'));assert.equal(reads,1);
    api.syncEditors(nativeState(state),rows.join('\n'));assert.equal(reads,1,'Unchanged editor styles do not add geometry readback.');
});

test('visible popup editors stay inside their surface stacking and coordinate space',()=>{
    const f=fixture(),editor=f.doc.createElement('input');f.doc.body.appendChild(editor);
    const entry={role:'textbox',element:editor,bounds:[12,45,354,44]};
    const state={canvas:f.root,width:800,height:600,visible:true,semanticNodes:new Map([[7,entry]])};
    const row=['7','sans-serif','14','400','normal','white','white','blue','','gray','12','5','12','5','start','auto'].map(encodeURIComponent).join('\t');
    api.syncEditors(nativeState(state),row);
    assert.equal(editor.parentNode,f.root,'A body-level peer would paint behind the popup z-index.');
    assert.equal(editor.style.position,'absolute');assert.equal(editor.style.left,'12px');assert.equal(editor.style.top,'45px');
    frame(f.root);assert.equal(f.root.children.at(-1),editor,'Retained commits leave the editor above surface ink.');
    const external=f.doc.createElement('button');f.doc.activeElement=external;
    api.syncEditors(nativeState(state),row);assert.equal(f.doc.activeElement,external);
    api.syncEditors(nativeState(state),'');
    assert.equal(editor.parentNode,f.doc.body);assert.equal(editor.style.position,'fixed');
    assert.equal(editor.style.left,'112px');assert.equal(editor.style.top,'245px');
    assert.equal(editor.style.opacity,'0');api.disposeHost(f.root);
});

test('retained commit budget for a normal viewport tree, without per-frame node creation',()=>{
    const f=fixture();
    const paint=()=>{const s=api.begin(f.root,1.75,1.75,1280,720,[]);
        for(let row=0;row<80;row++){api.save(s);api.transform(s,1,0,0,1,0,row*8);
            api.fillRectangle(s,0,0,500,8,'#141414');api.drawText(s,'visible row '+row,4,0,'white','sans-serif',12,400,false);api.restore(s);}
        api.end(s);};
    paint();const baseline=api.getDiagnostics(),start=performance.now();
    for(let i=0;i<30;i++)paint();const elapsed=performance.now()-start;
    assert.equal(api.getDiagnostics().createdNodes,baseline.createdNodes);
    assert.equal(api.getDiagnostics().changedProperties,baseline.changedProperties);
    assert.ok(elapsed<1500,`30 retained commits took ${elapsed.toFixed(2)} ms`);
    console.log(`DOM retained microbenchmark: 30 x 80 rows, ${elapsed.toFixed(2)} ms, no new DOM nodes.`);
    api.disposeHost(f.root);
});
test('3D projection is a CSS matrix3d group around its subtree',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    api.pushProjection(s,new Float64Array([1,0,0.001,0.2,1,0,5,6,1]));
    api.fillRectangle(s,0,0,10,10,'red');
    api.popProjection(s);api.end(s);
    const projected=f.root.children[0];
    assert.equal(projected.style.transform,'matrix3d(1,0,0,0.001,0.2,1,0,0,0,0,1,0,5,6,0,1)');
    assert.ok(projected.children.length>0,'The subtree is drawn inside the projection group.');
    assert.throws(()=>{const t=api.begin(f.root,1,1,800,600,[]);try{api.popProjection(t);}finally{api.abort(t);}},/Unbalanced DOM projection/);
    api.disposeHost(f.root);
});
test('blend layers are isolated CSS mix-blend-mode groups; Porter-Duff modes are rejected',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    api.pushBlendLayer(s,.5,22,false,0,0,0,0,1e9); // Multiply at half opacity
    api.fillRectangle(s,0,0,10,10,'red');
    api.popBlendLayer(s);api.end(s);
    const blended=f.root.children[0];
    assert.equal(blended.style.mixBlendMode,'multiply');
    assert.equal(blended.style.isolation,'isolate');
    assert.equal(blended.style.opacity,'0.5');
    assert.ok(blended.children.length>0,'The subtree is drawn inside the blend group.');
    assert.throws(()=>{const t=api.begin(f.root,1,1,800,600,[]);try{api.pushBlendLayer(t,1,5);}finally{api.abort(t);}},/Unsupported DOM blend layer/);
    api.disposeHost(f.root);
});
test('cached layers reuse the recorded vnode group while the epoch matches',()=>{
    const f=fixture();
    let s=api.begin(f.root,1,1,800,600,[]);
    assert.equal(api.tryDrawCachedLayerWithReason(s,5,1,1),1);
    api.pushCachedLayer(s,5,1,1);api.fillRectangle(s,0,0,10,10,'red');api.popCachedLayer(s);api.end(s);
    const first=f.root.children[0];
    s=api.begin(f.root,1,1,800,600,[]);
    assert.equal(api.tryDrawCachedLayer(s,5,1,1),true);api.end(s);
    assert.equal(f.root.children[0],first,'The retained DOM node is kept (no regeneration).');
    s=api.begin(f.root,1,1,800,600,[]);
    assert.equal(api.tryDrawCachedLayer(s,5,2,1),false,'A newer epoch records again.');api.end(s);
    s=api.begin(f.root,1,1,800,600,[]);
    assert.equal(api.tryDrawCachedLayerWithReason(s,5,2,1),2);
    assert.equal(api.tryDrawCachedLayerWithReason(s,5,1,2),3);api.end(s);
    const other=fixture();s=api.begin(other.root,1,1,800,600,[]);
    assert.equal(api.tryDrawCachedLayerWithReason(s,5,1,1),5);api.end(s);api.disposeHost(other.root);
    api.releaseCachedLayer(5);api.disposeHost(f.root);
});


test('blend sees the backdrop through ordinary transform and clip wrappers',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    api.fillRectangle(s,0,0,110,100,'yellow');
    api.save(s);api.transform(s,1,0,0,1,10,10);api.clip(s,0,0,70,70);
    api.pushBlendLayer(s,1,22);api.fillRectangle(s,0,0,70,70,'cyan');api.popBlendLayer(s);
    api.restore(s);api.end(s);
    const transformed=f.root.children[1];
    assert.equal(transformed.style.mixBlendMode,'multiply','Blend belongs outside the transform stacking context.');
    assert.equal(transformed.children[0].style.mixBlendMode,'normal');
    assert.equal(transformed.children[0].children[0].style.mixBlendMode,'normal');
    api.disposeHost(f.root);
});

test('blend promotion preserves sibling ink and opacity boundaries',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    api.pushOpacity(s);api.fillRectangle(s,0,0,110,100,'yellow');
    api.save(s);api.clip(s,0,0,70,70);api.pushBlendLayer(s,1,22);
    api.fillRectangle(s,0,0,70,70,'cyan');api.popBlendLayer(s);api.restore(s);
    api.popOpacity(s,.5);api.end(s);
    const opacity=f.root.children[0];
    assert.equal(opacity.style.opacity,'0.5');assert.equal(opacity.style.mixBlendMode,undefined);
    assert.equal(opacity.children[0].style.background,'yellow');
    assert.equal(opacity.children[1].style.mixBlendMode,'multiply');
    api.disposeHost(f.root);
});

test('cached blend can replay below a new wrapper without losing its recorded mode',()=>{
    const f=fixture();
    let s=api.begin(f.root,1,1,800,600,[]);
    api.pushCachedLayer(s,777,1,1);api.clip(s,0,0,70,70);api.pushBlendLayer(s,1,22);
    api.fillRectangle(s,0,0,70,70,'cyan');api.popBlendLayer(s);api.popCachedLayer(s);api.end(s);
    assert.equal(f.root.children[0].style.mixBlendMode,'multiply');
    for(let i=0;i<2;i++){
        s=api.begin(f.root,1,1,800,600,[]);api.fillRectangle(s,0,0,110,100,'yellow');
        api.save(s);api.transform(s,1,0,0,1,10,10);assert.equal(api.tryDrawCachedLayer(s,777,1,1),true);
        api.restore(s);api.end(s);
        assert.equal(f.root.children[1].style.mixBlendMode,'multiply');
        assert.equal(f.root.children[1].children[0].style.mixBlendMode,'normal');
    }
    api.releaseCachedLayer(777);api.disposeHost(f.root);
});


test('a blended native button keeps its semantics while wrappers expose its backdrop',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    api.fillRectangle(s,0,0,110,100,'yellow');api.save(s);api.clip(s,0,0,70,70);
    api.pushBlendLayer(s,1,22);api.beginNativeControl(s,33,'Blended button',true,70,70);
    api.fillRectangle(s,0,0,70,70,'cyan');api.endNativeControl(s);api.popBlendLayer(s);api.restore(s);api.end(s);
    const clip=f.root.children[1],button=clip.children[0].children[0];
    assert.equal(clip.style.mixBlendMode,'multiply');assert.equal(button.tagName,'BUTTON');
    assert.equal(button.attrs['aria-label'],'Blended button');assert.equal(button.attrs['aria-hidden'],undefined);
    assert.equal(button.style.pointerEvents,'auto');api.disposeHost(f.root);
});


test('brush mask uses native CSS alpha composition with exact local sizing',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    const image='url("data:image/svg+xml,%3Csvg%20xmlns%3D%22http%3A%2F%2Fwww.w3.org%2F2000%2Fsvg%22%2F%3E")';
    api.save(s);api.clip(s,0,0,80,60);api.pushBrushMask(s,image,22,5,7,80,60);
    api.beginNativeControl(s,11,'Masked button',true,80,60);api.fillRectangle(s,0,0,80,60,'red');api.endNativeControl(s);
    api.popBrushMask(s);api.restore(s);api.end(s);
    const clip=f.root.children[0],masked=clip.children[0],button=masked.children[0];
    assert.equal(clip.style.mixBlendMode,'multiply');assert.equal(masked.style.maskImage,image);
    assert.equal(masked.style.maskMode,'alpha');assert.equal(masked.style.maskRepeat,'no-repeat');
    assert.equal(masked.style.maskPosition,'5px 7px');assert.equal(masked.style.maskSize,'80px 60px');
    assert.equal(button.attrs['aria-hidden'],undefined);assert.equal(button.attrs['aria-label'],'Masked button');
    assert.equal(f.contexts,1,'Only detached font measurement acquires Canvas2D.');api.disposeHost(f.root);
});

test('invalid masks do not create a partial DOM layer',()=>{
    const f=fixture(),s=api.begin(f.root,1,1,800,600,[]);
    assert.throws(()=>api.pushBrushMask(s,'url(https://example.invalid/mask.svg)',0,0,0,10,10),/Invalid DOM brush mask/);
    assert.throws(()=>api.pushBrushMask(s,'url("data:image/svg+xml,a")',5,0,0,10,10),/Invalid DOM brush mask/);
    api.fillRectangle(s,0,0,10,10,'red');api.end(s);assert.equal(f.root.children.length,1);api.disposeHost(f.root);
});

test('discarded DOM recordings cannot resurrect a retired cache; host disposal clears only its own entries',()=>{
    const a=fixture(),b=fixture();let s=api.begin(a.root,1,1,800,600,[]);
    api.pushCachedLayer(s,901,1,1);api.fillRectangle(s,0,0,10,10,'red');api.popCachedLayer(s,false);api.end(s);
    s=api.begin(a.root,1,1,800,600,[]);assert.equal(api.tryDrawCachedLayer(s,901,1,1),false);
    api.pushCachedLayer(s,902,1,1);api.fillRectangle(s,0,0,10,10,'red');api.popCachedLayer(s);api.end(s);
    s=api.begin(b.root,1,1,800,600,[]);assert.equal(api.tryDrawCachedLayer(s,902,1,1),false,'Vnodes cannot cross host resources.');
    api.pushCachedLayer(s,903,1,1);api.fillRectangle(s,0,0,10,10,'blue');api.popCachedLayer(s);api.end(s);
    assert.equal(api.getCachedLayerCount(),2);api.disposeHost(a.root);assert.equal(api.getCachedLayerCount(),1);
    s=api.begin(b.root,1,1,800,600,[]);assert.equal(api.tryDrawCachedLayer(s,903,1,1),true);api.end(s);
    api.disposeHost(b.root);assert.equal(api.getCachedLayerCount(),0);
});

test('SVG color matrix and component transfer filters share the raster filter layer and release on repaint',()=>{
    const f=fixture();
    const countFilters=node=>(node.tagName==='FILTER'?1:0)+node.children.reduce((n,c)=>n+countFilters(c),0);
    const paint=(show,phase)=>{
        const s=api.begin(f.root,1,1,400,200,[]);
        if(show) {
            api.pushSvgColorMatrix(s,`0.5 0 0 0 0 0 0.5 0 0 0 0 0 0.5 0 0 0 0 0 1 ${phase*0.01}`,false,true,2,3,80,40);
            api.fillRectangle(s,2,3,80,40,'red');
            api.popRasterEffect(s);
            api.pushSvgComponentTransfer(s,'linear\t0.5\t0.25\ntable\t0.25 0.75\ngamma\t0.5\t2\t0.25\nidentity',true,false,0,0,0,0);
            api.fillRectangle(s,100,10,60,40,'blue');
            api.popRasterEffect(s);
        } else {
            api.fillRectangle(s,10,10,20,20,'green');
        }
        api.end(s);
    };
    paint(true,0);
    assert.equal(countFilters(f.root),2);
    const [svg1,group1,svg2,group2]=f.root.children;
    assert.equal(svg1.tagName,'SVG');
    assert.equal(svg1.attrs['aria-hidden'],'true');
    const f1=svg1.children[0].children[0];
    assert.equal(f1.tagName,'FILTER');
    assert.equal(f1.attrs.filterUnits,'userSpaceOnUse');
    assert.equal(f1.attrs.x,'2');assert.equal(f1.attrs.y,'3');assert.equal(f1.attrs.width,'80');assert.equal(f1.attrs.height,'40');
    assert.equal(f1.attrs['color-interpolation-filters'],'sRGB');
    assert.equal(f1.children[0].tagName,'FECOLORMATRIX');
    assert.equal(group1.style.filter,`url(#${f1.attrs.id})`);
    const f2=svg2.children[0].children[0];
    assert.equal(f2.attrs['color-interpolation-filters'],'linearRGB');
    assert.equal(f2.attrs.width,'400');assert.equal(f2.attrs.height,'200');
    assert.equal(f2.children[0].tagName,'FECOMPONENTTRANSFER');
    assert.deepEqual(f2.children[0].children.map(n=>n.tagName),['FEFUNCR','FEFUNCG','FEFUNCB','FEFUNCA']);
    assert.equal(f2.children[0].children[0].attrs.type,'linear');
    assert.equal(f2.children[0].children[1].attrs.tableValues,'0.25 0.75');
    assert.equal(f2.children[0].children[2].attrs.exponent,'2');
    assert.equal(f2.children[0].children[3].attrs.type,'identity');
    assert.equal(group2.style.filter,`url(#${f2.attrs.id})`);
    for(let i=1;i<=20;i++)paint(true,i);
    assert.equal(countFilters(f.root),2,'Repeated repaints must reuse filter nodes rather than accumulate them.');
    assert.equal(f.root.children[0],svg1);
    paint(false,0);
    assert.equal(countFilters(f.root),0,'Removing filtered layers must release their SVG filter nodes.');
    api.disposeHost(f.root);
    assert.equal(f.root.children.length,0);
});
