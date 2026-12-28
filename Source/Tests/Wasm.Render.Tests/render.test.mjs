// Deterministic DOM/RAF doubles: validates JS lifecycle logic, not browser rendering or .NET marshalling.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/render.js', import.meta.url), 'utf8');
const api = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);

test('visible trees own logical flat rows once, synchronize hierarchy and retire stale row activation',async()=>{
    const f=fixture(null,api.createDom);f.connect();const calls=[];
    api.attachSemantics(f.state,()=>calls.push(api.getLastSemanticId(f.state)));
    const wire=(id,parent,role,owner=0,index=0,expanded='',selected='false',focused='0')=>{
        const fields=new Array(41).fill('');fields.splice(0,9,String(id),String(parent),role,'Node '+id,'1','0','0','200','32');
        fields[19]=selected;fields[20]=focused;fields[30]=expanded;fields[31]=String(owner);fields[32]=String(index);
        if(role==='treeitem'){fields[36]=id===4?'2':'1';fields[37]='1';fields[38]='1';}
        return fields.join('\t');
    };
    const rows=[wire(1,0,'tree'),wire(2,1,'region'),wire(3,2,'treeitem',1,0,'true'),wire(4,3,'treeitem',1,1,'','true','1')].join('\n');
    const tree=Object.assign(new Element(),{tagName:'DIV',textContent:'Theme tree'});
    const root=Object.assign(new Element(),{tagName:'DIV',textContent:'Theme parent'});
    const leaf=Object.assign(new Element(),{tagName:'DIV',textContent:'Theme child'});
    api.setNativeControlPeers(f.state.canvas,new Map([[1,tree],[3,root],[4,leaf]]));api.syncSemantics(f.state,rows);
    assert.equal(tree.getAttribute('aria-owns'),root.id);assert.equal(root.getAttribute('aria-owns'),leaf.id);
    assert.equal(f.state.semanticNodes.get(2).element.getAttribute('aria-owns')??null,null);
    assert.equal(root.getAttribute('aria-expanded'),'true');assert.equal(leaf.getAttribute('aria-expanded')??null,null);
    assert.equal(leaf.getAttribute('aria-level'),'2');assert.equal(leaf.getAttribute('aria-selected'),'true');
    assert.equal(tree.getAttribute('aria-activedescendant'),leaf.id);assert.equal(leaf.textContent,'Theme child');
    api.syncSemantics(f.state,[wire(1,0,'tree'),wire(2,1,'region'),wire(3,2,'treeitem',1,0,'true'),
        wire(4,999,'treeitem',1,1,'','true','1')].join('\n'));
    assert.equal(tree.getAttribute('aria-owns'),`${root.id} ${leaf.id}`);
    assert.equal(root.getAttribute('aria-owns')??null,null);
    assert.equal(tree.getAttribute('aria-activedescendant'),leaf.id,'A clipped logical ancestor must not lose tree keyboard focus.');
    leaf.dispatchEvent(Object.assign(new Event('click'),{detail:1}));assert.deepEqual(calls,[]);
    leaf.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[4]);
    api.syncSemantics(f.state,wire(1,0,'tree'));leaf.dispatchEvent(Object.assign(new Event('click'),{detail:0}));
    assert.deepEqual(calls,[4]);assert.equal(tree.getAttribute('aria-activedescendant')??null,null);api.dispose(f.state);
});

test('two-axis native color group exposes scalar description without an editor or a fictitious range',()=>{
    const f=fixture(null,api.createDom);f.connect();const actions=[];
    api.attachSemantics(f.state,()=>actions.push('invoke'),()=>actions.push('text'),()=>{},()=>actions.push('focus'));
    const group=Object.assign(new Element(),{tagName:'DIV',textContent:'Color ink'});
    group.setAttribute('data-mxui-dom-control-kind','color-spectrum');
    api.setNativeControlPeers(f.state.canvas,new Map([[7,group]]));
    const wire=(description,enabled='1')=>{const fields=new Array(46).fill('');
        fields.splice(0,9,'7','0','group','Color spectrum',enabled,'0','0','280','160');
        fields[43]='1';fields[44]=encodeURIComponent(description);fields[45]='1';return fields.join('\t');};
    api.syncSemantics(f.state,wire('#FF0000; Saturation 1; Value 1'));
    assert.equal(group.getAttribute('role'),'group');assert.equal(group.getAttribute('aria-label'),'Color spectrum');
    assert.equal(group.getAttribute('aria-description'),'#FF0000; Saturation 1; Value 1');
    api.syncSemantics(f.state,wire('#FF0000; Saturation 1; Value 1')+'\t@help=Pick%20a%20colour');
    assert.equal(group.getAttribute('aria-description'),'Pick a colour');
    assert.equal(group.getAttribute('aria-valuenow')??null,null);assert.equal(group.getAttribute('aria-readonly')??null,null);
    assert.equal(group.hasAttribute('data-mxui-semantic-text'),false);assert.equal(group.textContent,'Color ink');
    const key=Object.assign(new Event('keydown',{cancelable:true}),{key:'ArrowUp'});group.dispatchEvent(key);
    assert.equal(key.defaultPrevented,false,'Shared scene navigation owns both axes.');
    group.dispatchEvent(new Event('focus'));assert.deepEqual(actions,['focus']);
    api.syncSemantics(f.state,wire('#00FF00; Saturation 1; Value 1','0'));
    assert.equal(f.state.semanticNodes.get(7).element,group);assert.equal(group.getAttribute('aria-description'),'#00FF00; Saturation 1; Value 1');
    assert.equal(group.getAttribute('aria-disabled'),'true');
    api.syncSemantics(f.state,'');group.dispatchEvent(new Event('focus'));assert.deepEqual(actions,['focus']);api.dispose(f.state);
});

test('native switches reuse toggle protocol without pressed state, duplicate pointer activation or stale actions',()=>{
    const f=fixture(null,api.createDom);f.connect();const calls=[];
    api.attachSemantics(f.state,()=>calls.push(api.getLastSemanticId(f.state)));
    const peer=Object.assign(new Element(),{tagName:'BUTTON',textContent:'Theme label'});
    peer.setAttribute('data-mxui-dom-control-kind','switch');peer.setAttribute('role','switch');
    peer.setAttribute('aria-busy','true');
    const row=(checked,enabled='1')=>{
        const fields=new Array(41).fill('');fields.splice(0,9,'1','0','togglebutton','Notifications',enabled,'0','0','100','22');
        fields[14]=checked;return fields.join('\t');
    };
    api.setNativeControlPeers(f.state.canvas,new Map([[1,peer]]));api.syncSemantics(f.state,row('true'));
    assert.equal(peer.getAttribute('role'),'switch');assert.equal(peer.getAttribute('aria-checked'),'true');
    assert.equal(peer.getAttribute('aria-pressed')??null,null);assert.equal(peer.getAttribute('aria-busy'),'true');
    assert.equal(peer.textContent,'Theme label');
    peer.dispatchEvent(Object.assign(new Event('click'),{detail:1}));assert.deepEqual(calls,[]);
    peer.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[1]);
    api.syncSemantics(f.state,row('mixed','0'));assert.equal(peer.getAttribute('aria-checked'),'false');assert.equal(peer.disabled,true);
    peer.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[1]);
    api.syncSemantics(f.state,row('false'));assert.equal(peer.disabled,false);assert.equal(peer.getAttribute('aria-checked'),'false');
    api.syncSemantics(f.state,'');peer.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[1]);api.dispose(f.state);
});

test('native Expander headers keep expansion and independent body actions out of the button ownership',()=>{
    const f=fixture(null,api.createDom);f.connect();const calls=[];api.attachSemantics(f.state,()=>calls.push(api.getLastSemanticId(f.state)));
    const header=Object.assign(new Element(),{tagName:'BUTTON',textContent:'Theme header'});
    header.setAttribute('data-mxui-dom-control-kind','expander');
    const row=(expanded,enabled='1')=>{const fields=new Array(41).fill('');fields.splice(0,9,'1','0','expander','Details',enabled,'0','0','900','200');fields[30]=expanded;return fields.join('\t');};
    const action=['2','1','button','Body','1','0','50','120','32'].join('\t');
    api.setNativeControlPeers(f.state.canvas,new Map([[1,header]]));api.syncSemantics(f.state,row('true')+'\n'+action);
    assert.equal(header.getAttribute('aria-expanded'),'true');assert.equal(header.getAttribute('aria-owns')??null,null);
    assert.equal(header.getAttribute('role')??null,null);assert.equal(header.textContent,'Theme header');
    header.dispatchEvent(Object.assign(new Event('click'),{detail:1}));assert.deepEqual(calls,[]);
    header.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[1]);
    api.syncSemantics(f.state,row('false','0'));assert.equal(header.disabled,true);assert.equal(header.getAttribute('aria-expanded'),'false');
    header.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[1]);
    api.syncSemantics(f.state,'');header.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[1]);api.dispose(f.state);
});

test('semantic focus from another textbox restores the rich selection',()=> {
    const f=fixture(null,api.createDom);f.connect();
    api.attachSemantics(f.state,()=>{});
    const row=(id,focused)=>{
        const fields=new Array(41).fill('');
        fields.splice(0,9,String(id),'0','textbox','Editor','1','0','0','240','120');
        fields[20]=focused?'1':'0';fields[22]='1';
        return fields.join('\t');
    };
    let restored=0;
    const richView=()=>({sync(){},restoreSelection(){ restored++; },dispose(){}});
    api.setNativeControlPeers(f.state.canvas,new Map(),0,new Map([[7,richView]]));
    api.syncSemantics(f.state,row(6,true)+'\n'+row(7,false));
    const first=f.state.semanticNodes.get(6).element,rich=f.state.semanticNodes.get(7).element;
    rich.focus=()=>{document.activeElement=rich;};
    document.activeElement=first;

    api.syncSemantics(f.state,row(6,false)+'\n'+row(7,true));
    assert.equal(document.activeElement,rich);
    assert.equal(restored,1);
    api.dispose(f.state);
});

test('visible rich peer sends range edits and retires its listeners when the slot becomes plain',()=>{
    const f=fixture(null,api.createDom);f.connect();
    const actions=[],snapshot=[];
    const formats = new Map();
    const clipboard = {
        get types() { return [...formats.keys()]; },
        getData: format => formats.get(format),
        setData: (format, value) => formats.set(format, value),
        clearData: format => formats.delete(format)
    };
    api.attachSemantics(f.state,()=>{},undefined,undefined,undefined,()=>{
        const pattern = api.getLastSemanticPattern(f.state);
        actions.push([api.getLastSemanticId(f.state),pattern,api.getLastSemanticText(f.state),
            api.getLastSemanticSelectionStart(f.state),api.getLastSemanticSelectionEnd(f.state)]);
        if (pattern === "rich-portable-copy")
            assert.equal(api.writeRichEditorClipboard(f.state, "文字", "<b>文字</b>"), true);
        if (pattern === "rich-portable-paste") {
            assert.equal(api.readRichEditorClipboard(f.state, "text/html"), "<b>文字</b>");
            assert.equal(api.readRichEditorClipboard(f.state, "text/plain"), "文字");
            assert.equal(api.readRichEditorClipboard(f.state, "text/rtf"), "");
        }
    });
    const fields=new Array(41).fill('');
    fields.splice(0,14,'7','0','textbox','Rich editor','1','0','0','240','120','draft','0','1','4','1');
    fields[22]='1';
    let command,retired=false;
    const bind=(entry,submit)=>{
        command=submit;
        return {sync:(...args)=>snapshot.push(args),dispose:()=>{retired=true;}};
    };
    api.setNativeControlPeers(f.state.canvas,new Map(),0,new Map([[7,bind]]));
    api.syncSemantics(f.state,fields.join('\t'));
    const rich=f.state.semanticNodes.get(7);
    assert.equal(rich.element.tagName,'DIV');
    assert.deepEqual(snapshot,[['draft',4,1]]);
    command('replace','文字',1,4);
    assert.deepEqual(actions,[],'Unattached rich peers cannot issue a document edit.');
    rich.nativeEditor=true;
    command('replace','文字',1,4);
    assert.deepEqual(actions,[[7,'rich-replace','文字',1,4]]);
    command('portable-copy','',0,0,clipboard);
    assert.deepEqual(clipboard.types, ['text/plain', 'text/html']);
    command('portable-paste','',0,0,clipboard);
    assert.equal(api.readRichEditorClipboard(f.state, 'text/plain'), '');
    assert.equal(api.writeRichEditorClipboard(f.state, 'outside the event', ''), false);
    api.setNativeControlPeers(f.state.canvas,new Map());
    api.syncSemantics(f.state,fields.join('\t'));
    assert(retired);assert.equal(f.state.semanticNodes.get(7).element.tagName,'TEXTAREA');
    command('portable-paste','',0,0,clipboard);assert.equal(actions.length,3);
    api.dispose(f.state);
});

test('native viewport offsets use guarded scroll semantics without moving focus', () => {
    const f=fixture();f.connect();const calls=[];
    api.attachSemantics(f.state,()=>{},undefined,undefined,undefined,()=>calls.push([
        api.getLastSemanticId(f.state),api.getLastSemanticPattern(f.state),api.getLastSemanticPatternValue(f.state)]));
    const row=enabled=>['9','0','region','Scroll',enabled?'1':'0','0','0','300','200'].join('\t');
    api.syncSemantics(f.state,row(true));const focus=document.activeElement;
    assert.equal(api.submitNativeScroll(f.state,9,75),true);
    assert.deepEqual(calls,[[9,'scroll-percent-y',75]]);assert.equal(document.activeElement,focus);
    for(const value of [-1,101,NaN,Infinity])assert.equal(api.submitNativeScroll(f.state,9,value),false);
    api.syncSemantics(f.state,row(false));assert.equal(api.submitNativeScroll(f.state,9,50),false);
    api.syncSemantics(f.state,'');assert.equal(api.submitNativeScroll(f.state,9,50),false);
    api.dispose(f.state);assert.equal(api.submitNativeScroll(f.state,9,50),false);assert.equal(calls.length,1);
});

test('paged offscreen semantic queries never scroll and release query actions with their owner', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {});
    const row = (id, parent, role, virtual, query) => {
        const fields = new Array(41).fill('');
        fields.splice(0, 9, String(id), String(parent), role, 'Item', '1', '0', '0', '0', '0');
        fields[31] = String(parent); fields[32] = '9999'; fields[33] = '10000'; fields[39] = virtual ? '1' : '0'; fields[40] = query ? '1' : '0';
        return fields.join('\t');
    };
    const owner = row(1, 0, 'listbox', false, true), child = row(2, 1, 'option', true, false);
    const calls = [];
    api.attachSemanticQueries(f.state, (parent, start, count) => { calls.push([parent, start, count]); api.syncSemantics(f.state, owner + '\n' + child); return '10000'; });
    api.syncSemantics(f.state, owner);
    assert.equal(f.state.semanticNodes.size, 1);
    assert.equal(api.querySemanticChildren(f.state, 1, 9999, 1), 10000);
    assert.deepEqual(calls, [[1, 9999, 1]]);
    assert.equal(f.state.semanticNodes.get(2).element.style.width, '1px');
    const action = f.state.semanticNodes.get(1).queryButton;
    action.dispatchEvent(new Event('click')); assert.deepEqual(calls[1], [1, 0, 100]);
    assert.equal(api.querySemanticChildren(f.state, 1, 0, 257), 0);
    api.syncSemantics(f.state, ''); assert.equal(action.isConnected, false);
    api.dispose(f.state); assert.equal(api.querySemanticChildren(f.state, 1, 0), 0);
});

test('queried list items retain source order among visible rows and independent template peers', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {});
    const row = (id, parent, role, index) => {
        const fields = new Array(41).fill('');
        fields.splice(0, 9, String(id), String(parent), role, 'Item', '1', '0', '0', '10', '10');
        fields[32] = String(index); return fields.join('\t');
    };
    api.syncSemantics(f.state, [row(1,0,'listbox',-1), row(2,1,'button',-1), row(3,1,'option',500), row(4,1,'option',0)].join('\n'));
    const id = key => f.state.semanticNodes.get(key).element.id;
    assert.equal(f.state.semanticNodes.get(1).element.getAttribute('aria-owns'), [id(2),id(4),id(3)].join(' '));
    api.dispose(f.state);
});

