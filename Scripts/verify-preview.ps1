#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('WinForms','WinUI','GTK3','GTK4','Android','macOS','iOS','Wasm','HarmonyOS')][string]$Profile = 'WinForms',
    [ValidateSet('Software','NativeGpu','SkiaSoftware','SkiaGpu','Dom')][string]$Mode = 'Software',
    [ValidateSet('x64','x86','arm64')][string]$Architecture = 'x64',
    [string]$OutputDirectory,
    [string]$CandidateDirectory,
    [string]$SharedCandidateDirectory,
    [ValidateSet('net10.0','net11.0')][string]$ConsumerFramework = 'net10.0',
    [ValidateSet('OpenGL','D3D11','Metal','WebGL2')][string]$ThreeDBackend,
    [switch]$ThreeDAot,
    [switch]$FrozenBatch,
    [switch]$SkipConsumers
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Join-Path $PSScriptRoot 'verification/preview-packages.ps1')
. (Join-Path $PSScriptRoot 'verification/preview-sdk.ps1')
$manifestRelativePath = if ($FrozenBatch) { 'Build/Release/first-preview-profiles.json' } else { 'Build/Release/preview.json' }
$manifest = Get-Content (Join-Path $repo $manifestRelativePath) -Raw | ConvertFrom-Json -AsHashtable
if ($SharedCandidateDirectory -and ($CandidateDirectory -or $FrozenBatch -or $SkipConsumers)) {
    throw 'Shared candidate validation requires a new consumer output directory and a full consumer run.'
}
$shared = if ($SharedCandidateDirectory) {
    $SharedCandidateDirectory = [IO.Path]::GetFullPath($SharedCandidateDirectory)
    Get-Content -LiteralPath (Join-Path $SharedCandidateDirectory 'summary.json') -Raw | ConvertFrom-Json -AsHashtable
}
$resume = if ($CandidateDirectory) {
    Get-Content -LiteralPath (Join-Path $CandidateDirectory 'summary.json') -Raw | ConvertFrom-Json -AsHashtable
}
if ($resume) {
    $Profile = $resume.profile; $Mode = $resume.mode
    if ($resume.architecture -and $resume.architecture -ne 'platform-default') { $Architecture = $resume.architecture }
    $FrozenBatch = [bool]$resume.frozenBatch
}
if ($ThreeDAot -and !$ThreeDBackend) { throw '-ThreeDAot requires -ThreeDBackend.' }
if ($ThreeDBackend -and (!$CandidateDirectory -or $FrozenBatch -or $SkipConsumers)) {
    throw '3D verification requires a current -CandidateDirectory and enabled consumers.'
}
$selection = $manifest.profiles[$Profile]
$runtimeHost = if ($IsWindows) { 'windows' } elseif ($IsMacOS) { 'macos' } else { 'linux' }
if ($runtimeHost -notin $selection.hosts -or $Mode -notin $selection.modes) { throw "Unsupported validation combination: $runtimeHost / $Profile / $Mode" }
$matrix = @(@{profile=$Profile;mode=$Mode;architecture=$Architecture})
$whitelist = $null
$whitelistPath = Join-Path $repo 'Build/Release/first-preview-whitelist.json'
if ($FrozenBatch) {
    $whitelist = Get-Content $whitelistPath -Raw | ConvertFrom-Json -AsHashtable
    if ($whitelist.packageVersion -ne $manifest.packageVersion) { throw 'Frozen whitelist/version mismatch.' }
    $manifest.dotnetSdk = $whitelist.dotnetSdk
    $matrix = @($whitelist.matrix)
    foreach ($cell in $matrix) {
        $supported = $manifest.profiles[$cell.profile]
        if (!$supported -or $runtimeHost -notin $supported.hosts -or $cell.mode -notin $supported.modes) { throw 'Frozen matrix requires a different build host.' }
    }
}
$version = $manifest.packageVersion
$consumerSdk = $manifest.dotnetSdk
if (!$FrozenBatch -and $ConsumerFramework -eq 'net10.0') {
    $consumerSdk = $manifest.dotnet10ConsumerSdk
}
if ($FrozenBatch -and $ConsumerFramework -ne 'net10.0') { throw 'The historical frozen batch is pinned to .NET 10.' }
$sdkMajor = if ($ConsumerFramework -eq 'net11.0') { '11' } else { '10' }
if (!(Test-PreviewReleaseVersion $version) -or $manifest.dotnetSdk -notmatch '^(10|11)\.0\.\d+$' -or $consumerSdk -notmatch ('^' + $sdkMajor + '\.0\.\d+$')) { throw 'Preview version and stable producer/consumer SDKs must be explicit.' }
# The manifest holds minimums. Reused packages keep the SDK that built them.
$sdkRollForward = if ($FrozenBatch) { 'disable' } else { $manifest.sdkRollForward }
$producerSdk = if ($shared) { $shared.sdk } elseif ($resume) { $resume.sdk } else { Resolve-PreviewSdk $manifest.dotnetSdk $sdkRollForward }
$consumerMinimum = $consumerSdk
if (!$SkipConsumers) { $consumerSdk = Resolve-PreviewSdk $consumerMinimum $sdkRollForward }
$run = if ($CandidateDirectory) { [IO.Path]::GetFullPath($CandidateDirectory) } elseif ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $repo ('Binary/preview-validation/' + [Guid]::NewGuid().ToString('N')) }
if (!$CandidateDirectory -and (Test-Path -LiteralPath $run)) { throw "Use a fresh output directory: $run" }
New-Item -ItemType Directory -Path $run -Force | Out-Null
$source = Join-Path $run 'source'
$feed = if ($shared) { Join-Path $SharedCandidateDirectory 'feed' } else { Join-Path $run 'feed' }
$logs = Join-Path $run 'logs'
New-Item -ItemType Directory -Path $logs -Force | Out-Null
if (!$shared) { New-Item -ItemType Directory -Path $feed -Force | Out-Null }
$report = [ordered]@{ schemaVersion=1; sourceCommit=''; sdk=$producerSdk; version=$version; profile=$Profile; mode=$Mode; architecture=$(if ($Profile -in @('WinForms','WinUI')) { $Architecture } else { 'platform-default' }); status='running'; publicPublishingReady=$false; cases=@(); packages=@(); deferred=$manifest.deferred; publicationBlockers=@('Complete selected release/platform matrix and dependency/license review','Public package ownership and candidate authorization') }
function Save-Report { $report | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $run 'summary.json') -Encoding utf8 }
if ($FrozenBatch) { $report.frozenBatch=$true; $report.matrix=$matrix; $report.whitelistSha256=(Get-FileHash $whitelistPath -Algorithm SHA256).Hash.ToLowerInvariant() }
function Invoke-SelectedConsumers {
    foreach ($cell in $matrix) {
        $Profile=$cell.profile; $Mode=$cell.mode; $Architecture=$cell.architecture
        $selection=$manifest.profiles[$Profile]
        $startCase=$report.cases.Count
        . (Join-Path $PSScriptRoot 'verification/preview-consumers.ps1')
        $report.consumerRuns=@($report.consumerRuns | Where-Object {$_})+@(@{profile=$Profile;mode=$Mode;architecture=$Architecture;targetFramework=$ConsumerFramework;sdk=$consumerSdk;consumerRoot=$report.consumerRoot;firstCase=$startCase;caseCount=($report.cases.Count-$startCase);status='passed'})
        Save-Report
    }
}
$sequence = 0
if ($CandidateDirectory) {
    $report = $resume
    if ($report.version -ne $version -or !(Test-PreviewSdk $report.sdk $manifest.dotnetSdk $sdkRollForward) -or $report.packageStructure -ne 'passed') { throw 'Candidate report does not match the current manifest or has no validated package set.' }
    if ($FrozenBatch) {
        if ((Get-FileHash $whitelistPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $report.whitelistSha256) { throw 'Frozen whitelist changed after candidate creation.' }
        $matrix=@($report.matrix)
    }
    $sequence = [int](@(Get-ChildItem $logs -File | Where-Object Name -Match '^\d+-' | ForEach-Object { [int]($_.Name.Split('-')[0]) }) | Measure-Object -Maximum).Maximum
    if ($report.error) { $report['previousFailures'] = @($report.previousFailures) + $report.error; $report.Remove('error') }
    $report.status = 'running'
}
function Invoke-DotNet([string]$Name, [string[]]$Arguments, [string]$WorkingDirectory, [switch]$Capture) {
    $script:sequence++
    $logPath = Join-Path $logs ('{0:d3}-{1}.log' -f $script:sequence,$Name)
    Push-Location $WorkingDirectory
    try { & dotnet @Arguments *> $logPath; $code = $LASTEXITCODE } finally { Pop-Location }
    $report.cases += @{ name=$Name; arguments=$Arguments; exitCode=$code; log=$logPath }
    Save-Report
    if ($code -ne 0) { throw "$Name failed ($code): $logPath" }
    Write-Host "PASS $Name"
    if ($Capture) { return [IO.File]::ReadAllText($logPath) }
}
$previousPackages = $env:NUGET_PACKAGES; $previousSource = $env:MXUI_SOURCE_ROOT
$previousRestoreConfig = $env:RestoreConfigFile
$env:MXUI_SOURCE_ROOT = $null
try {
    if ($shared) {
        . (Join-Path $PSScriptRoot 'verification/preview-batch.ps1')
        $batch = Read-CurrentPreviewBatch $repo
        $commit = Get-PreviewCommit $repo $shared.sourceCommit
        Assert-SharedPreviewCandidate $shared $batch $feed $commit
        $currentCell = Get-PreviewCellKey $report
        if ($currentCell -notin @($batch.matrix | ForEach-Object { Get-PreviewCellKey $_ }) -or
            $consumerMinimum -ne $batch.consumerSdks[$ConsumerFramework]) {
            throw "Consumer is outside the frozen release matrix: $currentCell / $ConsumerFramework"
        }
        $matrix = @($report)
        $report.sourceCommit = $commit
        $report['verifierCommit'] = Get-PreviewCommit $repo
        $report['packageStructure'] = 'passed'
        $report['whitelistSha256'] = $batch.sha256
        $report['feedSha256'] = $shared.feedSha256
        $report['sharedCandidateDirectory'] = $SharedCandidateDirectory
        $report['projects'] = $shared.projects
        $report.packages = $shared.packages
        Invoke-SelectedConsumers
        $report.status = 'passed'
        Save-Report
        Write-Host "PASS shared candidate consumer: $currentCell / $ConsumerFramework"
        return
    }
    $producerContext = @{}
    if (!$FrozenBatch) {
        . (Join-Path $PSScriptRoot 'verification/preview-batch.ps1')
        $producerContext = @{Batch=(Read-CurrentPreviewBatch $repo); ProducerCell=(Get-PreviewCellKey $report)}
    }
    if ($CandidateDirectory) {
        $packages = @(Test-PreviewPackageSet $feed $version @($report.projects.id) -RequirePortableCompiler:(!$FrozenBatch) -RequireMappedPdb:(!$FrozenBatch) @producerContext)
        foreach ($package in $packages) {
            $previous = @($report.packages | Where-Object id -EQ $package.id)
            if ($previous.Count -ne 1 -or $previous[0].sha256 -ne $package.sha256) { throw "Candidate bytes changed: $($package.id)" }
        }
        if ($ThreeDBackend) {
            . (Join-Path $PSScriptRoot 'verification/preview-3d.ps1')
            $exitCode = Invoke-Preview3D
            if ($exitCode) { exit $exitCode }
            Write-Host "PASS 3D $Profile / $ThreeDBackend"
            return
        }
        $report['reusedCandidateBytes'] = $true
        if (!$SkipConsumers) { Invoke-SelectedConsumers }
        $report.status = if ($SkipConsumers) { 'package-only' } else { 'passed' }; Save-Report
        Write-Host "PASS reused candidate validation. Report: $(Join-Path $run 'summary.json')"
        return
    }
    $commit = (& git -C $repo rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify repository commit.' }
    $report.sourceCommit = $commit
    # SourceLink serves the committed bytes. Keep checkout conversion local to
    # this command so the compiler hashes those bytes even on CRLF hosts.
    $checkoutOptions = if (!$FrozenBatch) { @('-c','core.autocrlf=false','-c','core.eol=lf') } else { @() }
    & git -C $repo @checkoutOptions worktree add --detach $source $commit *> (Join-Path $logs 'worktree.log')
    if ($LASTEXITCODE -ne 0) { throw 'Could not create isolated source worktree.' }
    # Active producers use the exact checkout bytes. The legacy frozen mode retains
    # its historical input overlay and is kept for reproducing the archived candidate.
    $inputs = @('Build/Release/first-preview-whitelist.json',$manifestRelativePath,'Build/Release/PackageMetadata.targets','Build/Release/README.md','LICENSE','Source/Tools/Mxui.Sdk/Mxui.Sdk.csproj','Build/Mxui.Drawing.Style.targets','Source/Core/Mxui.HotReload/HotReloadService.cs','Source/Core/Mxui.HotReload/HotReloadView.cs','Source/Tools/Mxui.Templates/content/app/MxuiProject.Shared/MainWindow.cs','Source/Tools/Mxui.Templates/content/app/MxuiProject.Shared/App.cs','Source/Tools/Mxui.Templates/content/singleproject/MainWindow.cs','Source/Tools/Mxui.Templates/content/app/MxuiProject.WinUI/MxuiProject.WinUI.csproj','Directory.Build.targets','Source/Bridges/Mxui.WinUI/Mxui.WinUI.csproj','Source/Bridges/Mxui.WinUI/buildTransitive/Mxui.WinUI.targets','Source/Tools/Mxui.Sdk/Sdk/Sdk.targets')
    if (!$FrozenBatch) {
        $inputs += 'Scripts/verification/preview-packages.ps1'
        $inputs += @(Get-ChildItem (Join-Path $source 'Build/Release') -Filter '*-current.json' -File |
            Sort-Object Name | ForEach-Object { 'Build/Release/' + $_.Name })
    }
    $report.validationInputs = @($inputs | ForEach-Object {
        $from = Join-Path $repo $_; $to = Join-Path $source $_
        New-Item -ItemType Directory -Force -Path (Split-Path $to) | Out-Null
        if ($FrozenBatch) { Copy-Item -LiteralPath $from -Destination $to }
        @{path=$_;sha256=(Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash.ToLowerInvariant()}
    })
    @{sdk=@{version=$producerSdk;allowPrerelease=$false;rollForward='disable'}} | ConvertTo-Json | Set-Content (Join-Path $source 'global.json') -Encoding utf8
    $selectedSdk = (Invoke-DotNet 'sdk' @('--version') $source -Capture).Trim()
    if ($selectedSdk -ne $producerSdk) { throw "Wrong SDK: $selectedSdk" }
    # Stage release defaults from the manifest, leaving development defaults unchanged.
    $sdkProps = Join-Path $source 'Source/Tools/Mxui.Sdk/Sdk/Sdk.props'
    foreach ($propertyName in @('MxuiVersion','MxuiCompilerVersion')) { Set-PreviewPropertyDefault $sdkProps $propertyName $version }
    foreach ($kind in @('app','singleproject')) {
        $configPath = Join-Path $source "Source/Tools/Mxui.Templates/content/$kind/.template.config/template.json"
        $config = Get-Content $configPath -Raw | ConvertFrom-Json -AsHashtable
        $config.symbols['mxui-version'].defaultValue = $version
        $config | ConvertTo-Json -Depth 30 | Set-Content $configPath -Encoding utf8
    }
    # The single project and the HarmonyOS host of the multi-project template name the SDK package themselves.
    foreach ($sdkProject in @('singleproject/MxuiSingleProject.csproj','app/MxuiProject.HarmonyOS/MxuiProject.HarmonyOS.csproj')) {
        $sdkProjectPath = Join-Path $source "Source/Tools/Mxui.Templates/content/$sdkProject"
        $sdkProjectText = [IO.File]::ReadAllText($sdkProjectPath)
        if ($sdkProjectText -notmatch 'Sdk="Mxui.Sdk/[^\"]+"') { throw "Missing SDK declaration: $sdkProject" }
        [IO.File]::WriteAllText($sdkProjectPath, [regex]::Replace($sdkProjectText,'Sdk="Mxui.Sdk/[^\"]+"', ('Sdk="Mxui.Sdk/' + $version + '"')))
    }
    $multiProps = Join-Path $source 'Source/Tools/Mxui.Templates/content/app/Directory.Build.props'
    Set-PreviewMultiProjectDefaults $multiProps ($producerContext.Batch ?? $manifest)
    $templateReadme = Join-Path $source 'Source/Tools/Mxui.Templates/content/singleproject/README.md'
    $readmeText = [IO.File]::ReadAllText($templateReadme)
    [IO.File]::WriteAllText($templateReadme, [regex]::Replace($readmeText, 'Mxui\.Sdk/[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.]+)?', ('Mxui.Sdk/' + $version)))
    $metadataPath = Join-Path $source 'Build/Release/PackageMetadata.targets'
    $buildProperties = @('-p:MxuiPreviewValidation=true',"-p:CustomAfterMicrosoftCommonTargets=$metadataPath","-p:CustomAfterMicrosoftCommonCrossTargetingTargets=$metadataPath",'-p:UseSharedCompilation=false','-p:SkipGtkInstall=true','-m:1','-nr:false')
    if (!$FrozenBatch) {
        $publishedPackages = Join-Path $run 'PublishedPackages.props'
        Write-PreviewPublishedPackages (Join-Path $source 'Build/Release') $publishedPackages $version
        $buildProperties += "-p:_MxuiPublishedPackagesFile=$publishedPackages"
        $projectVersions = Join-Path $run 'ProjectVersions.props'
        Write-PreviewProjectVersions $producerContext.Batch $projectVersions
        $buildProperties += "-p:_MxuiProjectVersionsFile=$projectVersions"
    } else {
        $buildProperties += "-p:Version=$version"
    }
    # Static catalog covers every production project; only evaluated profile roots are candidates.
    $catalog = @(foreach ($directory in @('Source/Core','Source/Bridges')) {
        foreach ($project in Get-ChildItem (Join-Path $source $directory) -Recurse -Filter '*.csproj') {
            [xml]$xml = Get-Content $project.FullName -Raw
            @{
                project=(Get-PreviewRelativePath $source $project.FullName)
                declaredPackageId=@($xml.SelectNodes('//PropertyGroup/PackageId') | ForEach-Object InnerText)
                declaredTargetFrameworks=@($xml.SelectNodes('//PropertyGroup/TargetFramework | //PropertyGroup/TargetFrameworks') | ForEach-Object InnerText)
                declaredProjectReferences=@($xml.SelectNodes('//ItemGroup/ProjectReference') | ForEach-Object { @{include=$_.GetAttribute('Include');condition=$_.GetAttribute('Condition')} })
                declaredPackages=@($xml.SelectNodes('//ItemGroup/PackageReference') | ForEach-Object { @{id=$_.GetAttribute('Include');version=$_.GetAttribute('Version');condition=$_.GetAttribute('Condition')} })
                status='not-selected';evaluation='source-declaration-only'
            }
        }
    })
    $catalog | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $run 'catalog.json') -Encoding utf8
    $ordered = [Collections.Generic.List[object]]::new(); $visited = @{}; $visiting = @{}
    function Visit-Project([string]$Relative) {
        $path = [IO.Path]::GetFullPath((Join-Path $source $Relative))
        $relativePath = Get-PreviewRelativePath $source $path
        if ($visited.ContainsKey($relativePath)) { return }
        if ($visiting.ContainsKey($relativePath)) { throw "Cyclic project reference: $relativePath" }
        $visiting[$relativePath] = $true
        $name = [IO.Path]::GetFileNameWithoutExtension($path)
        $raw = Invoke-DotNet ("evaluate-$name") (@('msbuild',$path,'-nologo','-getProperty:PackageId,TargetFramework,TargetFrameworks,IsPackable','-getItem:ProjectReference') + $buildProperties) $source -Capture
        $data = $raw.Substring($raw.IndexOf('{')) | ConvertFrom-Json
        if ($data.Properties.IsPackable -eq 'false') { throw "Non-packable project in candidate graph: $relativePath" }
        foreach ($reference in $data.Items.ProjectReference) {
            if ($reference.ReferenceOutputAssembly -eq 'false') { continue }
            $referencePath = if ($reference.FullPath) { $reference.FullPath } else { Join-Path (Split-Path $path) $reference.Identity }
            Visit-Project (Get-PreviewRelativePath $source $referencePath)
        }
        [void]$ordered.Add(@{project=$relativePath;id=$data.Properties.PackageId;framework=$data.Properties.TargetFramework;frameworks=$data.Properties.TargetFrameworks})
        $visited[$relativePath] = $true; $visiting.Remove($relativePath)
    }
    # The isolated checkout is detached. The runtime keeps the branch it was packed from for as long as it is reused.
    if (!$FrozenBatch) {
        $branch = & git -C $repo symbolic-ref --quiet HEAD
        if ($branch) { $buildProperties += "-p:RepositoryBranch=$branch" }
    }
    $roots = @($manifest.commonRoots)
    if ($manifest.hostRoots -and $manifest.hostRoots[$runtimeHost]) {
        $roots += @($manifest.hostRoots[$runtimeHost])
    }
    foreach ($cell in $matrix) {
        $selected=$manifest.profiles[$cell.profile]; $bridge=$selected.bridge
        $roots += "Source/Bridges/$bridge.Render/$bridge.Render.csproj"
        if ($selected.roots) { $roots += @($selected.roots) }
        if ($cell.mode -eq 'NativeGpu') { $backend="$bridge.Render.$($selected.gpu)"; $roots += "Source/Bridges/$backend/$backend.csproj" }
        if ($cell.mode -in @('SkiaSoftware','SkiaGpu')) { $backend="$bridge.Render.Skia"; $roots += "Source/Bridges/$backend/$backend.csproj" }
        if ($cell.mode -eq 'Dom') { $roots += 'Source/Bridges/Mxui.Wasm.Render.Dom/Mxui.Wasm.Render.Dom.csproj' }
    }
    if (!$FrozenBatch) {
        # 3D is independent of the selected 2D renderer. Include each designated
        # root even when no existing 2D project references it.
        foreach ($entry in $producerContext.Batch.packages) {
            if ($entry.producer -eq $producerContext.ProducerCell -and (Test-Preview3DId $entry.id)) {
                $roots += $entry.project
            }
        }
    }
    foreach ($rootProject in $roots) { Visit-Project $rootProject }
    foreach ($toolProject in $manifest.tools) { Visit-Project $toolProject }
    if ($FrozenBatch) {
        Assert-FrozenPreviewGraph @($ordered.ToArray()) @($whitelist.packages)
    }
    $report.projects = @($ordered.ToArray()); Save-Report
    foreach ($entry in $ordered) {
        if ($entry.id -ceq $PreviewRuntimeId -and $env:MxuiRuntimeFeed) {
            # Reuse the retained original package, never a rebuilt copy of a published version.
            $runtimeVersion = Get-PreviewPackageVersion $entry.id $version
            $file = Join-Path $env:MxuiRuntimeFeed "$($entry.id).$runtimeVersion.nupkg"
            $copy = Copy-Item -LiteralPath $file -Destination $feed -PassThru
            $runtime = Read-PreviewPackage $copy.FullName
            Assert-PreviewRuntimeMetadata $runtime -RequirePublished
            continue
        }
        Invoke-DotNet ("pack-$($entry.id)") (@('pack',(Join-Path $source $entry.project),'-c','Release','-o',$feed) + $buildProperties) $source
    }
    $report.packages = @(Test-PreviewPackageSet $feed $version @($ordered.ToArray().id) -RequirePortableCompiler:(!$FrozenBatch) -RequireMappedPdb:(!$FrozenBatch) @producerContext)
    if (!$FrozenBatch) {
        $report['feedSha256'] = Get-PreviewFeedHash @(Get-PreviewFeedFiles $feed)
    }
    $report.packageStructure = 'passed'; Save-Report
    if (!$SkipConsumers) { Invoke-SelectedConsumers }
    $report.status = if ($SkipConsumers) { 'package-only' } else { 'passed' }; Save-Report
    Write-Host "PASS preview validation. Report: $(Join-Path $run 'summary.json')"
} catch {
    if ($ThreeDBackend) { throw }
    $report.status = 'failed'; $report.error = $_.Exception.Message; Save-Report
    Write-Error ($_.Exception.Message + "; report: " + (Join-Path $run 'summary.json'))
} finally {
    $env:NUGET_PACKAGES = $previousPackages; $env:MXUI_SOURCE_ROOT = $previousSource
    $env:RestoreConfigFile = $previousRestoreConfig
}
if ($report.status -notin @('passed','package-only')) { exit 1 }
