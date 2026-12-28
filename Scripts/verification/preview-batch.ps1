. (Join-Path $PSScriptRoot 'preview-packages.ps1')
. (Join-Path $PSScriptRoot 'preview-sdk.ps1')

function Get-PreviewCellKey($Cell) {
    return "$($Cell.profile)-$($Cell.mode)"
}

function Read-CurrentPreviewBatch([string]$Repo) {
    $profiles = Get-Content (Join-Path $Repo 'Build/Release/preview.json') -Raw | ConvertFrom-Json -AsHashtable
    $path = Join-Path $Repo ('Build/Release/' + $profiles.currentBatch)
    $batch = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable
    if ($batch.schemaVersion -ne 2 -or $batch.packageVersion -ne $profiles.packageVersion -or
        $batch.dotnetSdk -ne $profiles.dotnetSdk -or $batch.sdkRollForward -ne $profiles.sdkRollForward -or
        $batch.consumerSdks['net11.0'] -ne $batch.dotnetSdk -or
        $batch.consumerSdks['net10.0'] -ne $profiles.dotnet10ConsumerSdk -or $batch.consumerSdks.Count -ne 2) {
        throw 'Active preview manifest and producer/consumer SDKs differ.'
    }

    $cells = @{}
    foreach ($cell in $batch.matrix) {
        $key = Get-PreviewCellKey $cell
        $profile = $profiles.profiles[$cell.profile]
        if ($cells.ContainsKey($key) -or !$profile -or $cell.mode -notin $profile.modes -or
            $cell.architecture -ne $(if ($cell.profile -in @('WinForms','WinUI')) { 'x64' } else { 'platform-default' }) -or
            !$cell.runner) {
            throw "Invalid or duplicate release matrix cell: $key"
        }
        $cells[$key] = $cell
    }
    if (@($profiles.profiles.Keys | Where-Object { $_ -notin $batch.matrix.profile }).Count) {
        throw 'The release matrix does not cover all platform profiles.'
    }
    if (!$cells.ContainsKey('WinUI-NativeGpu')) { throw 'The release matrix requires WinUI NativeGpu.' }
    Assert-FrozenPreviewGraph @($batch.packages) @($batch.packages)
    foreach ($package in $batch.packages) {
        if (!$cells.ContainsKey($package.producer)) { throw "Package has no designated producer: $($package.id)" }
        if ($package.id -ceq $PreviewRuntimeId) {
            if ($package.versionProperty -cne $PreviewRuntimeVersionProperty -or $package.publishOnce -ne $true) {
                throw "Missing independent runtime policy: $($package.id)"
            }
        } elseif ($package.versionProperty -or $package.publishOnce) {
            throw "Unexpected independent runtime policy: $($package.id)"
        }
        if ($package.version -and !(Test-PreviewReleaseVersion $package.version)) { throw "Invalid version: $($package.id) $($package.version)" }
        $project = Join-Path $Repo $package.project
        [void](Get-PreviewRelativePath $Repo $project)
        if (!(Test-Path -LiteralPath $project -PathType Leaf)) { throw "Missing release project: $($package.project)" }
    }
    foreach ($id in $batch.extensionPackages) {
        if ($id -in $batch.packages.id) { throw "Package is listed for both repositories: $id" }
    }
    if (!$batch.requiredPackages.Count) { throw 'The release list names no required packages.' }
    foreach ($id in $batch.requiredPackages) {
        if ($id -cnotin $batch.packages.id) { throw "Required release package is not frozen: $id" }
    }
    $batch.sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    $batch.manifestPath = $path
    return $batch
}