test('password semantic peer stays masked and reports the post-edit caret for ambiguous deletion', () => {
    const f = fixture(); f.connect(); let value, caret;
    api.attachSemantics(f.state, () => {}, () => { value = api.getLastSemanticText(f.state); caret = api.getLastSemanticSelectionEnd(f.state); });
    const row = ['7','0','textbox','Password','1','2','3','80','30', encodeURIComponent('••••'),'0','2','2','2','','','','','','','1','','0','1'].join('\t');
    api.syncSemantics(f.state, row);
    const input = f.state.semanticNodes.get(7).element;
    assert.equal(input.type, 'password'); assert.equal(input.value, '••••');
    input.value = '•••'; input.selectionEnd = 1; input.dispatchEvent(new Event('input'));
    assert.equal(value, '•••'); assert.equal(caret, 1);
    api.dispose(f.state);
});

test('visible password edits retire unmasked input and block clipboard and history', () => {
    const f = fixture(); f.connect(); let value, caret;
    api.attachSemantics(f.state, () => {}, () => { value = api.getLastSemanticText(f.state); }, () => { caret = api.getLastSemanticSelectionEnd(f.state); });
    const row = ['7','0','textbox','Password','1','2','3','80','30',encodeURIComponent('••••'),'0','2','2','2','','','','','','','1','','0','1'].join('\t');
    api.syncSemantics(f.state, row);
    const entry = f.state.semanticNodes.get(7), input = entry.element;
    api.setNativeEditorPresentation(f.state, entry, true);
    document.activeElement = input;
    input.setSelectionRange(1,1,'forward');
    api.syncSemantics(f.state,row);
    assert.equal(input.selectionEnd,1,'A repeated row must preserve movement before the browser selection event');
    input.dispatchEvent(new Event('selectionchange'));
    assert.equal(caret,1);
    input.value = '••x••'; input.dispatchEvent(new Event('input'));
    assert.equal(value, '••x••');
    assert.equal(input.value, '••••');
    assert.equal(api.getLastSemanticText(f.state), '');
    for (const type of ['copy','cut','beforeinput']) {
        const event = Object.assign(new Event(type,{cancelable:true}),{inputType:'historyUndo'});
        input.dispatchEvent(event); assert(event.defaultPrevented);
    }
    api.dispose(f.state);
});

test('password IME switches proxy type without retaining prior plaintext or stale listeners', () => {
    const f = fixture(); f.connect(); let committed = '';
    const handle = api.attachTextInput(f.state.canvas, () => { committed = api.getLastTextData(); }, () => {});
    const old = document.body.children.at(-1); old.value = 'temporary';
    api.setTextPassword(f.state.canvas, true);
    const secure = document.body.children.at(-1);
    assert.equal(secure.type, 'password'); assert.equal(old.value, ''); assert.equal(old.isConnected, false);
    old.dispatchEvent(Object.assign(new Event('input'), { data: 'stale' })); assert.equal(committed, '');
    secure.dispatchEvent(Object.assign(new Event('input'), { data: 'new', inputType: 'insertText' })); assert.equal(committed, 'new');
    api.setTextPassword(f.state.canvas, false); const regular = document.body.children.at(-1); assert.equal(regular.tagName, 'TEXTAREA');
    api.detachTextInput(handle); assert.equal(regular.isConnected, false); api.dispose(f.state);
});

test('multiline semantic peers preserve paragraphs and rebuild only when editor mode changes', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {}, () => {});
    const row = (text, acceptsReturn) => ['7','0','textbox','Notes','1','2','3','80','60',
        encodeURIComponent(text),'0','0','0','0','','','','','','','','',acceptsReturn ? '1' : '0'].join('\t');
    api.syncSemantics(f.state, row('first\nsecond', true));
    const multiline = f.state.semanticNodes.get(7).element;
    assert.equal(multiline.tagName, 'TEXTAREA');
    assert.equal(multiline.attributes.get('aria-multiline'), 'true');
    assert.equal(multiline.value, 'first\nsecond');
    api.syncSemantics(f.state, row('first\nsecond', false));
    assert.equal(f.state.semanticNodes.get(7).element, multiline);
    api.syncSemantics(f.state, row('single', false));
    const single = f.state.semanticNodes.get(7).element;
    assert.notEqual(single, multiline);
    assert.equal(single.tagName, 'INPUT');
    assert.equal(multiline.isConnected, false);
    api.dispose(f.state);
});

test('queued native selection echoes cannot restore the caret from the previous managed frame', () => {
    const f=fixture(); f.connect(); let selections=0;
    api.attachSemantics(f.state,()=>{},()=>{},()=>selections++,()=>{});
    api.syncSemantics(f.state,'7\t0\ttextbox\tNotes\t1\t2\t3\t80\t60\tabc\t0\t3\t3\t3');
    const peer=f.state.semanticNodes.get(7).element;
    // The native event is dispatched asynchronously, after the managed model has
    // inserted Return but before its next frame is published to this hidden peer.
    peer.dispatchEvent(new Event('select'));
    assert.equal(selections,0);
    peer.setSelectionRange(1,2,'forward'); peer.dispatchEvent(new Event('select'));
    assert.equal(selections,1);
    api.dispose(f.state);
});

test('WAAPI uses unequal offsets and seeks into delayed reversing keyframes', () => {
    const f=fixture(); f.connect();
    f.state.canvas.parentElement=new Element();
    const animate=(frames,options)=>({frames,options,pause(){this.paused=true;},play(){this.paused=false;},cancel(){}});
    f.state.canvas.animate=animate;
    document.createElement=tag=>Object.assign(new Element(),{tagName:tag.toUpperCase(),animate});
    const layer=api.createIndependentLayer(f.state);
    const handle=api.startIndependentAnimation(layer,'OffsetX',0,20,1000,200,2,true,'linear',()=>{},450,
        '[[0,0],[0.25,50],[1,20]]');
    assert.deepEqual(handle.native.frames.map(f=>[f.offset,f.transform]),
        [[0,'translateX(0px)'],[.25,'translateX(50px)'],[1,'translateX(20px)']]);
    assert.equal(handle.native.currentTime,450);
    assert.deepEqual(handle.native.options,{duration:1000,delay:200,iterations:4,direction:'alternate',easing:'linear',fill:'both'});
    api.pauseIndependentAnimation(handle); assert.equal(handle.native.paused,true);
    api.resumeIndependentAnimation(handle); assert.equal(handle.native.paused,false);
    api.disposeIndependentAnimation(handle); api.disposeIndependentLayer(layer);
});

test('WAAPI decorative layer publishes once, never requests managed RAF, and releases native callbacks', () => {
    const f=fixture();f.connect();
    f.state.canvas.parentElement=new Element();
    const animations=[];
    const animate=function(frames,options){
        const native={frames,options,paused:0,played:0,canceled:0,onfinish:null,
            pause(){this.paused++;},play(){this.played++;},cancel(){this.canceled++;}};
        animations.push(native);return native;
    };
    f.state.canvas.animate=animate;
    document.createElement=tag=>Object.assign(new Element(),{tagName:tag.toUpperCase(),animate});
    const layer=api.createIndependentLayer(f.state);
    const pixels=api.createIndependentPixels(layer,180,60);
    api.publishIndependentPixels(layer,pixels,20,20,90,30);
    assert.equal(layer.anchor.style.width,'90px');
    let ended=0;
    const handle=api.startIndependentAnimation(layer,'RotationAngle',0,Math.PI,1200,200,3,true,'linear',()=>ended++);
    assert.deepEqual(animations[0].frames,[{transform:'rotate(0rad)'},{transform:`rotate(${Math.PI}rad)`}]);
    assert.equal(animations[0].options.iterations,6);
    assert.equal(animations[0].options.direction,'alternate');
    api.pauseIndependentAnimation(handle);api.resumeIndependentAnimation(handle);
    assert.equal(animations[0].paused,1);assert.equal(animations[0].played,1);
    const late=animations[0].onfinish;late();late();assert.equal(ended,1);
    api.disposeIndependentAnimation(handle);api.disposeIndependentAnimation(handle);
    assert.equal(animations[0].canceled,1);assert.equal(animations[0].onfinish,null);
    let stale=0;
    api.startIndependentAnimation(layer,'OffsetX',0,80,1000,0,1,false,'linear',()=>stale++);
    const staleFinish=animations[1].onfinish;
    const replacement=api.createIndependentPixels(layer,200,60);
    api.publishIndependentPixels(layer,replacement,20,20,100,30);
    assert.equal(pixels.isConnected,false);
    const generation=f.state.generation;f.state.generation++;
    assert.throws(()=>api.publishIndependentPixels(layer,pixels,0,0,1,1),/Stale/);
    f.state.generation=generation;
    assert.equal(f.callbacks.size,0);assert.equal(f.frames(),0);
    api.dispose(f.state);staleFinish();
    assert.equal(stale,0);assert.equal(layer.disposed,true);assert.equal(layer.container.isConnected,false);
    assert.equal(layer.animations.size,0);assert.equal(f.state.independentLayers.size,0);
});

test('failed WAAPI cancellation still detaches effects, callbacks and registry entries', () => {
    const f=fixture(); f.connect(); f.state.canvas.parentElement=new Element();
    const error=new Error('cancel failure');
    const native={effect:{},onfinish:null,oncancel:null,cancel(){throw error;}};
    f.state.canvas.animate=()=>native;
    document.createElement=tag=>Object.assign(new Element(),{tagName:tag.toUpperCase(),animate(){return native;}});
    const layer=api.createIndependentLayer(f.state);
    const handle=api.startIndependentAnimation(layer,'Opacity',1,.2,100,0,1,false,'linear',()=>{});
    const late=native.onfinish;
    assert.throws(()=>api.disposeIndependentAnimation(handle),e=>e===error);
    assert.equal(native.effect,null); assert.equal(native.onfinish,null); assert.equal(handle.finished,null);
    assert.equal(layer.animations.size,0); late();
    api.disposeIndependentLayer(layer); assert.equal(f.state.independentLayers.size,0);
    api.dispose(f.state);
});

test('wheel payload includes mouse identity and normalizes pixel, line and page deltas', () => {
    const canvas = Object.assign(new EventTarget(), { clientWidth: 600, clientHeight: 400 });
    let payload;
    const handle = api.attachPointerListener(canvas, 'wheel', () => { payload = JSON.parse(api.getLastPointerData()); });
    try {
        for (const [mode, dx, dy] of [[0, 2, 3], [1, 80, 120], [2, 1200, 1200]]) {
            canvas.dispatchEvent(Object.assign(new Event('wheel'), {
                offsetX: 12, offsetY: 24, button: 0, buttons: 0,
                ctrlKey: false, shiftKey: false, altKey: false, metaKey: false,
                deltaX: 2, deltaY: 3, deltaMode: mode
            }));
            assert.equal(payload.pointerType, 'mouse');
            assert.equal(payload.pointerId, 0);
            assert.equal(payload.deltaX, dx); assert.equal(payload.deltaY, dy);
            assert.equal(payload.isPreciseWheel, mode !== 1);
            assert.equal(payload.x, 12); assert.equal(payload.y, 24);
        }
    } finally { api.detachListener(handle); }
});

test('handled Ctrl wheel prevents browser zoom; unhandled and detached events retain browser behavior', () => {
    const canvas = Object.assign(new EventTarget(), { clientWidth: 600, clientHeight: 400 });
    let handled = true, calls = 0, payload;
    const handle = api.attachWheelListener(canvas, () => {
        calls++; payload = JSON.parse(api.getLastPointerData()); return handled;
    });
    const wheel = () => Object.assign(new Event('wheel', { cancelable: true }), {
        offsetX: 12, offsetY: 24, deltaX: 0, deltaY: 120, deltaMode: 0,
        ctrlKey: true, shiftKey: false, altKey: false, metaKey: false
    });
    try {
        const consumed = wheel(); canvas.dispatchEvent(consumed);
        assert.equal(consumed.defaultPrevented, true); assert.equal(payload.ctrlKey, true);
        handled = false; const edge = wheel(); canvas.dispatchEvent(edge);
        assert.equal(edge.defaultPrevented, false); assert.equal(calls, 2);
    } finally { api.detachListener(handle); }
    const detached = wheel(); canvas.dispatchEvent(detached);
    assert.equal(detached.defaultPrevented, false); assert.equal(calls, 2);
});

class Element extends EventTarget {
    style = {}; isConnected = false; parentElement = null; resets = 0; attributes = new Map();
    _width = 300; _height = 150;
    get width() { return this._width; }
    set width(value) { this._width = value; this.resets++; }
    get height() { return this._height; }
    set height(value) { this._height = value; this.resets++; }
    getContext() { throw new Error('Host must not choose a context'); }
    setAttribute(name, value) { this.attributes.set(name, value); }
    getAttribute(name) { return this.attributes.get(name); }
    hasAttribute(name) { return this.attributes.has(name); }
    removeAttribute(name) { this.attributes.delete(name); }
    getBoundingClientRect() { return { left: 12, top: 18, width: this._width, height: this._height }; }
    setSelectionRange(start, end, direction = 'none') {
        this.selectionStart = start; this.selectionEnd = end; this.selectionDirection = direction;
    }
    appendChild(child) { child.parentElement = this; child.isConnected = true; (this.children ??= []).push(child); }
    remove() { this.isConnected = false;
        if (document.activeElement === this) document.activeElement = document.body; }
}

function fixture(configure, create = api.create) {
    const callbacks = new Map();
    let next = 0, changes = 0, frames = 0;
    globalThis.document = Object.assign(new EventTarget(), { hidden: false, documentElement: {}, body: new Element(),
        createElement: tag => Object.assign(new Element(), { tagName: tag.toUpperCase() }) });
    globalThis.window = Object.assign(new EventTarget(), { devicePixelRatio: 2,
        matchMedia: () => new EventTarget(),
        requestAnimationFrame: fn => { callbacks.set(++next, fn); return next; },
        cancelAnimationFrame: id => callbacks.delete(id) });
    globalThis.getComputedStyle = el => ({ display: 'block', visibility: 'visible', opacity: '1', width: '0px', height: '0px', ...el.style });
    globalThis.ResizeObserver = globalThis.MutationObserver = class {
        disconnected = false;
        constructor(fn) { this.callback = fn; }
        observe() {}
        disconnect() { this.disconnected = true; }
    };
    configure?.();
    const state = create(() => changes++, () => frames++);
    const tick = () => {
        const [id, fn] = callbacks.entries().next().value;
        callbacks.delete(id);
        fn(0);
    };
    const connect = () => { state.canvas.isConnected = true; api.setFrame(state, -2.5, 3, 100.25, 50.5); };
    return { state, callbacks, tick, connect, changes: () => changes, frames: () => frames };
}

test('construction does not call managed code or choose a context', () => {
    const before = api.getDiagnostics();
    const f = fixture();
    assert.equal(f.changes(), 0);
    assert.equal(f.state.available, false);
    assert.deepEqual(api.getDiagnostics(), {
        ...before,
        activeHosts: before.activeHosts + 1,
        activeObservers: before.activeObservers + 2,
        activeEventListeners: before.activeEventListeners + 9,
        pendingFrames: before.pendingFrames
    });
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('DOM peers bind to their selected surface module instance',async()=>{
    const f=fixture(null,api.createDom);f.connect();api.attachSemantics(f.state,()=>{});
    api.syncSemantics(f.state,'41\t0\tbutton\tCustom%20module\t1\t4\t5\t80\t30');
    const peer=Object.assign(new Element(),{tagName:'BUTTON',isConnected:true});
    const other=await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}#another-surface-module`);
    other.setNativeControlPeers(f.state.canvas,new Map([[41,peer]]));
    assert.notEqual(f.state.semanticNodes.get(41).element,peer,'Module registries are independent.');
    f.state.nativeControlBridge.publish(new Map([[41,peer]])); await Promise.resolve();
    assert.equal(f.state.semanticNodes.get(41).element,peer,'The captured bridge always reaches the owning module, including custom URLs.');
    api.dispose(f.state);
});

for(const role of ['button','togglebutton'])
test(`native ${role} controls adopt one semantic identity without erasing theme ink or owning its lifetime`, async () => {
    const f=fixture();f.connect();const invoked=[];
    api.attachSemantics(f.state,()=>invoked.push(api.getLastSemanticId(f.state)));
    const wire=`41\t0\t${role}\tNative%20button\t1\t4\t5\t80\t30`;
    api.syncSemantics(f.state,wire);const overlay=f.state.semanticNodes.get(41).element;
    const real=Object.assign(new Element(),{tagName:'BUTTON',textContent:'Theme ink',isConnected:true});
    Object.assign(real.style,{position:'absolute',left:'0px',width:'80px',background:'transparent'});
    api.setNativeControlPeers(f.state.canvas,new Map([[41,real]])); await Promise.resolve();
    assert.equal(overlay.isConnected,false);assert.equal(f.state.semanticNodes.get(41).element,real);
    assert.equal(real.textContent,'Theme ink');assert.equal(real.style.left,'0px');
    assert.equal(real.getAttribute('aria-label'),'Native button');
    real.dispatchEvent(Object.assign(new Event('click'),{detail:1}));
    assert.deepEqual(invoked,[],'Pointer release already invokes Drawing commands exactly once.');
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41]);
    const disabled=wire.replace('\t1\t4','\t0\t4');api.syncSemantics(f.state,disabled);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41]);
    assert.equal(real.disabled,true);
    api.setNativeControlPeers(f.state.canvas,new Map()); await Promise.resolve();
    assert.equal(real.isConnected,true,'Presentation, not semantic reconciliation, owns the native node.');
    const replacement=f.state.semanticNodes.get(41).element;assert.notEqual(replacement,real);
    api.syncSemantics(f.state,wire);real.disabled=false;
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));
    assert.deepEqual(invoked,[41],'Retired native listeners are removed, including after eligibility changes.');
    api.setNativeControlPeers(f.state.canvas,new Map([[41,real]])); await Promise.resolve();
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41,41]);
    api.dispose(f.state);assert.equal(real.isConnected,true);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41,41]);
});

