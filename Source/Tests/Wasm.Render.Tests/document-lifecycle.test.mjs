import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
const source=await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js',import.meta.url),'utf8');
let serial=0;
async function fixture() {
    const listeners=new Map();
    globalThis.window={addEventListener(type,handler){listeners.set(type,handler);},
        removeEventListener(type,handler){if(listeners.get(type)===handler)listeners.delete(type);}};
    const api=await import('data:text/javascript;base64,'+Buffer.from(source+`\n// ${++serial}`).toString('base64'));
    return {api,listeners};
}

test('cached pagehide retains the app; final discard releases its listener and closes once',async()=>{
    const {api,listeners}=await fixture();let closes=0;
    api.onDocumentDiscard(()=>closes++);const handler=listeners.get('pagehide');
    handler({persisted:true});assert.equal(closes,0);assert.equal(listeners.size,1);
    handler({persisted:false});assert.equal(closes,1);assert.equal(listeners.size,0);
    handler({persisted:false});assert.equal(closes,1);
});

test('cancelable beforeunload never shuts down a still-live document',async()=>{
    const {api,listeners}=await fixture();let closes=0;
    api.onDocumentDiscard(()=>closes++);
    assert.equal(listeners.has('beforeunload'),false);assert.equal(closes,0);
    listeners.get('pagehide')({persisted:false});assert.equal(closes,1);
});

test('throwing and reentrant shutdown cannot retain the listener or close twice',async()=>{
    const {api,listeners}=await fixture();let closes=0,handler;
    const failure=new Error('shutdown');
    api.onDocumentDiscard(()=>{closes++;handler({persisted:false});throw failure;});
    handler=listeners.get('pagehide');
    assert.throws(()=>handler({persisted:false}),error=>error===failure);
    assert.equal(closes,1);assert.equal(listeners.size,0);
    assert.doesNotThrow(()=>handler({persisted:false}));
});

test('explicit unsubscribe removes pending document disposal',async()=>{
    const {api,listeners}=await fixture();
    const handle=api.onDocumentDiscard(()=>assert.fail('Unsubscribed callback'));
    api.off(handle);api.off(handle);assert.equal(listeners.size,0);
});
