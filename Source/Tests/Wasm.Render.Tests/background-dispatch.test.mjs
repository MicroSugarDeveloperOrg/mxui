import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';

const source = await readFile(new URL('../../Bridges/Mxui.Wasm/wwwroot/mxui.js', import.meta.url), 'utf8');
const {postBackground} = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

test('background slices yield beyond the microtask checkpoint', async () => {
    let count = 0;
    const finished = new Promise(resolve => {
        function step() {
            if (++count === 391) resolve();
            else postBackground(step);
        }
        postBackground(step);
    });
    await Promise.resolve();
    assert.equal(count, 0);
    await finished;
    assert.equal(count, 391);
});

test('use browser background priority when available', () => {
    const previous = Object.getOwnPropertyDescriptor(globalThis, 'scheduler');
    try {
        const tasks = [];
        Object.defineProperty(globalThis, 'scheduler', {configurable: true, value: {
            postTask(task, options) { tasks.push({task, options}); }
        }});
        let calls = 0;
        postBackground(() => calls++);
        assert.equal(calls, 0);
        assert.equal(tasks.length, 1);
        assert.equal(tasks[0].options.priority, 'background');
        tasks[0].task();
        assert.equal(calls, 1);
    } finally {
        if (previous) Object.defineProperty(globalThis, 'scheduler', previous);
        else delete globalThis.scheduler;
    }
});