for(const role of ['slider','spinbutton'])
test(`visible ${role} uses shared keyboard routing without duplicate pointer actions or parsing editor input`,async()=>{
    const f=fixture(undefined,api.createDom);f.connect();const calls=[],patterns=[];
    api.attachSemantics(f.state,()=>calls.push(api.getLastSemanticId(f.state)),undefined,undefined,undefined,
        ()=>patterns.push(api.getLastSemanticPatternValue(f.state)));
    const fields=new Array(30).fill('');
    fields.splice(0,9,'41','0',role,'Value','1','4','5','160','32');
    fields.splice(24,6,'0','100','35','1','0','1');
    const real=Object.assign(new Element(),{tagName:'DIV',textContent:'Theme ink',isConnected:true});
    api.setNativeControlPeers(f.state.canvas,new Map([[41,real]]));api.syncSemantics(f.state,fields.join('\t'));
    assert.equal(real.type,undefined);
    assert.equal(real.getAttribute('role'),role==='spinbutton'?'group':'slider');
    assert.equal(real.getAttribute('aria-valuenow'),role==='spinbutton'?undefined:'35');
    for(const key of ['ArrowUp','ArrowLeft','Home','End','PageUp','PageDown','Tab']) {
        const event=Object.assign(new Event('keydown',{cancelable:true}),{key});
        real.dispatchEvent(event);assert.equal(event.defaultPrevented,false,`${key} must reach the managed scene.`);
    }
    real.dispatchEvent(new Event('input'));assert.deepEqual(patterns,[],'An embedded editor is not the range container value.');
    real.dispatchEvent(Object.assign(new Event('click'),{detail:1}));assert.deepEqual(calls,[]);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[41]);
    fields[4]='0';fields[26]='73';api.syncSemantics(f.state,fields.join('\t'));
    assert.equal(real.getAttribute('aria-valuenow'),role==='spinbutton'?undefined:'73');assert.equal(real.getAttribute('aria-disabled'),'true');
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[41]);
    api.setNativeControlPeers(f.state.canvas,new Map());await Promise.resolve();
    const fallback=f.state.semanticNodes.get(41).element;
    assert.equal(fallback.tagName,'INPUT');assert.equal(fallback.type,role==='slider'?'range':'number');
    fields[4]='1';api.syncSemantics(f.state,fields.join('\t'));
    fallback.value='42';fallback.dispatchEvent(new Event('input'));assert.deepEqual(patterns,[42]);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[41]);api.dispose(f.state);
});

test('native Select distinguishes pointer activation, nested AT actions and search-editor opening',()=>{
    const f=fixture(undefined,api.createDom);f.connect();const invoked=[],patterns=[];
    api.attachSemantics(f.state,()=>invoked.push(api.getLastSemanticId(f.state)),undefined,undefined,undefined,
        ()=>patterns.push([api.getLastSemanticId(f.state),api.getLastSemanticPattern(f.state),api.getLastSemanticPatternValue(f.state)]));
    const real=Object.assign(new Element(),{tagName:'DIV',isConnected:true});real.setAttribute('data-mxui-dom-combo-mode','search');
    const fields=new Array(41).fill('');fields.splice(0,9,'41','0','combobox','City','1','4','5','320','32');fields[30]='false';
    const rows=()=>fields.join('\t')+'\n42\t41\ttextbox\tSearch\t1\t4\t5\t280\t32';
    api.setNativeControlPeers(f.state.canvas,new Map([[41,real]]));api.syncSemantics(f.state,rows());
    assert.equal(real.getAttribute('role'),'group');assert.equal(real.getAttribute('aria-expanded'),undefined);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:1}));assert.deepEqual(invoked,[]);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41]);
    const child=new Element(),click=Object.assign(new Event('click'),{detail:0});Object.defineProperty(click,'target',{value:child});
    real.dispatchEvent(click);assert.deepEqual(invoked,[41],'A clear button action cannot toggle the picker through bubbling.');
    const editor=f.state.semanticNodes.get(42).element;
    editor.setAttribute('data-mxui-dom-combo','41');editor.setAttribute('data-mxui-dom-combo-search','');
    const press=()=>{const event=Object.assign(new Event('pointerdown',{cancelable:true}),{button:0});editor.dispatchEvent(event);return event;};
    assert.equal(press().defaultPrevented,false,'The browser still owns editor focus/selection.');
    assert.deepEqual(patterns,[[41,'expand',1]]);
    fields[4]='0';api.syncSemantics(f.state,rows());press();assert.equal(patterns.length,1);
    api.dispose(f.state);press();assert.equal(patterns.length,1,'Retired editor listeners cannot reopen a popup.');
});

test('visible multiple-choice options delegate keyboard and invoke AT activation exactly once',()=>{
    const f=fixture(undefined,api.createDom);f.connect();const invoked=[],patterns=[];
    api.attachSemantics(f.state,()=>invoked.push(api.getLastSemanticId(f.state)),undefined,undefined,undefined,()=>patterns.push('select'));
    const peer=Object.assign(new Element(),{tagName:'DIV',isConnected:true});
    const fields=new Array(41).fill('');fields.splice(0,9,'41','0','option','Gamma','1','0','0','520','32');fields[19]='false';
    api.setNativeControlPeers(f.state.canvas,new Map([[41,peer]]));api.syncSemantics(f.state,fields.join('\t'));
    for(const key of ['Enter',' ']) {let stopped=false;const event=Object.assign(new Event('keydown',{cancelable:true}),{key});
        event.stopPropagation=()=>{stopped=true};peer.dispatchEvent(event);assert.equal(stopped,false);assert.equal(event.defaultPrevented,false);}
    assert.deepEqual(patterns,[]);peer.dispatchEvent(Object.assign(new Event('click'),{detail:1}));assert.deepEqual(invoked,[]);
    peer.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41]);
    fields[4]='0';api.syncSemantics(f.state,fields.join('\t'));peer.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41]);
    api.dispose(f.state);
});

test('visible tabs route keys to Drawing, exclude page editors from tablist and keep fallback queries intact',async()=>{
    const f=fixture(undefined,api.createDom);f.connect();const invoked=[],patterns=[];
    api.attachSemantics(f.state,()=>invoked.push(api.getLastSemanticId(f.state)),undefined,undefined,undefined,()=>patterns.push('select'));
    api.attachSemanticQueries(f.state,()=>0);
    const owner=new Array(41).fill(''),tab=new Array(41).fill('');
    owner.splice(0,9,'41','0','tablist','Pages','1','0','0','900','220');owner[40]='1';
    tab.splice(0,9,'42','41','tab','Overview','1','0','0','100','46');tab[19]='true';tab[31]='41';tab[32]='0';
    const list=Object.assign(new Element(),{tagName:'DIV',isConnected:true}),real=Object.assign(new Element(),{tagName:'DIV',isConnected:true});
    api.setNativeControlPeers(f.state.canvas,new Map([[41,list],[42,real]]));
    const rows=()=>owner.join('\t')+'\n'+tab.join('\t')+'\n43\t41\ttextbox\tPage%20editor\t1\t0\t50\t300\t32';
    api.syncSemantics(f.state,rows());
    assert.equal(list.getAttribute('aria-owns'),real.id);assert.equal(f.state.semanticNodes.get(41).queryButton, null);
    for(const el of [list,real])for(const key of ['ArrowRight','ArrowDown','Home','End','Tab','Enter',' ']){
        const event=Object.assign(new Event('keydown',{cancelable:true}),{key});el.dispatchEvent(event);assert.equal(event.defaultPrevented,false);
    }
    assert.deepEqual(patterns,[],'The native peer must not select before the shared keyboard session.');
    real.dispatchEvent(Object.assign(new Event('click'),{detail:1}));assert.deepEqual(invoked,[]);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[42]);
    const nested=Object.assign(new Event('click'),{detail:0});Object.defineProperty(nested,'target',{value:new Element()});real.dispatchEvent(nested);assert.deepEqual(invoked,[42]);
    tab[4]='0';api.syncSemantics(f.state,rows());real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[42]);
    api.setNativeControlPeers(f.state.canvas,new Map());await Promise.resolve();api.syncSemantics(f.state,rows());
    const fallback=f.state.semanticNodes.get(41);assert.ok(fallback.queryButton);assert.match(fallback.element.getAttribute('aria-owns'),/mxui-semantic-\d+-43/);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[42]);api.dispose(f.state);
});

test('visible segmented group keeps checked radios and active descendant in sync through option removal',()=>{
    const f=fixture(undefined,api.createDom);f.connect();const invoked=[];
    api.attachSemantics(f.state,()=>invoked.push(api.getLastSemanticId(f.state)));
    api.attachSemanticQueries(f.state,()=>0);
    const group=Object.assign(new Element(),{tagName:'DIV',isConnected:true});
    group.setAttribute('data-mxui-dom-control-kind','radiogroup');
    const first=Object.assign(new Element(),{tagName:'BUTTON',isConnected:true});
    const second=Object.assign(new Element(),{tagName:'BUTTON',isConnected:true});
    const owner=new Array(41).fill('');
    owner.splice(0,9,'41','0','listbox','View','1','0','0','250','30');
    Object.assign(owner,{20:'1',33:'2',34:'1',35:'1',40:'1'});
    const option=(id,index,selected,enabled)=> {
        const row=new Array(41).fill('');
        row.splice(0,9,String(id),'41','radio',String(id),enabled?'1':'0','0','0','120','30');
        Object.assign(row,{14:String(selected),19:String(selected),20:selected?'1':'0',31:'41',32:String(index)});
        return row.join('\t');
    };
    api.setNativeControlPeers(f.state.canvas,new Map([[41,group],[42,first],[43,second]]));
    api.syncSemantics(f.state,[owner.join('\t'),option(42,0,true,true),option(43,1,false,false)].join('\n'));
    assert.equal(group.getAttribute('role'),'radiogroup');
    assert.equal(group.getAttribute('aria-required'),'true');
    assert.equal(group.getAttribute('aria-multiselectable'),undefined);
    assert.equal(group.getAttribute('aria-activedescendant'),first.id);
    assert.equal(group.getAttribute('aria-owns'),first.id+' '+second.id);
    assert.equal(first.getAttribute('aria-checked'),'true');
    assert.equal(first.getAttribute('aria-selected'),undefined);
    assert.equal(second.getAttribute('aria-disabled'),'true');
    assert.equal(f.state.semanticNodes.get(41).queryButton,null);
    second.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[]);
    api.setNativeControlPeers(f.state.canvas,new Map([[41,group],[43,second]]));
    owner[33]='1';
    api.syncSemantics(f.state,[owner.join('\t'),option(43,0,true,true)].join('\n'));
    assert.equal(group.getAttribute('aria-activedescendant'),second.id);
    assert.equal(group.getAttribute('aria-owns'),second.id);
    assert.equal(second.getAttribute('aria-checked'),'true');
    first.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[]);
    second.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[43]);
    api.dispose(f.state);
});

test('native tab content routes only a live exact close shortcut while keeping editor keys and IME',()=>{
    const f=fixture(undefined,api.createDom);f.connect();api.attachSemantics(f.state,()=>{});
    const list=Object.assign(new Element(),{tagName:'DIV',isConnected:true}),fields=new Array(41).fill('');
    fields.splice(0,9,'41','0','tablist','Pages','1','0','0','900','220');
    api.setNativeControlPeers(f.state.canvas,new Map([[41,list]]));
    const rows=()=>fields.join('\t')+'\n42\t41\ttextbox\tContent\t1\t0\t50\t300\t32';api.syncSemantics(f.state,rows());
    const editor=f.state.semanticNodes.get(42).element;let hasPanel=true;
    editor.closest=()=>hasPanel?{getAttribute:()=> '41'}:null;
    const routes=(properties)=>{
        let stopped=false;const event=Object.assign(new Event('keydown',{cancelable:true}),{key:'w',ctrlKey:true,metaKey:false,shiftKey:false,altKey:false,...properties});
        event.stopPropagation=()=>{stopped=true};editor.dispatchEvent(event);return !stopped;
    };
    assert.equal(routes({}),true);assert.equal(routes({ctrlKey:false,metaKey:true,key:'W'}),true);
    for(const properties of [{altKey:true},{shiftKey:true},{metaKey:true},{ctrlKey:false},{isComposing:true},{keyCode:229},{key:'ArrowRight'},{key:'Home'}])assert.equal(routes(properties),false);
    hasPanel=false;assert.equal(routes({}),false);hasPanel=true;fields[4]='0';api.syncSemantics(f.state,rows());assert.equal(routes({}),false);
    fields[4]='1';api.syncSemantics(f.state,rows());const owner=f.state.semanticNodes.get(41);owner.nativeControl=false;assert.equal(routes({}),false);api.dispose(f.state);
});

test('modal semantic removal hides retained native controls and restores them without duplicate actions',async()=>{
    const f=fixture();f.connect();const calls=[];
    api.attachSemantics(f.state,()=>calls.push(api.getLastSemanticId(f.state)));
    const row='41\t0\tbutton\tBackground\t1\t4\t5\t80\t30';
    const real=Object.assign(new Element(),{tagName:'BUTTON',isConnected:true});
    api.syncSemantics(f.state,row);
    api.setNativeControlPeers(f.state.canvas,new Map([[41,real]]));await Promise.resolve();
    assert.equal(real.inert,false);assert.equal(real.hasAttribute('aria-hidden'),false);
    api.syncSemantics(f.state,'');
    assert.equal(real.isConnected,true);assert.equal(real.inert,true);
    assert.equal(real.getAttribute('aria-hidden'),'true');
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[]);
    api.syncSemantics(f.state,row);
    assert.equal(real.inert,false);assert.equal(real.hasAttribute('aria-hidden'),false);
    real.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(calls,[41]);
    api.dispose(f.state);
});

test('native node commit never replays last-frame text or selection before fresh frame publication',async()=>{
    const f=fixture();f.connect();api.attachSemantics(f.state,()=>{},()=>{},()=>{});
    const button='41\t0\tbutton\tNative\t1\t4\t5\t80\t30';
    const text=value=>'42\t0\ttextbox\tEditor\t1\t4\t40\t80\t30\t'+value+'\t0\t0\t0\t0';
    api.syncSemantics(f.state,button+'\n'+text('old'));
    const editor=f.state.semanticNodes.get(42).element;
    editor.value='new input';editor.setSelectionRange(1,4);
    const real=Object.assign(new Element(),{tagName:'BUTTON',isConnected:true});
    api.setNativeControlPeers(f.state.canvas,new Map([[41,real]]));
    assert.equal(editor.value,'new input');assert.equal(editor.selectionStart,1);assert.equal(editor.selectionEnd,4);
    api.syncSemantics(f.state,button+'\n'+text('new%20input'));
    editor.setSelectionRange(1,4);
    await Promise.resolve();
    assert.equal(editor.value,'new input');assert.equal(editor.selectionStart,1);assert.equal(editor.selectionEnd,4);
    assert.equal(f.state.semanticNodes.get(41).element,real);api.dispose(f.state);
});

