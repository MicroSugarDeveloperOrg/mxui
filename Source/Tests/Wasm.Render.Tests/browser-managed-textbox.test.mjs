import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve,sep,extname} from 'node:path';
import test from 'node:test';
let playwright;
try { playwright=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}
// Build RenderSurface.Wasm first and pass its staticwebassets.runtime.json path.
test('managed DrawingTextBox edits multiline text in all three Wasm drawing modes',
 {skip:!playwright || !process.env.MXUI_WASM_ASSET_MANIFEST, timeout:180000}, async()=>{
const {chromium}=playwright;
const manifest=JSON.parse(await readFile(process.env.MXUI_WASM_ASSET_MANIFEST,'utf8'));
const server=createServer(async(req,res)=>{
  try {
    let path=new URL(req.url,'http://localhost').pathname;
    if(path==='/favicon.ico'){res.statusCode=204;res.end();return;}
    if(path==='/')path='/index.html';
    let entry=manifest.Root;
    for(const part of path.slice(1).split('/'))entry=entry?.Children?.[part];
    if(!entry?.Asset)throw new Error('missing');
    const root=resolve(manifest.ContentRoots[entry.Asset.ContentRootIndex]);
    const file=resolve(root,entry.Asset.SubPath);
    if(!file.startsWith(root+sep))throw new Error('outside root');
    res.setHeader('Content-Type',({'.js':'text/javascript','.json':'application/json','.html':'text/html','.wasm':'application/wasm'})[extname(file)]||'application/octet-stream');
    res.setHeader('Cross-Origin-Opener-Policy','same-origin');res.setHeader('Cross-Origin-Embedder-Policy','require-corp');
    res.end(await readFile(file));
  }catch{res.statusCode=404;res.end();}
});
await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
const browser=await chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
try{
 for(const mode of ['software','gpu','skia-gpu']){
  const page=await browser.newPage({viewport:{width:1400,height:950},deviceScaleFactor:1.5});
  const errors=[];page.on('pageerror',error=>errors.push(String(error)));
  page.on('console',message=>{if(message.type()==='error') errors.push(message.text());});
  await page.goto(`http://127.0.0.1:${server.address().port}/?mxuiDrawing=${mode}&mxuiPerformance=1`);
  await page.waitForFunction(()=>document.querySelector('canvas')&&[...document.querySelectorAll('button')].some(button=>button.textContent.includes('Input 输入框')),undefined,{timeout:90000});
  const button=page.getByRole('button',{name:'数据录入 / Input 输入框',exact:true}).first();
  await button.click();
  await page.waitForFunction(()=>[...document.querySelectorAll('textarea[aria-multiline=true]')].some(element=>element.value.includes('\n')),undefined,{timeout:30000});
  const editor=page.locator('textarea[aria-multiline=true]');
  if(await editor.count()!==1)throw new Error('Expected the gallery multiline editor.');
  const original=await editor.inputValue();
  const bounds=await editor.boundingBox();
  if(!bounds||bounds.width<=0||bounds.height<=0)throw new Error('Multiline editor has no drawing bounds.');
  // Hit the painted editor. Its semantic peer is transparent and must not own
  // these key events; the surface IME proxy dispatches them to managed editing.
  await page.mouse.click(bounds.x+20,bounds.y+20);
  await page.waitForFunction(()=>document.activeElement?.getAttribute('aria-label')==='Drawing text input',undefined,{timeout:10000});
  const valueIs=async expected=>page.waitForFunction(value=>document.querySelector('textarea[aria-multiline=true]')?.value===value,expected,{timeout:10000}).catch(async error=>{console.log(mode,'value mismatch',await editor.evaluate(e=>({actual:e.value,selection:[e.selectionStart,e.selectionEnd]})),{expected,errors});throw error;});
  const selectionIs=async(start,end=start)=>page.waitForFunction(([start,end])=>{
    const e=document.querySelector('textarea[aria-multiline=true]');return e?.selectionStart===start&&e.selectionEnd===end;
  },[start,end],{timeout:10000});
  await page.keyboard.press('Control+End');await selectionIs(original.length);
  await page.keyboard.press('Enter');await valueIs(original+'\n');
  await page.keyboard.insertText('浏览器多行验证');await valueIs(original+'\n浏览器多行验证');
  await page.keyboard.press('ArrowUp');await page.keyboard.press('Home');
  await selectionIs(original.lastIndexOf('\n')+1);
  await page.setViewportSize({width:850,height:950});
  const mixed='A אב - גד Z\nA \u202eXX \u202d'+ 'abc def '.repeat(38)+'\u202c YY\u202c Z\n'+
    'A \u2068'+' '.repeat(170)+'אב\u2069 B\n😀e\u0301';
  await page.keyboard.press('Control+A');await selectionIs(0,(await editor.inputValue()).length);await page.keyboard.insertText(mixed);await valueIs(mixed);
  await page.keyboard.press('Control+Home');await selectionIs(0);
  const positions=[];
  for(let i=0;i<12;i++) {
    const before=await editor.evaluate(e=>{const b=document.querySelector('textarea[aria-label="Drawing text input"]').getBoundingClientRect();return [e.selectionStart,e.selectionEnd,b.x,b.y];});
    await page.keyboard.press('ArrowRight');
    await page.waitForFunction(before=>{
      const e=document.querySelector('textarea[aria-multiline=true]');const b=document.querySelector('textarea[aria-label="Drawing text input"]').getBoundingClientRect();return e.selectionStart!==before[0]||e.selectionEnd!==before[1]||b.x!==before[2]||b.y!==before[3];
    },before,{timeout:10000}).catch(async error=>{console.log(mode,'arrow stalled',i,positions,before,await page.locator('textarea[aria-label="Drawing text input"]').boundingBox(),await editor.evaluate(e=>({selection:[e.selectionStart,e.selectionEnd],length:e.value.length})),await page.evaluate(()=>({active:document.activeElement?.getAttribute('aria-label'),error:document.getElementById('error-display')?.textContent})),errors);throw error;});
    positions.push(await editor.evaluate(e=>e.selectionStart));
  }
  if(!positions.some((value,i)=>i>0&&value<positions[i-1]))throw new Error('RTL arrows did not follow visual order: '+positions);
  // Cross soft wraps under carried override/isolate state through managed keys.
  const caret=page.locator('textarea[aria-label="Drawing text input"]');
  const rows=new Set();
  for(let i=0;i<90;i++){
    await page.keyboard.press('ArrowRight');
    await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
    rows.add(Math.round((await caret.boundingBox()).y));
  }
  if(rows.size<2)throw new Error('Visual navigation never crossed a soft wrap.');
  await page.keyboard.press('Control+Home');await selectionIs(0);
  await page.keyboard.press('Control+Shift+End');await selectionIs(0,mixed.length);
  await page.keyboard.insertText('A אב Z\n😀e\u0301');await valueIs('A אב Z\n😀e\u0301');
  await page.keyboard.press('Backspace');await valueIs('A אב Z\n😀');
  await page.keyboard.press('Backspace');await valueIs('A אב Z\n');
  await page.keyboard.press('Control+z');await valueIs('A אב Z\n😀');
  await page.keyboard.press('Control+z');await valueIs('A אב Z\n😀e\u0301');
  await page.keyboard.press('Control+y');await valueIs('A אב Z\n😀');
  if(errors.length)throw new Error(errors.join('\n'));
  const errorDisplay=await page.locator('#error-display').textContent();
  if(errorDisplay)throw new Error(errorDisplay);
  console.log(mode,'managed multiline input, RTL navigation, soft wraps, selection, graphemes and undo/redo passed');
  await page.close();
 }
}finally{await browser.close();await new Promise(resolve=>server.close(resolve));}

});
