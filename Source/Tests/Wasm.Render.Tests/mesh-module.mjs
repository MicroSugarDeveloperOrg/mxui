// Node contract tests use the actual browser module with only its URL remapped.
import {readFile} from 'node:fs/promises';
const assets=new URL('../../Bridges/Mxui.Wasm.Render/wwwroot/',import.meta.url);
const data=source=>'data:text/javascript;base64,'+Buffer.from(source).toString('base64');
const shaders=data(await readFile(new URL('mesh-shaders.js',assets),'utf8'));
export const triangleModuleUrl=data((await readFile(new URL('triangle-gpu.js',assets),'utf8')).replace("'./mesh-shaders.js'",JSON.stringify(shaders)));
export const workerModuleUrl=data((await readFile(new URL('triangle-worker-client.js',assets),'utf8')).replaceAll('import.meta.url', JSON.stringify(new URL('triangle-worker-client.js',assets).href)));

export const hdrModuleUrl=data(await readFile(new URL('hdr-output.js',assets),'utf8'));
