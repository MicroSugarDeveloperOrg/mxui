#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]]$ProducerDirectories,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceCommit
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Join-Path $PSScriptRoot 'verification/preview-batch.ps1')
$batch = Read-CurrentPreviewBatch $repo
$commit = Get-PreviewCommit $repo $SourceCommit
$producers = @{}
$graphs = @{}
foreach ($directory in $ProducerDirectories) {
    $root = [IO.Path]::GetFullPath($directory)
    $report = Get-Content -LiteralPath (Join-Path $root 'summary.json') -Raw | ConvertFrom-Json -AsHashtable
    $key = Get-PreviewCellKey $report
    $cell = @($batch.matrix | Where-Object { (Get-PreviewCellKey $_) -eq $key })
    if ($cell.Count -ne 1 -or $producers.ContainsKey($key) -or
        $report.sourceCommit -ne $commit -or
        !(Test-PreviewSdk $report.sdk $batch.dotnetSdk $batch.sdkRollForward) -or
        $report.architecture -ne $cell[0].architecture -or $report.version -ne $batch.packageVersion -or
        $report.frozenBatch -or $report.packageStructure -ne 'passed' -or
        $report.status -notin @('package-only','passed')) {
        throw "Invalid or duplicate producer report: $key"
    }

    $feed = Join-Path $root 'feed'
    $packages = @(Test-PreviewPackageSet $feed $batch.packageVersion @($report.projects.id) -RequirePortableCompiler -RequireMappedPdb -Batch $batch -ProducerCell $key)
    if ($packages.Count -ne $report.projects.Count -or $packages.Count -ne $report.packages.Count) {
        throw "Producer package set differs from its project graph: $key"
    }
    $byId = @{}
    foreach ($package in $packages) {
        $prior = @($report.packages | Where-Object id -EQ $package.id)
        if ($prior.Count -ne 1 -or $prior[0].sha256 -ne $package.sha256) {
            throw "Producer changed package: $key / $($package.id)"
        }
        $byId[$package.id] = $package
    }
    $files = @(Get-PreviewFeedFiles $feed)
    if ($report.feedSha256 -ne (Get-PreviewFeedHash $files)) { throw "Producer package or symbol bytes changed: $key" }
    foreach ($project in $report.projects) {
        if ($graphs.ContainsKey($project.id) -and $graphs[$project.id].project -ne $project.project) {
            throw "Different producer projects use the same package ID: $($project.id)"
        }
        $graphs[$project.id] = $project
    }
    $producers[$key] = @{packages=$byId;folder=$feed;files=$files;sourceCommit=$report.sourceCommit;sdk=$report.sdk;reportSha256=(Get-FileHash -LiteralPath (Join-Path $root 'summary.json') -Algorithm SHA256).Hash.ToLowerInvariant()}
}

if ($producers.Count -ne $batch.matrix.Count) { throw 'Missing producer matrix cells.' }
Assert-FrozenPreviewGraph @($graphs.Values) @($batch.packages)
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Use a fresh shared candidate directory.' }
$sharedFeed = Join-Path $output 'feed'
New-Item -ItemType Directory -Path $sharedFeed -Force | Out-Null
$selected = @(
    foreach ($entry in $batch.packages) {
        $producer = $producers[$entry.producer]
        $package = $producer.packages[$entry.id]
        if (!$package) { throw "Designated producer is missing $($entry.id)." }
        $name = [IO.Path]::GetFileName($package.path)
        $symbol = [IO.Path]::ChangeExtension($name, 'snupkg')
        Copy-Item -LiteralPath $package.path -Destination $sharedFeed
        if ($symbol -in $producer.files.file) {
            Copy-Item -LiteralPath (Join-Path $producer.folder $symbol) -Destination $sharedFeed
        }
        @{id=$package.id;file=$name;sha256=$package.sha256;producer=$entry.producer}
    }
)
$files = @(Get-PreviewFeedFiles $sharedFeed)
# sdk is the required minimum. Producers and consumer runs record the versions they used.
$candidate = [ordered]@{
    schemaVersion=2; sourceCommit=$commit; version=$batch.packageVersion; sdk=$batch.dotnetSdk
    packageStructure='passed'; status='package-only'; whitelistSha256=$batch.sha256
    feedSha256=(Get-PreviewFeedHash $files); feedFiles=$files; packages=$selected
    projects=@($graphs.Values | Sort-Object id); matrix=$batch.matrix; consumerSdks=$batch.consumerSdks
    producers=@($producers.Keys | Sort-Object | ForEach-Object { @{cell=$_;sdk=$producers[$_].sdk;reportSha256=$producers[$_].reportSha256} })
    publicPublishingReady=$false
}
Assert-SharedPreviewCandidate $candidate $batch $sharedFeed $commit
$candidate | ConvertTo-Json -Depth 15 | Set-Content -LiteralPath (Join-Path $output 'summary.json') -Encoding utf8
Write-Host "ASSEMBLED $($selected.Count) packages from $commit into one feed. SHA256 $($candidate.feedSha256)"