function Get-PreviewCommit([string]$Repo, [string]$SourceCommit) {
    $commit = (& git -C $Repo rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $commit -notmatch '^[0-9a-f]{40}$') { throw 'Cannot identify preview source commit.' }
    & git -C $Repo diff --quiet HEAD --
    if ($LASTEXITCODE -ne 0) { throw 'Use a checkout with no tracked changes to assemble or validate a release.' }
    if (!$SourceCommit -or $SourceCommit -eq $commit) { return $commit }
    if ($SourceCommit -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid preview source commit.' }
    & git -C $Repo merge-base --is-ancestor $SourceCommit $commit
    if ($LASTEXITCODE -ne 0) { throw 'Preview source commit is not an ancestor of the verification checkout.' }
    # The active manifest and consumer checks may be revised without changing
    # the package source. Assembly and sealing still hash the active manifest.
    $activeBatch = Read-CurrentPreviewBatch $Repo
    $batchPath = Get-PreviewRelativePath $Repo $activeBatch.manifestPath
    $verifierFiles = @('Build/Release/.gitattributes',$batchPath,
        'docs/first-nuget-release-plan.md',
        'Scripts/verification/preview-consumers.ps1','Scripts/verification/preview-sdk.ps1',
        'Scripts/verification/preview-csharp-markup.ps1','Scripts/verification/preview-batch.ps1',
        'Scripts/assemble-preview-candidate.ps1','Scripts/verify-preview.ps1',
        'Scripts/verify-preview-dependencies.ps1','Scripts/verification/preview-payloads.ps1','Build/Release/embedded-payloads.json',
        'Scripts/seal-shared-preview-candidate.ps1')
    $excluded = @($verifierFiles | ForEach-Object { ":(exclude,literal)$_" })
    & git -C $Repo diff --quiet $SourceCommit $commit -- . @excluded
    if ($LASTEXITCODE -ne 0) { throw 'The verification checkout differs from the candidate package inputs.' }
    return $SourceCommit
}

function Get-PreviewFeedHash($Files) {
    [string[]]$lines = @($Files | ForEach-Object { "$($_.file) $($_.bytes) $($_.sha256)" })
    [Array]::Sort($lines, [StringComparer]::Ordinal)
    $bytes = [Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
}

function Get-PreviewFeedFiles([string]$Feed) {
    return @(Get-ChildItem -LiteralPath $Feed -File | Sort-Object Name | ForEach-Object {
        if ($_.Name -notmatch '^[A-Za-z0-9_.-]+\.(nupkg|snupkg)$') { throw "Unexpected feed file: $($_.Name)" }
        @{file=$_.Name;bytes=$_.Length;sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}
    })
}

function Assert-SharedPreviewCandidate($Candidate, $Batch, [string]$Feed, [string]$Commit) {
    if ($Candidate.schemaVersion -ne 2 -or $Candidate.packageStructure -ne 'passed' -or
        $Candidate.sourceCommit -ne $Commit -or $Candidate.version -ne $Batch.packageVersion -or
        $Candidate.sdk -ne $Batch.dotnetSdk -or $Candidate.whitelistSha256 -ne $Batch.sha256) {
        throw 'Shared feed does not match the current frozen preview.'
    }
    Assert-FrozenPreviewGraph @($Candidate.projects) @($Batch.packages)
    $files = @(Get-PreviewFeedFiles $Feed)
    if ((Get-PreviewFeedHash $files) -ne $Candidate.feedSha256 -or
        (Get-PreviewFeedHash $Candidate.feedFiles) -ne $Candidate.feedSha256) {
        throw 'Candidate package or symbol bytes changed.'
    }
    $packages = @(Test-PreviewPackageSet $Feed $Candidate.version @($Batch.packages.id) -RequirePortableCompiler -RequireMappedPdb)
    if ($packages.Count -ne $Batch.packages.Count -or $Candidate.packages.Count -ne $packages.Count) {
        throw 'Shared package set differs from the frozen whitelist.'
    }
    foreach ($package in $packages) {
        $record = @($Candidate.packages | Where-Object id -EQ $package.id)
        if ($record.Count -ne 1 -or $record[0].sha256 -ne $package.sha256) {
            throw "Missing or mismatched shared package record: $($package.id)"
        }
    }
}

function Get-PreviewMatrixKey($Cell) {
    return "$(Get-PreviewCellKey $Cell)|$($Cell.architecture)|$($Cell.targetFramework)"
}

function Assert-PreviewReleaseMatrix($Runs, $Batch) {
    $expected = @(
        foreach ($cell in $Batch.matrix) {
            foreach ($framework in $Batch.consumerSdks.Keys) {
                "$(Get-PreviewCellKey $cell)|$($cell.architecture)|$framework"
            }
        }
    )
    $actual = @($Runs | Where-Object status -EQ 'passed' | ForEach-Object { Get-PreviewMatrixKey $_ })
    if ($actual.Count -ne $Runs.Count -or $actual.Count -ne $expected.Count -or
        (Compare-Object ($expected | Sort-Object) ($actual | Sort-Object))) {
        throw 'The current preview requires one passing isolated run for each platform/backend and each consumer SDK.'
    }
    foreach ($run in $Runs) {
        if (!(Test-PreviewSdk $run.sdk $Batch.consumerSdks[$run.targetFramework] $Batch.sdkRollForward)) {
            throw "Consumer SDK is outside the release policy: $(Get-PreviewMatrixKey $run) / $($run.sdk)"
        }
    }
}
