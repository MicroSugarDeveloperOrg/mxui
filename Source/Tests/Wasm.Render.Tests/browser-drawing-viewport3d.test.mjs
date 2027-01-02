import test from 'node:test';
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {inflateSync} from 'node:zlib';

let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

function decodePng(buf) {
    assert.equal(buf.subarray(0, 8).toString('hex'), '89504e470d0a1a0a', 'Expected PNG screenshot');
    let width = 0, height = 0, bitDepth = 0, colorType = 0;
    const idat = [];
    for (let o = 8; o < buf.length;) {
        const len = buf.readUInt32BE(o);
        const type = buf.subarray(o + 4, o + 8).toString('ascii');
        const data = buf.subarray(o + 8, o + 8 + len);
        if (type === 'IHDR') {
            width = data.readUInt32BE(0);
            height = data.readUInt32BE(4);
            bitDepth = data[8];
            colorType = data[9];
        } else if (type === 'IDAT') {
            idat.push(data);
        } else if (type === 'IEND') {
            break;
        }
        o += 12 + len;
    }
    assert.equal(bitDepth, 8, `Unsupported PNG bit depth: ${bitDepth}`);
    const bpp = colorType === 6 ? 4 : colorType === 2 ? 3 : 0;
    assert.ok(bpp === 3 || bpp === 4, `Unsupported PNG color type: ${colorType}`);
    const raw = inflateSync(Buffer.concat(idat));
    const stride = width * bpp;
    const pixels = Buffer.alloc(height * stride);
    const paeth = (a, b, c) => {
        const p = a + b - c;
        const pa = Math.abs(p - a), pb = Math.abs(p - b), pc = Math.abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    };
    for (let y = 0; y < height; y++) {
        const filter = raw[y * (stride + 1)];
        const src = y * (stride + 1) + 1;
        const dst = y * stride;
        for (let x = 0; x < stride; x++) {
            const v = raw[src + x];
            const a = x >= bpp ? pixels[dst + x - bpp] : 0;
            const b = y > 0 ? pixels[dst - stride + x] : 0;
            const c = x >= bpp && y > 0 ? pixels[dst - stride + x - bpp] : 0;
            pixels[dst + x] = (filter === 0 ? v : filter === 1 ? v + a : filter === 2 ? v + b
                : filter === 3 ? v + ((a + b) >> 1) : v + paeth(a, b, c)) & 0xff;
        }
    }
    return {
        width, height,
        rgb(x, y) {
            const i = (y * width + x) * bpp;
            return [pixels[i], pixels[i + 1], pixels[i + 2]];
        },
        count(x0, y0, x1, y1, pred) {
            let n = 0;
            for (let y = y0; y < y1; y++)
                for (let x = x0; x < x1; x++)
                    if (pred(...this.rgb(x, y))) n++;
            return n;
        },
    };
}

function assertScene3DPixels(png, label) {
    // Inspect the top 3D viewport band (y=0..310 in 1000x900 layout).
    const ground = png.count(80, 20, 920, 310, (r, g, b) => r >= 55 && r <= 105 && g >= 60 && g <= 110 && b >= 65 && b <= 115 && Math.abs(r - b) <= 20);
    const metal = png.count(340, 20, 485, 260, (r, g, b) => r >= 125 && r <= 210 && g >= 125 && g <= 210 && b >= 125 && b <= 220 && Math.abs(r - b) <= 20);
    const cyanGlass = png.count(440, 20, 560, 260, (r, g, b) => b >= r + 25 && g >= r + 20 && r <= 55 && g >= 55 && b >= 60 && Math.abs(b - g) <= 12);
    const magentaTop = png.count(470, 20, 540, 200, (r, g, b) => r >= g + 35 && b >= g + 35 && r >= 45 && b >= 45);
    const pillarThroughGlass = png.count(470, 40, 540, 240, (r, g, b) => b >= g + 15 && b >= r + 25 && g <= 55 && r <= 45 && b >= 45);
    const emissiveOrange = png.count(530, 20, 650, 260, (r, g, b) => r >= 130 && g >= 50 && g <= 125 && b <= 35 && r >= g + 45);
    assert.ok(ground > 15000, `${label}: expected gray ground plane, got ${ground} px`);
    assert.ok(metal > 400, `${label}: expected silvery metallic cube (C461), got ${metal} px`);
    assert.ok(cyanGlass > 500, `${label}: expected translucent cyan plate, got ${cyanGlass} px`);
    assert.ok(magentaTop > 120, `${label}: expected magenta pillar above cyan plate, got ${magentaTop} px`);
    assert.ok(pillarThroughGlass > 200, `${label}: expected magenta pillar visible through cyan plate (C466), got ${pillarThroughGlass} px`);
    assert.ok(emissiveOrange > 400, `${label}: expected bright orange emissive cube, got ${emissiveOrange} px`);
    return {ground, metal, cyanGlass, magentaTop, pillarThroughGlass, emissiveOrange};
}

