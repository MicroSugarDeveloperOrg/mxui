param([string]$OutputDirectory, [string]$NativeOutputDirectory)
$ErrorActionPreference = 'Stop'
$taskRepo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$taskSdk = Join-Path $taskRepo 'Source/Tools/Mxui.Sdk/Sdk'
if (!$OutputDirectory) { $OutputDirectory = Join-Path $taskRepo ('Binary/test/Wasm.CompilationSelection/' + [Guid]::NewGuid().ToString('N')) }
$taskRun = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $taskRun | Out-Null
$taskProject = Join-Path $taskRun 'SelectionProbe.csproj'
$taskLateProject = Join-Path $taskRun 'LateSelectionProbe.csproj'
$taskTemplate = @'
<Project>
  <PropertyGroup>
    <MxuiPlatform>Wasm</MxuiPlatform><MxuiRenderMode>Software</MxuiRenderMode>
    <MxuiEnableDefaultReferences>false</MxuiEnableDefaultReferences>
    <EnableDefaultMxuiItems>false</EnableDefaultMxuiItems><EnableDefaultMxuiStyleItems>false</EnableDefaultMxuiStyleItems>
    <MxuiSourceRoot>__REPO__/</MxuiSourceRoot><BaseIntermediateOutputPath>__RUN__/obj/</BaseIntermediateOutputPath>
    <MxuiOutputRoot>__RUN__/output/</MxuiOutputRoot>
  </PropertyGroup>
  <Import Project="__SDK__/Sdk.props" />
  __LATE__
  <Import Project="__SDK__/Sdk.targets" />
