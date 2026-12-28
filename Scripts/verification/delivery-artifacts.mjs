import {access,stat} from 'node:fs/promises';
import {constants} from 'node:fs';
import {join} from 'node:path';

export function packageVersion(xml) {
    const version=xml.match(/<Version>\s*([^<\s]+)\s*<\/Version>/)?.[1];
    if(!version)throw Error('Package has no explicit Version.');
    return version;
}
export function requireTemplateSdk(xml,version) {
    const sdk=xml.match(/<Project\s+Sdk="Mxui\.Sdk\/([^"]+)"/)?.[1];
    if(sdk!==version)throw Error(`Template SDK ${sdk??'(missing)'} differs from packed SDK ${version}.`);
}
export async function bundleExecutable(bundle,name) {
    if(!name||name==='.'||name==='..'||/[\\/]/.test(name))throw Error('Invalid CFBundleExecutable.');
    const executable=join(bundle,'Contents','MacOS',name);
    if(!(await stat(executable)).isFile())throw Error('Bundle executable is not a regular file.');
    await access(executable,constants.X_OK);
    return executable;
}
