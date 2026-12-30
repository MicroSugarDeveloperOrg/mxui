param([switch]$BuildCreatedWinForms, [string]$CompilerCommand)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$run = Join-Path $repo ('Binary/SingleProject/checks/template-' + [Guid]::NewGuid().ToString('N'))
$hive = Join-Path $run 'hive'
$packageFeed = Join-Path $run 'packages'
New-Item -ItemType Directory -Force -Path $run | Out-Null
function Checked([scriptblock]$Command) { & $Command; if ($LASTEXITCODE -ne 0) { throw "Command failed: $LASTEXITCODE" } }
Checked { dotnet pack (Join-Path $repo 'Source/Tools/Mxui.Sdk/Mxui.Sdk.csproj') -o $packageFeed --no-restore -m:1 -nr:false -v:q -p:NuGetAudit=false }
Checked { dotnet pack (Join-Path $repo 'Source/Tools/Mxui.Templates/Mxui.Templates.csproj') -o $packageFeed --no-restore -m:1 -nr:false -v:q -p:NuGetAudit=false }
$templateVersion = ([xml](Get-Content -LiteralPath "$repo/Source/Tools/Mxui.Templates/Mxui.Templates.csproj" -Raw)).Project.PropertyGroup.Version.InnerText
$templatePackage = Join-Path $packageFeed "MicroSugar.Mxui.Templates.$templateVersion.nupkg"
Checked { dotnet new install $templatePackage --debug:custom-hive $hive }
$created = Join-Path $run 'CreatedSdkApp'
Checked { dotnet new mxui.singleproject -n CreatedSdkApp --platform all --platform harmonyos -o $created --debug:custom-hive $hive }
foreach ($platform in @('WinForms','WinUI','GTK3','GTK4','Android','iOS','macOS','Wasm','HarmonyOS')) {
    if (!(Test-Path -LiteralPath (Join-Path $created "Platforms/$platform/PlatformStartup.cs"))) { throw "Missing $platform template entry." }
}
$app = Get-Content -LiteralPath (Join-Path $created 'App.cs') -Raw
$macros = Get-Content -LiteralPath (Join-Path $created 'ViewModels/PlatformName.cs') -Raw
if (!$app.Contains('#if MXUI_HOT_RELOAD') -or !$macros.Contains('#if MXUI_WINFORMS') -or !$macros.Contains('#elif MXUI_ANDROID') -or !$macros.Contains('#elif MXUI_HARMONYOS')) { throw 'Template expansion removed build-time macros.' }
if ($app.Contains('MxuiSingleProject') -or !(Test-Path -LiteralPath (Join-Path $created 'CreatedSdkApp.csproj'))) { throw 'Unexpanded namespace/project template token.' }
# Resolve the actual packed SDK with an isolated cache. It cannot be supplied by
# a previous global SDK installation or by the source-mode sample imports.
$feed = [Security.SecurityElement]::Escape($packageFeed)
"<configuration><packageSources><clear/><add key='MxuiLocal' value='$feed'/></packageSources><config><add key='globalPackagesFolder' value='./package-cache'/></config></configuration>" | Set-Content -LiteralPath (Join-Path $created 'NuGet.Config')
$project = Join-Path $created 'CreatedSdkApp.csproj'
$sdkVersion = ([xml](Get-Content -LiteralPath "$repo/Source/Tools/Mxui.Sdk/Mxui.Sdk.csproj" -Raw)).Project.PropertyGroup.Version.InnerText
if (([xml](Get-Content -LiteralPath $project -Raw)).Project.Sdk -ne "Mxui.Sdk/$sdkVersion") { throw 'Generated SDK version differs from the freshly packed SDK.' }
$raw = & dotnet msbuild $project -nologo -p:MxuiPlatform=WinForms "-p:MxuiSourceRoot=$repo" -getProperty:UsingMxuiSdk,TargetFramework,RootNamespace -getItem:Compile 2>&1
if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
$probe = $raw -join "`n" | ConvertFrom-Json -AsHashtable
if ($probe.Properties.UsingMxuiSdk -ne 'true' -or $probe.Properties.RootNamespace -ne 'CreatedSdkApp') { throw 'Packed SDK did not resolve for the created app.' }
if ($probe.Properties.TargetFramework -ne 'net10.0-windows') { throw 'Packed SDK still forces a versioned Windows SDK target for WinForms.' }
if (@($probe.Items.Compile | Where-Object { $_.Identity -like '*Platforms*Android*' }).Count) { throw 'Created WinForms app includes Android source.' }
$raw = & dotnet msbuild $project -nologo -p:Platform=Wasm-SkiaGpu -p:MxuiEnableDefaultReferences=false -p:ExcludeRestorePackageImports=true -getProperty:_MxuiWasmLauncher,RunArguments 2>&1
if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
$wasm = ($raw -join "`n" | ConvertFrom-Json -AsHashtable).Properties
if (!(Test-Path -LiteralPath $wasm._MxuiWasmLauncher) -or !$wasm.RunArguments.Contains($wasm._MxuiWasmLauncher)) { throw 'Packed SDK browser launcher is missing or cannot be resolved without source-mode imports.' }
foreach ($extension in @('deps.json','runtimeconfig.json')) {
    if (!(Test-Path -LiteralPath ([IO.Path]::ChangeExtension($wasm._MxuiWasmLauncher,$extension)))) { throw "Packed browser launcher has no $extension." }
}
$raw = & dotnet msbuild (Join-Path $created 'CreatedSdkApp.slnx') -nologo -t:CreatedSdkApp:MxuiDescribeTarget -p:Platform=Android "-p:MxuiSourceRoot=$repo" -v:minimal 2>&1
if ($LASTEXITCODE -ne 0 -or !($raw -join "`n").Contains('Mxui Android:')) { throw 'Created solution does not map its Android configuration to the Android host.' }
if ($BuildCreatedWinForms) {
    # Reuse the machine's existing runtime package cache for dependencies after
    # independently verifying SDK resolution in the isolated package cache.
    "<configuration><packageSources><clear/><add key='MxuiLocal' value='$feed'/><add key='nuget' value='https://api.nuget.org/v3/index.json'/></packageSources></configuration>" | Set-Content -LiteralPath (Join-Path $created 'NuGet.Config')
    $arguments = @('build',$project,'-p:MxuiPlatform=WinForms',"-p:MxuiSourceRoot=$repo",'-p:NuGetAudit=false','-p:RestoreIgnoreFailedSources=true','-m:1','-nr:false','-v:q')
    if ($CompilerCommand) { $arguments += @('-p:BuildProjectReferences=false',"-p:DrawingStyleCompilerCommand=$CompilerCommand") }
    Checked { dotnet @arguments }
}
Write-Output "Passed template creation, all nine platform folders, macro preservation, namespace replacement and packed SDK resolution: $created"