for (const [name, create] of [['Canvas', api.create], ['DOM', api.createDom]])
test(`${name} semantic editors route navigation and single-line Enter while retaining native editing`,()=>{
    const f=fixture(undefined,create);f.connect();api.attachSemantics(f.state,()=>{});
    api.syncSemantics(f.state,'7\t0\ttextbox\tEditor\t1\t2\t3\t80\t30\ttext');
    let peer=f.state.semanticNodes.get(7).element, lastKey;
    assert.equal(peer.hasAttribute('data-mxui-semantic-text'),true);
    const key=(name,properties={},handled=false)=>{let stopped=false;
        const event=Object.assign(new Event('keydown',{cancelable:true}),{key:name,...properties});
        if(handled)event.preventDefault();
        lastKey=event;
        event.stopPropagation=()=>{stopped=true;};peer.dispatchEvent(event);return stopped;};
    assert.equal(key('Backspace'),true,'Native editing must not be applied twice by the scene.');
    assert.equal(key('ArrowUp'),true,'Ordinary text navigation stays browser owned.');
    peer.setAttribute('data-mxui-dom-number','6');
    assert.equal(key('ArrowUp'),false);assert.equal(key('ArrowDown'),false,'Numeric steps reach the shared editor reservation.');
    assert.equal(key('ArrowUp',{ctrlKey:true}),true);assert.equal(key('ArrowDown',{shiftKey:true}),true);
    assert.equal(key('ArrowUp',{isComposing:true}),true);assert.equal(key('ArrowUp',{keyCode:229}),true);
    assert.equal(key('ArrowUp',{},true),true);peer.removeAttribute('data-mxui-dom-number');
    peer.setAttribute('data-mxui-dom-combo','6');
    for(const name of ['ArrowUp','ArrowDown','F4'])assert.equal(key(name),false);
    assert.equal(key('ArrowDown',{altKey:true}),false);assert.equal(key('F4',{altKey:true}),true);
    assert.equal(key('ArrowDown',{altKey:true,ctrlKey:true}),true);assert.equal(key('ArrowUp',{isComposing:true}),true);
    peer.setAttribute('data-mxui-dom-picker','date-picker');
    assert.equal(key('ArrowDown'),true);assert.equal(key('ArrowUp'),true,'Picker text keeps ordinary caret keys.');
    assert.equal(key('F4'),false);assert.equal(key('ArrowDown',{altKey:true}),false);
    peer.removeAttribute('data-mxui-dom-picker');
    peer.value='';assert.equal(key('Backspace'),true,'Single-select editing stays browser owned.');
    peer.setAttribute('data-mxui-dom-combo-multiple','');
    assert.equal(key('Backspace'),false,'Empty multiple-choice editors reserve token removal in Drawing.');
    peer.value='x';assert.equal(key('Backspace'),true,'Deleting query text must not delete a token.');peer.value='';
    for(const properties of [{ctrlKey:true},{shiftKey:true},{altKey:true},{isComposing:true},{keyCode:229}])assert.equal(key('Backspace',properties),true);
    assert.equal(key('Backspace',{},true),true);peer.removeAttribute('data-mxui-dom-combo-multiple');
    peer.removeAttribute('data-mxui-dom-combo');
    assert.equal(key('Tab'),false);assert.equal(key('Escape'),false,'Popup dismissal belongs to the scene/window.');
    assert.equal(key('Enter'),false);assert.equal(lastKey.defaultPrevented,false,
        'Single-line actions must reach the window before it decides Handled.');
    for(const name of ['Tab','Escape','Enter']) {
        assert.equal(key(name,{isComposing:true}),true,'IME keeps navigation and cancellation.');
        assert.equal(key(name,{keyCode:229}),true,'Legacy IME events stay with the editor.');
        assert.equal(key(name,{},true),true,'Handled keys must not route again.');
    }
    peer.dispatchEvent(new Event('compositionstart'));
    assert.equal(key('Tab'),true);assert.equal(key('Escape'),true);assert.equal(key('Enter'),true);
    assert.equal(lastKey.defaultPrevented,false,'Native IME confirmation remains browser-owned.');
    peer.dispatchEvent(new Event('compositionend'));
    assert.equal(key('Tab'),false);assert.equal(key('Escape'),false);
    const multiline=new Array(23).fill('');
    multiline.splice(0,10,'7','0','textbox','Editor','1','2','3','80','30','text'); multiline[22]='1';
    api.syncSemantics(f.state,multiline.join('\t')); peer=f.state.semanticNodes.get(7).element;
    assert.equal(peer.tagName,'TEXTAREA');assert.equal(key('Enter'),true);
    assert.equal(lastKey.defaultPrevented,false,'Native multiline insertion must not also reach managed editing.');
    const line=Object.assign(new Event('beforeinput',{cancelable:true}),{inputType:'insertLineBreak'});
    peer.dispatchEvent(line);assert.equal(line.defaultPrevented,false);
    api.syncSemantics(f.state,'');
    assert.equal(peer.hasAttribute('data-mxui-semantic-text'),false);
    api.dispose(f.state);
});

for (const [name, create] of [['Canvas', api.create], ['DOM', api.createDom]])
test(`${name} semantic editor focus follows logical Next without stealing external or composing focus`,async()=>{
    const f=fixture(undefined,create);f.connect();const focuses=[],edits=[];let blurs=0;
    f.state.canvas.addEventListener('blur',()=>blurs++);
    api.attachSemantics(f.state,()=>{},()=>edits.push(api.getLastSemanticText(f.state)),()=>{},
        ()=>focuses.push(api.getLastSemanticId(f.state)));
    const wire=focused=>[7,8].map(id=>{
        const fields=new Array(23).fill('');
        fields.splice(0,14,String(id),'0','textbox',`Editor ${id}`,'1','2','3','80','30',`text${id}`,'0','1','3','3');
        fields[20]=id===focused?'1':'0';return fields.join('\t');
    }).join('\n');
    api.syncSemantics(f.state,wire(7));
    const first=f.state.semanticNodes.get(7).element,second=f.state.semanticNodes.get(8).element;
    for(const element of [first,second])element.focus=function(){
        const old=document.activeElement;document.activeElement=document.body;
        assert.equal(api.isSurfaceTextFocusTransfer(f.state.canvas),true);
        old?.dispatchEvent(new Event('blur'));document.activeElement=this;this.dispatchEvent(new Event('focus'));
    };
    document.activeElement=first;first.dispatchEvent(new Event('focus'));
    api.syncSemantics(f.state,wire(8));await Promise.resolve();
    assert.equal(document.activeElement,second);assert.deepEqual(focuses,[7,8]);assert.equal(blurs,0);
    assert.equal(first.value,'text7');assert.equal(second.value,'text8');
    assert.deepEqual([first.selectionStart,first.selectionEnd],[1,3]);

    second.dispatchEvent(new Event('compositionstart'));second.value='IME preview';
    api.syncSemantics(f.state,wire(7));
    assert.equal(document.activeElement,second);assert.equal(second.value,'IME preview');
    second.dispatchEvent(new Event('compositionend'));await Promise.resolve();
    assert.equal(document.activeElement,first);assert.deepEqual(edits,['IME preview']);assert.equal(blurs,0);

    const external=new Element();document.activeElement=external;
    api.syncSemantics(f.state,wire(8));assert.equal(document.activeElement,external);
    first.dispatchEvent(new Event('compositionend'));assert.equal(document.activeElement,external,
        'A late composition event cannot reclaim focus from another surface or browser UI.');
    api.dispose(f.state);
});

test('surface pointer routing leaves native editor focus, selection and capture to the browser',()=>{
    const surface=new Element(),editor=new Element();let routed=0,focused=0,captured=0;
    surface.tabIndex=0;surface.focus=()=>focused++;surface.setPointerCapture=()=>captured++;
    editor.closest=selector=>selector==='[data-mxui-dom-editor]'?editor:null;
    const handles=['pointerdown','pointermove','pointerup'].map(name=>api.attachPointerListener(surface,name,()=>routed++));
    for(const name of ['pointerdown','pointermove','pointerup']) {
        const event=Object.assign(new Event(name,{cancelable:true}),{pointerId:1});
        Object.defineProperty(event,'target',{value:editor});surface.dispatchEvent(event);
        assert.equal(event.defaultPrevented,false);
    }
    assert.equal(routed,0);assert.equal(focused,0);assert.equal(captured,0);
    handles.forEach(api.detachListener);
});

for(const consumed of [false,true])test(`native editor popup preflight ${consumed?'consumes':'preserves'} browser defaults without drawing capture`,()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas;
    root.clientWidth=300;root.clientHeight=150;
    root.getBoundingClientRect=()=>({left:12,top:18,width:300,height:150});
    api.attachSemantics(f.state,()=>{});
    const fields=new Array(41).fill('');fields.splice(0,9,'7','0','textbox','Outside','1','0','0','120','32');
    api.syncSemantics(f.state,fields.join('\t'));const entry=f.state.semanticNodes.get(7),editor=entry.element;
    api.setNativeEditorPresentation(f.state,entry,true);editor.setAttribute('data-mxui-dom-editor','');
    editor.closest=selector=>selector==='[data-mxui-dom-editor]'?editor:null;
    editor.value='unchanged';editor.setSelectionRange(2,5);document.activeElement=editor;
    let focus=0,capture=0,press=0,preview=0,flush=0;
    root.tabIndex=0;root.focus=()=>focus++;root.setPointerCapture=()=>capture++;
    f.state.nativeControlBridge.publishScrolls(new Map([[editor,{flush(){flush++;}}]]));
    const preflight=api.attachNativePointerPreviewListener(root,()=>{preview++;assert.equal(flush,preview);return consumed;});
    const pointer=api.attachPointerListener(root,'pointerdown',()=>press++);
    const send=(target=editor,extra={})=>{const event=Object.assign(new Event('pointerdown',{cancelable:true}),{pointerType:'mouse',pointerId:5,button:0,clientX:32,clientY:38,...extra});
        Object.defineProperty(event,'target',{value:target});root.dispatchEvent(event);return event;};
    const event=send();assert.equal(preview,1);assert.equal(event.defaultPrevented,consumed);
    const payload=JSON.parse(api.getLastPointerData());assert.equal(payload.pointerId,5);assert.equal(payload.x,20);assert.equal(payload.y,20);
    assert.equal(press,0);assert.equal(focus,0);assert.equal(capture,0);assert.equal(document.activeElement,editor);
    assert.equal(editor.value,'unchanged');assert.deepEqual([editor.selectionStart,editor.selectionEnd],[2,5]);
    for(const extra of [{button:2},{isPrimary:false}])assert.equal(send(editor,extra).defaultPrevented,false);
    const foreign=new Element();foreign.closest=()=>foreign;assert.equal(send(foreign).defaultPrevented,false);assert.equal(preview,1);
    api.setNativeEditorPresentation(f.state,entry,false);assert.equal(send().defaultPrevented,false);assert.equal(preview,1);
    api.detachListener(preflight);api.detachListener(preflight);api.setNativeEditorPresentation(f.state,entry,true);send();assert.equal(preview,1,'Capture listener must detach with the input lease.');
    api.detachListener(pointer);api.dispose(f.state);
});

test('modal backdrop consumes pointer defaults before the restored focus can be taken back',()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas;
    api.attachSemantics(f.state,()=>{});
    const trigger=new Element(), close=new Element();
    const modal={contains:target=>target===close};
    f.state.nativePopupFocus=modal;
    document.activeElement=close;
    let previews=0, consumed=true;
    const handle=api.attachNativePointerPreviewListener(root,()=>{
        previews++;
        if(consumed)document.activeElement=trigger;
        return consumed;
    });
    const press=(target,pointerType='touch')=>{
        const event=Object.assign(new Event('pointerdown',{cancelable:true}),{pointerType,button:0,clientX:32,clientY:38});
        Object.defineProperty(event,'target',{value:target});
        root.dispatchEvent(event);return event.defaultPrevented;
    };
    assert.equal(press(close),false);assert.equal(previews,0);
    assert.equal(press(root),true);assert.equal(document.activeElement,trigger);
    assert.equal(press(root,'mouse'),true);assert.equal(previews,2);
    consumed=false;assert.equal(press(root),false);assert.equal(previews,3);
    f.state.nativePopupFocus=null;assert.equal(press(root),false);assert.equal(previews,3);
    api.detachListener(handle);api.dispose(f.state);
});

test('pixel surfaces never install DOM pointer preflight',()=>{
    const f=fixture();f.connect();assert.equal(api.attachNativePointerPreviewListener(f.state.canvas,()=>{throw Error('Pixel preflight');}),0);api.dispose(f.state);
});

test('registered DOM viewports own plain vertical wheel; modifiers, edges and retired nodes retain Drawing',()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas;
    const scroll=Object.assign(new Element(),{scrollTop:20});root.appendChild(scroll);
    const child=new Element();scroll.appendChild(child);let routed=0,flushed=0;
    const range={ownsInput:true,maximum:100,flush:()=>flushed++};
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,range]]));
    const handle=api.attachWheelListener(root,()=>{routed++;return true;});
    const wheel=props=>{const event=Object.assign(new Event('wheel',{cancelable:true}),{deltaX:0,deltaY:25,buttons:0,...props});
        Object.defineProperty(event,'target',{value:child});root.dispatchEvent(event);return event;};
    assert.equal(wheel().defaultPrevented,false);assert.equal(routed,0);assert.equal(flushed,0);
    for(const props of [{ctrlKey:true},{shiftKey:true},{altKey:true},{metaKey:true},{deltaX:3},{buttons:1}])
        assert.equal(wheel(props).defaultPrevented,true);
    assert.equal(routed,6);
    scroll.scrollTop=100;assert.equal(wheel().defaultPrevented,true);assert.equal(routed,7);assert.equal(flushed,1);
    range.ownsInput=false;scroll.scrollTop=20;assert.equal(wheel().defaultPrevented,true);assert.equal(routed,8);
    f.state.nativeControlBridge.publishScrolls(new Map());assert.equal(wheel().defaultPrevented,true);assert.equal(routed,9);
    api.detachListener(handle);api.dispose(f.state);
});

for (const rtl of [false,true]) test(`${rtl?'RTL':'LTR'} table wheel routes diagonals to one owner and flushes at boundaries`,()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas;
    const sign=rtl?-1:1;
    const scroll=Object.assign(new Element(),{scrollLeft:sign*20,scrollTop:30,scrollWidth:500,clientWidth:300,scrollHeight:700,clientHeight:200});
    root.appendChild(scroll);
    const order=[];
    let accepted=true;
    const range={axes:true,rightToLeft:rtl,ownsInput:true,maxX:200,maxY:500,canScroll:()=>accepted,
        setInput:enabled=>order.push(enabled),flush:()=>order.push('flush')};
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,range]]));
    const handle=api.attachWheelListener(root,()=>{order.push('drawing');return true;});
    const wheel=props=>{
        const event=Object.assign(new Event('wheel',{cancelable:true}),{deltaX:sign*40,deltaY:10,buttons:0,...props});
        Object.defineProperty(event,'target',{value:scroll});root.dispatchEvent(event);return event.defaultPrevented;
    };
    assert.equal(wheel({}),false);assert.deepEqual(order.splice(0),[true]);
    scroll.scrollLeft=sign*200;
    assert.equal(wheel({}),false);assert.deepEqual(order.splice(0),[true]);
    scroll.scrollTop=500;
    assert.equal(wheel({}),true);assert.deepEqual(order.splice(0),[true,'flush','drawing']);
    assert.equal(wheel({deltaX:-sign*40}),false);assert.deepEqual(order.splice(0),[true]);
    scroll.scrollLeft=0;
    assert.equal(wheel({deltaX:-sign*40}),true);assert.deepEqual(order.splice(0),[true,'flush','drawing']);
    assert.equal(wheel({shiftKey:true}),true);assert.deepEqual(order.splice(0),[false,'flush','drawing']);
    accepted=false;scroll.scrollTop=125;
    assert.equal(wheel({}),true);assert.deepEqual(order.splice(0),[false,'flush','drawing']);
    api.detachListener(handle);api.dispose(f.state);
});

test('a pointer press settles popup scroll before light dismissal',()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas;
    const outer=new Element(),popup=new Element(),calls=[];
    f.state.nativeControlBridge.publishScrolls(new Map([
        [outer,{axes:true,flush:()=>calls.push('outer scroll')}],
        [popup,{axes:true,popupViewport:true,flush:()=>calls.push('popup scroll')}]
    ]));
    root.addEventListener('pointerdown',()=>calls.push('dismiss'));
    root.dispatchEvent(new Event('pointerdown'));
    assert.deepEqual(calls,['popup scroll','dismiss']);
    api.dispose(f.state);
});

