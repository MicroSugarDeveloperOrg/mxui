$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$project = Join-Path $repo 'Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj'
function Evaluate([string[]]$Properties) {
    $raw = & dotnet msbuild $project -nologo @Properties -getProperty:RunCommand,RunArguments,RunWorkingDirectory,_MxuiWasmLaunchFile,_MxuiWasmHostArguments,MxuiUseWasmLauncher,MxuiWasmEnableDebugging,DebuggerSupport,MetadataUpdaterSupport,WasmEnableHotReload,_MxuiWasmHotReloadInitializer,_DotNetWatchBrowserToolsEnabled -getItem:ProjectCapability,PackageReference,WasmEnvironmentVariable 2>&1
    if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
    return ($raw -join "`n" | ConvertFrom-Json -AsHashtable)
}
foreach ($mode in @('Software','NativeGpu','SkiaGpu')) {
    # The official host command comes from the restored WebAssembly package, separately for each platform.
    $raw = & dotnet restore $project "-p:Platform=Wasm-$mode" -p:NuGetAudit=false 2>&1
    if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
    $ordinary = Evaluate @("-p:Platform=Wasm-$mode")
    $cps = Evaluate @("-p:Platform=Wasm-$mode",'-p:DesignTimeBuild=true','-p:BuildingInsideVisualStudio=true','-p:ExcludeRestorePackageImports=true')
    if ($ordinary.Properties.RunArguments -ne $cps.Properties.RunArguments -or !$cps.Properties.RunArguments.Contains('Mxui.Wasm.Launcher.dll')) { throw "$mode CPS launch differs from the fully restored build." }
    if (!$cps.Properties._MxuiWasmLaunchFile.Replace('\','/').Contains("/Wasm/$mode/Debug/")) { throw 'Launch configurations collide across render modes.' }
    if (!$cps.Properties._MxuiWasmHotReloadInitializer.EndsWith('WasmHotReload.lib.module.js') -or $ordinary.Properties._MxuiWasmHotReloadInitializer) { throw 'VS runtime initializer is missing or entered script builds.' }
    if ($cps.Properties._DotNetWatchBrowserToolsEnabled -ne 'false') { throw 'VS still loads the second dotnet-watch browser client without its settings endpoint.' }
    $watch = Evaluate @("-p:Platform=Wasm-$mode",'-p:BuildingInsideVisualStudio=true','-p:DOTNET_WATCH=1')
    if ($watch.Properties._DotNetWatchBrowserToolsEnabled -eq 'false') { throw 'VS settings disabled an explicitly active dotnet-watch transport.' }
    foreach ($value in @($ordinary,$cps)) {
        foreach ($flag in @('MxuiWasmEnableDebugging','DebuggerSupport','MetadataUpdaterSupport','WasmEnableHotReload')) {
            if ($value.Properties[$flag] -ne 'true') { throw "$mode lost $flag in its debug configuration." }
        }
        foreach ($capability in @('DotNetCoreWeb','WebAssembly')) {
            if ($capability -notin $value.Items.ProjectCapability.Identity) { throw "$mode lacks VS capability $capability." }
        }
        $transport = @($value.Items.PackageReference | Where-Object Identity -eq 'Microsoft.AspNetCore.Components.WebAssembly.DevServer')
        if ($transport.Count -ne 1 -or $transport[0].IncludeAssets -ne 'none' -or $transport[0].PrivateAssets -ne 'all') { throw 'Browser debugger transport entered application runtime assets.' }
        $modifiable = @($value.Items.WasmEnvironmentVariable | Where-Object Identity -eq 'DOTNET_MODIFIABLE_ASSEMBLIES')
        if ($modifiable.Count -ne 1 -or $modifiable[0].Value -ne 'debug') { throw "$mode lacks runtime assembly update support." }
    }
}
foreach ($properties in @(@('-p:Configuration=Release'),@('-p:PublishAot=true'),@('-p:RunAOTCompilation=true'),@('-p:MxuiUseWasmLauncher=false'))) {
    $value = Evaluate (@('-p:Platform=Wasm-Software') + $properties)
    if ($value.Properties.RunArguments.Contains('Mxui.Wasm.Launcher.dll')) { throw 'Development launcher leaked into Release/AOT/explicit opt-out.' }
    if ('-p:MxuiUseWasmLauncher=false' -notin $properties -and ($value.Properties.MxuiWasmEnableDebugging -eq 'true' -or 'Microsoft.AspNetCore.Components.WebAssembly.DevServer' -in $value.Items.PackageReference.Identity)) { throw 'Browser debugger leaked into Release/AOT.' }
    if ('-p:MxuiUseWasmLauncher=false' -notin $properties -and 'DOTNET_MODIFIABLE_ASSEMBLIES' -in $value.Items.WasmEnvironmentVariable.Identity) { throw 'Modifiable-assembly environment leaked into Release/AOT.' }
}
foreach ($properties in @(@('-p:Configuration=Release'),@('-p:PublishAot=true'),@('-p:RunAOTCompilation=true'))) {
    $value = Evaluate (@('-p:Platform=Wasm-Software','-p:BuildingInsideVisualStudio=true') + $properties)
    if ($value.Properties._MxuiWasmHotReloadInitializer) { throw 'VS Hot Reload initializer leaked into Release/AOT.' }
}
$native = Evaluate @('-p:Platform=WinForms-x64-Software')
if ($native.Properties.RunArguments.Contains('Mxui.Wasm.Launcher.dll') -or 'DotNetCoreWeb' -in $native.Items.ProjectCapability.Identity -or 'Microsoft.AspNetCore.Components.WebAssembly.DevServer' -in $native.Items.PackageReference.Identity) { throw 'Browser debugger/launcher leaked into a native host.' }
$raw = & dotnet msbuild $project -nologo -p:Platform=Wasm-Software -p:MxuiWasmLaunchBrowser=false -t:MxuiPrepareWasmLaunch -getProperty:_MxuiWasmLaunchFile 2>&1
if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
[xml]$configuration = Get-Content -LiteralPath ($raw -join "`n").Trim() -Raw
if ($configuration.WasmLaunch.LaunchBrowser -ne 'false' -or !$configuration.WasmLaunch.Arguments.Contains('WasmAppHost.dll') -or $configuration.WasmLaunch.Arguments.Contains('Mxui.Wasm.Launcher.dll')) { throw 'Host configuration recurses into the launcher or lost browser opt-out.' }
$launchFile = ($raw -join "`n").Trim()
$expected = Get-Content -LiteralPath $launchFile -Raw
$raw = & dotnet msbuild $project -nologo -p:Platform=Wasm-Software -p:ExcludeRestorePackageImports=true -t:MxuiPrepareWasmLaunch 2>&1
if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
if ((Get-Content -LiteralPath $launchFile -Raw) -cne $expected) { throw 'A build without the host package imports overwrote the launch configuration.' }
$raw = & dotnet msbuild $project -nologo -p:Platform=Wasm-Software '-p:WasmHostArguments=--example a%3Bb&c' -t:MxuiPrepareWasmLaunch -getProperty:_MxuiWasmLaunchFile 2>&1
if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
[xml]$escaped = Get-Content -LiteralPath ($raw -join "`n").Trim() -Raw
if (!$escaped.WasmLaunch.Arguments.Contains('--example a;b&c')) { throw 'MSBuild/XML serialization changed host argument punctuation.' }
# An explicit opt-in outside Debug must use the Debug tool built by MxuiPrepareWasmLaunch.
$raw = & dotnet msbuild $project -nologo -p:Platform=Wasm-Software -p:Configuration=Release -p:MxuiUseWasmLauncher=true -t:MxuiPrepareWasmLaunch -getProperty:_MxuiWasmLauncher 2>&1
if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
$launcher = ($raw -join "`n").Trim()
$expected = Join-Path $repo 'Binary/tools/Mxui.Wasm.Launcher/Debug/net10.0/Mxui.Wasm.Launcher.dll'
if ($launcher -ne $expected -or !(Test-Path -LiteralPath $launcher -PathType Leaf)) { throw "Release app did not resolve the source-built Debug launcher: $launcher" }
# Restore the ordinary launch configuration after exercising the opt-out.
& dotnet msbuild $project -nologo -p:Platform=Wasm-Software -t:MxuiPrepareWasmLaunch -v:q
if ($LASTEXITCODE -ne 0) { throw 'Could not restore ordinary launch configuration.' }
Write-Output 'Passed three-mode CPS/normal launch parity, isolated paths, browser opt-out, native/Release/AOT isolation and official host configuration.'
