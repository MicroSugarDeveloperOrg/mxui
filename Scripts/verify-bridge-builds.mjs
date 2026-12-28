import {bridgeProjects} from './verification/bridge-projects.mjs';
import {fileURLToPath} from 'node:url';
import {resolve,join} from 'node:path';
import {mkdir,writeFile,open} from 'node:fs/promises';
import {spawn} from 'node:child_process';
const root=fileURLToPath(new URL('../',import.meta.url));
const args=process.argv.slice(2),host=args[args.indexOf('--host')+1];
if(!args.includes('--host')||!['windows','linux','macos'].includes(host))throw Error('Required: --host windows|linux|macos [--list]');
const projects=await bridgeProjects(join(root,'Source/Bridges'));
if(args.includes('--list')){console.log(JSON.stringify({host,all:projects.length,projects:projects.filter(p=>p.host===host)},null,2));process.exit(0);}
const output=resolve(process.env.MXUI_BRIDGE_RESULTS||join(root,'TestResults/bridge-builds',host));
await mkdir(output,{recursive:true});const rows=[];
for(const project of projects) {
    if(project.host!==host){rows.push({...project,status:'other-host'});continue;}
    const log=await open(join(output,project.name+'.log'),'w');
    const command=['build',project.relative,'-c','Release','-p:SourceLinkEnabled=false','-p:NuGetAudit=false','-m:1','-nr:false','-p:UseSharedCompilation=false'];
    const started=Date.now();let code;
    try {code=await new Promise((done,fail)=>{const child=spawn('dotnet',command,{cwd:root,stdio:['ignore',log.fd,log.fd]});child.on('error',fail);child.on('exit',done);});}
    catch(error){code=-1;await log.write(String(error));}
    finally {await log.close();}
    rows.push({...project,status:code===0?'passed':'failed',exitCode:code,milliseconds:Date.now()-started,command});
    await writeFile(join(output,'summary.json'),JSON.stringify({host,rows},null,2)+'\n');
    console.log(`${code===0?'PASS':'FAIL'} ${project.name}`);
}
await writeFile(join(output,'summary.json'),JSON.stringify({host,rows},null,2)+'\n');
if(!rows.some(r=>r.status==='passed')||rows.some(r=>r.status==='failed'))process.exitCode=1;
