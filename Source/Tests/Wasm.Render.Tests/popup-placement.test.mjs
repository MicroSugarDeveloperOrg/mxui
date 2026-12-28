import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
const source=await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js',import.meta.url),'utf8');
const api=await import('data:text/javascript;base64,'+Buffer.from(source).toString('base64'));
function fixture(fail=false) {
    const events=new Map(), frames=new Map(); let serial=0, disconnected=0;
    globalThis.window={addEventListener(type,handler){if(fail&&type==='scroll')throw new Error('registration failed');events.set(type,handler);},removeEventListener(type){events.delete(type);}};
    globalThis.requestAnimationFrame=callback=>{const id=++serial;frames.set(id,callback);return id;};
    globalThis.cancelAnimationFrame=id=>frames.delete(id);
    globalThis.ResizeObserver=class {constructor(callback){this.callback=callback;}observe(){}disconnect(){disconnected++;}};
    const popup={isConnected:true,rect:{x:-120,y:240,width:200,height:180},getBoundingClientRect(){return this.rect;}};
    const anchor={...popup,rect:{x:0,y:200,width:80,height:40}};
    return {events,frames,popup,anchor,get disconnected(){return disconnected;},flush(){const pending=[...frames.values()];frames.clear();for(const frame of pending)frame();}};
}
test('geometry notifications are coalesced, compare actual DOM rectangles and stop while idle',()=>{
    const f=fixture();let count=0;const id=api.watchPopupGeometry(f.popup,f.anchor,()=>count++);
    f.events.get('resize')();f.events.get('scroll')();assert.equal(f.frames.size,1);f.flush();assert.equal(count,1);assert.equal(f.frames.size,0);
    f.events.get('resize')();f.flush();assert.equal(count,1);
    f.popup.rect.y=10;f.events.get('scroll')();f.flush();assert.equal(count,2);
    api.unwatchPopupGeometry(id);assert.equal(f.events.size,0);assert.equal(f.disconnected,1);
});
test('closing cancels queued callbacks and repeated close is harmless',()=>{
    const f=fixture();let count=0;const id=api.watchPopupGeometry(f.popup,f.anchor,()=>count++);
    const queued=[...f.frames.values()][0];api.unwatchPopupGeometry(id);api.unwatchPopupGeometry(id);queued();
    assert.equal(count,0);assert.equal(f.frames.size,0);assert.equal(f.events.size,0);assert.equal(f.disconnected,1);
});
test('partial observer registration rolls back every acquired resource',()=>{
    const f=fixture(true);assert.throws(()=>api.watchPopupGeometry(f.popup,f.anchor,()=>{}),/registration failed/);
    assert.equal(f.events.size,0);assert.equal(f.frames.size,0);assert.equal(f.disconnected,1);
});


test('popup viewport uses visible document coordinates instead of OS screen dimensions',()=>{
    const f=fixture();globalThis.document={documentElement:{clientWidth:1280,clientHeight:720}};
    Object.assign(window,{scrollX:40,scrollY:300,screen:{availWidth:2560,availHeight:1440}});
    assert.deepEqual(api.getPopupViewportRect(),[40,300,1280,720]);
    const events=new Map();window.visualViewport={offsetLeft:12,offsetTop:80,width:390,height:500,
        addEventListener:(name,callback)=>events.set(name,callback),removeEventListener:name=>events.delete(name)};
    assert.deepEqual(api.getPopupViewportRect(),[52,380,390,500]);
    let changes=0;const handle=api.watchPopupGeometry(f.popup,f.anchor,()=>changes++);f.flush();
    assert.equal(events.size,2);events.get('resize')();events.get('scroll')();assert.equal(f.frames.size,1);
    f.anchor.rect.y=180;f.flush();assert.equal(changes,2);
    api.unwatchPopupGeometry(handle);assert.equal(events.size,0);assert.equal(f.frames.size,0);
});
