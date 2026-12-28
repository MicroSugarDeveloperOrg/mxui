// Dedicated CI entry point. Ordinary Node tests never silently skip this gate.
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile, mkdir, writeFile} from 'node:fs/promises';
import {resolve, sep} from 'node:path';
import {fileURLToPath} from 'node:url';
const directory=fileURLToPath(new URL('.',import.meta.url));
const bridges=fileURLToPath(new URL('../../Bridges/',import.meta.url));
const output=resolve(process.env.MXUI_TEXT_PIXEL_RESULTS||'TestResults/wasm-text-pixels');
const server=createServer(async(request,response)=>{
    try {
        const path=new URL(request.url,'http://localhost').pathname;
        let file;
        if(path==='/text-baseline.html')file=resolve(directory,'text-baseline.html');
        else {
            const [bridge,...parts]=decodeURIComponent(path).slice(1).split('/');
            if(!['Mxui.Wasm.Render','Mxui.Wasm.Render.WebGL2','Mxui.Wasm.Render.Skia'].includes(bridge))throw Error('Unknown route');
            const root=resolve(bridges,bridge,'wwwroot');file=resolve(root,...parts);
            if(!file.startsWith(root+sep))throw Error('Outside asset root');
        }
        response.setHeader('Content-Type',file.endsWith('.wasm')?'application/wasm':file.endsWith('.html')?'text/html':'text/javascript');
        response.setHeader('Cache-Control','no-store');
        response.setHeader('Cross-Origin-Opener-Policy','same-origin');
        response.setHeader('Cross-Origin-Embedder-Policy','require-corp');
        response.end(await readFile(file));
    } catch {response.statusCode=404;response.end();}
});
let browser;
await mkdir(output,{recursive:true});
try {
    const {chromium}=createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH||'./browser-tools/node_modules/playwright');
    await new Promise((resolve,reject)=>{server.once('error',reject);server.listen(0,'127.0.0.1',resolve);});
    // CI uses Chromium's software GL. This gate makes no hardware speed claim.
    browser=await chromium.launch({headless:true,executablePath:process.env.MXUI_CHROMIUM_PATH||undefined,
        args:['--use-angle=swiftshader','--enable-unsafe-swiftshader']});
    for(const dpr of [1,2]) {
        const context=await browser.newContext({viewport:{width:1280,height:720},deviceScaleFactor:dpr});
        const page=await context.newPage(), errors=[];
        page.on('pageerror',error=>errors.push(String(error)));
        try {
            await page.goto(`http://127.0.0.1:${server.address().port}/text-baseline.html`);
            await page.locator('body[data-test-complete="true"]').waitFor({state:'attached',timeout:60000});
            const result=JSON.parse(await page.locator('#result').textContent());
            await writeFile(resolve(output,`dpr-${dpr}.json`),JSON.stringify({dpr,errors,...result},null,2)+'\n');
            await page.screenshot({path:resolve(output,`dpr-${dpr}.png`),fullPage:false});
            assert.deepEqual(errors,[]);
            assert.equal(result.status,'passed',JSON.stringify(result.rows.filter(r=>r.status!=='passed')));
            assert.deepEqual(result.rows.map(r=>r.backend),['Canvas2D','WebGL2','Skia']);
            for(const row of result.rows)assert.equal(row.cases.length,64,'Every matrix case must run');
            console.log(`DPR ${dpr}: ${result.rows.reduce((n,r)=>n+r.cases.length,0)} pixel cases passed`);
        } finally {await context.close();}
    }
} finally {await browser?.close();if(server.listening)await new Promise(resolve=>server.close(resolve));}
