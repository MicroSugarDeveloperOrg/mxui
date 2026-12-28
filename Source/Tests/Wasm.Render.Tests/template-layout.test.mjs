import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const directory='../../Bridges/Mxui.Wasm.Render.Dom/wwwroot/';
const moduleUrl=source=>`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`;
const source=await readFile(new URL(directory+'template-layout.js',import.meta.url),'utf8');
const layoutUrl=moduleUrl(source),layout=await import(layoutUrl);
const drawingUrl=moduleUrl(await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/drawing.js',import.meta.url),'utf8'));
const richUrl=moduleUrl(await readFile(new URL(directory+'rich-editor.js',import.meta.url),'utf8'));
const richBlockUrl=moduleUrl(await readFile(new URL(directory+'rich-text-block.js',import.meta.url),'utf8'));
const dom=await import(moduleUrl((await readFile(new URL(directory+'dom.js',import.meta.url),'utf8'))
    .replaceAll('./template-layout.js',layoutUrl).replace('./rich-editor.js',richUrl).replace('./rich-text-block.js',richBlockUrl).replace('../Mxui.Wasm.Render/drawing.js',drawingUrl)));

function fixture() {
    class Element {
        constructor(tag,doc){this.tagName=tag.toUpperCase();this.ownerDocument=doc;this.style={};this.attrs={};this.children=[];this.parentNode=null;this.text='';}
        setAttribute(key,value){this.attrs[key]=value;}
        getAttribute(key){return this.attrs[key]??null;}
        removeAttribute(key){delete this.attrs[key];}
        get nextSibling(){const siblings=this.parentNode?.children;return siblings?.[siblings.indexOf(this)+1]??null;}
        appendChild(element){this.insertBefore(element,null);}
        insertBefore(element,next){element.remove();const at=next?this.children.indexOf(next):this.children.length;assert.ok(at>=0);
            this.children.splice(at,0,element);element.parentNode=this;}
        remove(){if(this.parentNode){const siblings=this.parentNode.children;siblings.splice(siblings.indexOf(this),1);this.parentNode=null;}}
        set textContent(value){this.text=value;for(const child of this.children)child.parentNode=null;this.children=[];}
        get textContent(){return this.text+this.children.map(child=>child.textContent).join('');}
        getBoundingClientRect(){return this.measure?.()??this.ownerDocument.measure?.(this)??{width:200,height:80};}
        getContext(kind){assert.equal(this.tagName,'CANVAS');assert.equal(kind,'2d');return{canvas:this};}
    }
    const doc={createElement:tag=>new Element(tag,doc),createElementNS:(_,tag)=>new Element(tag,doc),dispatchEvent(){}};
    doc.body=new Element('body',doc);const root=doc.createElement('div');doc.body.appendChild(root);
    return{doc,root};
}
const plan=(text='safe <script>')=>JSON.stringify({nodes:[
    {parent:-1,kind:'border',style:{padding:'12px',borderRadius:'8px',border:'1px solid #444'}},
    {parent:0,kind:'grid',style:{gridTemplateColumns:'minmax(0,1fr) auto',gap:'8px'}},
    {parent:1,kind:'text',style:{fontSize:'14px',color:'#eee'},text},
    {parent:1,kind:'text',text:'status'}]});

test('passive template uses real CSS layout nodes and textContent',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan());
    assert.equal(handle.elements[0].style.display,'grid');assert.equal(handle.elements[1].style.display,'grid');
    assert.equal(handle.elements[1].style.gridTemplateColumns,'minmax(0,1fr) auto');
    assert.equal(handle.elements[2].textContent,'safe <script>');assert.equal(handle.elements[2].children.length,0);
    for(const element of handle.elements){assert.equal(element.tagName,'SPAN');assert.equal(element.style.position,'relative');assert.equal(element.style.pointerEvents,'none');assert.equal(element.style.userSelect,'none');}
    assert.equal(handle.root.parentNode.parentNode,f.doc.body);
    layout.disposeTemplateLayout(handle);assert.deepEqual(f.doc.body.children,[f.root]);
});

