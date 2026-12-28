#requires -Version 7.2
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'verification/preview-publication.ps1')
. (Join-Path $PSScriptRoot 'verification/preview-batch.ps1')
$root=Join-Path ([IO.Path]::GetTempPath()) ('mxui-publication-tests-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root > $null
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$release = Join-Path $repo 'Build/Release'
$batch = Read-CurrentPreviewBatch $repo
$version = $batch.packageVersion
$passed = 0
function Accept([string]$Name,[scriptblock]$Action){&$Action > $null;$script:passed++;Write-Host "PASS $Name"}
function Reject([string]$Name,[scriptblock]$Action,[string]$Expected){
    $message=$null;try{&$Action > $null}catch{$message=$_.Exception.Message}
    if(!$message -or $message -notlike "*$Expected*"){throw "$Name did not reject correctly: $message"}
    $script:passed++;Write-Host "PASS $Name"
}
function Package([string]$Id,[string[]]$Dependencies=@(),[string]$PackageVersion=(Get-PreviewPackageVersion $Id $version)){
    return @{id=$Id;version=$PackageVersion;dependencies=@($Dependencies | ForEach-Object {@{id=$_;version=(Get-PreviewPackageVersion $_ $version)}})}
}
Accept 'resolve each retained schemaVersion 2 manifest' {
    foreach ($file in Get-ChildItem -LiteralPath $release -Filter '*-current.json' -File) {
        $manifest = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -AsHashtable
        $resolved = Get-PreviewPublicationWhitelistPath $release @{schemaVersion=2;version=$manifest.packageVersion}
        if ($resolved -ne $file.FullName) { throw "Wrong manifest for $($manifest.packageVersion)." }
    }
}
Reject 'unknown current-format manifest version' { Get-PreviewPublicationWhitelistPath $release @{schemaVersion=2;version='unknown'} } 'Expected one release manifest'
$a=Package 'Mxui.App' @('Mxui.Core','Mxui.Rendering');$b=Package 'Mxui.Rendering' @('Mxui.Core');$c=Package 'Mxui.Core'
Accept 'dependency-first deterministic order' {
    $items=@(Get-PreviewPublicationOrder @($a,$c,$b) $version)
    if(($items.id -join ',') -ne 'Mxui.Core,Mxui.Rendering,Mxui.App'){throw 'Wrong order.'}
    if((@(Get-PreviewPublicationOrder @($b,$a,$c) $version).id -join ',') -ne ($items.id -join ',')){throw 'Nondeterministic ordering.'}
}
Accept 'SDK and templates follow runtime prerequisites' {
    $items=@(Get-PreviewPublicationOrder @((Package 'MicroSugar.Mxui.Templates'),$c,(Package 'Mxui.Sdk')) $version)
    if(($items.id -join ',') -ne 'Mxui.Core,Mxui.Sdk,MicroSugar.Mxui.Templates'){throw 'Entry points published before prerequisites.'}
}
Reject 'missing internal dependency' {Get-PreviewPublicationOrder @($a,$c) $version} 'Missing publication dependency'
Reject 'cycle' {Get-PreviewPublicationOrder @((Package 'Mxui.One' @('Mxui.Two')),(Package 'Mxui.Two' @('Mxui.One'))) $version} 'Cyclic'
Reject 'duplicate ID' {Get-PreviewPublicationOrder @($c,$c) $version} 'Duplicate publication'
Reject 'wrong package version' {Get-PreviewPublicationOrder @((Package 'Mxui.Core' @() '2.0.0')) $version} 'Publication version mismatch'
$wrongDependency=Package 'Mxui.Wrong' @('Mxui.Core');$wrongDependency.dependencies[0].version='2.0.0'
Reject 'wrong internal version' {Get-PreviewPublicationOrder @($wrongDependency,$c) $version} 'dependency version mismatch'
function Hash([byte[]]$Bytes){$s=[IO.MemoryStream]::new($Bytes);try{Get-PreviewStreamHash $s}finally{$s.Dispose()}}
function Seal([string]$Name,[switch]$BadPackage,[switch]$ExtraFeed,[switch]$Unsafe,[switch]$Duplicate,[switch]$MissingLicense,[switch]$IncompleteMatrix,[switch]$BadIdentity,[switch]$WrongCount,[switch]$Shared,[string]$ConsumerSdk11){
    $file=Join-Path $root ($Name+'.zip');$package=[Text.Encoding]::UTF8.GetBytes('package');$license=[Text.Encoding]::UTF8.GetBytes('license')
    $cell=@{profile='WinForms';mode='Software';architecture='x64';status='passed'}
    $graph=@(@{id='Mxui.Core';project='Source/Core.csproj'})
    $manifest=@{version=$version;sourceCommit='abc';sdk='10.0.201';whitelistSha256='white';matrix=@($cell);packages=@(@{file="Mxui.Core.$version.nupkg";bytes=$package.Length;sha256=(Hash $package)});licenseEvidence=@(@{path='licenses/LICENSE';sha256=(Hash $license)})}
    if($IncompleteMatrix){$manifest.matrix=@()};if($BadIdentity){$manifest.sourceCommit='other'}
    $summary=@{status='passed';frozenBatch=$true;sourceCommit='abc';version=$version;projects=$graph}
    $dependency=@{sourceCommit='abc';version=$version;advisoryReview=@{status='no-known-vulnerabilities-reported'}}
    $whitelist=@{matrix=@($cell);packages=$graph}
    if ($Shared) {
        $whitelist.schemaVersion=2
        $whitelist.consumerSdks=@{'net10.0'='10.0.404';'net11.0'='11.0.100'}
        $whitelist.sdkRollForward='latestFeature'
        $manifest.schemaVersion=2
        $manifest.matrix=@(foreach ($framework in $whitelist.consumerSdks.Keys) {
            $record=$cell.Clone()
            $record.targetFramework=$framework
            $record.sdk=if($ConsumerSdk11 -and $framework -eq 'net11.0'){$ConsumerSdk11}else{$whitelist.consumerSdks[$framework]}
            $record
        })
        if ($IncompleteMatrix) { $manifest.matrix=@($manifest.matrix[0]) }
        $manifest.feedSha256=Get-PreviewFeedHash $manifest.packages
        $summary.schemaVersion=2
        $summary.feedSha256=$manifest.feedSha256
        $dependency.feedSha256=$manifest.feedSha256
    }
    $zip=[IO.Compression.ZipFile]::Open($file,[IO.Compression.ZipArchiveMode]::Create)
    try{
        foreach($item in @(@{path='materials/candidate.json';value=$manifest},@{path='materials/summary.json';value=$summary},@{path='materials/dependency-review.json';value=$dependency})){
            $stream=[IO.StreamWriter]::new($zip.CreateEntry($item.path).Open());try{$stream.Write(($item.value|ConvertTo-Json -Depth 15))}finally{$stream.Dispose()}
        }
        $name="feed/Mxui.Core.$version.nupkg";$stream=$zip.CreateEntry($name).Open();try{$stream.Write($package)}finally{$stream.Dispose()}
        if(!$MissingLicense){$stream=$zip.CreateEntry('materials/licenses/LICENSE').Open();try{$stream.Write($license)}finally{$stream.Dispose()}}
        if($ExtraFeed){[void]$zip.CreateEntry('feed/unknown.nupkg')};if($Unsafe){[void]$zip.CreateEntry('../outside')};if($Duplicate){[void]$zip.CreateEntry($name)}
    }finally{$zip.Dispose()}
    if($BadPackage){$zip=[IO.Compression.ZipFile]::Open($file,[IO.Compression.ZipArchiveMode]::Update);try{$entry=$zip.GetEntry("feed/Mxui.Core.$version.nupkg");$entry.Delete();$w=[IO.StreamWriter]::new($zip.CreateEntry("feed/Mxui.Core.$version.nupkg").Open());try{$w.Write('changed')}finally{$w.Dispose()}}finally{$zip.Dispose()}}
    return @{path=$file;evidence=@{archiveSha256=(Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant();sourceCommit='abc';version=$version;sdk='10.0.201';whitelistSha256='white';packageCount=$(if($WrongCount){2}else{1});symbolCount=0;feedSha256=$manifest.feedSha256};whitelist=$whitelist}
}
$valid=Seal 'valid'
Accept 'sealed evidence readback' {Read-VerifiedPreviewSeal $valid.path $valid.evidence $valid.whitelist}
$bad=$valid.evidence.Clone();$bad.archiveSha256='bad'
Reject 'wrong whole archive SHA' {Read-VerifiedPreviewSeal $valid.path $bad $valid.whitelist} 'SHA256 mismatch'
foreach($item in @(
 @{name='changed payload';flag='BadPackage';message='hash mismatch'},
 @{name='extra feed payload';flag='ExtraFeed';message='Undeclared'},
 @{name='unsafe zip path';flag='Unsafe';message='Unsafe'},
 @{name='duplicate zip path';flag='Duplicate';message='Duplicate sealed'},
 @{name='missing license';flag='MissingLicense';message='Missing sealed license'},
 @{name='missing matrix cell';flag='IncompleteMatrix';message='matrix is incomplete'},
 @{name='wrong sealed identity';flag='BadIdentity';message='identity differs'},
 @{name='wrong package count';flag='WrongCount';message='count differs'})){
    $args=@{Name=$item.flag};$args[$item.flag]=$true;$fixture=Seal @args
    Reject $item.name {Read-VerifiedPreviewSeal $fixture.path $fixture.evidence $fixture.whitelist} $item.message
}
$shared=Seal 'shared' -Shared
Accept 'shared seal requires both consumer SDKs' {Read-VerifiedPreviewSeal $shared.path $shared.evidence $shared.whitelist}
$incomplete=Seal 'shared-missing-sdk' -Shared -IncompleteMatrix
Reject 'shared seal missing one SDK' {Read-VerifiedPreviewSeal $incomplete.path $incomplete.evidence $incomplete.whitelist} 'each consumer SDK'
$newer=Seal 'shared-newer-sdk' -Shared -ConsumerSdk11 '11.0.101'
Accept 'shared seal with a newer consumer SDK' {Read-VerifiedPreviewSeal $newer.path $newer.evidence $newer.whitelist}
$newer.whitelist.sdkRollForward=$null
Reject 'exact SDK policy of earlier previews' {Read-VerifiedPreviewSeal $newer.path $newer.evidence $newer.whitelist} 'outside the release policy'
$older=Seal 'shared-older-sdk' -Shared -ConsumerSdk11 '11.0.99'
Reject 'shared seal with an SDK below the minimum' {Read-VerifiedPreviewSeal $older.path $older.evidence $older.whitelist} 'outside the release policy'
$badFeed=$shared.evidence.Clone();$badFeed.feedSha256='different feed'
Reject 'shared seal mismatched candidate bytes' {Read-VerifiedPreviewSeal $shared.path $badFeed $shared.whitelist} 'Shared feed identity'
$runtime = $PreviewRuntimeId
$pin = Get-PreviewPackageVersion $runtime $version
$bridge = Package 'Mxui.HarmonyOS' @($runtime)
$bridge.dependencies[0].version = "[$pin]"
$independent = Package $runtime @() $pin
Accept 'runtime precedes bridge with independent pin' {
    $order = @(Get-PreviewPublicationOrder @($bridge,$independent) $version)
    if ($order[0].id -ne $runtime) { throw 'Incorrect runtime ordering' }
}
Reject 'runtime must not follow preview version' { Get-PreviewPublicationOrder @((Package $runtime @() $version)) $version } 'Publication version mismatch'
$bridge.dependencies[0].version = $pin
Reject 'runtime range must be exact' { Get-PreviewPublicationOrder @($bridge,$independent) $version } 'dependency version mismatch'

function New-RuntimeFixture($Name, $Payload) {
    $file = Join-Path $root $Name
    $archive = [IO.Compression.ZipFile]::Open($file, 'Create')
    try {
        $stream = $archive.CreateEntry('payload').Open()
        try { $stream.WriteByte($Payload) } finally { $stream.Dispose() }
        if ($Name -ne 'original.zip') { [void]$archive.CreateEntry('.signature.p7s') }
    } finally { $archive.Dispose() }
    return $file
}
$original = New-RuntimeFixture 'original.zip' 1
Accept 'repository signature does not change payload' { Assert-PreviewRuntimeReuse $original (New-RuntimeFixture 'signed.zip' 1) }
Reject 'changed runtime cannot reuse version' { Assert-PreviewRuntimeReuse $original (New-RuntimeFixture 'changed.zip' 2) } 'Published runtime differs'
Write-Host "PASS $passed publication-preflight checks; $root"
