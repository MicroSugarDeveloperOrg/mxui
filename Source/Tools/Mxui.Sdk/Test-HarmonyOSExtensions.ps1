#Requires -Version 7.0
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
)
$ErrorActionPreference = 'Stop'

function Check([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
}

$harmonyTargets = Join-Path $RepoRoot 'Source/Tools/Mxui.Sdk/Sdk/HarmonyOS.targets'

$root = Join-Path ([IO.Path]::GetTempPath()) "mxui-c453-test-$PID"
New-Item -ItemType Directory -Force $root | Out-Null

function Run-SyncProject([string]$Dir, [string]$ProjectBody, [string[]]$ExtraArgs = @()) {
    $hapDir = Join-Path $Dir 'Platforms/HarmonyOS/hap'
    New-Item -ItemType Directory -Force (Join-Path $hapDir 'entry/src/main/ets/mxui') | Out-Null
    $bp = Join-Path $hapDir 'build-profile.json5'
    if (-not (Test-Path $bp)) { Set-Content -LiteralPath $bp '{}' -Encoding utf8NoBOM }
    $mj = Join-Path $hapDir 'entry/src/main/module.json5'
    if (-not (Test-Path $mj)) { Set-Content -LiteralPath $mj '{"module":{"name":"entry","requestPermissions":[]}}' -Encoding utf8NoBOM }
    $csproj = Join-Path $Dir 'App.csproj'
    $xml = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <MxuiPlatform>HarmonyOS</MxuiPlatform>
    <MxuiSourceRoot>$RepoRoot</MxuiSourceRoot>
    <OhosHapProjectDir>$hapDir</OhosHapProjectDir>
    <MxuiEnableHarmonyOSHost Condition="'`$(MxuiEnableHarmonyOSHost)' == ''">true</MxuiEnableHarmonyOSHost>
  </PropertyGroup>
  $ProjectBody
  <Import Project="$harmonyTargets" />
</Project>
"@
    Set-Content -LiteralPath $csproj $xml -Encoding utf8NoBOM
    $out = & dotnet msbuild $csproj -nologo -t:MxuiSyncHarmonyOSHost @ExtraArgs 2>&1
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($out -join "`n"); HapDir = $hapDir }
}

function Invoke-PrepareHost([string]$HapDir) {
    $node = Get-Command node -ErrorAction SilentlyContinue
    if (-not $node) {
        $cltNode = Join-Path $HOME 'opt/hmos/command-line-tools/tool/node/bin/node'
        if (Test-Path $cltNode) { $node = $cltNode }
    } else { $node = $node.Source }
    Check ([bool]$node) 'node is required to execute prepareHost.ts'
    $prepareTs = Join-Path $HapDir 'mxui/Build/HarmonyOS/prepareHost.ts'
    $prepareJs = Join-Path $HapDir 'mxui/Build/HarmonyOS/prepareHost.cjs'
    $ts = Get-Content -LiteralPath $prepareTs -Raw
    # Strip lightweight TypeScript syntax so plain Node can run the exact prepareHost.ts logic.
    $js = $ts -replace "import \* as fs from 'fs';", "const fs = require('fs');" `
              -replace "import \* as path from 'path';", "const path = require('path');" `
              -replace "(?s)interface ExtensionManifest \{.*?\}", "" `
              -replace "export function prepareHost\(entry: string\): void", "exports.prepareHost = function prepareHost(entry)" `
              -replace "function write\(file: string, content: string\): void", "function write(file, content)" `
              -replace "function prune\(dir: string\): void", "function prune(dir)" `
              -replace "\(file: string\) =>", "(file) =>" `
              -replace " as ExtensionManifest", "" `
              -replace "new Set<string>\(\)", "new Set()"
    Set-Content -LiteralPath $prepareJs $js -Encoding utf8NoBOM
    $entryDir = Join-Path $HapDir 'entry'
    & $node -e "require(process.argv[1]).prepareHost(process.argv[2]);" $prepareJs $entryDir
    Check ($LASTEXITCODE -eq 0) "prepareHost failed for $HapDir"
    Remove-Item -LiteralPath $prepareJs -Force
}