test('measurement reads an isolated mirror without moving or styling the presented shell',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan()),next=f.doc.createElement('span');
    f.root.appendChild(handle.root);f.root.appendChild(next);Object.assign(handle.root.style,{position:'absolute',width:'300px',height:'100px'});
    let calls=0;
    f.doc.measure=probe=>{calls++;assert.notEqual(probe,handle.root);assert.equal(probe.parentNode,handle.host.container);
        assert.equal(handle.root.parentNode,f.root);assert.equal(handle.host.container.style.contain,'strict');
        assert.equal(probe.style.height,'auto');assert.equal(probe.style.width,'220px');assert.equal(probe.style.maxHeight,'70px');
        return{width:220,height:80};};
    assert.deepEqual(layout.measureTemplateLayout(handle,220,70),{width:220,height:70});assert.equal(calls,1);
    assert.deepEqual(f.root.children,[handle.root,next]);assert.equal(handle.root.style.position,'absolute');
    assert.equal(handle.root.style.width,'300px');assert.equal(handle.root.style.height,'100px');
    const mirror=handle.measurement.root;
    f.doc.measure=probe=>{assert.equal(probe,mirror);assert.equal(probe.style.width,'max-content');assert.equal(probe.style.maxHeight,'none');return{width:321.5,height:80.25};};
    assert.deepEqual(layout.measureTemplateLayout(handle,-1,-1),{width:321.5,height:80.25});
    layout.disposeTemplateLayout(handle);assert.equal(mirror.parentNode,null);
});

test('measurement failures preserve node identity, parent order and original style',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan());f.root.appendChild(handle.root);
    handle.root.style.height='45px';f.doc.measure=()=>({width:Infinity,height:20});
    assert.throws(()=>layout.measureTemplateLayout(handle,100,-1),/non-finite/);
    assert.equal(handle.root.parentNode,f.root);assert.equal(handle.root.style.height,'45px');
    assert.throws(()=>layout.measureTemplateLayout(handle,NaN,100),/constraint/);
    assert.throws(()=>layout.measureTemplateLayout(handle,-2,100),/constraint/);
    layout.disposeTemplateLayout(handle);
});

test('retained measurement mirrors receive item text, style and tree changes',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan('before'));
    layout.measureTemplateLayout(handle,200,-1);const mirror=handle.measurement,old=mirror.elements[2];
    const next=JSON.parse(plan('after'));next.nodes[2].style.fontSize='23px';delete next.nodes[2].style.color;
    layout.updateTemplateLayout(handle,JSON.stringify(next));
    assert.equal(mirror.elements[2],old);assert.equal(old.textContent,'after');assert.equal(old.style.fontSize,'23px');assert.equal(old.style.color,'');
    layout.updateTemplateLayout(handle,JSON.stringify({nodes:[{parent:-1,kind:'text',text:'new tree'}]}));
    assert.equal(mirror.root.textContent,'new tree');assert.equal(handle.root.textContent,'new tree');assert.equal(old.parentNode.parentNode.parentNode,null);
    layout.disposeTemplateLayouts(f.root);assert.equal(mirror.root.parentNode,null);assert.deepEqual(f.doc.body.children,[f.root]);
});

test('typed slot updates retain the DOM tree and clear obsolete CSS declarations',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan());const elements=[...handle.elements];
    const next=JSON.parse(plan('changed 中文'));delete next.nodes[2].style.color;
    next.nodes[2].style['-webkit-line-clamp']='2';next.nodes[2].style.display='-webkit-box';next.nodes[2].style.webkitBoxOrient='vertical';
    layout.updateTemplateLayout(handle,JSON.stringify(next));assert.deepEqual(handle.elements,elements);
    assert.equal(elements[2].textContent,'changed 中文');assert.equal(elements[2].style.color,'');assert.equal(elements[2].style.webkitLineClamp,'2');
    layout.disposeTemplateLayout(handle);
});

