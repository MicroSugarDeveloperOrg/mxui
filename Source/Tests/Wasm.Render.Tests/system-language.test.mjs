import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
let serial=0;
async function fixture(fail=false) {
    function surface(){const events=new Map();return {events,
        addEventListener(name,handler){if(fail&&name==='pageshow')throw new Error('registration failed');if(!events.has(name))events.set(name,new Set());events.get(name).add(handler);},
        removeEventListener(name,handler){events.get(name)?.delete(handler);},
        emit(name){for(const handler of [...(events.get(name)||[])])handler();},count(){return [...events.values()].reduce((sum,set)=>sum+set.size,0);}};}
    globalThis.window=surface();globalThis.document=surface();document.visibilityState='visible';
    Object.defineProperty(globalThis,'navigator',{configurable:true,value:{language:'en-US',languages:['zh-CN','en-US']}});
    const api=await import('data:text/javascript;base64,'+Buffer.from(source+`\n// language-${++serial}`).toString('base64'));
    return {api,window:globalThis.window,document:globalThis.document};
}
test('reads browser UI preference and observes live change plus foreground recovery',async()=>{
    const f=await fixture();assert.equal(f.api.getSystemLanguage(),'zh-CN');let notifications=0;
    const id=f.api.watchSystemLanguage(()=>notifications++);assert.equal(notifications,0);
    navigator.languages=['fr-FR'];f.window.emit('languagechange');assert.equal(notifications,1);assert.equal(f.api.getSystemLanguage(),'fr-FR');
    f.document.visibilityState='hidden';f.document.emit('visibilitychange');assert.equal(notifications,1);
    f.document.visibilityState='visible';f.document.emit('visibilitychange');f.window.emit('pageshow');assert.equal(notifications,3);
    f.api.unwatchSystemLanguage(id);assert.equal(f.window.count()+f.document.count(),0);
});
test('leases are independent and disposed queued callbacks cannot call managed code',async()=>{
    const f=await fixture();let first=0,second=0;const a=f.api.watchSystemLanguage(()=>first++),b=f.api.watchSystemLanguage(()=>second++);
    const queued=[...f.window.events.get('languagechange')][0];f.api.unwatchSystemLanguage(a);queued();f.window.emit('languagechange');assert.equal(first,0);assert.equal(second,1);
    f.api.unwatchSystemLanguage(a);f.api.unwatchSystemLanguage(b);assert.equal(f.window.count()+f.document.count(),0);
});
test('partial registration is rolled back',async()=>{
    const f=await fixture(true);assert.throws(()=>f.api.watchSystemLanguage(()=>{}),/registration failed/);assert.equal(f.window.count()+f.document.count(),0);
});