for (const alias of [false,true]) test(`segmented ${alias?'horizontal list alias':'direct wheel'} flushes an unreported edge before routing`,()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas;
    const scroll=Object.assign(new Element(),{scrollLeft:-999_700,scrollTop:0,
        scrollWidth:1_000_000,clientWidth:300,scrollHeight:200,clientHeight:200,
        scrollBy({left}){this.scrollLeft+=left;}});
    root.appendChild(scroll);
    let canRecenter=true,flushes=0,routed=0;
    const range={axes:true,rightToLeft:true,ownsInput:true,segmentedX:true,horizontalItems:alias,maxX:4_000_000,maxY:0,
        canScroll:()=>true,setInput:()=>{},flush:()=>{flushes++;if(canRecenter)scroll.scrollLeft=-500_000;}};
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,range]]));
    const handle=api.attachWheelListener(root,()=>{routed++;return true;});
    const wheel=()=>{
        const event=Object.assign(new Event('wheel',{cancelable:true}),{deltaX:alias?0:-60,deltaY:alias?60:0,buttons:0});
        Object.defineProperty(event,'target',{value:scroll});root.dispatchEvent(event);return event;
    };
    assert.equal(wheel().defaultPrevented,alias);
    assert.equal(scroll.scrollLeft,alias?-500_060:-500_000);
    assert.equal(flushes,1);assert.equal(routed,0);
    canRecenter=false;scroll.scrollLeft=-999_700;
    assert.equal(wheel().defaultPrevented,true);
    assert.equal(flushes,2);assert.equal(routed,1);
    api.detachListener(handle);api.dispose(f.state);
});

for (const rtl of [false,true]) test(`${rtl?'RTL':'LTR'} horizontal virtual wheel alias advances the browser and hands off its edge`,()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas,sign=rtl?-1:1,order=[];
    const scroll=Object.assign(new Element(),{scrollLeft:sign*20,scrollWidth:500,clientWidth:300,
        scrollBy:({left})=>{order.push(['browser',left]);scroll.scrollLeft+=left;}});
    root.appendChild(scroll);
    const range={axes:true,horizontalItems:true,rightToLeft:rtl,ownsInput:true,maxX:200,maxY:0,
        canScroll:()=>true,setInput:()=>{},flush:()=>order.push('flush')};
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,range]]));
    const handle=api.attachWheelListener(root,()=>{order.push('drawing');return true;});
    const wheel=props=>{
        const event=Object.assign(new Event('wheel',{cancelable:true}),{deltaX:0,deltaY:3,deltaMode:1,buttons:0,...props});
        Object.defineProperty(event,'target',{value:scroll});root.dispatchEvent(event);return event.defaultPrevented;
    };
    assert.equal(wheel({}),true);
    assert.deepEqual(order.splice(0),[['browser',sign*120]]);
    assert.equal(wheel({deltaX:sign*40}),false);
    assert.deepEqual(order.splice(0),[]);
    scroll.scrollLeft=sign*200;
    assert.equal(wheel({}),true);
    assert.deepEqual(order.splice(0),['flush','drawing']);
    assert.equal(wheel({ctrlKey:true,deltaY:-3}),true);
    assert.deepEqual(order,['flush','drawing']);
    api.detachListener(handle);api.dispose(f.state);
});

for(const listBox of [false,true])
test(`${listBox?'ListBox':'Ordinary'} mouse selection keeps Drawing focus instead of default-focusing the overflow container`,()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas;
    const scroll=new Element(),row=new Element();root.appendChild(scroll);scroll.appendChild(row);
    root.tabIndex=0;root.focus=()=>{document.activeElement=root;};root.setPointerCapture=()=>{};
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,{listBox,ownsInput:true,flush(){}}]]));
    let pressed=0;const handle=api.attachPointerListener(root,'pointerdown',()=>{pressed++;assert.equal(document.activeElement,root);});
    const event=Object.assign(new Event('pointerdown',{cancelable:true}),{pointerType:'mouse',pointerId:1,button:0});
    Object.defineProperty(event,'target',{value:row});root.dispatchEvent(event);
    assert.equal(pressed,1);assert.equal(event.defaultPrevented,true,'The browser must not focus the tabindex=-1 overflow after managed selection.');
    api.detachListener(handle);api.dispose(f.state);
});

test('ListBox keyboard flushes pending browser offsets before shared selection and retires with its surface',()=>{
    const before=api.getDiagnostics().activeEventListeners;
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas,order=[];
    let pending=640,managed=0;
    const scroll=new Element();root.appendChild(scroll);
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,{listBox:true,flush(){managed=pending;order.push('scroll');}}],
        [new Element(),{listBox:false,flush(){throw new Error('Unrelated viewport');}}]]));
    const key=()=>{order.push(['key',managed]);};root.addEventListener('keydown',key);
    root.dispatchEvent(new Event('keydown'));
    assert.deepEqual(order,['scroll',['key',640]]);
    pending=960;order.length=0;root.dispatchEvent(Object.assign(new Event('keydown'),{isComposing:true}));
    assert.deepEqual(order,[['key',640]],'Composition keeps its existing editor route.');
    f.state.nativeControlBridge.publishScrolls(new Map());order.length=0;
    root.dispatchEvent(new Event('keydown'));assert.deepEqual(order,[['key',640]]);
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,{listBox:true,flush(){order.push('retired');}}]]));
    api.dispose(f.state);order.length=0;root.dispatchEvent(new Event('keydown'));
    assert.deepEqual(order,[['key',640]]);root.removeEventListener('keydown',key);
    assert.equal(api.getDiagnostics().activeEventListeners,before);
});

test('ListBox boundary flush precedes Drawing parent wheel, while inner wheel and keyboard modifiers keep one owner',()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas,order=[];
    const scroll=Object.assign(new Element(),{scrollTop:10});root.appendChild(scroll);
    const range={listBox:true,ownsInput:true,maximum:100,flush(){order.push(['flush',scroll.scrollTop]);}};
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,range]]));
    const handle=api.attachWheelListener(root,()=>{order.push('drawing-parent');return true;});
    const wheel=props=>{const e=Object.assign(new Event('wheel',{cancelable:true}),{deltaX:0,deltaY:10,buttons:0,...props});
        Object.defineProperty(e,'target',{value:scroll});root.dispatchEvent(e);return e;};
    assert.equal(wheel().defaultPrevented,false);assert.deepEqual(order,[]);
    scroll.scrollTop=100;assert.equal(wheel().defaultPrevented,true);
    assert.deepEqual(order,[['flush',100],'drawing-parent']);
    order.length=0;scroll.scrollTop=10;assert.equal(wheel({ctrlKey:true}).defaultPrevented,true);
    assert.deepEqual(order,['drawing-parent']);
    api.detachListener(handle);api.dispose(f.state);
});

test('pointerup releases browser capture even when the managed release command throws (C103)',()=>{
    const canvas=Object.assign(new Element(),{tabIndex:-1});let captured=true,releases=0;
    canvas.hasPointerCapture=()=>captured;canvas.releasePointerCapture=()=>{releases++;captured=false;};
    // Call the listener directly: EventTarget would report the throw asynchronously.
    const listeners={},add=canvas.addEventListener.bind(canvas);
    canvas.addEventListener=(type,listener,options)=>{listeners[type]=listener;add(type,listener,options);};
    const handle=api.attachPointerListener(canvas,'pointerup',()=>{throw new Error('command');});
    const up=Object.assign(new Event('pointerup'),{pointerType:'mouse',pointerId:1,button:0,buttons:0,offsetX:1,offsetY:1});
    Object.defineProperty(up,'target',{value:canvas});
    assert.throws(()=>listeners.pointerup(up),/command/);
    assert.equal(releases,1,'capture is released in finally, after the throwing callback');
    api.detachListener(handle);
});

test('native touch pans do not capture, prevent defaults or forward moves; cancel and taps stay balanced',()=>{
    const f=fixture(null,api.createDom);f.connect();const root=f.state.canvas;
    const scroll=new Element();root.appendChild(scroll);let captures=0,focuses=0;const received=[];
    root.tabIndex=0;root.focus=()=>focuses++;root.setPointerCapture=()=>captures++;
    root.releasePointerCapture=()=>{};
    f.state.nativeControlBridge.publishScrolls(new Map([[scroll,{ownsInput:true,maximum:100,flush(){}}]]));
    const handles=['pointerdown','pointermove','pointerup','pointercancel'].map(type=>api.attachPointerListener(root,type,()=>received.push(type)));
    const send=(type,id=7)=>{const event=Object.assign(new Event(type,{cancelable:true}),{pointerType:'touch',pointerId:id,isPrimary:true,button:0});
        Object.defineProperty(event,'target',{value:scroll});root.dispatchEvent(event);return event;};
    assert.equal(send('pointerdown').defaultPrevented,false);send('pointermove');send('pointercancel');send('pointerup');
    assert.deepEqual(received,['pointerdown','pointercancel','pointerup']);assert.equal(captures,0);
    received.length=0;send('pointerdown',8);send('pointerup',8);
    assert.deepEqual(received,['pointerdown','pointerup']);assert.equal(captures,0);
    f.state.nativeControlBridge.publishScrolls(new Map());received.length=0;send('pointerdown',9);send('pointermove',9);send('pointerup',9);
    assert.deepEqual(received,['pointerdown','pointermove','pointerup']);assert.equal(captures,1);
    assert.ok(focuses>0);handles.forEach(api.detachListener);api.dispose(f.state);
});

test('nested DOM pointer coordinates are relative to the surface, canvas path stays unchanged', () => {
    const canvas=Object.assign(new Element(),{clientWidth:400,clientHeight:200,tabIndex:-1});
    canvas.getBoundingClientRect=()=>({left:20,top:30,width:800,height:400});
    const child=new Element();let value;
    const handle=api.attachPointerListener(canvas,'pointermove',()=>value=JSON.parse(api.getLastPointerData()));
    const event=Object.assign(new Event('pointermove'),{clientX:220,clientY:130,offsetX:2,offsetY:3});
    Object.defineProperty(event,'target',{value:child});canvas.dispatchEvent(event);
    assert.equal(value.x,100);assert.equal(value.y,50);
    canvas.getBoundingClientRect=()=>{throw new Error('Ordinary surface input must not read geometry.');};
    canvas.dispatchEvent(Object.assign(new Event('pointermove'),{offsetX:12,offsetY:18}));
    assert.equal(value.x,12);assert.equal(value.y,18);api.detachListener(handle);
});

test('native focus survives presentation replacement without stealing external focus', async () => {
    const f=fixture();f.connect();api.attachSemantics(f.state,()=>{});
    f.state.canvas.focus=()=>{document.activeElement=f.state.canvas;};
    const fields=new Array(21).fill('');fields.splice(0,9,'41','0','button','Native','1','4','5','80','30');fields[20]='1';
    const wire=fields.join('\t');api.syncSemantics(f.state,wire);
    const native=()=>Object.assign(new Element(),{tagName:'BUTTON',isConnected:true,
        focus(){
            document.activeElement=document.body; // Browser blur precedes assigning the next activeElement.
            assert.equal(api.isSurfaceTextFocusTransfer(f.state.canvas),true);
            document.activeElement=this;
        }});
    const first=native();api.setNativeControlPeers(f.state.canvas,new Map([[41,first]])); await Promise.resolve();
    document.activeElement=document.body;const replacement=native();
    api.setNativeControlPeers(f.state.canvas,new Map([[41,replacement]]),41); await Promise.resolve();
    assert.equal(document.activeElement,replacement);
    document.activeElement=document.body;
    api.setNativeControlPeers(f.state.canvas,new Map([[41,replacement]]),41); await Promise.resolve();
    assert.equal(document.activeElement,replacement,'Same-map keyed moves must still restore focus.');
    document.activeElement=document.body;api.setNativeControlPeers(f.state.canvas,new Map(),41); await Promise.resolve();
    assert.equal(document.activeElement,f.state.canvas,'Unsupported content returns to the common input surface.');
    const external=new Element();document.activeElement=external;
    api.setNativeControlPeers(f.state.canvas,new Map([[41,native()]]),41); await Promise.resolve();
    assert.equal(document.activeElement,external);api.dispose(f.state);
});
test('native list and editor handoffs retain scene focus across the browser blur microtask checkpoint',async()=>{
    const f=fixture(null,api.createDom);f.connect();api.attachSemantics(f.state,()=>{});
    const row=(id,role)=>{const fields=new Array(41).fill('');fields.splice(0,9,String(id),'0',role,'Color','1','0','0','120','32');return fields.join('\t');};
    const palette=Object.assign(new Element(),{tagName:'DIV'});
    api.setNativeControlPeers(f.state.canvas,new Map([[6,palette]]));await Promise.resolve();
    api.syncSemantics(f.state,[row(6,'listbox'),row(7,'textbox')].join('\n'));
    const editor=f.state.semanticNodes.get(7).element;let blurs=0;
    f.state.canvas.addEventListener('blur',()=>blurs++);
    for(const [source,target] of [[palette,editor],[editor,palette],[editor,f.state.canvas]]) {
        document.activeElement=document.body;
        source.dispatchEvent(Object.assign(new Event('blur'),{relatedTarget:target}));
        await Promise.resolve(); // Chromium reaches this checkpoint before target's focus event.
        assert.equal(blurs,0,'A same-surface relatedTarget must preserve the popup and scene focus.');
        document.activeElement=target;
    }
    document.activeElement=document.body;
    palette.dispatchEvent(Object.assign(new Event('blur'),{relatedTarget:new Element()}));await Promise.resolve();
    assert.equal(blurs,1,'Leaving the surface still releases scene focus.');
    api.dispose(f.state);
});

for(const departure of ['none','external','window'])test(`moving a visible editor keeps its focus lease and respects ${departure} departure`,async()=>{
    const f=fixture(null,api.createDom);f.connect();let blurs=0,focusCallbacks=0;
    api.attachSemantics(f.state,()=>{},()=>{},()=>{},()=>focusCallbacks++);
    f.state.canvas.addEventListener('blur',()=>blurs++);
    const fields=new Array(41).fill('');fields.splice(0,9,'7','0','textbox','Color','1','0','0','120','32');fields[20]='1';
    api.syncSemantics(f.state,fields.join('\t'));const entry=f.state.semanticNodes.get(7),peer=entry.element;
    peer.focus=()=>{document.activeElement=peer;peer.dispatchEvent(new Event('focus'));};
    const slot=new Element(),append=slot.appendChild.bind(slot);
    slot.appendChild=el=>{if(document.activeElement===el){document.activeElement=document.body;el.dispatchEvent(new Event('blur'));}return append(el);};
    entry.domEditorSlot=slot;const external=new Element();
    document.activeElement=departure==='external'?external:peer;document.hasFocus=()=>departure!=='window';
    api.setNativeEditorPresentation(f.state,entry,true);await Promise.resolve();
    assert.equal(document.activeElement===peer,departure==='none');
    if(departure==='external')assert.equal(document.activeElement,external);
    assert.equal(focusCallbacks,0,'Restoring a presented editor must not reenter semantic focus.');
    assert.equal(blurs,departure==='window'?1:0);delete document.hasFocus;api.dispose(f.state);
});

test('semantic peers track live bounds, activation and disposal without intercepting canvas input', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect();
    f.state.canvas.getBoundingClientRect = () => ({ left: 12, top: 18, width: 100.25, height: 50.5 });
    const invoked = [];
    api.attachSemantics(f.state, () => invoked.push(api.getLastSemanticId(f.state)));
    api.syncSemantics(f.state, '41\t0\tbutton\tOpen%20file\t1\t4\t5\t20\t10');
    const peer = f.state.semanticNodes.get(41).element;
    assert.equal(peer.tagName, 'BUTTON');
    assert.equal(peer.textContent, 'Open file');
    assert.equal(peer.style.pointerEvents, 'none');
    assert.equal(peer.style.left, '16px');
    assert.equal(peer.style.top, '23px');
    peer.dispatchEvent(new Event('click'));
    assert.deepEqual(invoked, [41]);
    peer.getBoundingClientRect = () => { throw new Error('peer must not be used for positioning'); };
    f.state.canvas.getBoundingClientRect = () => ({ left: 30, top: 40, width: 200.5, height: 101 });
    document.dispatchEvent(new Event('scroll'));
    assert.equal(peer.style.left, '38px');
    assert.equal(peer.style.top, '50px');
    api.syncSemantics(f.state, '41\t0\tbutton\tRenamed\t0\t4\t5\t20\t10');
    assert.equal(peer.textContent, 'Renamed');
    assert.equal(peer.getAttribute('aria-disabled'), 'true');
    api.syncSemantics(f.state, '41\t0\tbutton\tRenamed\t0\t4\t5\t20\t10\n42\t0\timage\tRoute%20map\t1\t8\t9\t40\t30');
    const image = f.state.semanticNodes.get(42).element;
    assert.equal(image.tagName, 'SPAN');
    assert.equal(image.getAttribute('role'), 'img');
    assert.equal(image.getAttribute('aria-label'), 'Route map');
    image.dispatchEvent(new Event('click'));
    assert.deepEqual(invoked, [41]);
    api.syncSemantics(f.state, '');
    assert.equal(peer.isConnected, false);
    assert.equal(image.isConnected, false);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});
