#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$CandidateDirectory)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'verification/preview-packages.ps1')
. (Join-Path $PSScriptRoot 'verification/preview-sdk.ps1')
. (Join-Path $PSScriptRoot 'verification/preview-payloads.ps1')
$run=[IO.Path]::GetFullPath($CandidateDirectory)
$reportPath=Join-Path $run 'summary.json'
$report=Get-Content $reportPath -Raw | ConvertFrom-Json -AsHashtable
if($report.status -ne 'passed' -or !$report.consumerRoot){throw 'A passed candidate with isolated consumers is required.'}
$consumerRuns=@($report.consumerRuns | Where-Object {$_ -and $_.consumerRoot})
if(!$consumerRuns.Count){$consumerRuns=@(@{consumerRoot=$report.consumerRoot;profile=$report.profile;mode=$report.mode})}
$packages=@{}; $assetsFiles=@(); $licenseEvidence=@(); $candidateCacheEvidence=@()
$feed = if ($report.sharedCandidateDirectory) { Join-Path $report.sharedCandidateDirectory 'feed' } else { Join-Path $run 'feed' }
foreach($consumerRun in $consumerRuns){
$root=[IO.Path]::GetFullPath($consumerRun.consumerRoot)
$cache=Join-Path $root 'package-cache'
if ($report.sharedCandidateDirectory) {
    # MSBuild SDK packages live in the isolated cache but not in project.assets.json.
    $verified = @{}
    foreach ($id in Get-ChildItem -LiteralPath $cache -Directory | Where-Object Name -Match '^(Mxui\.|MicroSugar\.Mxui\.)') {
        $record = @($report.packages | Where-Object id -EQ $id.Name)
        $versions = @(Get-ChildItem -LiteralPath $id.FullName -Directory)
        if ($record.Count -ne 1 -or $versions.Count -ne 1 -or $versions[0].Name -ne (Get-PreviewPackageVersion $id.Name $report.version)) {
            throw "Unexpected framework package in isolated cache: $($id.Name)"
        }
        $cached = @(Get-ChildItem -LiteralPath $versions[0].FullName -Filter '*.nupkg' -File)
        if ($cached.Count -ne 1 -or
            (Get-FileHash -LiteralPath $cached[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant() -ne $record[0].sha256) {
            throw "Restored framework package bytes differ from the shared candidate: $($id.Name)"
        }
        $verified[$id.Name] = $record[0].sha256
    }
    foreach ($required in @('Mxui.Sdk','MicroSugar.Mxui.Drawing.Style.Compiler','Mxui.CSharpMarkup')) {
        if (!$verified.ContainsKey($required)) { throw "Missing package in isolated consumer cache: $required" }
    }
    $candidateCacheEvidence += @($verified.Keys | Sort-Object | ForEach-Object { @{id=$_;sha256=$verified[$_]} })
}
$runAssets=@(Get-ChildItem $root -Recurse -Filter project.assets.json | Where-Object FullName -NotMatch '[\\/]package-cache[\\/]')
$assetsFiles+=$runAssets
foreach($file in $runAssets){
    $assets=Get-Content $file.FullName -Raw | ConvertFrom-Json -AsHashtable
    foreach($library in $assets.libraries.GetEnumerator()){
        if($library.Value.type -ne 'package' -or $packages.ContainsKey($library.Key)){continue}
        $directory=[IO.Path]::GetFullPath((Join-Path $cache $library.Value.path))
        if(!$directory.StartsWith($cache+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Package escapes isolated cache.'}
        $nuspec=@(Get-ChildItem $directory -Filter '*.nuspec')
        if($nuspec.Count -ne 1){throw "Missing/ambiguous nuspec: $($library.Key)"}
        [xml]$xml=Get-Content $nuspec[0].FullName -Raw
        $metadata=$xml.SelectSingleNode('/*[local-name()="package"]/*[local-name()="metadata"]')
        function Field([string]$Name){$node=$metadata.SelectSingleNode('*[local-name()="'+$Name+'"]'); if($node){$node.InnerText}else{''}}
        $license=$metadata.SelectSingleNode('*[local-name()="license"]')
        $id=Field 'id'; $kind=if($id -eq 'Preview.Components'){'test-fixture'}elseif($id -match '^(Mxui\.|MicroSugar\.Mxui\.)'){'candidate'}else{'third-party'}
        $licenseFiles=@(Get-ChildItem $directory -Recurse -File | Where-Object Name -Match '^(license|notice|third.party)' | ForEach-Object { $_.FullName.Substring($directory.Length+1).Replace('\','/') })
        $resolvedVersion = Field 'version'
        if ($report.sharedCandidateDirectory -and $kind -eq 'third-party') {
            if ($id -notmatch '^[A-Za-z0-9_.-]+$' -or $resolvedVersion -notmatch '^[A-Za-z0-9_.+-]+$' -or
                $id -in @('.','..') -or $resolvedVersion -in @('.','..')) {
                throw "Unexpected dependency identity: $($library.Key)"
            }
            foreach ($file in @($licenseFiles) + @($nuspec[0].Name)) {
                $relative = "licenses/$id/$resolvedVersion/$file"
                $destination = Join-Path $run $relative
                [void](Get-PreviewRelativePath $run $destination)
                New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
                Copy-Item -LiteralPath (Join-Path $directory $file) -Destination $destination
                $licenseEvidence += @{id=$id;version=$resolvedVersion;path=$relative;sha256=(Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()}
            }
        }
        $packages[$library.Key]=[ordered]@{id=$id;version=$resolvedVersion;kind=$kind;licenseType=$(if($license){$license.GetAttribute('type')}else{''});license=$(if($license){$license.InnerText}else{''});legacyLicenseUrl=(Field 'licenseUrl');projectUrl=(Field 'projectUrl');licenseFiles=$licenseFiles;manualReviewRequired=($kind -eq 'third-party');licenseDeclarationPresent=($null -ne $license);packageSha512=$library.Value.sha512}
    }
}
}
$payloadRules=Read-PreviewPayloadRules ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')))
$payloads=@(foreach($entry in $report.packages){
    # A retained runtime keeps its own version.
    $archive=Join-Path $feed ($entry.id+'.'+(Get-PreviewPackageVersion $entry.id $report.version)+'.nupkg')
    if((Get-FileHash $archive -Algorithm SHA256).Hash.ToLowerInvariant() -ne $entry.sha256){throw "Candidate bytes changed: $($entry.id)"}
    $zip=[IO.Compression.ZipFile]::OpenRead($archive)
    try {
        $libraries=@(Get-PreviewEmbeddedPayloads $entry.id @(Get-PreviewArchiveEntries $zip) $payloadRules)
        [ordered]@{id=$entry.id;embeddedLibraries=$libraries;noticeFiles=@($zip.Entries | Where-Object FullName -Match '(^|/)(license|notice|third.party)' | ForEach-Object FullName);manualEmbeddedPayloadReview=$false;review='Reviewed payload list, third-party source digests and packaged notices; downstream application distribution remains subject to component terms.'}
    } finally {$zip.Dispose()}
})
# Evaluate the restored projects with the release SDK (which has the required workloads),
# without changing the original consumer SDK or writing new restore assets.
$sdkRollForward = if ($report.frozenBatch) { 'disable' } else {
    (Get-Content (Join-Path $PSScriptRoot '../Build/Release/preview.json') -Raw | ConvertFrom-Json).sdkRollForward
}
$auditSdk = Resolve-PreviewSdk $report.sdk $sdkRollForward
$auditFramework = 'net' + ($report.sdk -split '\.')[0] + '.0'
$auditWorkspace = Join-Path ([IO.Path]::GetTempPath()) ('mxui-preview-dependency-audit-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $auditWorkspace | Out-Null
$audits=@()
try {
@{sdk=@{version=$auditSdk;rollForward='disable';allowPrerelease=$false}} | ConvertTo-Json | Set-Content (Join-Path $auditWorkspace 'global.json') -Encoding utf8
foreach($consumerRun in $consumerRuns){
$root=[IO.Path]::GetFullPath($consumerRun.consumerRoot)
foreach($kind in @('single','multi')){
    $project=if($kind -eq 'single'){Join-Path $root 'Previewsingle/Previewsingle.csproj'}else{@(Get-ChildItem (Join-Path $root 'Previewmulti') -Recurse -Filter '*.csproj' | Where-Object Name -NotLike '*.Shared.csproj')[0].FullName}
    $framework = if ($consumerRun.targetFramework) { $consumerRun.targetFramework } else { 'net10.0' }
    $log = Join-Path $run ('logs/dependency-audit-'+$consumerRun.profile+'-'+$consumerRun.mode+'-'+$framework+'-'+$kind+'.json')
    $consumerEnvironment = @{
        NUGET_PACKAGES=(Join-Path $root 'package-cache')
        RestoreConfigFile=(Join-Path $root 'NuGet.Config')
        MXUI_SOURCE_ROOT=$null
        Configuration='Debug'
        MxuiPlatform=$consumerRun.profile
        MxuiRenderMode=$consumerRun.mode
        MxuiTargetFramework=$framework
    }
    if ($consumerRun.profile -in @('WinForms','WinUI') -and $consumerRun.architecture) {
        $consumerEnvironment.MxuiArchitecture = $consumerRun.architecture
        $consumerEnvironment.PlatformTarget = $consumerRun.architecture
    }
    $previousEnvironment = @{}
    foreach ($name in $consumerEnvironment.Keys) {
        $previousEnvironment[$name] = [Environment]::GetEnvironmentVariable($name)
    }
    Push-Location $auditWorkspace
    try {
        foreach ($name in $consumerEnvironment.Keys) {
            [Environment]::SetEnvironmentVariable($name,$consumerEnvironment[$name])
        }
        & dotnet list $project package --vulnerable --include-transitive --format json --no-restore *> $log
        $exitCode=$LASTEXITCODE
    } finally {
        foreach ($name in $previousEnvironment.Keys) {
            [Environment]::SetEnvironmentVariable($name,$previousEnvironment[$name])
        }
        Pop-Location
    }
    $data=$null;try{$data=Get-Content $log -Raw | ConvertFrom-Json -AsHashtable}catch{}
    $vulnerable=@(if($data){foreach($target in $data.projects.frameworks){foreach($package in @($target.topLevelPackages)+@($target.transitivePackages)){if($package.vulnerabilities){$package}}}})
    $warnings=@(if($data){$data.problems | Where-Object { $_ }})
    $audits+=@{consumer=$kind;profile=$consumerRun.profile;mode=$consumerRun.mode;targetFramework=$framework;consumerSdk=$consumerRun.sdk;auditSdk=$auditSdk;exitCode=$exitCode;log=$log;status=$(if($exitCode -eq 0 -and $data -and !$warnings.Count){if($vulnerable.Count){'vulnerabilities-found'}else{'no-known-vulnerabilities-reported'}}else{'incomplete'});findings=$vulnerable;problems=$warnings}
}
}
# Query the advisory service against the exact restored third-party versions. This path
# does not reevaluate custom SDK targets and never treats a CLI error as a clean audit.
$advisoryReview=@{status='incomplete';source='https://api.nuget.org/v3/index.json';findings=@();datasets=@();error=$null}
try {
    $service=Invoke-RestMethod $advisoryReview.source
    $resource=@($service.resources | Where-Object {$_.'@type' -Like 'VulnerabilityInfo/*'})
    if($resource.Count -ne 1){throw 'Missing/ambiguous NuGet vulnerability resource.'}
    $indexes=Invoke-RestMethod -Uri ([string]$resource[0].'@id')
    if(!$indexes.Count){throw 'No advisory data sets were returned.'}
    $datasets=@(); $number=0
    foreach($index in $indexes){
        if($index.'@id' -notmatch '^https://api\.nuget\.org/'){throw 'Unexpected advisory source.'}
        $number++;$file=Join-Path $run ("logs/nuget-advisories-$number.json")
        Invoke-WebRequest -Uri ([string]$index.'@id') -OutFile $file
        $advisoryReview.datasets+=@{url=$index.'@id';updated=$index.'@updated';sha256=(Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()}
        $datasets += $file
    }
    # NuGet.Versioning belongs to the selected .NET runtime. PowerShell 7.5 runs on
    # .NET 9 and cannot load the library shipped with the .NET 11 release SDK.
    $matcher = Join-Path $auditWorkspace 'matcher'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'verification/PreviewAdvisoryMatcher') -Destination $matcher -Recurse
    $config = Join-Path $auditWorkspace 'NuGet.Config'
    '<configuration><packageSources><clear /></packageSources></configuration>' | Set-Content -LiteralPath $config -Encoding utf8
    $inputPath = Join-Path $auditWorkspace 'restored.json'
    $thirdParty = @($packages.Values | Where-Object kind -EQ 'third-party' | ForEach-Object { @{id=$_.id;version=$_.version} })
    ConvertTo-Json -InputObject $thirdParty | Set-Content -LiteralPath $inputPath -Encoding utf8
    $buildLog = Join-Path $run 'logs/advisory-matcher-build.txt'
    $buildOutput = Join-Path $auditWorkspace 'build'
    Push-Location $auditWorkspace
    try {
        & dotnet build (Join-Path $matcher 'PreviewAdvisoryMatcher.csproj') -c Release -o $buildOutput --configfile $config "-p:PreviewAdvisoryFramework=$auditFramework" -p:NuGetAudit=false *> $buildLog
        if ($LASTEXITCODE -ne 0) { throw "Could not build the pinned NuGet advisory matcher. See $buildLog" }
        $matchLog = Join-Path $run 'logs/advisory-matcher-runtime.txt'
        $raw = & dotnet (Join-Path $buildOutput 'PreviewAdvisoryMatcher.dll') $inputPath @datasets 2> $matchLog
        if ($LASTEXITCODE -ne 0) { throw "Could not match restored versions against NuGet advisories. See $matchLog" }
    } finally { Pop-Location }
    $advisoryReview.findings=@(($raw | Out-String) | ConvertFrom-Json -AsHashtable)
    $advisoryReview.status=if($advisoryReview.findings.Count){'vulnerabilities-found'}else{'no-known-vulnerabilities-reported'}
} catch {$advisoryReview.error=$_.Exception.Message}
} finally {
    Remove-Item -LiteralPath $auditWorkspace -Recurse -Force
}
$result=[ordered]@{schemaVersion=1;sourceCommit=$report.sourceCommit;sdk=$report.sdk;version=$report.version;profile=$report.profile;mode=$report.mode;architecture=$report.architecture;generatedAtUtc=[DateTime]::UtcNow.ToString('o');feedSha256=$report.feedSha256;candidateCacheEvidence=$candidateCacheEvidence;licenseEvidence=$licenseEvidence;scope='Declared dependency licenses and current NuGet advisory results, not distribution/legal approval';packages=@($packages.Values | Sort-Object id,version);consumerRuns=$consumerRuns;assetsFiles=$assetsFiles.FullName;embeddedPayloads=$payloads;cliAdvisories=$audits;advisoryReview=$advisoryReview;publicPublishingReady=$false;remaining=@('Public NuGet package ownership and publishing authorization; downstream applications must retain third-party licenses and meet native redistribution terms')}
$result | ConvertTo-Json -Depth 15 | Set-Content (Join-Path $run 'dependency-review.json') -Encoding utf8
Write-Host "Reviewed $($packages.Count) declared packages. Report: $run/dependency-review.json"
foreach($audit in $audits){Write-Host ($audit.consumer+': '+$audit.status)}

Write-Host ("Exact restored-version advisory query: "+$advisoryReview.status)