test('Auto text keeps native paragraph direction resolution across item updates',()=>{
    const f=fixture(),packet=JSON.parse(plan('English prototype'));
    packet.nodes[2].style.unicodeBidi='plaintext';packet.nodes[2].style.textAlign='start';
    const handle=layout.createTemplateLayout(f.root,JSON.stringify(packet)),text=handle.elements[2];
    assert.equal(text.getAttribute('dir'),'auto');assert.equal(text.style.direction,undefined);
    for(const value of ['שלום עולם','مرحبا بالعالم','123 — שלום\nEnglish paragraph']) {
        packet.nodes[2].text=value;layout.updateTemplateLayout(handle,JSON.stringify(packet));
        assert.equal(handle.elements[2],text);assert.equal(text.textContent,value);
        assert.equal(text.getAttribute('dir'),'auto');assert.equal(text.style.unicodeBidi,'plaintext');
        assert.equal(text.style.direction,undefined);
    }
    delete packet.nodes[2].style.unicodeBidi;packet.nodes[2].style.direction='ltr';
    layout.updateTemplateLayout(handle,JSON.stringify(packet));assert.equal(text.getAttribute('dir'),null);
    assert.equal(text.style.direction,'ltr');layout.disposeTemplateLayout(handle);
});

test('malformed or unsupported plans fail before changing an existing tree',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan());const elements=[...handle.elements];
    const invalid=[{nodes:[]},{nodes:[{parent:-1,kind:'input'}]},
        {nodes:[{parent:-1,kind:'text',text:'x'},{parent:0,kind:'text',text:'child'}]},
        {nodes:[{parent:-1,kind:'grid'},{parent:1,kind:'text'}]},
        {nodes:[{parent:-1,kind:'text',style:{position:'absolute'}}]},
        {nodes:[{parent:-1,kind:'text',style:{background:'url(https://example.com/pixel)'}}]}];
    for(const next of invalid)assert.throws(()=>layout.updateTemplateLayout(handle,JSON.stringify(next)));
    assert.deepEqual(handle.elements,elements);assert.equal(elements[2].textContent,'safe <script>');
    layout.disposeTemplateLayout(handle);
});

test('frame reconciliation borrows the same shell and keeps its CSS subtree and text semantics',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan());const shell=handle.root,inner=handle.elements[0];
    const paint=()=>{const session=dom.begin(f.root,1.75,1.75,800,600,[]);
        dom.presentTemplateLayout(session,handle,220,80);dom.end(session);};
    paint();paint();assert.equal(f.root.children[0],shell);assert.equal(shell.children[0],inner);
    assert.equal(shell.style.width,'220px');assert.equal(shell.style.height,'80px');
    assert.equal(shell.getAttribute('aria-hidden'),null);assert.equal(inner.textContent,'safe <script>status');
    const invalidSession=dom.begin(f.root,1,1,800,600,[]);
    assert.throws(()=>dom.presentTemplateLayout(invalidSession,handle,NaN,80),/bounds/);dom.abort(invalidSession);
    dom.disposeHost(f.root);assert.equal(handle.disposed,true);
});

test('recycled table rows keep layout shells moved out of an old cell branch',()=>{
    const f=fixture(),a=layout.createTemplateLayout(f.root,plan('row A')),b=layout.createTemplateLayout(f.root,plan('row B'));
    const paint=(rows,offset=0)=>{
        const s=dom.begin(f.root,1,1,800,600,[]);
        dom.beginNativeControl(s,1,'Table',true,640,300,'treegrid');
        for(const [index,handle]of rows.entries()){
            dom.beginNativeControl(s,index+2+offset,'Row',true,640,36,'row');
            dom.beginNativeControl(s,index+4+offset,'Cell',true,180,36,'gridcell');
            dom.presentTemplateLayout(s,handle,180,36);
            dom.endNativeControl(s);dom.endNativeControl(s);
        }
        dom.endNativeControl(s);dom.end(s);
    };
    paint([a,b]);paint([b,a]);
    assert.equal(f.root.children[0].children[0].children[0].children[0],b.root);
    assert.equal(f.root.children[0].children[1].children[0].children[0],a.root);
    assert.equal(b.root.textContent,'row Bstatus');assert.equal(a.root.textContent,'row Astatus');
    paint([b,a],10);
    assert.equal(f.root.children[0].children[0].children[0].children[0],b.root);
    assert.equal(f.root.children[0].children[1].children[0].children[0],a.root);
    const cleared=dom.begin(f.root,1,1,800,600,[]);dom.end(cleared);
    assert.equal(b.root.parentNode,null);assert.equal(a.root.parentNode,null);
    paint([a,b]);dom.disposeHost(f.root);assert.equal(a.disposed,true);assert.equal(b.disposed,true);
});