try {
    # Shared fixture extension files
    $fixtures = Join-Path $root 'fixtures'
    New-Item -ItemType Directory -Force "$fixtures/pkgA", "$fixtures/pkgB", "$fixtures/projExt" | Out-Null
    Set-Content -LiteralPath "$fixtures/pkgA/Utils.ets" "export const TAG_A = 'A';" -Encoding utf8NoBOM
    Set-Content -LiteralPath "$fixtures/pkgA/HandlerA.ets" "export function createA() { return { handle: () => -1 }; }" -Encoding utf8NoBOM
    Set-Content -LiteralPath "$fixtures/pkgB/Utils.ets" "export const TAG_B = 'B';" -Encoding utf8NoBOM
    Set-Content -LiteralPath "$fixtures/pkgB/HandlerB.ets" "export function createB() { return { handle: () => -1 }; }" -Encoding utf8NoBOM
    Set-Content -LiteralPath "$fixtures/projExt/ProjBle.ets" "export function createProjBle() { return { handle: () => -1 }; }" -Encoding utf8NoBOM
    Set-Content -LiteralPath "$fixtures/projExt/ProjExt.csproj" @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <Target Name="GetMxuiHarmonyOSArkTS" Returns="@(_Out)">
    <ItemGroup>
      <_Out Include="`$(MSBuildThisFileDirectory)ProjBle.ets" PackageId="Mxui.Proj.Ble" LogicalName="ProjBle.ets" ServiceFactory="createProjBle" ServiceKindPrefixes="projble." />
    </ItemGroup>
  </Target>
  <Target Name="GetMxuiHarmonyOSRequiredPermissions" Returns="@(_Perms)">
    <ItemGroup><_Perms Include="ohos.permission.ACCESS_BLUETOOTH" PackageId="Mxui.Proj.Ble" /></ItemGroup>
  </Target>
</Project>
"@ -Encoding utf8NoBOM

    # Group 1: 0 extensions -> 0 extra files, empty registry
    $d1 = Join-Path $root 'g1-zero'
    $r1 = Run-SyncProject $d1 ''
    Check ($r1.ExitCode -eq 0) "Group 1 failed: $($r1.Output)"
    Invoke-PrepareHost $r1.HapDir
    $reg1 = Get-Content -LiteralPath (Join-Path $r1.HapDir 'entry/src/main/ets/mxui/MxuiServiceRegistry.ets') -Raw
    Check ($reg1.Contains('Auto-generated by Mxui.Sdk') -and $reg1.Contains('return [];')) "Group 1 registry unexpected: $reg1"
    Check (-not (Test-Path (Join-Path $r1.HapDir 'mxui/extensions/arkts'))) 'Group 1 created arkts dir for 0 extensions'
    Check (-not (Test-Path (Join-Path $r1.HapDir 'entry/src/main/ets/mxui/extensions'))) 'Group 1 created entry extensions dir for 0 extensions'
    Check (Test-Path (Join-Path $r1.HapDir 'entry/src/main/ets/mxui/MxuiServiceExtension.ets')) 'Group 1 missing MxuiServiceExtension.ets'
    Write-Host 'PASS Group 1: 0 extensions -> 0 extra files/bytes, empty registry.'

    # Group 2: 1 extension via NuGet-style item + ProjectReference source mode
    $d2a = Join-Path $root 'g2-nuget'
    $r2a = Run-SyncProject $d2a @"
  <ItemGroup>
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/Utils.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="Utils.ets" />
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/HandlerA.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="HandlerA.ets" ServiceFactory="createA" ServiceKindPrefixes="alpha." />
  </ItemGroup>
"@
    Check ($r2a.ExitCode -eq 0) "Group 2a failed: $($r2a.Output)"
    Invoke-PrepareHost $r2a.HapDir
    Check (Test-Path (Join-Path $r2a.HapDir 'entry/src/main/ets/mxui/extensions/mxui_harmonyos_alpha/Utils.ets')) 'Group 2a missing Utils.ets'
    $reg2a = Get-Content -LiteralPath (Join-Path $r2a.HapDir 'entry/src/main/ets/mxui/MxuiServiceRegistry.ets') -Raw
    Check ($reg2a.Contains("import { createA as ext0 } from './extensions/mxui_harmonyos_alpha/HandlerA';")) "Group 2a registry wrong: $reg2a"

    $d2b = Join-Path $root 'g2-projref'
    $r2b = Run-SyncProject $d2b "<ItemGroup><ProjectReference Include=`"$fixtures/projExt/ProjExt.csproj`" /></ItemGroup>"
    Check ($r2b.ExitCode -eq 0) "Group 2b failed: $($r2b.Output)"
    Check ($r2b.Output.Contains('MXUISDK018')) "Group 2b did not warn MXUISDK018 for missing ACCESS_BLUETOOTH: $($r2b.Output)"
    Invoke-PrepareHost $r2b.HapDir
    Check (Test-Path (Join-Path $r2b.HapDir 'entry/src/main/ets/mxui/extensions/mxui_proj_ble/ProjBle.ets')) 'Group 2b missing ProjBle.ets'
    Write-Host 'PASS Group 2: 1 extension (NuGet item + ProjectReference) auto-wired.'

    # Group 3: 2 extensions both shipping Utils.ets -> slug isolation & deterministic alphabetical order
    $d3 = Join-Path $root 'g3-merge'
    # Intentionally declare Zeta before Alpha to verify deterministic alphabetical ordering
    $r3 = Run-SyncProject $d3 @"
  <ItemGroup>
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgB/Utils.ets" PackageId="Mxui.HarmonyOS.Zeta" LogicalName="Utils.ets" />
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgB/HandlerB.ets" PackageId="Mxui.HarmonyOS.Zeta" LogicalName="HandlerB.ets" ServiceFactory="createB" ServiceKindPrefixes="zeta." />
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/Utils.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="Utils.ets" />
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/HandlerA.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="HandlerA.ets" ServiceFactory="createA" ServiceKindPrefixes="alpha." />
  </ItemGroup>
"@
    Check ($r3.ExitCode -eq 0) "Group 3 failed: $($r3.Output)"
    Invoke-PrepareHost $r3.HapDir
    Check ((Get-Content -LiteralPath (Join-Path $r3.HapDir 'entry/src/main/ets/mxui/extensions/mxui_harmonyos_alpha/Utils.ets') -Raw).Contains('TAG_A')) 'Group 3 Alpha Utils mismatch'
    Check ((Get-Content -LiteralPath (Join-Path $r3.HapDir 'entry/src/main/ets/mxui/extensions/mxui_harmonyos_zeta/Utils.ets') -Raw).Contains('TAG_B')) 'Group 3 Zeta Utils mismatch'
    $reg3 = Get-Content -LiteralPath (Join-Path $r3.HapDir 'entry/src/main/ets/mxui/MxuiServiceRegistry.ets') -Raw
    Check ($reg3.IndexOf('mxui_harmonyos_alpha') -lt $reg3.IndexOf('mxui_harmonyos_zeta')) "Group 3 order not deterministic: $reg3"
    Write-Host 'PASS Group 3: 2 extensions merged with slug isolation and deterministic order.'

    # Group 4: Conflict detection (MXUISDK016 duplicate LogicalName, MXUISDK017 StartsWith prefix conflict + builtin conflict)
    $d4a = Join-Path $root 'g4-dup-name'
    $r4a = Run-SyncProject $d4a @"
  <ItemGroup>
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/Utils.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="Dup.ets" />
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgB/Utils.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="Dup.ets" />
  </ItemGroup>
"@
    Check ($r4a.ExitCode -ne 0 -and $r4a.Output.Contains('MXUISDK016')) "Group 4a expected MXUISDK016: $($r4a.Output)"

    $d4b = Join-Path $root 'g4-prefix-sub'
    $r4b = Run-SyncProject $d4b @"
  <ItemGroup>
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/HandlerA.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="HandlerA.ets" ServiceFactory="createA" ServiceKindPrefixes="ble." />
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgB/HandlerB.ets" PackageId="Mxui.HarmonyOS.Beta" LogicalName="HandlerB.ets" ServiceFactory="createB" ServiceKindPrefixes="ble.scan." />
  </ItemGroup>
"@
    Check ($r4b.ExitCode -ne 0 -and $r4b.Output.Contains('MXUISDK017')) "Group 4b expected MXUISDK017 for ble. vs ble.scan.: $($r4b.Output)"

    $d4c = Join-Path $root 'g4-prefix-builtin'
    # Extract every kind === '...' and kind.startsWith('...') from MxuiHost.ets and MxuiServices.ets
    # plus 'web.' to verify all built-in host commands are rejected with MXUISDK017.
    $arktsDir = Join-Path $RepoRoot 'Source/Shared/ProjectHarmonyOSHostShared/ArkTS'
    $builtinKinds = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    foreach ($hostEts in @('MxuiHost.ets', 'MxuiServices.ets')) {
        $src = Get-Content -LiteralPath (Join-Path $arktsDir $hostEts) -Raw
        foreach ($m in [regex]::Matches($src, "kind\s*===\s*'([^']+)'|kind\.startsWith\('([^']+)'\)")) {
            $k = if ($m.Groups[1].Success) { $m.Groups[1].Value } else { $m.Groups[2].Value }
            if ($k) { [void]$builtinKinds.Add($k) }
        }
    }
    [void]$builtinKinds.Add('web.')
    Check ($builtinKinds.Count -ge 15) "Group 4c extracted too few built-in kinds ($($builtinKinds.Count))"
    $joinedKinds = ($builtinKinds | Sort-Object) -join ','
    $r4c = Run-SyncProject $d4c @"
  <ItemGroup>
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/HandlerA.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="HandlerA.ets" ServiceFactory="createA" ServiceKindPrefixes="$joinedKinds" />
  </ItemGroup>
"@
    Check ($r4c.ExitCode -ne 0) "Group 4c expected failure for built-in prefixes: $($r4c.Output)"
    foreach ($k in $builtinKinds) {
        Check ($r4c.Output.Contains("prefix '$k'") -and $r4c.Output.Contains('MXUISDK017')) "Group 4c missing MXUISDK017 for built-in host kind '$k': $($r4c.Output)"
    }

    $d4d = Join-Path $root 'g4-missing-prefixes'
    $r4d = Run-SyncProject $d4d @"
  <ItemGroup>
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/HandlerA.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="HandlerA.ets" ServiceFactory="createA" />
  </ItemGroup>
"@
    Check ($r4d.ExitCode -ne 0 -and $r4d.Output.Contains('MXUISDK017')) "Group 4d expected MXUISDK017 when ServiceFactory has no ServiceKindPrefixes: $($r4d.Output)"
    Write-Host "PASS Group 4: MXUISDK016 duplicate, MXUISDK017 missing prefixes, bidirectional & all $($builtinKinds.Count) built-in host kinds rejected."

    # Group 5: Incremental mtime stability & stale removal cleanup
    $d5 = Join-Path $root 'g5-incremental'
    $body5 = @"
  <ItemGroup>
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/Utils.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="Utils.ets" />
    <MxuiHarmonyOSArkTS Include="$fixtures/pkgA/HandlerA.ets" PackageId="Mxui.HarmonyOS.Alpha" LogicalName="HandlerA.ets" ServiceFactory="createA" ServiceKindPrefixes="alpha." />
  </ItemGroup>
"@
    $r5a = Run-SyncProject $d5 $body5
    Check ($r5a.ExitCode -eq 0) "Group 5 initial build failed"
    Invoke-PrepareHost $r5a.HapDir
    $regPath5 = Join-Path $r5a.HapDir 'entry/src/main/ets/mxui/MxuiServiceRegistry.ets'
    $utilPath5 = Join-Path $r5a.HapDir 'entry/src/main/ets/mxui/extensions/mxui_harmonyos_alpha/Utils.ets'
    $tReg1 = (Get-Item $regPath5).LastWriteTimeUtc
    $tUtil1 = (Get-Item $utilPath5).LastWriteTimeUtc
    Start-Sleep -Milliseconds 1100
    $r5b = Run-SyncProject $d5 $body5
    Check ($r5b.ExitCode -eq 0) "Group 5 incremental rebuild failed"
    Invoke-PrepareHost $r5b.HapDir
    Check ((Get-Item $regPath5).LastWriteTimeUtc -eq $tReg1) 'Group 5 incremental rebuild touched MxuiServiceRegistry.ets mtime'
    Check ((Get-Item $utilPath5).LastWriteTimeUtc -eq $tUtil1) 'Group 5 incremental rebuild touched Utils.ets mtime'
    # Remove extension -> stale files and extensions dir must be pruned
    $r5c = Run-SyncProject $d5 ''
    Check ($r5c.ExitCode -eq 0) "Group 5 removal build failed"
    Invoke-PrepareHost $r5c.HapDir
    Check (-not (Test-Path (Join-Path $r5c.HapDir 'mxui/extensions/arkts'))) 'Group 5 stale staged arkts dir remained'
    Check (-not (Test-Path (Join-Path $r5c.HapDir 'entry/src/main/ets/mxui/extensions'))) 'Group 5 stale entry extensions dir remained'
    Check ((Get-Content -LiteralPath $regPath5 -Raw).Contains('return [];')) 'Group 5 registry not reset to empty'
    Write-Host 'PASS Group 5: Incremental mtime preserved and removed extension pruned cleanly.'

    # Group 6: Read-only module.json5 MXUISDK018 warning & MxuiEnableHarmonyOSHost=false opt-out
    $d6 = Join-Path $root 'g6-perms'
    New-Item -ItemType Directory -Force "$d6/Platforms/HarmonyOS/hap/entry/src/main" | Out-Null
    $mj6 = "$d6/Platforms/HarmonyOS/hap/entry/src/main/module.json5"
    $origMj = '{"module":{"name":"entry","requestPermissions":[]}}'
    [IO.File]::WriteAllText($mj6, $origMj)
    $r6a = Run-SyncProject $d6 @"
  <ItemGroup>
    <MxuiHarmonyOSRequiredPermission Include="ohos.permission.ACCESS_BLUETOOTH" PackageId="Mxui.HarmonyOS.Bluetooth" />
  </ItemGroup>
"@
    Check ($r6a.ExitCode -eq 0 -and $r6a.Output.Contains('MXUISDK018')) "Group 6a expected MXUISDK018 warning: $($r6a.Output)"
    Check ([IO.File]::ReadAllText($mj6) -eq $origMj) 'Group 6a modified module.json5!'
    # Add permission -> warning disappears
    Set-Content -LiteralPath $mj6 '{"module":{"name":"entry","requestPermissions":[{"name":"ohos.permission.ACCESS_BLUETOOTH"}]}}' -Encoding utf8NoBOM
    $r6b = Run-SyncProject $d6 @"
  <ItemGroup>
    <MxuiHarmonyOSRequiredPermission Include="ohos.permission.ACCESS_BLUETOOTH" PackageId="Mxui.HarmonyOS.Bluetooth" />
  </ItemGroup>
"@
    Check ($r6b.ExitCode -eq 0 -and -not $r6b.Output.Contains('MXUISDK018')) "Group 6b still warned MXUISDK018 after permission added: $($r6b.Output)"
    # MxuiEnableHarmonyOSHost=false -> generates nothing
    $d6c = Join-Path $root 'g6-optout'
    $r6c = Run-SyncProject $d6c '' @('-p:MxuiEnableHarmonyOSHost=false')
    Check ($r6c.ExitCode -eq 0 -and -not (Test-Path (Join-Path $r6c.HapDir 'mxui'))) 'Group 6c generated files when MxuiEnableHarmonyOSHost=false'
    Write-Host 'PASS Group 6: Read-only MXUISDK018 warning & MxuiEnableHarmonyOSHost=false passed.'

    # Group 7: Upgrade legacy rc.4 HarmonyOS HAP (no MxuiServiceRegistry.ets / no MxuiServiceExtension.ets)
    $d7 = Join-Path $root 'g7-rc4-upgrade'
    $legacyEts = Join-Path $d7 'Platforms/HarmonyOS/hap/entry/src/main/ets/mxui'
    New-Item -ItemType Directory -Force $legacyEts | Out-Null
    Set-Content -LiteralPath (Join-Path $legacyEts 'MxuiServices.ets') "// legacy rc.4 MxuiServices without registry" -Encoding utf8NoBOM
    $r7 = Run-SyncProject $d7 ''
    Check ($r7.ExitCode -eq 0) "Group 7 rc.4 upgrade failed: $($r7.Output)"
    Invoke-PrepareHost $r7.HapDir
    Check (Test-Path (Join-Path $legacyEts 'MxuiServiceExtension.ets')) 'Group 7 missing MxuiServiceExtension.ets after upgrade'
    Check (Test-Path (Join-Path $legacyEts 'MxuiServiceRegistry.ets')) 'Group 7 missing MxuiServiceRegistry.ets after upgrade'
    $svc7 = Get-Content -LiteralPath (Join-Path $legacyEts 'MxuiServices.ets') -Raw
    Check ($svc7.Contains("from './MxuiServiceRegistry'") -and $svc7.Contains("from './MxuiServiceExtension'")) 'Group 7 MxuiServices.ets not upgraded'
    Write-Host 'PASS Group 7: Legacy rc.4 HarmonyOS HAP upgraded cleanly on first sync.'

    Write-Host 'ALL 7 C453 HARMONYOS EXTENSION GROUPS PASSED.'
}
finally {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
