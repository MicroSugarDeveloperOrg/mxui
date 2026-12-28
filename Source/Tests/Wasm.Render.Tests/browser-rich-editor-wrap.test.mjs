import test from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { readFile } from 'node:fs/promises';

let playwright;
try { playwright = createRequire(import.meta.url)(process.env.MXUI_PLAYWRIGHT_PATH || 'playwright'); } catch {}

test('Scaled rich text reflows at grapheme boundaries and shares its final line with subsequent styles',
    { skip: !playwright, timeout: 60000 }, async () => {
    const source = await readFile(new URL('../../Bridges/Mxui.Wasm.Render.Dom/wwwroot/rich-editor.js', import.meta.url), 'utf8');
    const url = 'data:text/javascript;base64,' + Buffer.from(source).toString('base64');
    const browser = await playwright.chromium.launch({
        headless: true, executablePath: process.env.MXUI_CHROMIUM_PATH || undefined
    });
    try {
        const page = await browser.newPage();
        await page.setContent('<div contenteditable="true" style="width:180px;height:100px;padding:8px;overflow:auto;font:20px sans-serif;white-space:pre-wrap"></div>');
        const result = await page.evaluate(async url => {
            const { bindRichEditor } = await import(url);
            const element = document.querySelector('[contenteditable]');
            const text = [
                'PneumonoultramicroscopicsilicovolcanoconiosisCafe\u0301👩🏽‍💻🇯🇵Extraordinaryword',
                '中文自动换行（括号）和标点。日本語の「括弧」を含めて折り返す。한국어문장도공백없이줄바꿈됩니다。',
                'שָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָם'
            ];
            const scales = [1.3, .8, 1.25];
            const followers = [' tag', '續文日本語한국어混合続き文字偏移验收', ' ף'];
            const row = (text, scale = '', bold = '') => [text, '', '', bold, ...Array(9).fill(''), scale].map(encodeURIComponent).join('\t');
            const packet = text.map((part, index) =>
                [row(part, scales[index]), row(followers[index], '', '700')].join('\n')).join('\n'+row('\n')+'\n');
            const editor = bindRichEditor({ element }, () => {});
            const measure = () => {
                const range = document.createRange();
                const centersOf = (node, start, length) => {
                    range.setStart(node, start);
                    range.setEnd(node, start + length);
                    return [...range.getClientRects()].filter(rect => rect.width > 0)
                        .map(rect => rect.y + rect.height / 2);
                };
                const runs = scales.map((scale, index) => {
                    const boxes = [...element.querySelectorAll(`[data-mxui-rich-editor-scale="${scale}"]`)];
                    const rows = [];
                    let wholeGraphemes = true;
                    for (const box of boxes) {
                        const node = box.firstChild.firstChild;
                        for (const {segment, index} of new Intl.Segmenter().segment(node.data)) {
                            const centers = centersOf(node, index, segment.length);
                            wholeGraphemes &&= Math.max(...centers) - Math.min(...centers) < 8;
                            for (const center of centers) {
                                if (!rows.some(line => Math.abs(line - center) < 8)) rows.push(center);
                            }
                        }
                    }
                    const firstFollower = [...element.children].find(span => span.textContent === followers[index]).firstChild;
                    const [first] = centersOf(firstFollower, followers[index].startsWith(' ') ? 1 : 0, 1);
                    const [last] = centersOf(firstFollower, followers[index].length - 1, 1);
                    return {rows: rows.length, wholeGraphemes, pieces: boxes.length, width: Math.max(...boxes.map(box => box.getBoundingClientRect().width)),
                        sharesLine: Math.abs(Math.max(...rows) - first) < 8, followerWraps: last > first + 8};
                });
                return {runs, width: element.clientWidth - 16, horizontalOverflow: element.scrollWidth - element.clientWidth};
            };
            const settle = () => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
            editor.render(packet, undefined, true);
            await settle();
            const initial = measure();
            const source = text.map((part, index) => part + followers[index]).join('\n');
            const anchor = text[0].length - 5, caret = text[0].length + 2;
            element.focus();
            editor.sync(source, anchor, caret);
            element.style.width = '100px';
            await settle();
            const narrower = measure();
            const selected = document.getSelection();
            const range = document.createRange();
            const offsetOf = (node, index) => {
                range.selectNodeContents(element);
                range.setEnd(node, index);
                return range.toString().length;
            };
            const retainedSelection = [offsetOf(selected.anchorNode, selected.anchorOffset), offsetOf(selected.focusNode, selected.focusOffset)];
            const sourceUnchanged = element.textContent === source;
            editor.render(packet, undefined, false);
            const nowrap = measure();

            const pairs = [
                [text[1], .8, '中文「標點」和日本語の括弧。한국어이어쓰기연속으로확인합니다。次の行も継続。', 1.2],
                [text[2] + 'שָׁלוֹם', 1.25, 'אָ\u200Bבגדהווזחט\u200Bשָׁלוֹםעוֹלָם\u200Bשָׁלוֹםעוֹלָם\u200Bשָׁלוֹםעוֹלָם', 1.1],
                [text[0], 1.3, 'HonorificabilitudinitatibusHonorificabilitudinitatibus', .9],
            ];
            const adjacentSource = pairs.map(([a,,b]) => a + b).join('\n');
            const adjacentPacket = pairs.map(([a,scaleA,b,scaleB]) =>
                [row(a,scaleA),row(b,scaleB,'700')].join('\n')).join('\n'+row('\n')+'\n');
            element.style.width = '180px';
            editor.render(adjacentPacket,undefined,true);
            editor.sync(adjacentSource,0,0);
            await settle();
            const boxesOf = scale => [...element.querySelectorAll(`[data-mxui-rich-editor-scale="${scale}"]`)];
            const endOf = (box, end) => {
                const node = box.firstChild.firstChild;
                const cluster = new Intl.Segmenter().segment(node.data).containing(end ? node.length - 1 : 0);
                range.setStart(node,cluster.index);
                range.setEnd(node,cluster.index + cluster.segment.length);
                const rect = range.getBoundingClientRect();
                return {x:rect.x,y:rect.y + rect.height / 2};
            };
            const adjacent = pairs.map(([a,scaleA,b,scaleB]) => {
                const before = boxesOf(scaleA), after = boxesOf(scaleB);
                return {left:endOf(before.at(-1),true), first:endOf(after[0],false), last:endOf(after.at(-1),true),
                    pieces:after.length, matches:before.map(box=>box.textContent).join('')===a &&
                        after.map(box=>box.textContent).join('')===b};
            });
            const adjacentOverflow = element.scrollWidth - element.clientWidth;

            const punctuationCases = [
                {parts:[['甲乙丙丁戊己庚辛壬癸（',.8],['日',''],['）。한국어이어쓰기。',1.6]], group:'（日）。', direction:'ltr'},
                {parts:[['甲乙丙丁戊己庚辛壬癸カ\u3099',.8],['）。中文、日本語、한국어继续。',1.6]], group:'カ\u3099）。', direction:'ltr'},
                {parts:[['מממממממממממאָב',1.25],['）。',1.6],['שָׁלוֹםעוֹלָם',1.35]], group:'ב）。', direction:'rtl'},
                {parts:[['甲乙丙丁戊己庚辛壬癸（',.8],['  ',''],['日한국어 이어쓰기',1.6]], group:'（  日', direction:'ltr'},
                {parts:[['甲（',.8],['\n',''],['。乙',1.6]], group:null},
            ];
            element.style.height = '300px';
            const punctuation = [];
            for (const {parts,group,direction} of punctuationCases) {
                const value = parts.map(([text])=>text).join('');
                const packet = parts.map(([text,scale])=>row(text,scale)).join('\n');
                editor.render(packet,undefined,false);
                const left = element.firstElementChild.firstElementChild;
                element.style.width = Math.ceil(left.getBoundingClientRect().width + 2) + 'px';
                editor.render(packet,undefined,true);
                const start = group ? value.indexOf(group) : 0;
                const end = group ? start + group.length - 1 : 0;
                editor.sync(value,start,end);
                await settle();
                const joined = [...element.querySelectorAll('[data-mxui-rich-punctuation]')];
                const box = joined[0];
                const selected = document.getSelection();
                const offsets = [offsetOf(selected.anchorNode,selected.anchorOffset),offsetOf(selected.focusNode,selected.focusOffset)];
                const p = {actual:joined.map(span=>span.textContent),expected:group?[group]:[],source:element.textContent===value,
                    selection:offsets[0]===start&&offsets[1]===end};
                if (box) {
                    const before = box.previousElementSibling.firstElementChild;
                    const earlier = endOf(before,true);
                    const centers = [...box.firstElementChild.children].map(span=>{
                        range.selectNodeContents(span);
                        const rect = range.getBoundingClientRect();
                        return rect.y + rect.height / 2;
                    });
                    p.singleLine = Math.max(...centers)-Math.min(...centers)<8;
                    p.moved = centers[0]>earlier.y+8;
                    p.direction = box.getAttribute('dir')===direction && (direction!=='rtl' ||
                        box.firstElementChild.lastElementChild.getAttribute('dir')==='rtl');
                    p.overflow = element.scrollWidth-element.clientWidth;
                }
                punctuation.push(p);
            }
            editor.dispose();
            return {initial, narrower, sourceUnchanged, nowrap, retainedSelection, expectedSelection: [anchor, caret],
                adjacent, adjacentOverflow, punctuation};
        }, url);
        for (const {runs, width, horizontalOverflow} of [result.initial, result.narrower]) {
            assert.equal(runs.length, 3);
            assert(horizontalOverflow <= 1, horizontalOverflow);
            assert(runs.every(run => run.rows > 1 && run.wholeGraphemes && run.pieces === 2 && run.width <= width + .1), JSON.stringify(runs));
        }
        assert(result.initial.runs[0].sharesLine, JSON.stringify(result.initial));
        assert(result.initial.runs[1].sharesLine && result.initial.runs[1].followerWraps, JSON.stringify(result.initial));
        assert(result.narrower.runs.every((run, index) => run.rows > result.initial.runs[index].rows), JSON.stringify(result));
        assert(result.sourceUnchanged);
        assert.deepEqual(result.retainedSelection, result.expectedSelection);
        assert(result.nowrap.runs.every(run => run.rows === 1 && run.width > 180), JSON.stringify(result.nowrap));
        const [cjk, rtl, unbreakable] = result.adjacent;
        assert(result.adjacentOverflow <= 1 && result.adjacent.every(run => run.matches), JSON.stringify(result.adjacent));
        assert(Math.abs(cjk.left.y-cjk.first.y)<8 && cjk.first.x>cjk.left.x && cjk.last.y>cjk.first.y+8 && cjk.pieces>=2,
            JSON.stringify(cjk));
        assert(Math.abs(rtl.left.y-rtl.first.y)<8 && rtl.first.x<rtl.left.x && rtl.last.y>rtl.first.y+8 && rtl.pieces>=2,
            JSON.stringify(rtl));
        assert(unbreakable.first.y>unbreakable.left.y+8, JSON.stringify(unbreakable));
        for (const resultCase of result.punctuation) {
            assert.deepEqual(resultCase.actual,resultCase.expected,JSON.stringify(resultCase));
            assert(resultCase.source&&resultCase.selection,JSON.stringify(resultCase));
            if (resultCase.actual.length)
                assert(resultCase.singleLine&&resultCase.moved&&resultCase.direction&&resultCase.overflow<=1,JSON.stringify(resultCase));
        }
    } finally { await browser.close(); }
});