test('surface ownership and host teardown dispose pending layout resources',()=>{
    const f=fixture(),other=fixture(),handle=layout.createTemplateLayout(f.root,plan());
    assert.throws(()=>layout.templateLayoutNode(handle,other.root),/another render surface/);
    dom.disposeHost(f.root);assert.equal(handle.disposed,true);assert.deepEqual(f.doc.body.children,[f.root]);
    assert.throws(()=>layout.measureTemplateLayout(handle,100,100),/disposed/);layout.disposeTemplateLayout(handle);
});

test('paint updates preserve live and measurement nodes without geometry or text writes',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan());
    layout.measureTemplateLayout(handle,220,80);
    const root=handle.root,live=[...handle.elements],mirror=[...handle.measurement.elements];
    let reads=0;f.doc.measure=()=>{reads++;return{width:220,height:80};};
    const originalText=handle.elements[2].textContent;
    layout.updateTemplateLayoutPaint(handle,JSON.stringify([[0,{backgroundColor:'#111',borderRadius:'12px'}],[2,{color:'#ddd',opacity:'0.5'}]]));
    assert.equal(reads,0);assert.equal(handle.root,root);
    assert.deepEqual(handle.elements,live);assert.deepEqual(handle.measurement.elements,mirror);
    for(const elements of [live,mirror]){
        assert.equal(elements[0].style.backgroundColor,'#111');assert.equal(elements[0].style.borderRadius,'12px');
        assert.equal(elements[2].style.color,'#ddd');assert.equal(elements[2].style.opacity,'0.5');
        assert.equal(elements[2].textContent,originalText);assert.equal(elements[2].style.fontSize,'14px');
    }
    assert.equal(handle.nodes[2].style.color,'#ddd');assert.equal(handle.measurement.nodes[2].style.color,'#ddd');
    layout.updateTemplateLayoutPaint(handle,JSON.stringify([[2,{color:null,opacity:null}]]));
    assert.equal('color' in handle.nodes[2].style,false);assert.equal(live[2].style.color,'');assert.equal(mirror[2].style.color,'');
    layout.updateTemplateLayout(handle,plan());
    assert.equal(live[2].style.color,'#eee');assert.equal(mirror[2].style.color,'#eee');
    layout.disposeTemplateLayout(handle);
});

test('invalid paint packets fail atomically before changing live or mirror CSS',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan());layout.measureTemplateLayout(handle,220,80);
    for(const invalid of [
        [[2,{color:'#f00'}],[3,{width:'20px'}]],
        [[2,{color:'#f00'}],[2,{color:'#0f0'}]],
        [[2,{text:'changed'}]],[[99,{color:'#f00'}]],[[2,{color:'url(https://example.test/x)'}]],
        '[[2,{"opacity":1e999}]]',[[2,[]]],{}
    ]){
        assert.throws(()=>layout.updateTemplateLayoutPaint(handle,typeof invalid === 'string' ? invalid : JSON.stringify(invalid)));
        assert.equal(handle.elements[2].style.color,'#eee');assert.equal(handle.measurement.elements[2].style.color,'#eee');
        assert.equal(handle.nodes[2].style.color,'#eee');assert.equal(handle.elements[2].textContent,'safe <script>');
    }
    layout.disposeTemplateLayout(handle);
    assert.throws(()=>layout.updateTemplateLayoutPaint(handle,'[]'),/disposed/);
});

test('repeated paint values perform no native style writes',()=>{
    const f=fixture(),handle=layout.createTemplateLayout(f.root,plan());layout.measureTemplateLayout(handle,220,80);
    let writes=0;
    for(const element of [handle.elements[2],handle.measurement.elements[2]])
        element.style=new Proxy(element.style,{set(target,key,value){writes++;target[key]=value;return true;}});
    layout.updateTemplateLayoutPaint(handle,JSON.stringify([[2,{color:'#eee'}]]));assert.equal(writes,0);
    layout.updateTemplateLayoutPaint(handle,JSON.stringify([[2,{'color':'#123'}]]));assert.equal(writes,2);
    layout.updateTemplateLayoutPaint(handle,JSON.stringify([[2,{color:'#123'}]]));assert.equal(writes,2);
    layout.disposeTemplateLayout(handle);
});