async function runEmbeddedViewport3DCase(label, url, screenshotPath, recoveryScreenshotPath) {
    assert.ok(playwright, `Configure MXUI_PLAYWRIGHT_PATH or install Playwright before running ${label}.`);
    const {chromium} = playwright;
    const browser = await chromium.launch({
        headless: true,
        executablePath: process.env.MXUI_CHROMIUM_PATH || undefined,
        args: ['--enable-webgl', '--ignore-gpu-blocklist', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'],
    });
    try {
        const page = await browser.newPage({viewport: {width: 1000, height: 900}, deviceScaleFactor: 1});
        await page.route('**/favicon.ico', route => route.fulfill({status: 204, body: ''}));
        const errors = [];
        page.on('pageerror', e => errors.push(`pageerror: ${e}`));
        page.on('console', m => { if (m.type() === 'error') errors.push(`console.error: ${m.text()}`); });

        await page.goto(url, {waitUntil: 'domcontentloaded', timeout: 60000});
        // Wait for the managed page to finish initial 3D presentation and publish status via document.title.
        await page.waitForFunction(() => document.title.startsWith('3D: gpu '), null, {timeout: 30000});
        const initialStatus = await page.title();
        assert.equal(initialStatus, '3D: gpu True, error none', `${label}: initial 3D status failed: ${initialStatus}`);

        const initialBuf = await page.screenshot(screenshotPath ? {path: screenshotPath} : undefined);
        const initialMetrics = assertScene3DPixels(decodePng(initialBuf), `${label} initial`);

        // C460: trigger 1100-batch overflow, then switch back to 96 batches WITHOUT RetryRendering().
        // Buttons are placed right below the status line (y ~ 340): Overflow 1100 at x=90, Recover 96 at x=250.
        await page.mouse.click(90, 340);
        await page.waitForFunction(() => document.title.startsWith('3D: ') && !document.title.endsWith('error none'), null, {timeout: 15000});
        const overflowStatus = await page.title();
        assert.match(overflowStatus, /1024|batch|limit/i, `${label}: expected batch overflow error, got ${overflowStatus}`);

        await page.mouse.click(250, 340);
        await page.waitForFunction(() => document.title === '3D: gpu True, error none', null, {timeout: 15000});
        await page.waitForTimeout(300);
        const recoveredBuf = await page.screenshot(recoveryScreenshotPath ? {path: recoveryScreenshotPath} : undefined);
        const recoveredMetrics = assertScene3DPixels(decodePng(recoveredBuf), `${label} recovered`);

        assert.deepEqual(errors, [], `${label}: unexpected browser errors`);
        console.log(`PASS ${label}`, {initialStatus, overflowStatus, initialMetrics, recoveredMetrics});
    } finally {
        await browser.close();
    }
}

test('Wasm NativeGpu DrawingViewport3D renders via UseRender3D() without SessionFactory and auto-recovers 1100 -> 96',
    {skip: !process.env.MXUI_DRAWING_VIEWPORT3D_NATIVEGPU_URL, timeout: 90000}, async () => {
    await runEmbeddedViewport3DCase(
        'Wasm-NativeGpu',
        process.env.MXUI_DRAWING_VIEWPORT3D_NATIVEGPU_URL,
        process.env.MXUI_DRAWING_VIEWPORT3D_NATIVEGPU_SCREENSHOT,
        process.env.MXUI_DRAWING_VIEWPORT3D_NATIVEGPU_RECOVERY_SCREENSHOT
    );
});

test('Wasm SkiaGpu DrawingViewport3D renders via UseRender3D() without SessionFactory and auto-recovers 1100 -> 96',
    {skip: !process.env.MXUI_DRAWING_VIEWPORT3D_SKIAGPU_URL, timeout: 90000}, async () => {
    await runEmbeddedViewport3DCase(
        'Wasm-SkiaGpu',
        process.env.MXUI_DRAWING_VIEWPORT3D_SKIAGPU_URL,
        process.env.MXUI_DRAWING_VIEWPORT3D_SKIAGPU_SCREENSHOT,
        process.env.MXUI_DRAWING_VIEWPORT3D_SKIAGPU_RECOVERY_SCREENSHOT
    );
});

test('Wasm NativeGpu DrawingViewport3D renders via UseRender3D(worker: true) without SessionFactory and auto-recovers 1100 -> 96',
    {skip: !process.env.MXUI_DRAWING_VIEWPORT3D_WORKER_URL, timeout: 90000}, async () => {
    await runEmbeddedViewport3DCase(
        'Wasm-NativeGpu-Worker',
        process.env.MXUI_DRAWING_VIEWPORT3D_WORKER_URL,
        process.env.MXUI_DRAWING_VIEWPORT3D_WORKER_SCREENSHOT,
        process.env.MXUI_DRAWING_VIEWPORT3D_WORKER_RECOVERY_SCREENSHOT
    );
});