test('checkable semantic peers expose live roles, mixed state and guarded activation', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect();
    const invoked = [];
    api.attachSemantics(f.state, () => invoked.push(api.getLastSemanticId(f.state)));
    const row = (id, role, checked, enabled = '1') =>
        `${id}\t0\t${role}\tChoice\t${enabled}\t2\t3\t40\t20\t\t0\t0\t0\t0\t${checked}`;
    api.syncSemantics(f.state, [row(1, 'checkbox', 'mixed'), row(2, 'radio', 'true'), row(3, 'togglebutton', 'false')].join('\n'));
    const check = f.state.semanticNodes.get(1).element;
    const radio = f.state.semanticNodes.get(2).element;
    const toggle = f.state.semanticNodes.get(3).element;
    assert.equal(check.getAttribute('role'), 'checkbox');
    assert.equal(check.getAttribute('aria-checked'), 'mixed');
    assert.equal(radio.getAttribute('role'), 'radio');
    assert.equal(radio.getAttribute('aria-checked'), 'true');
    assert.equal(toggle.getAttribute('aria-pressed'), 'false');
    check.dispatchEvent(new Event('click'));
    assert.deepEqual(invoked, [1]);
    api.syncSemantics(f.state, row(1, 'checkbox', 'true', '0'));
    assert.equal(check.getAttribute('aria-checked'), 'true');
    assert.equal(check.disabled, true);
    check.dispatchEvent(new Event('click')); radio.dispatchEvent(new Event('click'));
    assert.deepEqual(invoked, [1]);
    api.syncSemantics(f.state, '');
    check.dispatchEvent(new Event('click'));
    assert.deepEqual(invoked, [1]);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

for(const role of ['checkbox','radio'])test(`visible ${role} peers adopt shared checked state, avoid duplicate pointer activation and retire listeners`,async()=>{
    const f=fixture(null,api.createDom);f.connect();const invoked=[];
    api.attachSemantics(f.state,()=>invoked.push(api.getLastSemanticId(f.state)));
    const wire=(state,enabled='1')=>`41\t0\t${role}\tChoice\t${enabled}\t4\t5\t80\t30\t\t0\t0\t0\t0\t${state}`;
    api.syncSemantics(f.state,wire('mixed'));const hidden=f.state.semanticNodes.get(41).element;
    const visible=Object.assign(new Element(),{tagName:'BUTTON',textContent:'Original theme ink',isConnected:true});
    api.setNativeControlPeers(f.state.canvas,new Map([[41,visible]]));await Promise.resolve();
    assert.equal(hidden.isConnected,false);assert.equal(f.state.semanticNodes.get(41).element,visible);
    assert.equal(visible.getAttribute('role'),role);
    assert.equal(visible.getAttribute('aria-checked'),role==='radio'?'false':'mixed');
    assert.equal(visible.textContent,'Original theme ink');assert.notEqual(visible.style.opacity,'0');
    visible.dispatchEvent(Object.assign(new Event('click'),{detail:1}));assert.deepEqual(invoked,[]);
    visible.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41]);
    api.syncSemantics(f.state,wire('true'));assert.equal(visible.getAttribute('aria-checked'),'true');
    api.syncSemantics(f.state,wire('false','0'));assert.equal(visible.disabled,true);
    visible.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41]);
    api.setNativeControlPeers(f.state.canvas,new Map());await Promise.resolve();visible.disabled=false;
    visible.dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[41]);
    assert.notEqual(f.state.semanticNodes.get(41).element,visible);api.dispose(f.state);
});

test('native radio focus acknowledgement does not feed shared selection back into its own DOM commit',async()=>{
    const f=fixture(null,api.createDom);f.connect();let selected=0,gotFocus=0;
    api.attachSemantics(f.state,()=>{},undefined,undefined,()=>selected++);
    f.state.canvas.addEventListener('focus',()=>gotFocus++);
    const fields=Array(36).fill('');
    Object.assign(fields,{0:'41',1:'0',2:'radio',3:'Choice',4:'1',5:'0',6:'0',7:'80',8:'30',14:'true',20:'1'});
    const peer=Object.assign(new Element(),{tagName:'BUTTON',isConnected:true});
    peer.focus=()=>{document.activeElement=peer;peer.dispatchEvent(new Event('focus'));};
    api.syncSemantics(f.state,fields.join('\t'));
    api.setNativeControlPeers(f.state.canvas,new Map([[41,peer]]));await Promise.resolve();
    api.focusSemanticPeer(f.state,peer);
    assert.equal(selected,0);assert.equal(gotFocus,0,'Acknowledgement must not restart managed focus/reveal.');
    peer.dispatchEvent(new Event('focus'));assert.equal(selected,1);assert.equal(gotFocus,1,'External browser/AT focus still enters the shared model.');
    api.dispose(f.state);
});

test('a DOM commit can restore a detached focused editor before reporting surface blur',async()=>{
    const f=fixture(null,api.createDom);f.connect();let blurs=0;
    api.attachSemantics(f.state,()=>{});
    f.state.canvas.addEventListener('blur',()=>blurs++);
    const fields=Array(36).fill('');
    Object.assign(fields,{0:'7',1:'0',2:'textbox',3:'Page',4:'1',5:'0',6:'0',7:'80',8:'30',20:'1'});
    api.syncSemantics(f.state,fields.join('\t'));
    const entry=f.state.semanticNodes.get(7);
    api.setNativeEditorPresentation(f.state,entry,true);
    entry.element.setAttribute('data-mxui-dom-editor','');
    entry.element.focus=()=>{document.activeElement=entry.element;};
    document.activeElement=document.body;
    entry.element.dispatchEvent(new Event('blur'));
    api.setNativeControlPeers(f.state.canvas,new Map(),7);
    const slot=document.createElement('div');f.state.canvas.appendChild(slot);
    f.state.nativeControlBridge.rebindEditorSlots(new Map([[7,slot]]));
    assert.equal(entry.element.parentElement,slot);
    await Promise.resolve();
    assert.equal(blurs,0);
    assert.equal(document.activeElement,entry.element);
    document.activeElement=document.body;
    entry.element.dispatchEvent(new Event('blur'));
    await Promise.resolve();
    assert.equal(blurs,1);
    api.dispose(f.state);
});

test('retained semantic peers avoid repeated label and attribute writes while bounds stay live', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {});
    f.state.canvas.getBoundingClientRect = () => ({ left: 12, top: 18, width: 100.25, height: 50.5 });
    const row = x => `41\t0\tbutton\tRetained\t1\t${x}\t5\t20\t10`;
    api.syncSemantics(f.state, row(4)); const peer = f.state.semanticNodes.get(41).element;
    let labelWrites = 0, attributeWrites = 0; let label = peer.textContent;
    Object.defineProperty(peer, 'textContent', { get: () => label, set: value => { labelWrites++; label = value; } });
    const set = peer.setAttribute.bind(peer), remove = peer.removeAttribute.bind(peer);
    peer.setAttribute = (...args) => { attributeWrites++; set(...args); };
    peer.removeAttribute = (...args) => { attributeWrites++; remove(...args); };
    for (let i = 0; i < 100; i++) api.syncSemantics(f.state, row(i % 2 ? 4 : 8));
    assert.equal(labelWrites, 0); assert.equal(attributeWrites, 0);
    assert.equal(peer.style.left, '16px'); assert.equal(f.state.semanticNodes.size, 1);
    api.dispose(f.state);
});
for (const role of ['grid','treegrid']) test(`visible ${role} reuses painted cells, carries absolute virtual indices and retires stale activation`,()=>{
    const f=fixture(null,api.createDom);f.connect();const invoked=[];
    api.attachSemantics(f.state,()=>invoked.push(api.getLastSemanticId(f.state)));
    const peers=new Map([1,2,3,4,5].map(id=>[id,Object.assign(new Element(),{tagName:'DIV',textContent:'Theme ink '+id})]));
    api.setNativeControlPeers(f.state.canvas,peers);
    const wire=(id,parent,kind,row=-1,column=-1,focus='0')=>{
        const fields=new Array(46).fill('');fields.splice(0,9,String(id),String(parent),kind,'Name '+id,'1','0','0','180','36');
        fields[15]='20000';fields[16]='32';fields[17]=String(row);fields[18]=String(column);fields[19]='true';fields[20]=focus;fields[21]='true';return fields.join('\t');
    };
    const header=wire(2,1,'row'),title=wire(3,2,'columnheader',-1,31),row=wire(4,1,'row',19999),cell=wire(5,4,'gridcell',19999,31,'1');
    api.syncSemantics(f.state,[wire(1,0,role),header,title,row,cell].join('\n'));
    assert.equal(f.state.semanticNodes.get(5).element,peers.get(5));assert.equal(peers.get(5).textContent,'Theme ink 5');
    assert.equal(peers.get(1).getAttribute('aria-rowcount'),'20001');assert.equal(peers.get(1).getAttribute('aria-colcount'),'32');
    assert.equal(peers.get(5).getAttribute('aria-rowindex'),'20001');assert.equal(peers.get(5).getAttribute('aria-colindex'),'32');
    assert.equal(peers.get(1).getAttribute('aria-activedescendant'),peers.get(5).id);assert.equal(peers.get(4).getAttribute('aria-owns'),peers.get(5).id);
    peers.get(3).dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[3]);
    api.syncSemantics(f.state,wire(1,0,role));peers.get(3).dispatchEvent(Object.assign(new Event('click'),{detail:0}));assert.deepEqual(invoked,[3]);
    assert.equal(peers.get(1).getAttribute('aria-activedescendant')??null,null);api.dispose(f.state);
});

for (const tableRole of ['grid', 'treegrid']) test(`virtualized ${tableRole} ARIA carries hierarchy, absolute indices and unique surface IDs`, () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {});
    const row = (id, parent, role, rowIndex = -1, colIndex = -1) =>
        `${id}\t${parent}\t${role}\tInventory\t1\t0\t0\t100\t20\t\t0\t0\t0\t0\tfalse\t20000\t1000\t${rowIndex}\t${colIndex}\ttrue\t0\ttrue`;
    api.syncSemantics(f.state, [row(1, 0, tableRole), row(2, 1, 'row', 9999), row(3, 2, 'gridcell', 9999, 999)].join('\n'));
    const grid = f.state.semanticNodes.get(1).element, dataRow = f.state.semanticNodes.get(2).element, cell = f.state.semanticNodes.get(3).element;
    assert.equal(grid.getAttribute('role'), tableRole); assert.equal(grid.getAttribute('aria-rowcount'), '20001');
    assert.equal(grid.getAttribute('aria-colcount'), '1000'); assert.equal(grid.getAttribute('aria-owns'), dataRow.id);
    assert.equal(grid.getAttribute('aria-multiselectable'), 'true');
    assert.equal(dataRow.getAttribute('aria-owns'), cell.id); assert.equal(cell.getAttribute('aria-rowindex'), '10001');
    assert.equal(cell.getAttribute('aria-colindex'), '1000'); assert.equal(cell.getAttribute('aria-selected'), 'true');
    const other = fixture(); other.connect(); api.attachSemantics(other.state, () => {}); api.syncSemantics(other.state, row(1, 0, tableRole));
    assert.notEqual(grid.id, other.state.semanticNodes.get(1).element.id);
    api.syncSemantics(f.state, row(1, 0, tableRole)); assert.equal(grid.getAttribute('aria-owns'), undefined);
    api.dispose(f.state); api.dispose(other.state);
});

test('pixel scroll updates only dirty peer positions without rebuilding ARIA metadata or hierarchy', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {});
    let origin = { left: 12, top: 18, width: 100.25, height: 50.5 };
    f.state.canvas.getBoundingClientRect = () => origin;
    const row = (id, parent, role, y) => `${id}\t${parent}\t${role}\tName%20${id}\t1\t0\t${y}\t30\t10\t\t0\t0\t0\t0\tfalse\t20000\t32\t4\t2\tfalse\t0\ttrue`;
    const wire = y => [row(1, 0, 'grid', 0), row(2, 1, 'row', y), row(3, 2, 'gridcell', y)].join('\n');
    api.syncSemantics(f.state, wire(10));
    let attributeLookups = 0, styleReads = 0, styleWrites = 0;
    for (const entry of f.state.semanticNodes.values()) {
        const get = entry.attributes.get.bind(entry.attributes);
        entry.attributes.get = key => { attributeLookups++; return get(key); };
        entry.element.style = new Proxy(entry.element.style, {
            get(target, key) { styleReads++; return target[key]; },
            set(target, key, value) { styleWrites++; target[key] = value; return true; }
        });
    }
    for (let frame = 0; frame < 40; frame++) api.syncSemantics(f.state, wire(10));
    assert.equal(attributeLookups, 0); assert.equal(styleReads, 0); assert.equal(styleWrites, 0);
    api.syncSemantics(f.state, wire(9.5));
    assert.equal(attributeLookups, 0); assert.equal(styleReads, 8); assert.equal(styleWrites, 2);
    assert.equal(f.state.semanticNodes.get(3).element.style.top, '27.5px');
    origin = { left: 20, top: 40, width: 200.5, height: 101 };
    api.positionSemantics(f.state);
    assert.equal(f.state.semanticNodes.get(3).element.style.left, '20px');
    assert.equal(f.state.semanticNodes.get(3).element.style.top, '59px');
    assert.equal(f.state.semanticNodes.get(3).element.style.width, '60px');
    f.state.visible = false; api.positionSemantics(f.state);
    assert.equal(f.state.semanticNodes.get(3).element.hidden, true);
    f.state.visible = true; api.positionSemantics(f.state);
    assert.equal(f.state.semanticNodes.get(3).element.hidden, false);
    api.dispose(f.state); assert.equal(f.state.semanticNodes.size, 0); assert.equal(f.state.semanticPosition, null);
});

test('retained hierarchy refreshes for reorder, reparent, focus, recycled membership and role changes', () => {
    const f = fixture(); f.connect(); const actions = [];
    api.attachSemantics(f.state, () => actions.push(api.getLastSemanticId(f.state)));
    const row = (id, parent, role, focused = false, selected = false, index = 4) =>
        `${id}\t${parent}\t${role}\tRow%20${index}\t1\t0\t10\t30\t10\t\t0\t0\t0\t0\tfalse\t20000\t32\t${index}\t2\t${selected}\t${focused ? 1 : 0}\ttrue`;
    const grid = row(1, 0, 'grid'), a = row(2, 1, 'row'), b = row(3, 1, 'row');
    api.syncSemantics(f.state, [grid, a, b, row(4, 2, 'gridcell', true)].join('\n'));
    const peer = id => f.state.semanticNodes.get(id).element;
    const retired = peer(4);
    assert.equal(peer(1).getAttribute('aria-activedescendant'), retired.id);
    api.syncSemantics(f.state, [grid, b, a, row(4, 3, 'gridcell', false, true, 99)].join('\n'));
    assert.equal(peer(1).getAttribute('aria-owns'), `${peer(3).id} ${peer(2).id}`);
    assert.equal(peer(2).getAttribute('aria-owns'), undefined);
    assert.equal(peer(3).getAttribute('aria-owns'), retired.id);
    assert.equal(peer(1).getAttribute('aria-activedescendant'), undefined);
    assert.equal(retired.getAttribute('aria-rowindex'), '101');
    assert.equal(retired.getAttribute('aria-selected'), 'true');
    api.syncSemantics(f.state, [grid, a, row(5, 2, 'gridcell', true)].join('\n'));
    retired.dispatchEvent(new Event('click')); assert.deepEqual(actions, []);
    peer(5).dispatchEvent(new Event('click')); assert.deepEqual(actions, [5]);
    assert.equal(peer(1).getAttribute('aria-activedescendant'), peer(5).id);
    api.syncSemantics(f.state, [grid, a, row(5, 2, 'button')].join('\n'));
    assert.equal(peer(5).tagName, 'BUTTON');
    assert.equal(peer(1).getAttribute('aria-activedescendant'), undefined);
    api.syncSemantics(f.state, ''); assert.equal(f.state.semanticNodes.size, 0);
    api.dispose(f.state);
});

