// VS's browser-refresh transport expects this compatibility API even for a
// standalone .NET Wasm application. Use the SDK agent, without a Blazor runtime.
let enabled = false;

export function onRuntimeConfigLoaded(config) {
    enabled = config.debugLevel !== 0 && !globalThis.Blazor?._internal?.applyHotReloadDeltas;
    if (!enabled) return;
    config.environmentVariables ??= {};
    config.environmentVariables.DOTNET_MODIFIABLE_ASSEMBLIES ??= 'debug';
    config.environmentVariables.__DOTNET_WATCH_BROWSER_TOOLS ??= 'true';
}

export async function onRuntimeReady(runtime) {
    if (!enabled || globalThis.Blazor?._internal?.applyHotReloadDeltas) return;
    let agent;
    let failure = new Error('Mxui Wasm Hot Reload agent is not ready.');
    const api = (globalThis.Blazor ??= {})._internal ??= {};
    api.getApplyUpdateCapabilities = () => agent?.GetApplyUpdateCapabilities() ?? '';
    api.applyHotReloadDeltas = (deltas, loggingLevel) => {
        if (!agent) throw failure;
        return JSON.parse(agent.ApplyHotReloadDeltas(JSON.stringify(deltas), loggingLevel) ?? '[]');
    };
    try {
        const exports = await runtime.getAssemblyExports('Microsoft.DotNet.HotReload.WebAssembly.Browser');
        const candidate = exports.Microsoft.DotNet.HotReload.WebAssembly.Browser.WebAssemblyHotReload;
        if (!candidate.GetApplyUpdateCapabilities()) await candidate.InitializeAsync(document.baseURI);
        if (!candidate.GetApplyUpdateCapabilities())
            throw new Error('The SDK Hot Reload agent does not support updates in this runtime.');
        agent = candidate;
        console.debug('Mxui Wasm Hot Reload: SDK agent ready.');
    } catch (error) {
        failure = error;
        console.error('Mxui Wasm Hot Reload: SDK agent unavailable.', error);
    }
}
