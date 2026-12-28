import {readdir} from 'node:fs/promises';
import {join} from 'node:path';
// This is a host policy, not a hand-maintained project list. A new backend in
// an existing platform family is automatically included; unknown families fail.
export function bridgeHost(name) {
    if(/^Mxui\.(WinForms|WinUI|Windows|Android)(\.|$)/.test(name))return 'windows';
    if(/^Mxui\.(macOS|iOS|Apple)(\.|$)/.test(name))return 'macos';
    if(/^Mxui\.(GTK|GTK4|Wasm|Linux|Cups|Dbus|GStreamer|Portal|HarmonyOS)(\.|$)/.test(name))return 'linux';
    throw Error(`Bridge has no build-host policy: ${name}`);
}
export async function bridgeProjects(root) {
    const result=[];
    for(const directory of await readdir(root,{withFileTypes:true})) {
        if(!directory.isDirectory())continue;
        for(const file of await readdir(join(root,directory.name)))if(file.endsWith('.csproj'))
            result.push({name:file.slice(0,-7),host:bridgeHost(file.slice(0,-7)),relative:`Source/Bridges/${directory.name}/${file}`});
    }
    if(!result.length)throw Error('No bridge projects discovered.');
    return result.sort((a,b)=>a.relative.localeCompare(b.relative,'en'));
}