test('text semantic peer reports live value, selection, composition commit and stale removal', () => {
    const f = fixture(); f.connect();
    const edits = [], selections = [], focuses = [];
    api.attachSemantics(f.state, () => {},
        () => edits.push([api.getLastSemanticId(f.state), api.getLastSemanticText(f.state)]),
        () => selections.push([api.getLastSemanticId(f.state),
            api.getLastSemanticSelectionStart(f.state), api.getLastSemanticSelectionEnd(f.state)]),
        () => focuses.push(api.getLastSemanticId(f.state)));
    api.syncSemantics(f.state, '7\t0\ttextbox\tSearch\t1\t2\t3\t80\t20\tA%F0%9F%98%80B\t0\t1\t3\t3');
    const peer = f.state.semanticNodes.get(7).element;
    assert.equal(peer.tagName, 'INPUT');
    assert.equal(peer.getAttribute('aria-label'), 'Search');
    assert.equal(peer.value, 'A😀B');
    assert.equal(peer.readOnly, false);
    assert.equal(peer.selectionStart, 1);
    assert.equal(peer.selectionEnd, 3);
    peer.dispatchEvent(new Event('focus'));
    assert.deepEqual(focuses, [7]);
    peer.value = '中文';
    peer.dispatchEvent(new Event('input'));
    assert.deepEqual(edits, [[7, '中文']]);
    peer.setSelectionRange(0, 1, 'backward');
    peer.dispatchEvent(new Event('select'));
    assert.deepEqual(selections, [[7, 1, 0]]);
    peer.dispatchEvent(new Event('compositionstart'));
    peer.value = '拼音';
    peer.dispatchEvent(new Event('input'));
    assert.equal(edits.length, 1);
    peer.dispatchEvent(new Event('compositionend'));
    assert.deepEqual(edits.at(-1), [7, '拼音']);
    api.syncSemantics(f.state, '7\t0\ttextbox\tSearch\t1\t2\t3\t80\t20\t%E4%B8%AD\t1\t0\t0\t0');
    assert.equal(peer.value, '中');
    assert.equal(peer.readOnly, true);
    api.syncSemantics(f.state, '');
    peer.value = 'stale';
    peer.dispatchEvent(new Event('input'));
    assert.equal(edits.length, 2);
    api.dispose(f.state);
});
test('slotted native editor sizes in local coordinates and publishes its caret before a resize echo', () => {
    const f=fixture(null,api.createDom); f.connect();
    const selections=[];
    api.attachSemantics(f.state,()=>{},undefined,()=>selections.push([api.getLastSemanticSelectionStart(f.state),
        api.getLastSemanticSelectionEnd(f.state)]));
    const row=(width,height)=>['7','0','textbox','Scaled','1','12','16',width,height,'abcdef','0','1','1','1'].join('\t');
    api.syncSemantics(f.state,row(240,64));
    const entry=f.state.semanticNodes.get(7), editor=entry.element, slot=new Element();
    f.state.canvas.appendChild(slot);entry.domEditorSlot=slot;
    api.setNativeEditorPresentation(f.state,entry,true);
    api.positionSemantics(f.state);
    assert.equal(editor.style.width,'100%');assert.equal(editor.style.height,'100%');
    assert.equal(editor.style.left,'0px');assert.equal(editor.style.top,'0px');
    document.activeElement=editor;
    editor.setSelectionRange(2,4,'backward');
    api.syncSemantics(f.state,row(180,48));
    assert.equal(editor.selectionStart,2);assert.equal(editor.selectionEnd,4);
    editor.dispatchEvent(new Event('selectionchange'));
    assert.deepEqual(selections,[[4,2]]);
    assert.equal(document.activeElement,editor);
    assert.equal(editor.parentElement,slot);
    api.dispose(f.state);
});

test('unchanged text wire still reconciles silent DOM edits after composition ends', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {}, () => {});
    const wire = '7\t0\ttextbox\tSearch\t1\t2\t3\t80\t20\tcommitted\t0\t1\t3\t3';
    api.syncSemantics(f.state, wire);
    const peer = f.state.semanticNodes.get(7).element;
    peer.value = 'DOM preview'; peer.setSelectionRange(0, 0);
    peer.dispatchEvent(new Event('compositionstart'));
    api.syncSemantics(f.state, wire);
    assert.equal(peer.value, 'DOM preview'); assert.equal(peer.selectionStart, 0);
    peer.dispatchEvent(new Event('compositionend'));
    api.syncSemantics(f.state, wire);
    assert.equal(peer.value, 'committed'); assert.equal(peer.selectionStart, 1); assert.equal(peer.selectionEnd, 3);
    api.dispose(f.state);
});

test('semantic editor retains the surface focus lease without switching to the IME proxy', async () => {
    const f = fixture(); f.connect();
    const focusEvents = [];
    f.state.canvas.addEventListener('focus', () => focusEvents.push('focus'));
    f.state.canvas.addEventListener('blur', () => focusEvents.push('blur'));
    api.attachSemantics(f.state, () => {}, () => {}, () => {}, () => {});
    api.syncSemantics(f.state, '7\t0\ttextbox\tSearch\t1\t2\t3\t80\t20\thello\t0\t0\t0\t0');
    const peer = f.state.semanticNodes.get(7).element;
    const handle = api.attachTextInput(f.state.canvas, () => {}, () => {});
    const ime = document.body.children.find(child => child.tagName === 'TEXTAREA');
    document.activeElement=ime;assert.equal(api.ownsSemanticFocus(f.state),true,'An editor command may temporarily activate this surface\'s IME proxy.');
    document.activeElement=new Element();assert.equal(api.ownsSemanticFocus(f.state),false,'Other surfaces never grant a native focus lease.');
    document.activeElement = peer;
    ime.dispatchEvent(new Event('blur')); // Transferring from IME must not drop scene focus.
    peer.dispatchEvent(new Event('focus'));
    api.setTextCaret(f.state.canvas, true, 2, 3, 1, 10);
    assert.equal(api.requestSurfaceFocus(f.state.canvas), true);
    assert.equal(api.isSurfaceTextFocusTransfer(f.state.canvas), true);
    assert.equal(document.activeElement, peer);
    assert.deepEqual(focusEvents, ['focus']);
    document.activeElement = document.body;
    peer.dispatchEvent(new Event('blur'));
    await Promise.resolve();
    assert.deepEqual(focusEvents, ['focus', 'blur']);
    document.activeElement = peer;
    peer.dispatchEvent(new Event('focus'));
    api.syncSemantics(f.state, '');
    assert.deepEqual(focusEvents, ['focus', 'blur', 'focus', 'blur']);
    api.detachTextInput(handle);
    api.dispose(f.state);
});

test('DOM pointer press transfers editor focus before managed capture without activating the IME proxy', async () => {
    const f=fixture();f.connect();const canvas=f.state.canvas;
    canvas.setAttribute('data-mxui-dom-surface','');
    api.attachSemantics(f.state,()=>{},()=>{},()=>{},()=>{});
    api.syncSemantics(f.state,'7\t0\ttextbox\tSearch\t1\t2\t3\t80\t20\thello\t0\t0\t0\t0');
    const peer=f.state.semanticNodes.get(7).element;
    const text=api.attachTextInput(canvas,()=>{},()=>{});
    const ime=document.body.children.find(child=>child.tagName==='TEXTAREA');
    document.activeElement=peer;
    api.setTextCaret(canvas,true,2,3,1,10);
    canvas.focus=()=>{document.activeElement=canvas;peer.dispatchEvent(new Event('blur'));canvas.dispatchEvent(new Event('focus'));};
    ime.focus=()=>{throw new Error('Pointer transfer must not open the hidden IME editor.');};
    let pressed=false;
    const pointer=api.attachPointerListener(canvas,'pointerdown',()=>{pressed=true;assert.equal(document.activeElement,canvas);});
    canvas.dispatchEvent(Object.assign(new Event('pointerdown'),{pointerId:1,offsetX:30,offsetY:20}));
    await Promise.resolve();assert.equal(pressed,true);assert.equal(document.activeElement,canvas);
    api.detachListener(pointer);api.detachTextInput(text);api.dispose(f.state);
});
test('surface pointer press preserves focus handed to a popup before the browser default', () => {
    const f=fixture(); f.connect(); const canvas=f.state.canvas;
    api.setSurfaceInputState(canvas,true,true);
    canvas.focus=()=>{document.activeElement=canvas;};
    const popup=new Element(); popup.isConnected=true;
    const pointer=api.attachPointerListener(canvas,'pointerdown',()=>{
        assert.equal(document.activeElement,canvas);
        document.activeElement=popup; // The managed popup's synchronous focus handoff.
    });
    const press=Object.assign(new Event('pointerdown',{cancelable:true}),{pointerId:1,offsetX:2,offsetY:3});
    canvas.dispatchEvent(press);
    if (!press.defaultPrevented) canvas.focus(); // Browser mousedown default action.
    assert.equal(document.activeElement,popup);
    api.detachListener(pointer); api.dispose(f.state);
});

test('ordinary presses keep browser default and nonfocusable surfaces never take focus', () => {
    const f=fixture(); f.connect(); const canvas=f.state.canvas;
    const previous=new Element(); document.activeElement=previous;
    let focuses=0; canvas.focus=()=>{focuses++;document.activeElement=canvas;};
    api.setSurfaceInputState(canvas,true,false);
    const pointer=api.attachPointerListener(canvas,'pointerdown',()=>{});
    canvas.dispatchEvent(new Event('pointerdown',{cancelable:true}));
    assert.equal(focuses,0); assert.equal(document.activeElement,previous);
    api.setSurfaceInputState(canvas,true,true);
    const press=new Event('pointerdown',{cancelable:true});canvas.dispatchEvent(press);
    assert.equal(focuses,1); assert.equal(press.defaultPrevented,false);
    api.detachListener(pointer);api.dispose(f.state);
});

test('CSS logical size and fractional DPR produce independent pixel dimensions', () => {
    const f = fixture(); f.connect();
    assert.equal(f.state.canvas.style.left, '-2.5px');
    assert.equal(f.state.width, 100.25);
    assert.equal(f.state.canvas.width, 201);
    assert.equal(f.state.canvas.height, 101);
    const resets = f.state.canvas.resets;
    api.refresh(f.state);
    api.setFrame(f.state, -2.5, 3, 100.25, 50.5);
    assert.equal(f.state.canvas.resets, resets);
    window.devicePixelRatio = 1.5;
    api.refresh(f.state);
    assert.equal(f.state.canvas.width, 151);
    assert.equal(f.state.canvas.height, 76);
    api.dispose(f.state);
});
test('frame requests coalesce and canceled callbacks cannot consume a newer request', () => {
    const f = fixture(); f.connect();
    api.requestFrame(f.state); api.requestFrame(f.state);
    assert.equal(f.callbacks.size, 1);
    const old = [...f.callbacks.values()][0];
    api.cancelFrame(f.state); api.requestFrame(f.state);
    old(0);
    assert.equal(f.frames(), 0);
    assert.equal(f.callbacks.size, 1);
    f.tick();
    assert.equal(f.frames(), 1);
    assert.equal(f.callbacks.size, 0);
    api.dispose(f.state);
});
test('state callback failure during RAF releases pending request and permits the next frame', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect();
    const changed = f.state.changed;
    const expected = new Error('state callback failed');
    f.state.changed = () => { throw expected; };
    api.requestFrame(f.state);
    window.devicePixelRatio = 1.5;
    assert.throws(() => f.tick(), error => error === expected);
    assert.equal(f.state.raf, null);
    assert.equal(api.getDiagnostics().pendingFrames, before.pendingFrames);
    f.state.changed = changed;
    api.requestFrame(f.state);
    f.tick();
    assert.equal(f.frames(), 1);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('failed RAF refresh preserves a newer request made by the state callback', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect();
    const changed = f.state.changed;
    const expected = new Error('state callback failed');
    f.state.changed = () => {
        api.cancelFrame(f.state);
        api.requestFrame(f.state);
        throw expected;
    };
    api.requestFrame(f.state);
    window.devicePixelRatio = 1.5;
    assert.throws(() => f.tick(), error => error === expected);
    assert.equal(f.callbacks.size, 1);
    assert.notEqual(f.state.raf, null);
    assert.equal(api.getDiagnostics().pendingFrames, before.pendingFrames + 1);
    f.state.changed = changed;
    f.tick();
    assert.equal(f.frames(), 1);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('late frame failure reports once, cancels a queued continuation and requires explicit recovery', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect();
    const frame = f.state.frame;
    const expected = new Error('frame callback failed');
    const changes = f.changes();
    f.state.frame = () => { api.requestFrame(f.state); throw expected; };
    api.requestFrame(f.state);
    f.tick();
    assert.equal(f.state.frameError, expected.message);
    assert.equal(f.changes(), changes + 1);
    api.requestFrame(f.state);
    assert.equal(f.callbacks.size, 0);
    assert.equal(f.state.raf, null);
    assert.equal(api.getDiagnostics().pendingFrames, before.pendingFrames);
    f.state.frameError = null; // Explicit host recovery clears the failure.
    f.state.frame = frame;
    api.requestFrame(f.state);
    f.tick();
    assert.equal(f.frames(), 1);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('hidden document cancels pending frames and restoration notifies', () => {
    const f = fixture(); f.connect(); api.requestFrame(f.state);
    document.hidden = true; api.refresh(f.state);
    assert.equal(f.state.visible, false);
    assert.equal(f.callbacks.size, 0);
    const count = f.changes();
    document.hidden = false; api.refresh(f.state);
    assert.equal(f.state.visible, true);
    assert.equal(f.changes(), count + 1);
    api.dispose(f.state);
});
test('visibility loss inside a RAF callback decrements the pending count once', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect(); api.requestFrame(f.state);
    document.hidden = true;
    f.tick();
    assert.equal(f.frames(), 0);
    assert.equal(api.getDiagnostics().pendingFrames, before.pendingFrames);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});
test('ancestor display changes pause without changing surface generation', () => {
    const f = fixture(); f.connect();
    const parent = new Element(); f.state.canvas.parentElement = parent;
    parent.style.display = 'none'; api.refresh(f.state);
    assert.equal(f.state.visible, false);
    parent.style.display = 'block'; api.refresh(f.state);
    assert.equal(f.state.visible, true);
    assert.equal(f.state.generation, 1);
    api.dispose(f.state);
});
test('detach and reattach increments generation', () => {
    const f = fixture(); f.connect();
    f.state.canvas.isConnected = false; api.refresh(f.state);
    assert.equal(f.state.available, false);
    f.state.canvas.isConnected = true; api.refresh(f.state);
    assert.equal(f.state.generation, 2);
    api.dispose(f.state);
});
test('WebGL context loss cancels frames and restoration increases generation', () => {
    const f = fixture(); f.connect(); api.requestFrame(f.state);
    const event = new Event('webglcontextlost', { cancelable: true });
    f.state.canvas.dispatchEvent(event);
    assert.equal(event.defaultPrevented, true);
    assert.equal(f.state.available, false);
    assert.equal(f.callbacks.size, 0);
    f.state.canvas.dispatchEvent(new Event('webglcontextrestored'));
    assert.equal(f.state.generation, 2);
    assert.equal(f.state.available, true);
    api.dispose(f.state);
});
test('zero-sized surfaces do not request frames', () => {
    const f = fixture(); f.connect();
    api.setFrame(f.state, 0, 0, 0, 10); api.requestFrame(f.state);
    assert.equal(f.callbacks.size, 0);
    api.dispose(f.state);
});
test('dispose notifies before removal and stops queued observers and frames', async () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect(); api.requestFrame(f.state);
    assert.equal(api.getDiagnostics().pendingFrames, before.pendingFrames + 1);
    const old = [...f.callbacks.values()][0];
    f.state.mutations.callback();
    let attachedDuringDetach = false;
    f.state.changed = () => { attachedDuringDetach = f.state.canvas.isConnected; };
    api.dispose(f.state); api.dispose(f.state);
    old(0); await Promise.resolve();
    assert.equal(attachedDuringDetach, true);
    assert.equal(f.frames(), 0);
    assert.equal(f.state.resize.disconnected, true);
    assert.equal(f.state.mutations.disconnected, true);
    assert.equal(f.state.canvas.isConnected, false);
    assert.deepEqual(api.getDiagnostics(), before);
});

for (const expected of [new Error('detach failed'), undefined]) {
    test(`dispose survives reentry and a throwing detach callback (${String(expected)})`, async () => {
        const before = api.getDiagnostics();
        const f = fixture(); f.connect(); api.requestFrame(f.state);
        const queued = [...f.callbacks.values()][0];
        let calls = 0;
        f.state.changed = () => {
            calls++;
            assert.equal(f.state.canvas.isConnected, true);
            assert.equal(f.state.available, false);
            api.dispose(f.state);
            api.requestFrame(f.state);
            throw expected;
        };
        let thrown = false;
        try { api.dispose(f.state); }
        catch (error) { thrown = true; assert.equal(error, expected); }
        assert.equal(thrown, true);
        api.dispose(f.state);
        queued(0);
        f.state.mutations.callback();
        f.state.onDpr();
        await Promise.resolve();
        assert.equal(calls, 1);
        assert.equal(f.frames(), 0);
        assert.equal(f.callbacks.size, 0);
        assert.equal(f.state.resize.disconnected, true);
        assert.equal(f.state.mutations.disconnected, true);
        assert.equal(f.state.canvas.isConnected, false);
        assert.equal(f.state.changed, null);
        assert.equal(f.state.frame, null);
        assert.deepEqual(api.getDiagnostics(), before);
    });
}

test('dispose attempts later cleanup after observer failure and retains the first error', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect(); api.requestFrame(f.state);
    const expected = new Error('detach failed');
    f.state.changed = () => { throw expected; };
    let attempts = 0;
    f.state.resize.disconnect = () => { attempts++; throw new Error('disconnect failed'); };
    assert.throws(() => api.dispose(f.state), error => error === expected);
    assert.equal(f.state.mutations.disconnected, true);
    assert.equal(f.state.canvas.isConnected, false);
    assert.equal(f.state.changed, null);
    assert.equal(f.state.frame, null);
    assert.equal(f.callbacks.size, 0);
    assert.deepEqual(api.getDiagnostics(), { ...before, activeObservers: before.activeObservers + 1 });
    api.dispose(f.state);
    assert.equal(attempts, 1); // Failed native release is reported, not silently counted as successful.
});

