// Run on a desktop host with its native .NET workload installed. The SDK and
// template come from fresh packages; framework libraries use source references.
import {spawn} from 'node:child_process';
import {mkdtemp,mkdir,readFile,writeFile,readdir,open,stat,realpath} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join,resolve} from 'node:path';
import {fileURLToPath} from 'node:url';
import {packageVersion,requireTemplateSdk,bundleExecutable} from './verification/delivery-artifacts.mjs';

const root=fileURLToPath(new URL('../',import.meta.url));
const platform=process.platform==='darwin'?'macOS':process.platform==='win32'?'WinForms':null;
if(!platform)throw Error('Delivery launch requires macOS or Windows.');
const output=resolve(process.env.MXUI_DELIVERY_RESULTS||join(root,'TestResults/singleproject-delivery'));
await mkdir(output,{recursive:true});
// Keep the consumer outside the repository: repository Directory.Build.props
// must not supply SDK defaults that a dotnet-new user would not receive.
const run=await realpath(await mkdtemp(join(tmpdir(),'mxui-delivery-')));
const feed=join(run,'feed'),cache=join(run,'packages'),created=join(run,'CreatedDeliveryApp');
await mkdir(feed);await mkdir(cache);
const rows=[];let sequence=0;
const extraProperties=JSON.parse(process.env.MXUI_DELIVERY_BUILD_PROPERTIES||'[]');
if(!Array.isArray(extraProperties)||extraProperties.some(p=>typeof p!=='string'||!p.startsWith('-p:')))throw Error('Build properties must be a JSON array of -p: arguments.');
const env={...process.env};delete env.MXUI_SOURCE_ROOT;
const save=()=>writeFile(join(output,'summary.json'),JSON.stringify({platform,run,frameworkReferences:'source',nativeAot:false,rows},null,2)+'\n');
async function command(name,args,{isolated=false,capture=false,cwd=root}={}) {
    const path=join(output,`${++sequence}-${name}.log`),log=await open(path,'w');
    const started=Date.now();let text='',exitCode;
    try {
        exitCode=await new Promise((done,fail)=>{
            const child=spawn('dotnet',args,{cwd,env:{...env,...(isolated?{NUGET_PACKAGES:cache}:{})},stdio:['ignore',capture?'pipe':log.fd,log.fd]});
            if(capture)child.stdout.on('data',data=>{text+=data;});
            const timer=setTimeout(()=>{child.kill();},20*60*1000);
            child.once('error',error=>{clearTimeout(timer);fail(error);});
            child.once('exit',code=>{clearTimeout(timer);done(code);});
        });
        if(capture)await log.write(text);
    } finally {await log.close();}
    rows.push({name,args,exitCode,log:path,milliseconds:Date.now()-started});await save();
    if(exitCode!==0)throw Error(`${name} failed (${exitCode}); see ${path}`);
    console.log(`PASS ${name}`);return text;
}
function xml(value){return value.replaceAll('&','&amp;').replaceAll('"','&quot;').replaceAll('<','&lt;');}
async function nugetConfig(sources) {
    await writeFile(join(created,'NuGet.Config'),`<configuration><packageSources><clear/>${sources.map((source,i)=>`<add key="source${i}" value="${xml(source)}"/>`).join('')}</packageSources><config><add key="globalPackagesFolder" value="${xml(cache)}"/></config></configuration>`);
}
async function filesBelow(directory,predicate) {
    const result=[];
    for(const item of await readdir(directory,{withFileTypes:true})) {
        const path=join(directory,item.name);
        if(predicate(item.name))result.push(path);
        else if(item.isDirectory())result.push(...await filesBelow(path,predicate));
    }
    return result;
}
async function launch(executable,configuration) {
    const marker=join(run,`${configuration}-window-ready.txt`),path=join(output,`${configuration}-startup.log`),log=await open(path,'w');
    const child=spawn(executable,[],{cwd:created,env:{...env,MXUI_DELIVERY_DRAW_MARKER:marker},stdio:['ignore',log.fd,log.fd]});
    let exited=false,spawnError;
    child.once('error',error=>{spawnError=error;exited=true;});
    const stopped=new Promise(done=>child.once('exit',code=>{exited=true;done(code);}));
    const deadline=Date.now()+45_000;let drawn=false;
    try {
        while(Date.now()<deadline&&!exited) {
            try {drawn=(await readFile(marker,'utf8'))==='ContentDraw';}catch{}
            if(drawn)break;
            await new Promise(done=>setTimeout(done,100));
        }
        if(!drawn||exited)throw Error(`Main view did not draw: ${spawnError??path}`);
        await new Promise(done=>setTimeout(done,1500));
        if(exited)throw Error(`App exited immediately after drawing: ${path}`);
        rows.push({name:`${configuration}-startup`,status:'passed',executable,contentDrawn:true,remainedAliveMilliseconds:1500,log:path});await save();
        console.log(`PASS ${configuration} native content draw`);
    } finally {
        if(!exited){child.kill();const timer=setTimeout(()=>child.kill('SIGKILL'),5000);await stopped;clearTimeout(timer);}
        await log.close();
    }
}
try {
    const dotnetVersion=(await command('selected-sdk',['--version'],{capture:true})).trim();
    if(!/^10\.0\.\d+$/.test(dotnetVersion))throw Error('Delivery gate requires a pinned stable .NET 10 SDK.');
    const sdkVersion=packageVersion(await readFile(join(root,'Source/Tools/Mxui.Sdk/Mxui.Sdk.csproj'),'utf8'));
    const templateVersion=packageVersion(await readFile(join(root,'Source/Tools/Mxui.Templates/Mxui.Templates.csproj'),'utf8'));
    requireTemplateSdk(await readFile(join(root,'Source/Tools/Mxui.Templates/content/singleproject/MxuiSingleProject.csproj'),'utf8'),sdkVersion);
    for(const project of ['Mxui.Sdk','Mxui.Templates'])await command(`pack-${project}`,['pack',`Source/Tools/${project}/${project}.csproj`,'-c','Release','-o',feed,'-m:1','-nr:false','-p:SourceLinkEnabled=false','-p:NuGetAudit=false','-p:UseSharedCompilation=false',...extraProperties]);
    const hive=join(run,'hive');
    await command('install-template',['new','install',join(feed,`MicroSugar.Mxui.Templates.${templateVersion}.nupkg`),'--debug:custom-hive',hive]);
    await command('create-project',['new','mxui.singleproject','-n','CreatedDeliveryApp','-o',created,'--debug:custom-hive',hive]);
    // Keep the outside consumer on the same exact SDK as the package builds.
    await writeFile(join(run,'global.json'),JSON.stringify({sdk:{version:dotnetVersion,allowPrerelease:false,rollForward:'disable'}}));
    const project=join(created,'CreatedDeliveryApp.csproj');
    requireTemplateSdk(await readFile(project,'utf8'),sdkVersion);
    for(const host of ['WinForms','WinUI','GTK3','GTK4','macOS','iOS','Android','Wasm'])await stat(join(created,`Platforms/${host}/PlatformStartup.cs`));
    await nugetConfig([feed]);
    const raw=await command('isolated-packed-sdk',['msbuild',project,'-nologo',`-p:MxuiPlatform=${platform}`,'-p:MxuiEnableDefaultReferences=false','-p:ExcludeRestorePackageImports=true','-getProperty:UsingMxuiSdk,RootNamespace,MSBuildAllProjects','-getItem:Compile'],{isolated:true,capture:true,cwd:created});
    const probe=JSON.parse(raw);
    const packedSdk=join(cache,'mxui.sdk',sdkVersion);
    await stat(join(packedSdk,'Sdk','Sdk.props'));
    if(probe.Properties.UsingMxuiSdk!=='true'||probe.Properties.RootNamespace!=='CreatedDeliveryApp')throw Error('Generated project did not resolve packed SDK/defaults.');
    if(probe.Items.Compile.some(item=>/Platforms[\\/](Android|Wasm)[\\/]/.test(item.Identity)))throw Error('Inactive platform source entered desktop build.');
    rows.push({name:'packed-sdk-resolution',status:'passed',sdkVersion,templateVersion,packedSdk});await save();
    await nugetConfig([feed,...(process.env.MXUI_DELIVERY_RESTORE_SOURCES?process.env.MXUI_DELIVERY_RESTORE_SOURCES.split('|'):['https://api.nuget.org/v3/index.json'])]);
    // Test-only instrumentation in the generated consumer, never in the template
    // or Gallery. Observe real content drawing, without forcing layout, focus or
    // paint. PlatformInitialized/Shown depend on activation on some desktop hosts.
    await writeFile(join(created,'Views','DeliveryDrawProbe.cs'),`namespace CreatedDeliveryApp.Views;
public partial class MainView
{
    private bool _deliveryDrawReported;
    protected override void OnDraw(MicroSugar.Mxui.Rendering.IDrawingContext context)
    {
        base.OnDraw(context);
        if (_deliveryDrawReported) return;
        var path = System.Environment.GetEnvironmentVariable("MXUI_DELIVERY_DRAW_MARKER");
        if (!string.IsNullOrEmpty(path)) System.IO.File.WriteAllText(path, "ContentDraw");
        _deliveryDrawReported = true;
    }
}
`);
    for(const configuration of ['Debug','Release']) {
        const rid=platform==='macOS'?`osx-${process.arch==='arm64'?'arm64':'x64'}`:'win-x64';
        await command(`${configuration}-build`,['build',project,'-c',configuration,'-r',rid,`-p:MxuiPlatform=${platform}`,'-p:MxuiRenderMode=Software',`-p:MxuiSourceRoot=${root}`,'-p:PublishAot=false','-p:RunAOTCompilation=false','-p:SourceLinkEnabled=false','-p:NuGetAudit=false','-m:1','-nr:false','-p:UseSharedCompilation=false',...extraProperties],{isolated:true,cwd:created});
        const bin=join(created,'bin',platform,configuration,'Software');let executable;
        if(platform==='macOS') {
            const bundles=await filesBelow(bin,name=>name==='CreatedDeliveryApp.app');
            if(bundles.length!==1)throw Error(`Expected one app bundle, found ${bundles.length}.`);
            const plist=join(bundles[0],'Contents','Info.plist');
            const {execFileSync}=await import('node:child_process');
            const name=execFileSync('/usr/bin/plutil',['-extract','CFBundleExecutable','raw','-o','-',plist],{encoding:'utf8'}).trim();
            executable=await bundleExecutable(bundles[0],name);
            const architecture=execFileSync('/usr/bin/file',[executable],{encoding:'utf8'}).trim();
            if(!architecture.includes('Mach-O')||!architecture.includes(process.arch==='arm64'?'arm64':'x86_64'))throw Error(`Unexpected bundle executable architecture: ${architecture}`);
            rows.push({name:`${configuration}-bundle`,status:'passed',bundle:bundles[0],executable,architecture});await save();
        } else {
            const executables=await filesBelow(bin,name=>name==='CreatedDeliveryApp.exe');
            if(executables.length!==1)throw Error(`Expected one desktop executable, found ${executables.length}.`);
            executable=executables[0];
            if((await readFile(executable)).subarray(0,2).toString('ascii')!=='MZ')throw Error('Windows executable has no PE signature.');
        }
        await launch(executable,configuration);
    }
} catch(error) {
    rows.push({name:'delivery',status:'failed',error:String(error)});await save();throw error;
}
console.log(`PASS ${platform} packed SDK/template delivery; evidence: ${output}`);
