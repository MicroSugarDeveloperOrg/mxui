import {test} from 'node:test';
import assert from 'node:assert/strict';
import {mkdtemp,mkdir,writeFile,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {bridgeHost,bridgeProjects} from '../../../Scripts/verification/bridge-projects.mjs';
import {packageVersion,requireTemplateSdk,bundleExecutable} from '../../../Scripts/verification/delivery-artifacts.mjs';

test('all current bridge families have exactly one build host; an unknown family fails',async()=>{
    const projects=await bridgeProjects(fileURLToPath(new URL('../../Bridges/',import.meta.url)));
    assert.ok(projects.length>0);
    assert.equal(new Set(projects.map(p=>p.relative)).size,projects.length);
    for(const name of ['Mxui.WinForms.Render.Direct2D','Mxui.WinUI.Render.Skia','Mxui.Android.Render3D.Vulkan'])assert.equal(bridgeHost(name),'windows');
    for(const name of ['Mxui.macOS.Render.Metal','Mxui.iOS.Render.Skia','Mxui.Apple.Media.FFmpeg'])assert.equal(bridgeHost(name),'macos');
    for(const name of ['Mxui.GTK.Render.OpenGL','Mxui.GTK4.Render.Skia','Mxui.Wasm.Render.Dom','Mxui.Dbus.StatusNotifier'])assert.equal(bridgeHost(name),'linux');
    assert.throws(()=>bridgeHost('Mxui.NewPlatform.Render'),/no build-host policy/);
    for(const host of ['windows','macos','linux'])assert.ok(projects.some(p=>p.host===host));
});

test('a stale generated SDK reference fails even if an old SDK is cached',()=>{
    const version=packageVersion('<Project><PropertyGroup><Version>0.1.12</Version></PropertyGroup></Project>');
    requireTemplateSdk('<Project Sdk="Mxui.Sdk/0.1.12">',version);
    assert.throws(()=>requireTemplateSdk('<Project Sdk="Mxui.Sdk/0.1.10">',version),/differs/);
    assert.throws(()=>packageVersion('<Project/>'),/Version/);
});

test('an app bundle must contain its declared runnable executable',async()=>{
    const root=await mkdtemp(join(tmpdir(),'mxui-bundle-contract-'));
    try {
        const directory=join(root,'Contents','MacOS');await mkdir(directory,{recursive:true});
        await assert.rejects(bundleExecutable(root,'Missing'));
        for(const name of ['','..','../Elsewhere','path/file','path\\file'])await assert.rejects(bundleExecutable(root,name),/Invalid/);
        const path=join(directory,'CreatedApp');await writeFile(path,'#!/bin/sh\nexit 0\n',{mode:0o755});
        assert.equal(await bundleExecutable(root,'CreatedApp'),path);
        await mkdir(join(directory,'Folder'));
        await assert.rejects(bundleExecutable(root,'Folder'),/regular file/);
    } finally {await rm(root,{recursive:true,force:true});}
});
