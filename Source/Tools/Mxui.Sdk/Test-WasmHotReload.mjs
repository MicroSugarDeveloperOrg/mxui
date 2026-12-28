import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('./Sdk/WasmHotReload.lib.module.js', import.meta.url), 'utf8');
let sequence = 0;
async function load() {
    delete globalThis.Blazor;
    globalThis.document = { baseURI: 'http://localhost/' };
    return import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}#${++sequence}`);
}
function runtime(candidate) {
    return { getAssemblyExports: async name => {
        assert.equal(name, 'Microsoft.DotNet.HotReload.WebAssembly.Browser');
        return { Microsoft: { DotNet: { HotReload: { WebAssembly: { Browser: { WebAssemblyHotReload: candidate } } } } } };
    } };
}

const disabled = await load();
const disabledConfig = { debugLevel: 0 };
disabled.onRuntimeConfigLoaded(disabledConfig);
await disabled.onRuntimeReady({ getAssemblyExports() { assert.fail('Disabled runtime loaded the agent.'); } });
assert.equal(disabledConfig.environmentVariables, undefined);
assert.equal(globalThis.Blazor, undefined);

const enabled = await load();
const config = { debugLevel: -1, environmentVariables: { CUSTOM: 'retained' } };
enabled.onRuntimeConfigLoaded(config);
assert.equal(config.environmentVariables.DOTNET_MODIFIABLE_ASSEMBLIES, 'debug');
assert.equal(config.environmentVariables.__DOTNET_WATCH_BROWSER_TOOLS, 'true');
assert.equal(config.environmentVariables.CUSTOM, 'retained');
let initialized = 0;
let received;
const candidate = {
    GetApplyUpdateCapabilities: () => initialized ? 'Baseline AddMethodToExistingType' : '',
    InitializeAsync: async uri => { assert.equal(uri, document.baseURI); initialized++; },
    ApplyHotReloadDeltas: (json, level) => { received = [JSON.parse(json), level]; return JSON.stringify([{ message: 'applied', severity: 0 }]); }
};
await enabled.onRuntimeReady(runtime(candidate));
const api = globalThis.Blazor._internal;
assert.equal(api.getApplyUpdateCapabilities(), 'Baseline AddMethodToExistingType');
const delta = { moduleId: 'module', metadataDelta: 'AA==', ilDelta: 'AA==', pdbDelta: '', updatedTypes: [1] };
assert.deepEqual(api.applyHotReloadDeltas([delta], 2), [{ message: 'applied', severity: 0 }]);
assert.deepEqual(received, [[delta], 2]);
await enabled.onRuntimeReady(runtime(candidate));
assert.equal(initialized, 1);

const existing = await load();
const existingApi = { applyHotReloadDeltas() {} };
globalThis.Blazor = { _internal: existingApi };
existing.onRuntimeConfigLoaded({ debugLevel: -1 });
await existing.onRuntimeReady({ getAssemblyExports() { assert.fail('Existing agent replaced.'); } });
assert.equal(globalThis.Blazor._internal, existingApi);

const unavailable = await load();
unavailable.onRuntimeConfigLoaded({ debugLevel: -1 });
const originalError = console.error;
const failure = new Error('unavailable');
try {
    console.error = () => {};
    await unavailable.onRuntimeReady({ getAssemblyExports: async () => { throw failure; } });
} finally { console.error = originalError; }
assert.equal(globalThis.Blazor._internal.getApplyUpdateCapabilities(), '');
assert.throws(() => globalThis.Blazor._internal.applyHotReloadDeltas([], 0), error => error === failure);
delete globalThis.Blazor;
delete globalThis.document;
console.log('Passed SDK agent initialization, exact delta forwarding, idempotence, existing-agent preservation, disabled runtime and explicit apply failure.');