for (const stage of ['resize constructor', 'resize observe', 'mutation constructor', 'mutation observe', 'window listener', 'DPR query', 'canvas listener']) {
    test(`creation failure rolls back acquired resources: ${stage}`, async () => {
        const before = api.getDiagnostics();
        const expected = new Error(stage);
        const observers = [];
        let attached = 0;
        const track = (target, fail) => {
            const add = target.addEventListener.bind(target);
            const remove = target.removeEventListener.bind(target);
            const listeners = new Set();
            target.addEventListener = (name, fn) => {
                add(name, fn); listeners.add(name); attached++;
                if (fail) { fail = false; throw expected; }
            };
            target.removeEventListener = (name, fn) => {
                remove(name, fn);
                if (listeners.delete(name)) attached--;
            };
            return target;
        };
        assert.throws(() => fixture(() => {
            const Observer = globalThis.ResizeObserver;
            const observerType = kind => class extends Observer {
                constructor(fn) {
                    if (stage === `${kind} constructor`) throw expected;
                    super(fn); observers.push(this);
                }
                observe() { if (stage === `${kind} observe`) throw expected; }
            };
            globalThis.ResizeObserver = observerType('resize');
            globalThis.MutationObserver = observerType('mutation');
            track(document, false);
            track(window, stage === 'window listener');
            document.createElement = () => track(new Element(), stage === 'canvas listener');
            window.matchMedia = () => {
                if (stage === 'DPR query') throw expected;
                return track(new EventTarget(), false);
            };
        }), error => error === expected);
        assert.equal(attached, 0);
        for (const observer of observers) {
            assert.equal(observer.disconnected, true);
            observer.callback(); // Queued callbacks must not touch the failed host.
        }
        await Promise.resolve();
        assert.deepEqual(api.getDiagnostics(), before);
        const retry = fixture(); retry.connect(); api.dispose(retry.state);
        assert.deepEqual(api.getDiagnostics(), before);
    });
}

test('creation rollback continues after disconnect failure without hiding the original error', () => {
    const before = api.getDiagnostics();
    const expected = new Error('mutation observe failed');
    let resizeReleased = false;
    assert.throws(() => fixture(() => {
        const Observer = globalThis.ResizeObserver;
        globalThis.ResizeObserver = class extends Observer {
            disconnect() { resizeReleased = true; super.disconnect(); }
        };
        globalThis.MutationObserver = class extends Observer {
            observe() { throw expected; }
            disconnect() { throw new Error('disconnect failed'); }
        };
    }), error => error === expected);
    assert.equal(resizeReleased, true);
    assert.deepEqual(api.getDiagnostics(), { ...before, activeObservers: before.activeObservers + 1 });
});

test('RAF registration failure leaves no pending marker and a later request succeeds', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect();
    const request = window.requestAnimationFrame;
    const expected = new Error('RAF registration failed');
    window.requestAnimationFrame = () => { throw expected; };
    assert.throws(() => api.requestFrame(f.state), error => error === expected);
    assert.equal(f.state.raf, null);
    assert.equal(f.callbacks.size, 0);
    assert.equal(api.getDiagnostics().pendingFrames, before.pendingFrames);
    window.requestAnimationFrame = request;
    api.requestFrame(f.state); f.tick();
    assert.equal(f.frames(), 1);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('late RAF after cancellation failure cannot consume a replacement', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect(); api.requestFrame(f.state);
    const cancel = window.cancelAnimationFrame;
    const expected = new Error('cancel failed');
    window.cancelAnimationFrame = () => { throw expected; };
    assert.throws(() => api.cancelFrame(f.state), error => error === expected);
    assert.equal(f.state.raf, null);
    assert.equal(api.getDiagnostics().pendingFrames, before.pendingFrames);
    window.cancelAnimationFrame = cancel;
    api.requestFrame(f.state);
    const current = f.state.raf;
    f.tick(); // Delivers the old callback which the failed cancellation left queued.
    assert.equal(f.frames(), 0);
    assert.equal(f.state.raf, current);
    assert.equal(api.getDiagnostics().pendingFrames, before.pendingFrames + 1);
    f.tick();
    assert.equal(f.frames(), 1);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('reused native RAF ID does not make an old callback current', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect();
    const callbacks = [];
    window.requestAnimationFrame = callback => { callbacks.push(callback); return 7; };
    window.cancelAnimationFrame = () => {};
    api.requestFrame(f.state); api.cancelFrame(f.state); api.requestFrame(f.state);
    callbacks[0](0);
    assert.equal(f.frames(), 0);
    assert.equal(f.state.raf, 7);
    callbacks[1](0);
    assert.equal(f.frames(), 1);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('callback from a detached surface cannot consume its new generation request', () => {
    const before = api.getDiagnostics();
    const f = fixture(); f.connect(); api.requestFrame(f.state);
    const old = [...f.callbacks.values()][0];
    const generation = f.state.generation;
    f.state.canvas.isConnected = false; api.refresh(f.state);
    f.state.canvas.isConnected = true; api.refresh(f.state);
    assert.equal(f.state.generation, generation + 1);
    api.requestFrame(f.state);
    const current = f.state.raf;
    old(0);
    assert.equal(f.frames(), 0);
    assert.equal(f.state.raf, current);
    f.tick();
    assert.equal(f.frames(), 1);
    api.dispose(f.state);
    assert.deepEqual(api.getDiagnostics(), before);
});

test('external backing owner receives DPR dimensions without assigning transferred canvas attributes', () => {
    const f=fixture();f.connect();const canvas=f.state.canvas,calls=[];
    const width=canvas.width,height=canvas.height;
    Object.defineProperty(canvas,'width',{get:()=>width,set:()=>{throw Error('transferred width');}});
    Object.defineProperty(canvas,'height',{get:()=>height,set:()=>{throw Error('transferred height');}});
    api.setExternalBackingStore(canvas,(w,h)=>calls.push([w,h]));
    window.devicePixelRatio=1.5;api.setFrame(f.state,0,0,101,67);
    assert.deepEqual(calls.at(-1),[152,101]);
    assert.equal(f.state.pixelWidth,152);assert.equal(f.state.pixelHeight,101);
    api.dispose(f.state);
});


test('range peers expose native values, reject readonly keyboard writes and retire callbacks', () => {
    const f = fixture(); f.connect(); const actions = [];
    api.attachSemantics(f.state, () => {}, null, null, null, () => actions.push([api.getLastSemanticId(f.state), api.getLastSemanticPattern(f.state), api.getLastSemanticPatternValue(f.state)]));
    const row = (value, readonly = '0', hasValue = '1') => ['1','0','slider','Volume','1','0','0','100','20','','0','0','0','0','false','-1','-1','-1','-1','false','0','false','0','0','0','100',String(value),'5',readonly,hasValue,'','0','-1','-1','0','0'].join('\t');
    api.syncSemantics(f.state, row(25)); const peer = f.state.semanticNodes.get(1).element;
    assert.equal(peer.type, 'range'); assert.equal(peer.getAttribute('aria-valuenow'), '25'); assert.equal(peer.getAttribute('aria-valuemin'), '0'); assert.equal(peer.getAttribute('aria-label'), 'Volume');
    peer.dispatchEvent(Object.assign(new Event('keydown', { cancelable: true }), { key: 'ArrowRight' })); assert.deepEqual(actions.pop(), [1,'range',30]);
    peer.value = '40'; peer.dispatchEvent(new Event('input')); assert.deepEqual(actions.pop(), [1,'range',40]);
    api.syncSemantics(f.state, row(40,'1')); assert.equal(peer.getAttribute('aria-readonly'), 'true'); assert.equal(peer.disabled, true);
    peer.dispatchEvent(Object.assign(new Event('keydown'), { key: 'ArrowRight' })); assert.equal(actions.length,0);
    api.syncSemantics(f.state, row(40,'1','0')); assert.equal(peer.getAttribute('aria-valuenow'), undefined);
    api.syncSemantics(f.state, ''); peer.dispatchEvent(new Event('input')); assert.equal(actions.length,0); api.dispose(f.state);
});

test('tree selection and disclosure publish independent ARIA states with active descendant ownership', () => {
    const f = fixture(); f.connect(); const actions = [];
    api.attachSemantics(f.state, () => {}, null, null, null, () => actions.push([api.getLastSemanticId(f.state), api.getLastSemanticPattern(f.state), api.getLastSemanticPatternValue(f.state)]));
    const row = (id,parent,role,expanded='',selected='false',focused='0',owner='0',index='-1',count='-1',selection='0') => [String(id),String(parent),role,'Tree','1','0','0','100','20','','0','0','0','0','false','-1','-1','-1','-1',selected,focused,'false','0','0','','','','','0','0',expanded,owner,index,count,selection,'0'].join('\t');
    const root = row(1,0,'tree','','false','0','0','-1','5000','1');
    api.syncSemantics(f.state,[root,row(2,1,'treeitem','false','true','1','1','2999')].join('\n'));
    const parent = f.state.semanticNodes.get(1).element, peer = f.state.semanticNodes.get(2).element;
    assert.equal(parent.getAttribute('role'),'tree'); assert.equal(peer.getAttribute('aria-expanded'),'false'); assert.equal(peer.getAttribute('aria-selected'),'true');
    assert.equal(peer.getAttribute('aria-posinset'),'3000'); assert.equal(peer.getAttribute('aria-setsize'),'5000'); assert.equal(parent.getAttribute('aria-activedescendant'),peer.id);
    peer.dispatchEvent(Object.assign(new Event('keydown'),{key:'ArrowRight'})); assert.deepEqual(actions.pop(),[2,'expand',1]);
    peer.dispatchEvent(Object.assign(new Event('keydown'),{key:'Enter'})); assert.deepEqual(actions.pop(),[2,'select',1]);
    api.syncSemantics(f.state,[root,row(2,1,'treeitem','','false','0','1','2999')].join('\n'));
    assert.equal(peer.getAttribute('aria-expanded'),undefined); assert.equal(peer.getAttribute('aria-selected'),'false'); assert.equal(parent.getAttribute('aria-activedescendant'),undefined);
    api.dispose(f.state);
});

test('scalar combobox values keep their independent label and readonly state across updates and removal', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {});
    const row = value => {
        const fields = new Array(43).fill('');
        fields.splice(0, 9, '17', '0', 'combobox', encodeURIComponent('地区'), '1', '0', '0', '300', '32');
        if (value !== null) fields.push('1', encodeURIComponent(value), '1');
        return fields.join('\t');
    };
    api.syncSemantics(f.state, row('杭州😀')); const peer = f.state.semanticNodes.get(17).element;
    assert.equal(peer.getAttribute('role'), 'combobox'); assert.equal(peer.getAttribute('aria-label'), '地区');
    assert.equal(peer.getAttribute('aria-readonly'), 'true'); assert.equal(peer.textContent, '杭州😀');
    assert.notEqual(peer.tagName, 'INPUT');
    api.syncSemantics(f.state, row('')); assert.equal(peer.textContent, ''); assert.equal(peer.getAttribute('aria-label'), '地区');
    api.syncSemantics(f.state, row(null)); assert.equal(peer.getAttribute('aria-label'), undefined);
    assert.equal(peer.getAttribute('aria-readonly'), undefined); assert.equal(peer.textContent, '地区');
    api.dispose(f.state);
});

test('closed picker publishes a selected logical option and retires it when cleared', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {});
    const owner = new Array(43).fill('');
    owner.splice(0, 9, '1', '0', 'combobox', 'Region', '1', '0', '0', '320', '32');
    owner[30] = 'false'; owner[33] = '1'; owner[34] = '1'; owner.push('1', 'Hangzhou', '1');
    const item = new Array(43).fill('');
    item.splice(0, 9, '2', '1', 'option', 'Hangzhou', '1', '0', '0', '0', '0');
    item[19] = 'true'; item[31] = '1'; item[32] = '0'; item[39] = '1';
    api.syncSemantics(f.state, [owner.join('\t'), item.join('\t')].join('\n'));
    const combo = f.state.semanticNodes.get(1).element, option = f.state.semanticNodes.get(2).element;
    assert.equal(combo.getAttribute('aria-expanded'), 'false'); assert.equal(option.getAttribute('aria-selected'), 'true');
    assert.equal(option.getAttribute('role'), 'option'); assert.equal(combo.getAttribute('aria-owns'), option.id);
    owner[33] = '0'; owner[44] = '';
    api.syncSemantics(f.state, owner.join('\t'));
    assert.equal(f.state.semanticNodes.has(2), false); assert.equal(combo.getAttribute('aria-expanded'), 'false');
    api.dispose(f.state);
});

test('combobox and scroll region keep roles and send guarded expansion or scroll actions', () => {
    const f=fixture(); f.connect(); const actions=[];
    api.attachSemantics(f.state,()=>{},null,null,null,()=>actions.push([api.getLastSemanticId(f.state),api.getLastSemanticPattern(f.state),api.getLastSemanticPatternValue(f.state)]));
    const row=(id,role,enabled='1',expanded='')=>[String(id),'0',role,'Choose',enabled,'0','0','100','20','','0','0','0','0','false','-1','-1','-1','-1','false','0','false','0','0','','','','','0','0',expanded,'0','-1','-1','0','0'].join('\t');
    api.syncSemantics(f.state,[row(1,'combobox','1','false'),row(2,'region')].join('\n'));
    const combo=f.state.semanticNodes.get(1).element,scroll=f.state.semanticNodes.get(2).element;
    assert.equal(combo.getAttribute('role'),'combobox');assert.equal(combo.getAttribute('aria-expanded'),'false');assert.equal(scroll.getAttribute('role'),'region');
    combo.dispatchEvent(Object.assign(new Event('keydown'),{key:'ArrowDown'}));assert.deepEqual(actions.pop(),[1,'expand',1]);
    combo.dispatchEvent(Object.assign(new Event('keydown'),{key:'Escape'}));assert.deepEqual(actions.pop(),[1,'expand',0]);
    scroll.dispatchEvent(Object.assign(new Event('keydown'),{key:'PageDown'}));assert.deepEqual(actions.pop(),[2,'scroll',1]);
    api.syncSemantics(f.state,[row(1,'combobox','0','false'),row(2,'region','0')].join('\n'));
    combo.dispatchEvent(Object.assign(new Event('keydown'),{key:'ArrowDown'}));scroll.dispatchEvent(Object.assign(new Event('keydown'),{key:'PageUp'}));assert.equal(actions.length,0);
    api.dispose(f.state);combo.dispatchEvent(Object.assign(new Event('keydown'),{key:'ArrowDown'}));assert.equal(actions.length,0);
});

test('tree rows use sibling position and level independently of their flattened index', () => {
    const f = fixture(); f.connect(); api.attachSemantics(f.state, () => {}, null, null, null, () => {});
    const row = (id,parent,role,owner,index,count,level,position,size) => [id,parent,role,'Tree','1','0','0','100','20','','0','0','0','0','false','-1','-1','-1','-1','false','0','false','0','0','','','','','0','0','',owner,index,count,role==='tree'?'1':'0','0',level,position,size].join('\t');
    api.syncSemantics(f.state,[row(1,0,'tree',0,-1,5000,0,0,0),row(2,1,'treeitem',1,2999,-1,2,3,10)].join('\n'));
    const peer=f.state.semanticNodes.get(2).element;
    assert.equal(peer.getAttribute('aria-level'),'2'); assert.equal(peer.getAttribute('aria-posinset'),'3'); assert.equal(peer.getAttribute('aria-setsize'),'10');
    api.dispose(f.state);
});