</Project>
'@
$taskTemplate = $taskTemplate.Replace('__REPO__', [Security.SecurityElement]::Escape($taskRepo.Replace('\','/'))).
    Replace('__RUN__', [Security.SecurityElement]::Escape($taskRun.Replace('\','/'))).
    Replace('__SDK__', [Security.SecurityElement]::Escape($taskSdk.Replace('\','/')))
Set-Content -LiteralPath $taskProject -Value $taskTemplate.Replace('__LATE__', '') -Encoding utf8
Set-Content -LiteralPath $taskLateProject -Value $taskTemplate.Replace('__LATE__', '<PropertyGroup><MxuiWasmCompilation>NativeAotLlvm</MxuiWasmCompilation></PropertyGroup>') -Encoding utf8
$taskResults = [Collections.Generic.List[object]]::new()
$taskProperties = 'MxuiWasmCompilation,_MxuiSelectedWasmCompilation,UsingMicrosoftNETSdkWebAssembly,UsingMicrosoftNETSdkStaticWebAssets,MSBuildProjectExtensionsPath,IntermediateOutputPath,OutputPath,RunAOTCompilation,PublishAot,DotNetJsApi,MxuiEnableHotReload,WasmEnableHotReload,MxuiWasmEnableDebugging,WasmDebugLevel,MetadataUpdaterSupport,RuntimeIdentifier,NETCoreSdkPortableRuntimeIdentifier,MxuiNativeAotLlvmVersion,RestoreConfigFile,ManagePackageVersionsCentrally,BrowserWorkloadDisabled,UsingBrowserRuntimeWorkload'

function Invoke-Selection([string]$Name, [string[]]$Properties = @(), [string]$ExpectedError = '', [string]$Project = $taskProject, [string]$Target = 'MxuiValidateWasmCompilation') {
    $taskArguments = @('msbuild', $Project, '-nologo', '-nr:false', '-v:quiet', '-p:ExcludeRestorePackageImports=true',
        '-p:NuGetAudit=false', "-target:$Target", "-getProperty:$taskProperties", '-getItem:PackageReference') + $Properties
    $taskLines = & dotnet @taskArguments 2>&1
    $taskCode = $LASTEXITCODE
    $taskRaw = $taskLines -join "`n"
    Set-Content -LiteralPath (Join-Path $taskRun ($Name + '.log')) -Value $taskRaw -Encoding utf8
    if ($ExpectedError) {
        if ($taskCode -eq 0 -or !$taskRaw.Contains($ExpectedError)) { throw "$Name did not report $ExpectedError (exit $taskCode):`n$taskRaw" }
        $taskResults.Add([pscustomobject]@{ Name=$Name; Diagnostic=$ExpectedError; Passed=$true })
        return
    }
    if ($taskCode -ne 0) { throw "$Name failed (exit $taskCode):`n$taskRaw" }
    $taskParsed = $taskRaw | ConvertFrom-Json
    $taskResults.Add([pscustomobject]@{ Name=$Name; Passed=$true; Properties=$taskParsed.Properties; Packages=$taskParsed.Items.PackageReference })
    return $taskParsed
}

function Assert-Selection([bool]$Condition, [string]$Message) { if (!$Condition) { throw $Message } }
function Llvm-Packages($Selection) { return @($Selection.Items.PackageReference | Where-Object { $_.Identity -eq 'Microsoft.DotNet.ILCompiler.LLVM' -or $_.Identity -like 'runtime.*.Microsoft.DotNet.ILCompiler.LLVM' }) }
function Slash([string]$Path) { return $Path.Replace('\','/') }

function Test-CoreLibOption {
    $taskCoreRoot = Join-Path $taskRun 'corelib-option'
    New-Item -ItemType Directory -Path $taskCoreRoot -Force | Out-Null
    $taskOriginal = [object].Assembly.Location
    $taskValid = Join-Path $taskCoreRoot 'valid/System.Private.CoreLib.dll'
    New-Item -ItemType Directory -Path (Split-Path $taskValid) -Force | Out-Null
    Copy-Item -LiteralPath $taskOriginal -Destination $taskValid
    $taskWrongName = Join-Path $taskCoreRoot 'Other.dll'
    Copy-Item -LiteralPath $taskOriginal -Destination $taskWrongName
    $taskWrongIdentity = Join-Path $taskCoreRoot 'wrong/System.Private.CoreLib.dll'
    New-Item -ItemType Directory -Path (Split-Path $taskWrongIdentity) -Force | Out-Null
    Copy-Item -LiteralPath ([Uri].Assembly.Location) -Destination $taskWrongIdentity
    $taskInvalidPe = Join-Path $taskCoreRoot 'invalid/System.Private.CoreLib.dll'
    New-Item -ItemType Directory -Path (Split-Path $taskInvalidPe) -Force | Out-Null
    Set-Content -LiteralPath $taskInvalidPe -Value 'Not a PE assembly.'
    $taskHarness = @'
<Project>
  <PropertyGroup><MxuiPlatform>Wasm</MxuiPlatform><MxuiWasmCompilation>NativeAotLlvm</MxuiWasmCompilation><Configuration>Release</Configuration></PropertyGroup>
  <Import Project="__TARGETS__" />
  <Target Name="SetupProperties">
    <ItemGroup><DefaultFrameworkAssemblies Include="__ORIGINAL__" Condition="'$(TestReferenceCount)' != '0'" /><DefaultFrameworkAssemblies Include="__VALID__" Condition="'$(TestReferenceCount)' == '2'" /></ItemGroup>
  </Target>
  <Target Name="Check" DependsOnTargets="SetupProperties">
    <Error Condition="'$(MxuiNativeAotLlvmCoreLibPath)' != '' and '$(_MxuiLlvmCoreLibSha256)' == ''" Text="No validated CoreLib hash." />
    <WriteLinesToFile File="$(MSBuildProjectDirectory)/selected.txt" Lines="@(DefaultFrameworkAssemblies)" Overwrite="true" />
  </Target>
</Project>
'@
    $taskHarness = $taskHarness.Replace('__TARGETS__', [Security.SecurityElement]::Escape((Join-Path $taskSdk 'WasmCompilation.targets'))).
        Replace('__ORIGINAL__', [Security.SecurityElement]::Escape($taskOriginal)).Replace('__VALID__', [Security.SecurityElement]::Escape($taskValid))
    $taskHarnessPath = Join-Path $taskCoreRoot 'CoreLib.proj'
    Set-Content -LiteralPath $taskHarnessPath -Value $taskHarness -Encoding utf8
    $taskCases = @(
        @{Name='corelib-default-untouched'; Path=''; Count='1'},
        @{Name='corelib-valid'; Path=$taskValid; Count='1'},
        @{Name='corelib-relative'; Path='valid/System.Private.CoreLib.dll'; Count='1'},
        @{Name='corelib-missing'; Path=(Join-Path $taskCoreRoot 'missing/System.Private.CoreLib.dll'); Count='1'; Error='MXUISDK034'},
        @{Name='corelib-filename'; Path=$taskWrongName; Count='1'; Error='MXUISDK034'},
        @{Name='corelib-identity'; Path=$taskWrongIdentity; Count='1'; Error='MXUISDK035'},
        @{Name='corelib-invalid-pe'; Path=$taskInvalidPe; Count='1'; Error='MXUISDK035'},
        @{Name='corelib-no-resolved'; Path=$taskValid; Count='0'; Error='MXUISDK036'},
        @{Name='corelib-duplicate-resolved'; Path=$taskValid; Count='2'; Error='MXUISDK036'}
    )
    foreach ($taskCase in $taskCases) {
        $taskLines = & dotnet msbuild $taskHarnessPath -target:Check -nologo -nr:false -v:minimal "-p:MxuiNativeAotLlvmCoreLibPath=$($taskCase.Path)" "-p:TestReferenceCount=$($taskCase.Count)" 2>&1
        $taskCode = $LASTEXITCODE; $taskRaw = $taskLines -join "`n"
        Set-Content -LiteralPath (Join-Path $taskRun ($taskCase.Name + '.log')) -Value $taskRaw -Encoding utf8
        if ($taskCase.Error) { Assert-Selection ($taskCode -ne 0 -and $taskRaw.Contains($taskCase.Error)) "$($taskCase.Name) did not report $($taskCase.Error): $taskRaw" }
        else {
            Assert-Selection ($taskCode -eq 0) "$($taskCase.Name) failed: $taskRaw"
            $taskSelected = [IO.File]::ReadAllText((Join-Path $taskCoreRoot 'selected.txt')).Trim()
            $taskExpected = if ($taskCase.Path) { $taskValid } else { $taskOriginal }
            Assert-Selection ($taskSelected -eq $taskExpected) "$($taskCase.Name) changed the wrong runtime reference."
        }
        $taskResults.Add([pscustomobject]@{Name=$taskCase.Name; Passed=$true; Diagnostic=$taskCase.Error})
    }
}

function Test-StartupTask {
    if (!$NativeOutputDirectory) {
        $NativeOutputDirectory = Join-Path $taskRepo 'Binary/test/NativeAotLlvm/Interop.Tests/Wasm/Release/Software/NativeAotLlvm/net10.0-browser/native'
    }
    if (!(Test-Path -LiteralPath (Join-Path $NativeOutputDirectory 'dotnet.native.wasm'))) {
        $taskResults.Add([pscustomobject]@{ Name='startup-task-existing-native-output'; Skipped=$true; Reason='No previously compiled native output. Pass -NativeOutputDirectory to validate boot preparation without publishing.' })
        Write-Output 'Skipped startup task checks: no previously compiled native output; no AOT publish was started.'
        return
    }
    $taskBootRoot = Join-Path $taskRun 'boot-task'
    New-Item -ItemType Directory -Path $taskBootRoot -Force | Out-Null
    $taskAssemblyValue = 'quote"slash\line' + "`r`n" + [char]9 + [char]8 + [char]12 + [char]1 + [char]0x2028 + [char]0x2029 + ' 中文 😀 </script>'
    $taskCompilerValue = 'test-version' + $taskAssemblyValue
    $taskBootXml = @'
<Project>
  <UsingTask TaskName="MxuiPrepareNativeAotLlvm" TaskFactory="RoslynCodeTaskFactory" AssemblyFile="$(MSBuildToolsPath)/Microsoft.Build.Tasks.Core.dll">
    <Task><Code Type="Class" Language="cs" Source="__TASK__" /></Task>
  </UsingTask>
  <PropertyGroup>
    <TestAssemblyName>$([MSBuild]::ConvertFromBase64('__ASSEMBLY__'))</TestAssemblyName>
    <TestCompilerVersion>$([MSBuild]::ConvertFromBase64('__VERSION__'))</TestCompilerVersion>
    <TestNativeDirectory Condition="'$(TestNativeDirectory)' == ''">__NATIVE__</TestNativeDirectory>
  </PropertyGroup>
  <Target Name="Generate">
    <MxuiPrepareNativeAotLlvm NativeDirectory="$(TestNativeDirectory)" WebRoot="__OUTPUT__" AssemblyName="$(TestAssemblyName)" CompilerVersion="$(TestCompilerVersion)" />
  </Target>
</Project>
'@
    $taskBootXml = $taskBootXml.Replace('__TASK__', [Security.SecurityElement]::Escape((Join-Path $taskSdk 'Tasks/MxuiPrepareNativeAotLlvm.cs'))).
        Replace('__ASSEMBLY__', [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($taskAssemblyValue))).
        Replace('__VERSION__', [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($taskCompilerValue))).
        Replace('__NATIVE__', [Security.SecurityElement]::Escape([IO.Path]::GetFullPath($NativeOutputDirectory))).
        Replace('__OUTPUT__', [Security.SecurityElement]::Escape($taskBootRoot))
    $taskBootProject = Join-Path $taskRun 'StartupTask.proj'
    Set-Content -LiteralPath $taskBootProject -Value $taskBootXml -Encoding utf8
    $taskBootLines = & dotnet msbuild $taskBootProject -target:Generate -nologo -nr:false -v:minimal 2>&1
    $taskBootCode = $LASTEXITCODE
    $taskBootRaw = $taskBootLines -join "`n"
    Set-Content -LiteralPath (Join-Path $taskRun 'startup-task.log') -Value $taskBootRaw -Encoding utf8
    if ($taskBootCode -ne 0) { throw "Startup task failed without publishing:`n$taskBootRaw" }
    $taskBoot = [IO.File]::ReadAllText((Join-Path $taskBootRoot '_framework/dotnet.js'))
    $taskLiteral = [Regex]::Match($taskBoot, 'mainAssemblyName:\s*("(?:\\.|[^"\\])*")')
    Assert-Selection $taskLiteral.Success 'Generated boot has no JSON string mainAssemblyName.'
    $taskMainJson = [System.Text.Json.JsonDocument]::Parse($taskLiteral.Groups[1].Value)
    $taskMetadata = [System.Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText((Join-Path $taskBootRoot 'mxui-compilation.json')))
    try {
        Assert-Selection ($taskMainJson.RootElement.GetString() -ceq $taskAssemblyValue) 'JS boot changed or failed to escape the assembly value.'
        Assert-Selection ($taskMetadata.RootElement.GetProperty('mainAssembly').GetString() -ceq $taskAssemblyValue) 'Metadata changed or failed to escape the assembly value.'
        Assert-Selection ($taskMetadata.RootElement.GetProperty('compilerVersion').GetString() -ceq $taskCompilerValue) 'Metadata changed or failed to escape the version value.'
        Assert-Selection (!$taskMetadata.RootElement.GetProperty('hotReload').GetBoolean()) 'Experimental boot incorrectly enables Hot Reload.'
    }
    finally { $taskMainJson.Dispose(); $taskMetadata.Dispose() }
    foreach ($taskAsset in @('dotnet.native.js','dotnet.runtime.js','dotnet.native.wasm')) {
        $taskSourcePath = Join-Path $NativeOutputDirectory $taskAsset
        $taskDestinationPath = Join-Path (Join-Path $taskBootRoot '_framework/native') $taskAsset
        Assert-Selection ((Get-FileHash -LiteralPath $taskSourcePath).Hash -eq (Get-FileHash -LiteralPath $taskDestinationPath).Hash) "Startup changed native asset $taskAsset."
        $taskHash = [Security.Cryptography.SHA256]::Create()
        try { $taskIntegrity = 'sha256-' + [Convert]::ToBase64String($taskHash.ComputeHash([IO.File]::ReadAllBytes($taskDestinationPath))) }
        finally { $taskHash.Dispose() }
        Assert-Selection ($taskBoot.Contains($taskIntegrity)) "Boot integrity does not match $taskAsset."
    }
    $taskResults.Add([pscustomobject]@{ Name='startup-task-escaping-and-integrity'; Passed=$true; NativeDirectory=[IO.Path]::GetFullPath($NativeOutputDirectory) })
    $taskMissing = Join-Path $taskRun 'missing-native'
    New-Item -ItemType Directory -Path $taskMissing -Force | Out-Null
    $taskBadLines = & dotnet msbuild $taskBootProject -target:Generate "-p:TestNativeDirectory=$taskMissing" -nologo -nr:false -v:minimal 2>&1
    $taskBadCode = $LASTEXITCODE
    $taskBadRaw = $taskBadLines -join "`n"
    Set-Content -LiteralPath (Join-Path $taskRun 'startup-task-missing.log') -Value $taskBadRaw -Encoding utf8
    Assert-Selection ($taskBadCode -ne 0 -and $taskBadRaw.Contains('MXUISDK032')) 'Missing native assets were not diagnosed.'
    $taskResults.Add([pscustomobject]@{ Name='startup-task-missing-artifact'; Passed=$true; Diagnostic='MXUISDK032' })
}

try {
    $taskInterpreter = Invoke-Selection 'interpreter-default' @('-p:Configuration=Debug')
    Assert-Selection ($taskInterpreter.Properties.MxuiWasmCompilation -eq 'Interpreter') 'Default Wasm compilation changed.'
    Assert-Selection ($taskInterpreter.Properties.UsingMicrosoftNETSdkWebAssembly -eq 'true') 'Interpreter did not import the original WebAssembly SDK.'
    Assert-Selection ($taskInterpreter.Properties.BrowserWorkloadDisabled -ne 'true') 'Interpreter disabled the browser workload.'
    Assert-Selection ((Llvm-Packages $taskInterpreter).Count -eq 0) 'Interpreter acquired experimental compiler packages.'
    Assert-Selection ($taskInterpreter.Properties.WasmEnableHotReload -eq 'true' -and $taskInterpreter.Properties.MxuiWasmEnableDebugging -eq 'true') 'Interpreter Debug lost its existing Hot Reload/debug path.'

    Assert-Selection ($taskInterpreter.Properties.WasmDebugLevel -ne '0') 'Interpreter Debug unexpectedly disabled its runtime debugger.'
    $taskRelease = Invoke-Selection 'interpreter-release-runtime' @('-p:Configuration=Release','-p:MxuiWasmCompilation=Interpreter')
    Assert-Selection ($taskRelease.Properties.MxuiWasmEnableDebugging -eq 'false' -and $taskRelease.Properties.WasmDebugLevel -eq '0') 'Release still emits a debug browser runtime.'
    $taskNoDebug = Invoke-Selection 'interpreter-debug-disabled' @('-p:Configuration=Debug','-p:MxuiWasmEnableDebugging=false')
    Assert-Selection ($taskNoDebug.Properties.WasmDebugLevel -eq '0' -and $taskNoDebug.Properties.WasmEnableHotReload -ne 'true') 'Disabling debugging did not disable the browser debug runtime.'
    $taskOverride = Invoke-Selection 'interpreter-runtime-override' @('-p:Configuration=Release','-p:WasmDebugLevel=-1')
    Assert-Selection ($taskOverride.Properties.WasmDebugLevel -eq '-1') 'Explicit SDK runtime debug-level override was lost.'

    $taskMono = Invoke-Selection 'mono-explicit' @('-p:Configuration=Release','-p:MxuiWasmCompilation=MonoAot')
    $taskLegacy = Invoke-Selection 'mono-legacy-flag' @('-p:Configuration=Release','-p:RunAOTCompilation=true')
    foreach ($taskChoice in @($taskMono,$taskLegacy)) {
        Assert-Selection ($taskChoice.Properties.MxuiWasmCompilation -eq 'MonoAot' -and $taskChoice.Properties.RunAOTCompilation -eq 'true') 'Existing Mono AOT or its compatibility flag changed.'
        Assert-Selection ($taskChoice.Properties.UsingMicrosoftNETSdkWebAssembly -eq 'true' -and (Llvm-Packages $taskChoice).Count -eq 0) 'Mono AOT selected the experimental SDK/packages.'
        Assert-Selection ($taskChoice.Properties.BrowserWorkloadDisabled -ne 'true') 'Mono AOT disabled the browser workload.'
        Assert-Selection ((Slash $taskChoice.Properties.MSBuildProjectExtensionsPath).Contains('/MonoAot/')) 'Mono AOT assets are not isolated.'
    }

    $taskPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($taskMode in @('Software','NativeGpu','SkiaGpu','Dom')) {
        $taskSelection = Invoke-Selection ('llvm-' + $taskMode) @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm',"-p:MxuiRenderMode=$taskMode",'-p:ManagePackageVersionsCentrally=true')
        $taskValues = $taskSelection.Properties
        Assert-Selection ($taskValues.UsingMicrosoftNETSdkWebAssembly -ne 'true' -and $taskValues.UsingMicrosoftNETSdkStaticWebAssets -eq 'true') "$taskMode did not select the early StaticWebAssets SDK branch."
        Assert-Selection ($taskValues.BrowserWorkloadDisabled -eq 'true' -and $taskValues.UsingBrowserRuntimeWorkload -ne 'true') "$taskMode imported the Mono browser workload."
        Assert-Selection ($taskValues.RuntimeIdentifier -eq 'browser-wasm' -and $taskValues.DotNetJsApi -eq 'true') "$taskMode lost browser/JSImport setup."
        Assert-Selection ($taskValues.MxuiEnableHotReload -ne 'true' -and $taskValues.WasmEnableHotReload -ne 'true' -and $taskValues.MxuiWasmEnableDebugging -ne 'true' -and $taskValues.MetadataUpdaterSupport -ne 'true') "$taskMode incorrectly enables development Hot Reload in NativeAOT-LLVM."
        $taskPackages = Llvm-Packages $taskSelection
        Assert-Selection ($taskPackages.Count -eq 2) "$taskMode needs the matched compiler and host runtime packages."
        foreach ($taskPackage in $taskPackages) {
            Assert-Selection ($taskPackage.VersionOverride -eq $taskValues.MxuiNativeAotLlvmVersion -and !$taskPackage.Version -and $taskPackage.PrivateAssets -eq 'all') 'CPM package versions or isolation are incorrect.'
        }
        Assert-Selection ((Slash $taskValues.MSBuildProjectExtensionsPath).Contains('/NativeAotLlvm/')) 'NativeAOT-LLVM NuGet assets are not isolated.'
        Assert-Selection ((Slash $taskValues.OutputPath).Contains('/NativeAotLlvm/')) 'NativeAOT-LLVM output is not isolated.'
        Assert-Selection ($taskPaths.Add($taskValues.MSBuildProjectExtensionsPath)) 'Two render modes share NativeAOT-LLVM assets.'
    }

    $taskClassic = Invoke-Selection 'llvm-non-cpm' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm','-p:ManagePackageVersionsCentrally=false')
    foreach ($taskPackage in (Llvm-Packages $taskClassic)) {
        Assert-Selection ($taskPackage.Version -eq $taskClassic.Properties.MxuiNativeAotLlvmVersion -and !$taskPackage.VersionOverride) 'Non-CPM version pinning changed.'
    }
    $taskCustomConfig = Join-Path $taskRun 'Application.NuGet.Config'
    Set-Content -LiteralPath $taskCustomConfig -Value '<configuration><packageSources><clear /></packageSources></configuration>' -Encoding utf8
    $taskCustom = Invoke-Selection 'llvm-custom-restore-config' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm',"-p:RestoreConfigFile=$taskCustomConfig")
    Assert-Selection ($taskCustom.Properties.RestoreConfigFile -eq $taskCustomConfig) 'Explicit application restore config was overridden.'

    Invoke-Selection 'invalid-mode' @('-p:MxuiWasmCompilation=Future') 'MXUISDK021'
    Invoke-Selection 'wrong-platform' @('-p:MxuiPlatform=GTK3','-p:MxuiWasmCompilation=NativeAotLlvm') 'MXUISDK020'
    Invoke-Selection 'late-mode' @('-p:Configuration=Release') 'MXUISDK022' $taskLateProject
    Invoke-Selection 'interpreter-mono-conflict' @('-p:MxuiWasmCompilation=Interpreter','-p:RunAOTCompilation=true') 'MXUISDK023'
    Invoke-Selection 'llvm-mono-conflict' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm','-p:RunAOTCompilation=true') 'MXUISDK024'
    Invoke-Selection 'llvm-sdk-aot-conflict' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm','-p:PublishAot=true') 'MXUISDK024'
    Invoke-Selection 'llvm-debug' @('-p:Configuration=Debug','-p:MxuiWasmCompilation=NativeAotLlvm') 'MXUISDK025'
    foreach ($taskFlag in @('MxuiEnableHotReload','WasmEnableHotReload','MxuiWasmEnableDebugging')) {
        Invoke-Selection ('llvm-' + $taskFlag) @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm',"-p:${taskFlag}=true") 'MXUISDK025'
    }
    Invoke-Selection 'llvm-host-unsupported' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm','-p:NETCoreSdkPortableRuntimeIdentifier=linux-arm64') 'MXUISDK026'
    Invoke-Selection 'llvm-floating-version' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm','-p:MxuiNativeAotLlvmVersion=10.0.*') 'MXUISDK027'
    Invoke-Selection 'llvm-version-range' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm','-p:MxuiNativeAotLlvmVersion=[10.0.0%2C)') 'MXUISDK027'
    # Additional conflict diagnostics are deliberately checked rather than
    # accepting a mislabeled interpreter build or an incorrect native RID.
    Invoke-Selection 'mono-explicit-false' @('-p:Configuration=Release','-p:MxuiWasmCompilation=MonoAot','-p:RunAOTCompilation=false') 'MXUISDK028'
    Invoke-Selection 'llvm-wrong-rid' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm','-p:RuntimeIdentifier=win-x64') 'MXUISDK029'
    Invoke-Selection 'llvm-run-boundary' @('-p:Configuration=Release','-p:MxuiWasmCompilation=NativeAotLlvm') 'MXUISDK030' $taskProject 'MxuiNativeAotLlvmRunBoundary'
    Invoke-Selection 'interpreter-corelib-option' @('-p:MxuiNativeAotLlvmCoreLibPath=custom/System.Private.CoreLib.dll') 'MXUISDK033'
    Invoke-Selection 'mono-corelib-option' @('-p:Configuration=Release','-p:MxuiWasmCompilation=MonoAot','-p:MxuiNativeAotLlvmCoreLibPath=custom/System.Private.CoreLib.dll') 'MXUISDK033'
    Test-CoreLibOption
    Test-StartupTask
    $taskResults | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $taskRun 'results.json') -Encoding utf8
    $taskPassed = @($taskResults | Where-Object Passed).Count
    $taskSkipped = @($taskResults | Where-Object Skipped).Count
    Write-Output "Passed $taskPassed SDK evaluation/boot-task cases; skipped $taskSkipped. No restore, AOT publish or application build ran. Results: $taskRun"
    # Negative diagnostic cases intentionally run failing child processes.
    # Do not leak their exit status from an otherwise successful test script.
    $global:LASTEXITCODE = 0
}
catch {
    $taskResults | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $taskRun 'results.partial.json') -Encoding utf8
    throw
}
