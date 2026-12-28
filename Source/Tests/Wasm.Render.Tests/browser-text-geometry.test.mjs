// Real Chromium text shaping and three independent rendering contexts.
// npm's playwright and a Chromium installation are optional on non-browser CI.
import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
import {resolve, sep} from 'node:path';
import {fileURLToPath} from 'node:url';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

test('browser multiline geometry follows native drawing in Canvas2D, WebGL2 and CanvasKit',
    {skip:!playwright}, async () => {
    const bridges = fileURLToPath(new URL('../../Bridges/', import.meta.url));
    const server = createServer(async (request, response) => {
        try {
            const path = new URL(request.url, 'http://localhost').pathname;
            if (path === '/') { response.end('<!doctype html><html lang="zh-CN"><meta charset="utf-8"><body>'); return; }
            const [bridge, ...relative] = path.slice(1).split('/');
            if (!['Mxui.Wasm.Render','Mxui.Wasm.Render.WebGL2','Mxui.Wasm.Render.Skia'].includes(bridge)) throw new Error();
            const root = resolve(bridges, bridge, 'wwwroot'), file = resolve(root, ...relative);
            if (!file.startsWith(root + sep)) throw new Error();
            response.setHeader('Content-Type', file.endsWith('.wasm') ? 'application/wasm' : 'text/javascript');
            response.end(await readFile(file));
        } catch { response.statusCode = 404; response.end(); }
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    let browser;
    try {
        browser = await playwright.chromium.launch({headless:true,
            executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
        const page = await browser.newPage({deviceScaleFactor:2});
        await page.goto(`http://127.0.0.1:${server.address().port}/`);
        const result = await page.evaluate(async () => {
            const modules = await Promise.all([
                import('/Mxui.Wasm.Render/drawing.js'),
                import('/Mxui.Wasm.Render.WebGL2/gpu2d.js'),
                import('/Mxui.Wasm.Render.Skia/skia-gpu.js')]);
            await modules[2].initialize();
            const output = [];
            const fixtures = [
                ['A אב - גד Z', [0,0,1,1,1,1,1,1,1,0,0]],
                ['A \u202eXY - Z\u202c B', [0,0,0,1,1,1,1,1,1,1,0,0]],
                ['A \u202eXX \u202dabc\u202c YY\u202c Z', [0,0,0,1,1,1,1,2,2,2,2,1,1,1,1,0,0]]
            ];
            const joined='A אב - גד ZA \u202eXX \u202dabc\u202c YY\u202c Z\u2067אב\u2069 A\u2066AB\u2069 אב😀e\u0301';
            const joinedLevels=Array(joined.length).fill(0);
            for(const i of [2,3,4,5,6,7,8,14,15,16,17,22,23,24,25,29,30,39,40])joinedLevels[i]=1;
            for(const i of [18,19,20,21,35,36])joinedLevels[i]=2;
            fixtures.push([joined,joinedLevels]);
            await document.fonts.ready;
            const localeReferences = new Map();
            let zoomReference;
            for (const api of modules) {
                const canvas = document.createElement('canvas');
                canvas.width = 640; canvas.height = 400; canvas.style.width = '320px'; canvas.style.height = '200px';
                document.body.append(canvas);
                const session = api.begin(canvas, 2, 2, 320, 200, []);
                const layout = api.createTextLayout(session, 'abcd efgh ijkl\r\n\r\nאבג CD\n😀e\u0301\n',
                    'Arial', 18, false, false, 72, Infinity, 1, 0, 0, 0, 0, 24, null);
                const before = document.body.childElementCount;
                const lineLevels=layout.lines.map(line=>[line.direction==='rtl'?1:0,
                    Array.from({length:line.text.length},(_,i)=>line.start+i>=18&&line.start+i<22?1:
                        line.start+i>=22&&line.start+i<24?2:0)]);
                const geometry = JSON.parse(api.getTextGeometryJson(layout,JSON.stringify(lineLevels)));
                if (before !== document.body.childElementCount) throw new Error('Temporary geometry DOM leaked.');
                api.drawTextLayout(session, layout, 8, 8, '#000000ff');
                output.push({metrics:JSON.parse(layout.metricsJson), geometry});
                for (const [text, levels] of fixtures) {
                    const nested = api.createTextLayout(session,text,'Arial',18,false,false,Infinity,Infinity,0,0,0,0,0,24,null,'[[0,1]]');
                    // An old primary-caret snapshot must not poison resolved geometry.
                    api.getTextGeometryJson(nested,JSON.stringify([[0,levels.map(()=>0)]]));
                    const key=JSON.stringify([[0,levels]]), cells=JSON.parse(api.getTextGeometryJson(nested,key))[0];
                    for (const cell of cells) {
                        if (cell.leading===cell.trailing) continue;
                        if ((cell.leading>cell.trailing)!==Boolean(levels[cell.start]&1))
                            throw new Error(`Wrong neutral/override edge: ${text}, ${cell.start}`);
                        if (Math.min(cell.leading,cell.trailing)<-0.1 || Math.max(cell.leading,cell.trailing)>nested.width+0.1)
                            throw new Error(`Caret escaped native line bounds: ${text}, ${cell.start}`);
                    }
                    if (api.getTextGeometryJson(nested,key)!==JSON.stringify([cells])) throw new Error('Resolved geometry cache changed.');
                    let mismatch=false;
                    try {api.getTextGeometryJson(nested,'[[1,[]]]');} catch {mismatch=true;}
                    if(!mismatch)throw new Error('Mismatched native base accepted.');
                    api.drawTextLayout(session,nested,8.3,80.2,'#000000ff');
                    api.disposeTextLayout(nested);
                }
                // Explicit state begins before the wrap and closes on a later line.
                for(const value of [
                    'A \u202eXY ZW UV ST \u202dabc def ghi\u202c QR MN\u202c B',
                    'A \u202bאב גד הו \u202aabc def ghi\u202c זח טי\u202c B',
                    'A \u2067אב גד הו \u2066abc def ghi\u2069 זח טי\u2069 B',
                    'A \u2068    אב גד הו \u2066abc def\u2069 זח טי\u2069 B']) {
                    const native=value.replace('\u2068','\u2067');
                    const wrapped=api.createTextLayout(session,value,'Arial',24,false,false,85,1000,1,0,0,0,0,32,null,JSON.stringify([[0,1,native]]));
                    if(wrapped.lines.length<4)throw new Error('Explicit state fixture did not soft wrap.');
                    const rtlAt=p=>/[\u0590-\u05ff]/u.test(value[p]) || value.includes('\u202e') &&
                        (p>value.indexOf('\u202e')&&p<value.indexOf('\u202d') || p>value.indexOf('\u202c')&&p<value.lastIndexOf('\u202c'));
                    const key=JSON.stringify(wrapped.lines.map(line=>[0,Array.from({length:line.text.length},(_,i)=>rtlAt(line.start+i)?1:0)]));
                    const cells=JSON.parse(api.getTextGeometryJson(wrapped,key));
                    let letters=0,carried=false;
                    for(let n=1;n<wrapped.lines.length;n++) {
                        const line=wrapped.lines[n];if(line.prefixLength>0)carried=true;
                        for(const cell of cells[n]) {
                            if(!/\p{Letter}/u.test(value.slice(cell.start,cell.end)))continue;
                            if(rtlAt(cell.start)?cell.leading<=cell.trailing:cell.leading>=cell.trailing)
                                throw new Error(`Soft-wrap direction lost: ${value}, ${cell.start}`);
                            if(Math.min(cell.leading,cell.trailing)<line.left-.5 || Math.max(cell.leading,cell.trailing)>line.left+line.width+.5)
                                throw new Error('Soft-wrap selection escaped its native drawing line.');
                            letters++;
                        }
                    }
                    if(!carried||letters<10)throw new Error('Continuation geometry fixture incomplete.');
                    api.drawTextLayout(session,wrapped,8,8,'#ffffffff');api.disposeTextLayout(wrapped);
                }
                const isolated=api.createTextLayout(session,'\u2067אב\u2069 A\n\u2066AB\u2069 אב','Arial',18,false,false,300,100,0,0,0,0,0,24,null,'[[0,1],[7,2]]');
                const isolatedLines=JSON.parse(isolated.metricsJson).lines;
                if(isolatedLines[0].direction!=='ltr'||isolatedLines[1].direction!=='rtl')throw new Error('Isolate changed outer Auto base.');
                api.disposeTextLayout(isolated);
                api.end(session); api.disposeTextLayout(layout);
                let disposed = false;
                try { api.getTextGeometryJson(layout); } catch { disposed = true; }
                if (!disposed) throw new Error('Disposed geometry accepted.');
                if (api !== modules[0]) {
                    const copy=document.createElement('canvas');copy.width=canvas.width;copy.height=canvas.height;
                    const read=copy.getContext('2d');
                    const pixels=[];
                    for(const origin of [8.11,8.18]) {
                        const sharpSession=api.begin(canvas,2,2,320,200,[]);
                        const sharp=api.createTextLayout(sharpSession,'H I X','Arial',18,false,false,120,48,0,0,0,1,0,24,null,'[[0,1]]');
                        api.drawTextLayout(sharpSession,sharp,origin,origin,'#ffffffff');api.end(sharpSession);api.disposeTextLayout(sharp);
                        read.clearRect(0,0,copy.width,copy.height);read.drawImage(canvas,0,0);
                        pixels.push(read.getImageData(0,0,copy.width,copy.height).data);
                    }
                    if(!pixels[0].some((channel,i)=>i%4===3&&channel>0))throw new Error('GPU glyph pixel check painted nothing.');
                    if(pixels[0].some((channel,i)=>Math.abs(channel-pixels[1][i])>1))
                        throw new Error('Native-pitch fractional origins resampled GPU glyph coverage.');
                }
                {
                    const zoomSession=api.begin(canvas,2,2,320,200,[]);
                    api.transform(zoomSession,4,0,0,4,0,0);
                    const sharp=api.createTextLayout(zoomSession,'H I X','Arial',18,false,false,70,48,0,0,0,1,0,24,null,'[[0,1]]');
                    api.drawTextLayout(zoomSession,sharp,0,0,'#ffffffff');api.end(zoomSession);api.disposeTextLayout(sharp);
                    const copy=document.createElement('canvas');copy.width=640;copy.height=400;
                    const read=copy.getContext('2d');read.drawImage(canvas,0,0);
                    const zoom=read.getImageData(0,0,640,400).data;
                    if(api===modules[0])zoomReference=zoom;
                    else {
                        let difference=0,ink=0;
                        for(let n=3;n<zoom.length;n+=4)if(zoom[n]||zoomReference[n]) {difference+=Math.abs(zoom[n]-zoomReference[n]);ink++;}
                        if(!ink||difference/ink>4)throw new Error(`Magnified GPU text differs from native-resolution coverage: ${difference/ink}`);
                    }
                }
                if(api===modules[2]) {
                    canvas.width=3840;canvas.height=2160;
                    const copy=document.createElement('canvas');copy.width=128;copy.height=128;
                    const read=copy.getContext('2d');
                    for(let frame=0;frame<4;frame++) {
                        const opacitySession=api.begin(canvas,1.5,1.5,2560,1440,[]);
                        api.clip(opacitySession,0,0,64,64);api.pushOpacity(opacitySession,.5);
                        api.pushOpacity(opacitySession,.5);api.fillRectangle(opacitySession,0,0,40,40,'#ff0000ff');
                        api.popOpacity(opacitySession);api.popOpacity(opacitySession);api.end(opacitySession);
                        read.clearRect(0,0,128,128);read.drawImage(canvas,0,0);
                        const pixel=read.getImageData(15,15,1,1).data;
                        if(pixel[0]<250||Math.abs(pixel[3]-64)>2)throw new Error('4K nested Skia opacity failed to present.');
                    }
                }
                // Bitmap emoji geometry and native painting must share the page DPI.
                for(const size of [8,14,16,18,24])for(const text of ['Hello 中文 😀','A😀B🇨🇳👩🏽‍💻e\u0301']) {
                    const s=api.begin(canvas,2,2,320,200,[]);
                    const l=api.createTextLayout(s,text,'Arial',size,400,false,300,200,0,0,0,1,0,0,'en');
                    const cells=JSON.parse(api.getTextGeometryJson(l,JSON.stringify([[0,Array(text.length).fill(0)]])))[0];
                    if(!cells.length||Math.abs(cells.at(-1).trailing-l.lines[0].width)>.5)
                        throw new Error('Emoji caret and retained line advance disagree.');
                    api.drawTextLayout(s,l,0,0,'black');api.end(s);api.disposeTextLayout(l);
                }
                // Use the browser font cascade for mixed scripts. The caret DOM
                // and the drawing canvas must retain the same shaping locale.
                const localeText='多行编辑与输入法保持原有实现。\n中文 😀 e\u0301 / Hello / שלום مرحبا\n计数不截断业务文本。';
                canvas.width=640;canvas.height=400;
                const copy=document.createElement('canvas');copy.width=640;copy.height=400;
                const read=copy.getContext('2d');
                for(const language of [null,'en-US','zh-CN']) {
                    const s=api.begin(canvas,2,2,320,200,[]);
                    const l=api.createTextLayout(s,localeText,'sans-serif',14,400,false,300,200,1,0,0,0,0,24,language);
                    const before=document.body.childElementCount;
                    const key=JSON.stringify(l.lines.map(line=>[0,Array.from({length:line.text.length},(_,i)=>/[\u0590-\u08ff]/u.test(line.text[i])?1:0)]));
                    const cells=JSON.parse(api.getTextGeometryJson(l,key));
                    if(l.language!==(language??'zh-CN'))throw new Error('Layout lost its shaping locale.');
                    if(l.lines.length!==3||l.lines.some(line=>!(line.width>0))||cells.length!==3||before!==document.body.childElementCount)throw new Error('Localized multiline geometry failed or leaked.');
                    for(let i=0;i<cells.length;i++)for(const cell of cells[i])
                        if(Math.min(cell.leading,cell.trailing)<-.5||Math.max(cell.leading,cell.trailing)>l.lines[i].width+.5)
                            throw new Error('Localized caret escaped its painted line.');
                    api.drawTextLayout(s,l,8,8,'#ffffffff');api.end(s);
                    read.clearRect(0,0,640,400);read.drawImage(canvas,0,0);
                    const pixels=read.getImageData(0,0,640,400).data;
                    if(api===modules[0])localeReferences.set(language,{pixels,lines:l.lines.map(l=>l.width)});
                    else {
                        const expected=localeReferences.get(language);let difference=0,ink=0;
                        if(JSON.stringify(expected.lines)!==JSON.stringify(l.lines.map(l=>l.width)))throw new Error('Backend locale metrics differ.');
                        for(let i=3;i<pixels.length;i+=4)if(pixels[i]||expected.pixels[i]){difference+=Math.abs(pixels[i]-expected.pixels[i]);ink++;}
                        if(!ink||difference/ink>4)throw new Error(`GPU locale glyphs disagree with retained geometry: ${difference/ink}`);
                    }
                    api.disposeTextLayout(l);
                }
                api.disposeCanvas?.(canvas); canvas.remove();
            }
            return output;
        });
        assert.equal(result.length, 3);
        for (const value of result) {
            assert.ok(value.metrics.lines.length > 5);
            assert.equal(value.geometry.length, value.metrics.lines.length);
            assert.ok(value.geometry.some(line => line.length === 0));
            assert.ok(value.geometry.flat().some(cell => cell.leading > cell.trailing));
            assert.ok(value.geometry.flat().some(cell => cell.end - cell.start === 2));
            for (let index = 0; index < value.geometry.length; index++)
                for (const cell of value.geometry[index]) {
                    const line = value.metrics.lines[index];
                    assert.ok(cell.start >= line.start && cell.end <= line.start + line.length);
                    assert.ok(Number.isFinite(cell.leading) && Number.isFinite(cell.trailing));
                }
        }
        assert.deepEqual(result[0], result[1]); assert.deepEqual(result[0], result[2]);
    } finally { await browser?.close(); await new Promise(resolve => server.close(resolve)); }
});
