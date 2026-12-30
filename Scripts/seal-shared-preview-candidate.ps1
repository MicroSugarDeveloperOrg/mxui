#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CandidateDirectory,
    [Parameter(Mandatory)][string[]]$ValidationDirectories,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$CheckReleasePlan
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Join-Path $PSScriptRoot 'verification/preview-publication.ps1')
. (Join-Path $PSScriptRoot 'verification/preview-batch.ps1')
$batch = Read-CurrentPreviewBatch $repo
if ($CheckReleasePlan) {
    & (Join-Path $PSScriptRoot 'check-release-plan.ps1') -Version $batch.packageVersion -Freeze
} else {
    Write-Warning '没有检查发布计划'
}
$feed = Join-Path $CandidateDirectory 'feed'
$candidate = Get-Content -LiteralPath (Join-Path $CandidateDirectory 'summary.json') -Raw | ConvertFrom-Json -AsHashtable
$commit = Get-PreviewCommit $repo $candidate.sourceCommit
Assert-SharedPreviewCandidate $candidate $batch $feed $commit

$cases = @{}
$notices = @{}
foreach ($directory in $ValidationDirectories) {
    $root = [IO.Path]::GetFullPath($directory)
    $report = Get-Content -LiteralPath (Join-Path $root 'summary.json') -Raw | ConvertFrom-Json -AsHashtable
    $review = Get-Content -LiteralPath (Join-Path $root 'dependency-review.json') -Raw | ConvertFrom-Json -AsHashtable
    $run = @($report.consumerRuns)
    $key = Get-PreviewMatrixKey $run[0]
    if ($run.Count -ne 1 -or $cases.ContainsKey($key) -or $report.status -ne 'passed' -or
        $report.sourceCommit -ne $commit -or $report.version -ne $candidate.version -or
        $report.whitelistSha256 -ne $batch.sha256 -or $report.feedSha256 -ne $candidate.feedSha256 -or
        $review.sourceCommit -ne $commit -or $review.version -ne $candidate.version -or
        $review.feedSha256 -ne $candidate.feedSha256 -or $review.advisoryReview.status -ne 'no-known-vulnerabilities-reported') {
        throw "Missing, duplicate or incomplete same-feed validation: $root"
    }
    foreach ($name in @('pure-package-single','pure-package-multi','csharp-pure-package-single','csharp-pure-package-multi')) {
        if (@($report.cases | Where-Object { $_.name -eq $name -and $_.status -eq 'passed' }).Count -ne 1) {
            throw "Missing package consumer evidence: $key / $name"
        }
    }
    foreach ($item in $review.candidateCacheEvidence) {
        $package = @($candidate.packages | Where-Object id -EQ $item.id)
        if ($package.Count -ne 1 -or $package[0].sha256 -ne $item.sha256) {
            throw "Consumer restored different package bytes: $key / $($item.id)"
        }
    }
    foreach ($required in @('Mxui.Sdk','MicroSugar.Mxui.Drawing.Style.Compiler','Mxui.CSharpMarkup')) {
        if ($required -notin $review.candidateCacheEvidence.id) {
            throw "Missing restored package evidence: $key / $required"
        }
    }
    foreach ($item in $review.licenseEvidence) {
        $file = Join-Path $root $item.path
        [void](Get-PreviewRelativePath $root $file)
        if ($item.path -notmatch '^licenses/' -or
            (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() -ne $item.sha256 -or
            ($notices.ContainsKey($item.path) -and $notices[$item.path].evidence.sha256 -ne $item.sha256)) {
            throw "Dependency license evidence changed: $($item.path)"
        }
        $notices[$item.path] = @{file=$file;evidence=$item}
    }
    foreach ($dependency in $review.packages | Where-Object kind -EQ 'third-party') {
        if (!@($review.licenseEvidence | Where-Object { $_.id -eq $dependency.id -and $_.version -eq $dependency.version }).Count) {
            throw "Missing dependency license declaration: $($dependency.id) $($dependency.version)"
        }
    }
    $name = "$(Get-PreviewCellKey $run[0])-$($run[0].targetFramework)"
    $cases[$key] = @{name=$name;root=$root;run=$run[0];advisoryReview=$review.advisoryReview}
}
$matrix = @($cases.Keys | Sort-Object | ForEach-Object { $cases[$_].run })
Assert-PreviewReleaseMatrix $matrix $batch

$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Use a fresh output directory for the sealed candidate.' }
New-Item -ItemType Directory -Path $output | Out-Null
$archive = Join-Path $output "Mxui-$($candidate.version)-$($commit.Substring(0,8)).zip"
$manifest = [ordered]@{
    schemaVersion=2; sourceCommit=$commit; version=$candidate.version; sdk=$candidate.sdk
    whitelistSha256=$batch.sha256; feedSha256=$candidate.feedSha256; packages=$candidate.feedFiles
    matrix=$matrix; licenseEvidence=@($notices.Values.evidence | Sort-Object path)
    publicPublishingReady=$false; deferred=$batch.deferred
}
$candidate.status = 'passed'
$candidate.consumerRuns = $matrix
$dependencyReview = @{
    schemaVersion=2; sourceCommit=$commit; version=$candidate.version; feedSha256=$candidate.feedSha256
    advisoryReview=@{status='no-known-vulnerabilities-reported'; runs=@($cases.Values | ForEach-Object { @{cell=$_.name;review=$_.advisoryReview} })}
}
$zip = [IO.Compression.ZipFile]::Open($archive,[IO.Compression.ZipArchiveMode]::Create)
try {
    function Add-File([string]$Source,[string]$Name) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$Source,$Name,[IO.Compression.CompressionLevel]::Optimal)
    }
    function Add-Json($Data,[string]$Name) {
        $entry = $zip.CreateEntry($Name)
        $writer = [IO.StreamWriter]::new($entry.Open())
        try { $writer.Write(($Data | ConvertTo-Json -Depth 20)) } finally { $writer.Dispose() }
    }
    foreach ($item in $candidate.feedFiles) { Add-File (Join-Path $feed $item.file) ('feed/'+$item.file) }
    Add-File $batch.manifestPath ('materials/' + (Split-Path -Leaf $batch.manifestPath))
    Add-File (Join-Path $repo 'LICENSE') 'materials/LICENSE'
    Add-Json $candidate 'materials/summary.json'
    Add-Json $manifest 'materials/candidate.json'
    Add-Json $dependencyReview 'materials/dependency-review.json'
    foreach ($item in $notices.Values) { Add-File $item.file ('materials/'+$item.evidence.path) }
    foreach ($item in $cases.Values) {
        Add-File (Join-Path $item.root 'summary.json') "materials/validation/$($item.name)/summary.json"
        Add-File (Join-Path $item.root 'dependency-review.json') "materials/validation/$($item.name)/dependency-review.json"
    }
} finally { $zip.Dispose() }
$evidence = [ordered]@{
    schemaVersion=2; sourceCommit=$commit; version=$candidate.version; sdk=$candidate.sdk
    whitelistSha256=$batch.sha256; feedSha256=$candidate.feedSha256; archive=[IO.Path]::GetFileName($archive)
    archiveSha256=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    packageCount=@($candidate.feedFiles | Where-Object file -Match '\.nupkg$').Count
    symbolCount=@($candidate.feedFiles | Where-Object file -Match '\.snupkg$').Count
    consumerCount=$matrix.Count; publicPublishingReady=$false
}
[void](Read-VerifiedPreviewSeal $archive $evidence $batch)
$evidence | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'evidence.json') -Encoding utf8
Write-Host "SEALED $archive. SHA256 $($evidence.archiveSha256)"
