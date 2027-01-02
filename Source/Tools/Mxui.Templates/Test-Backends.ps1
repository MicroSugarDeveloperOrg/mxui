param(
    [switch]$BuildWinForms,
    # A checkout of mxui-extensions, where the Skia and Vulkan projects live.
    [string]$ExtensionsSourceRoot = $env:MxuiExtensionsSourceRoot
)
$ErrorActionPreference = 'Stop'
if (!$ExtensionsSourceRoot) { throw 'Pass -ExtensionsSourceRoot, a checkout of mxui-extensions: Skia and Vulkan live there.' }
$ExtensionsSourceRoot = [IO.Path]::GetFullPath($ExtensionsSourceRoot)
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$run = Join-Path $repo ('Binary/SingleProject/checks/backends-' + [Guid]::NewGuid().ToString('N'))
$hive = Join-Path $run 'hive'
New-Item -ItemType Directory -Force $run | Out-Null
function Checked([string[]]$Arguments) {
    $output = & dotnet @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw ($output -join "`n") }
    return $output
}
$templateVersion = ([xml](Get-Content -LiteralPath "$PSScriptRoot/Mxui.Templates.csproj" -Raw)).Project.PropertyGroup.Version.InnerText
$null = Checked @('new','install',"$repo/Binary/packages/MicroSugar.Mxui.Templates.$templateVersion.nupkg",'--debug:custom-hive',$hive)
$hosts = @('WinForms','WinUI','GTK','GTK4','Android','iOS','macOS','Wasm')
$modes = [ordered]@{ software='Software'; nativegpu='NativeGpu'; skia='SkiaSoftware'; skiagpu='SkiaGpu'; vulkan='NativeGpu' }
$results = [Collections.Generic.List[object]]::new()
foreach ($kind in @('single','multi','harmonyos')) {
    # HarmonyOS is one of the platforms of the single project, and a multi-project host of its own.
    $kindHosts = if ($kind -eq 'multi') { $hosts } elseif ($kind -eq 'single') { $hosts + 'HarmonyOS' } else { @('HarmonyOS') }
    foreach ($backend in $modes.Keys) {
        $name = "Created${kind}${backend}"
        $directory = Join-Path $run $name
        $arguments = if ($kind -eq 'harmonyos') { @('new','mxui.multi','--platform','harmonyos') } elseif ($kind -eq 'multi') { @('new','mxui.multi','--platform','all') } else { @('new','mxui.single','--platform','all','--platform','harmonyos') }
        $null = Checked ($arguments + @('-n',$name,'-o',$directory,'--backend',$backend,'--debug:custom-hive',$hive))
        [xml]$solution = Get-Content -LiteralPath (Join-Path $directory "$name.slnx") -Raw
        $expectedCount = @{ single=1; multi=9; harmonyos=2 }[$kind]
        if (@($solution.Solution.Project).Count -ne $expectedCount) { throw "$kind solution project count mismatch." }
        foreach ($entry in $solution.Solution.Project) {
            if (!(Test-Path (Join-Path $directory $entry.Path))) { throw 'Broken solution project path.' }
        }
        if ($kind -ne 'multi') {
            $feed = [Security.SecurityElement]::Escape("$repo/Binary/packages")
            "<configuration><packageSources><clear/><add key='MxuiLocal' value='$feed'/></packageSources><config><add key='globalPackagesFolder' value='./package-cache'/></config></configuration>" | Set-Content (Join-Path $directory 'NuGet.Config')
        }
        foreach ($hostName in $kindHosts) {
            $hostId = if ($hostName -eq 'GTK') { 'GTK3' } else { $hostName }
            $project = if ($kind -eq 'single') { Join-Path $directory "$name.csproj" } else { Join-Path $directory "$name.$hostName/$name.$hostName.csproj" }
            $isSkia = $backend -in @('skia','skiagpu')
            # The single project offers SkiaSoftware on Wasm; the multi-project host does not.
            $invalid = ($hostName -eq 'Wasm' -and ($backend -eq 'vulkan' -or ($backend -eq 'skia' -and $kind -eq 'multi'))) -or ($hostName -eq 'HarmonyOS' -and $isSkia)
            $args = @('msbuild',$project,'-nologo',"-p:MxuiSourceRoot=$repo","-p:MxuiExtensionsSourceRoot=$ExtensionsSourceRoot",'-getProperty:MxuiRenderMode,MxuiEnableVulkan,DefineConstants,MSBuildProjectExtensionsPath,OutputPath','-getItem:ProjectReference')
            if ($kind -eq 'single') { $args += "-p:MxuiPlatform=$hostId" }
            $raw = Checked $args
            $json = $raw -join "`n"
            $data = $json.Substring($json.IndexOf('{')) | ConvertFrom-Json
            if ($data.Properties.MxuiRenderMode -ne $modes[$backend] -or ($data.Properties.MxuiEnableVulkan -eq 'true') -ne ($backend -eq 'vulkan')) { throw 'Backend selection was not preserved.' }
            $references = @($data.Items.ProjectReference.Identity)
            if ($hostName -eq 'WinForms') {
                if (@($references | Where-Object { $_ -match 'WinForms.Render.Win2D' }).Count -ne 0) { throw 'Generated WinForms still selects Win2D.' }
                if ((@($references | Where-Object { $_ -match 'WinForms.Render.Direct2D' }).Count -gt 0) -ne ($backend -in @('nativegpu','vulkan'))) { throw 'Generated Direct2D backend isolation failed.' }
            }
            foreach ($reference in $references) {
                if ($invalid) { break } # The validation below reports it before the reference is used.
                $resolved = if ([IO.Path]::IsPathRooted($reference)) { $reference } else { Join-Path (Split-Path $project) $reference }
                if (!(Test-Path -LiteralPath $resolved)) { throw "Missing reference $reference" }
            }
            if (!$invalid -and (@($references | Where-Object { $_ -match '\.Render\.Skia' }).Count -gt 0) -ne $isSkia) { throw 'Skia reference isolation failed.' }
            if ($data.Properties.DefineConstants.Contains('MXUI_RENDER_SKIA') -ne $isSkia) { throw 'Skia macro isolation failed.' }
            $validationArgs = @('msbuild',$project,'-nologo',"-p:MxuiSourceRoot=$repo","-p:MxuiExtensionsSourceRoot=$ExtensionsSourceRoot",'-v:q')
            if ($kind -eq 'single') { $validationArgs += @("-p:MxuiPlatform=$hostId",$(if ($hostName -eq 'HarmonyOS') { '-t:MxuiValidateSingleProject;MxuiValidateHarmonyOS' } else { '-t:MxuiValidateSingleProject' })) }
            elseif ($kind -eq 'harmonyos') { $validationArgs += '-t:MxuiValidateSingleProject;MxuiValidateHarmonyOS' } else { $validationArgs += '-t:ValidateMxuiRenderer' }
            $validation = & dotnet @validationArgs 2>&1
            if (($LASTEXITCODE -eq 0) -eq $invalid) { throw "Wrong support boundary: $kind $hostName $backend`: $validation" }
            if ($hostName -eq 'HarmonyOS' -and $invalid -and !($validation -join "`n").Contains('MXUISDK013')) { throw 'HarmonyOS Skia needs an explicit diagnostic.' }
            $results.Add(@{ Kind=$kind; Host=$hostName; Backend=$backend; Supported=!$invalid; Passed=$true })
        }
    }
}
# Old aliases still create usable projects, and one-platform multi generation
# removes both inactive folders and inactive solution entries.
foreach ($alias in @('mxui.app','mxui.singleproject')) {
    $args = @('new',$alias,'-n','Legacy','-o',(Join-Path $run $alias),'--debug:custom-hive',$hive)
    $args += @('--platform','gtk4')
    $null = Checked $args
}
[xml]$legacy = Get-Content (Join-Path $run 'mxui.app/Legacy.slnx') -Raw
if (@($legacy.Solution.Project).Count -ne 2 -or (Test-Path (Join-Path $run 'mxui.app/Legacy.WinForms'))) { throw 'Selected-platform multi layout failed.' }
$extra = Join-Path $run 'AdditiveVulkan'
$null = Checked @('new','mxui.multi','-n','Additive','-o',$extra,'--platform','winforms','--backend','skiagpu','--vulkan','--debug:custom-hive',$hive)
$props = Get-Content (Join-Path $extra 'Directory.Build.props') -Raw
if (!$props.Contains('>SkiaGpu<') -or !$props.Contains('>true<')) { throw 'Independent Vulkan opt-in failed.' }
if ($BuildWinForms) {
    foreach ($backend in $modes.Keys) {
        $name = "Createdmulti$backend"
        $project = Join-Path $run "$name/$name.WinForms/$name.WinForms.csproj"
        $log = Join-Path $run "build-$backend.log"
        & dotnet build $project "-p:MxuiSourceRoot=$repo" "-p:MxuiExtensionsSourceRoot=$ExtensionsSourceRoot" -p:NuGetAudit=false -p:RestoreIgnoreFailedSources=true -m:1 -nr:false -v:q *> $log
        if ($LASTEXITCODE -ne 0) { throw "Generated backend build failed: $log" }
    }
}
$results | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $run 'results.json') -Encoding utf8
Write-Output "PASS: $($results.Count) single/multi host/backend checks, compatibility aliases and additive Vulkan. $run"
