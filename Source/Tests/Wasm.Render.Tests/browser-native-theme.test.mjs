import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {createServer} from 'node:http';
import {readFile} from 'node:fs/promises';
let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

test('DOM native theme follows live OS preferences, manual overrides and release without changing canvases',
    {skip: !playwright, timeout: 60000}, async () => {
    const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url));
    const overlays = await Promise.all(['RenderSample.Wasm','RenderSample.Skia.Wasm'].map(async name => {
        const html = await readFile(new URL(`../../Samples/Render/${name}/wwwroot/index.html`, import.meta.url), 'utf8');
        return html.match(/<label\b[\s\S]*?<\/label>/)[0].replace('<label ', '<label id="overlay" ');
    }));
    const server = createServer((request, response) => {
        if (request.url === '/mxui.js') { response.setHeader('Content-Type', 'text/javascript'); response.end(source); }
        else if (request.url.startsWith('/overlay/')) response.end(`<body>${overlays[Number(request.url.split('/').at(-1))]}</body>`);
        else response.end('<body><div id="label">Native label</div><button id="button">Button</button><input id="input"><textarea id="text"></textarea><button id="custom" style="background:rgb(255,0,0);color:rgb(0,255,0)">User colors</button><div style="color-scheme:light"><input id="local"></div><canvas width="4" height="4"></canvas></body>');
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    let browser;
    try {
        browser = await playwright.chromium.launch({headless:true, executablePath:process.env.MXUI_CHROMIUM_PATH || undefined});
        const page = await browser.newPage({colorScheme:'light'});
        await page.goto(`http://127.0.0.1:${server.address().port}/`);
        await page.evaluate(async () => {
            window.api = await import('/mxui.js');
            document.documentElement.style.setProperty('color-scheme','only light','important');
            window.originalScheme = document.documentElement.style.getPropertyValue('color-scheme');
            window.lease = api.beginApplicationColorScheme('light dark');
            window.context = document.querySelector('canvas').getContext('2d');
            context.fillStyle = 'blue'; context.fillRect(0,0,4,4);
        });
        const appearance = () => page.evaluate(() => Object.fromEntries(['button','input','text','label','custom','local'].map(id => {
            const s = getComputedStyle(document.getElementById(id)); return [id,[s.color,s.backgroundColor,s.colorScheme]];
        })));
        const light = await appearance();
        await page.emulateMedia({colorScheme:'dark'}); const dark = await appearance();
        for (const id of ['button','input','text']) assert.notEqual(dark[id][1],light[id][1]);
        assert.notEqual(dark.label[0],light.label[0]);
        assert.deepEqual(dark.custom.slice(0,2),['rgb(0, 255, 0)','rgb(255, 0, 0)']);
        assert.deepEqual(dark.local,light.local);
        await page.evaluate(() => api.setApplicationColorScheme(lease,'light'));
        assert.deepEqual((await appearance()).input,light.input.map((x,i) => i===2 ? 'light' : x));
        assert.equal(await page.evaluate(() => api.getSystemTheme()),'dark');
        await page.evaluate(() => api.setApplicationColorScheme(lease,'dark'));
        await page.emulateMedia({colorScheme:'light'});
        assert.equal((await appearance()).input[1],dark.input[1]);
        await page.evaluate(() => api.setApplicationColorScheme(lease,'light dark'));
        assert.deepEqual(await appearance(),light);
        const state = await page.evaluate(() => {
            let rejected = false; try { api.setApplicationColorScheme(lease,'invalid'); } catch { rejected = true; }
            const pixel = [...context.getImageData(0,0,1,1).data];
            api.endApplicationColorScheme(lease); api.endApplicationColorScheme(lease);
            api.setApplicationColorScheme(lease,'dark');
            return {pixel,rejected,value:document.documentElement.style.getPropertyValue('color-scheme'),priority:document.documentElement.style.getPropertyPriority('color-scheme')};
        });
        assert.deepEqual(state,{pixel:[0,0,255,255],rejected:true,value:await page.evaluate(() => originalScheme),priority:'important'});
        const external = await page.evaluate(() => {
            const h = api.beginApplicationColorScheme('dark');
            document.documentElement.style.setProperty('color-scheme','light','important');
            api.endApplicationColorScheme(h);
            return [document.documentElement.style.getPropertyValue('color-scheme'),document.documentElement.style.getPropertyPriority('color-scheme')];
        });
        assert.deepEqual(external,['light','important']);
        for (let index = 0; index < overlays.length; index++) {
            await page.emulateMedia({colorScheme:'light'});
            await page.goto(`http://127.0.0.1:${server.address().port}/overlay/${index}`);
            await page.evaluate(async () => (await import('/mxui.js')).beginApplicationColorScheme('light dark'));
            const overlayAppearance = () => page.evaluate(() => {
                const s = getComputedStyle(document.getElementById('overlay')); return [s.color,s.backgroundColor];
            });
            const before = await overlayAppearance();
            await page.emulateMedia({colorScheme:'dark'});
            const after = await overlayAppearance();
            assert.notEqual(before[0],after[0]); assert.notEqual(before[1],after[1]);
            assert.notEqual(after[0],after[1], 'Real sample overlays must remain readable in dark mode.');
        }
    } finally { await browser?.close(); await new Promise(resolve => server.close(resolve)); }
});
