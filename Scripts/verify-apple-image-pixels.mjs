// Native Apple host: generic dotnet testhost cannot initialize Quartz bindings.
import {spawn} from 'node:child_process';
import {mkdir,open,readFile,readdir,writeFile} from 'node:fs/promises';
import {join,resolve} from 'node:path';
import {fileURLToPath} from 'node:url';

if(process.platform!=='darwin')throw Error('Apple image pixels require macOS.');
const root=fileURLToPath(new URL('../',import.meta.url));
const output=resolve(process.env.MXUI_APPLE_IMAGE_RESULTS||join(root,'TestResults/apple-image-pixels'));
const extra=JSON.parse(process.env.MXUI_APPLE_IMAGE_BUILD_PROPERTIES||'[]');
if(!Array.isArray(extra)||extra.some(p=>typeof p!=='string'||!p.startsWith('-p:')))throw Error('Build properties must be a JSON array of -p: arguments.');
const rid=process.arch==='arm64'?'osx-arm64':'osx-x64';
await mkdir(output,{recursive:true});
const rows=[];
async function command(name,executable,args) {
    const logPath=join(output,name+'.log'),log=await open(logPath,'w');
    let exitCode;
    try {
        exitCode=await new Promise((done,fail)=>{
            const child=spawn(executable,args,{cwd:root,stdio:['ignore',log.fd,log.fd]});
            const timer=setTimeout(()=>child.kill(),10*60*1000);
            child.once('error',error=>{clearTimeout(timer);fail(error);});
            child.once('exit',code=>{clearTimeout(timer);done(code);});
        });
    } finally {await log.close();}
    rows.push({name,executable,args,exitCode,log:logPath});
    await writeFile(join(output,'summary.json'),JSON.stringify({rid,scope:'Native offscreen pixel assertions; not Gallery, screen-reader or performance acceptance',rows},null,2)+'\n');
    if(exitCode!==0)throw Error(`${name} failed (${exitCode}); see ${logPath}`);
}
const bin=join(output,'bin');
await command('build','dotnet',['build','Source/Tests/Apple.Image.Tests/Apple.Image.Tests.csproj','-c','Release','-r',rid,'-p:OutputPath='+bin+'/','-m:1','-nr:false','-p:UseSharedCompilation=false',...extra]);
async function findApps(directory) {
    const found=[];
    for(const entry of await readdir(directory,{withFileTypes:true}))if(entry.isDirectory()) {
        const path=join(directory,entry.name);
        if(entry.name.endsWith('.app'))found.push(path);else found.push(...await findApps(path));
    }
    return found;
}
const apps=await findApps(bin);
if(apps.length!==1)throw Error(`Expected one fresh probe bundle, found ${apps.length}`);
await command('pixels',join(apps[0],'Contents/MacOS/Apple.Image.Tests'),[]);
if(!(await readFile(join(output,'pixels.log'),'utf8')).includes('MXUI_APPLE_IMAGE_PIXELS_PASS'))throw Error('Native probe did not finish both pixel assertions.');
console.log('PASS Apple image pixels: crop, 2x scale, direct/brush orientation and centered mirror tiles');
