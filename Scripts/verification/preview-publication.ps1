# Shared read-only checks for promoting sealed preview bytes; never rebuilds or pushes.
. (Join-Path $PSScriptRoot 'preview-packages.ps1')
function Get-PreviewPublicationWhitelistPath([string]$ReleaseDir, $Evidence) {
    if ($Evidence.schemaVersion -ne 2) { return Join-Path $ReleaseDir 'first-preview-whitelist.json' }

    $candidates = @(Get-ChildItem -LiteralPath $ReleaseDir -Filter '*-current.json' -File | Where-Object {
        $manifest = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json -AsHashtable
        $manifest.schemaVersion -eq 2 -and $manifest.packageVersion -eq $Evidence.version
    })
    if ($candidates.Count -ne 1) { throw "Expected one release manifest for preview evidence version: $($Evidence.version)" }
    return $candidates[0].FullName
}

function Read-PreviewArchiveJson($Archive, [string]$Name) {
    $entry=$Archive.GetEntry($Name)
    if(!$entry){throw "Missing sealed material: $Name"}
    $reader=[IO.StreamReader]::new($entry.Open())
    try { return $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable } finally {$reader.Dispose()}
}
function Get-PreviewStreamHash([IO.Stream]$Stream) {
    $algorithm=[Security.Cryptography.SHA256]::Create()
    try { return [Convert]::ToHexString($algorithm.ComputeHash($Stream)).ToLowerInvariant() } finally {$algorithm.Dispose()}
}
function Read-VerifiedPreviewSeal([string]$ArchivePath, $Evidence, $Whitelist) {
    if((Get-FileHash -LiteralPath $ArchivePath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $Evidence.archiveSha256){throw 'Sealed archive SHA256 mismatch.'}
    $zip=[IO.Compression.ZipFile]::OpenRead($ArchivePath)
    try {
        $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach($entry in $zip.Entries){
            if(!$names.Add($entry.FullName)){throw 'Duplicate sealed archive entry.'}
            if($entry.FullName -match '(^|[/\\])\.\.([/\\]|$)|^[\\/]|^[A-Za-z]:'){throw 'Unsafe sealed archive path.'}
        }
        $manifest=Read-PreviewArchiveJson $zip 'materials/candidate.json'
        $summary=Read-PreviewArchiveJson $zip 'materials/summary.json'
        $dependency=Read-PreviewArchiveJson $zip 'materials/dependency-review.json'
        if($manifest.sourceCommit -ne $Evidence.sourceCommit -or $manifest.version -ne $Evidence.version -or $manifest.sdk -ne $Evidence.sdk -or $manifest.whitelistSha256 -ne $Evidence.whitelistSha256){throw 'Sealed candidate identity differs from reviewed evidence.'}
        if ($summary.status -ne 'passed' -or $summary.sourceCommit -ne $manifest.sourceCommit -or $summary.version -ne $manifest.version) {
            throw 'Sealed validation summary is not a matching passed batch.'
        }
        if($dependency.sourceCommit -ne $manifest.sourceCommit -or $dependency.version -ne $manifest.version -or $dependency.advisoryReview.status -ne 'no-known-vulnerabilities-reported'){throw 'Sealed dependency review is incomplete or mismatched.'}
        Assert-FrozenPreviewGraph @($summary.projects) @($Whitelist.packages)
        if ($manifest.schemaVersion -eq 2) {
            . (Join-Path $PSScriptRoot 'preview-batch.ps1')
            if ($Whitelist.schemaVersion -ne 2 -or $summary.schemaVersion -ne 2 -or
                $manifest.feedSha256 -ne $Evidence.feedSha256 -or $summary.feedSha256 -ne $manifest.feedSha256 -or
                $dependency.feedSha256 -ne $manifest.feedSha256 -or
                (Get-PreviewFeedHash $manifest.packages) -ne $manifest.feedSha256) {
                throw 'Shared feed identity is inconsistent.'
            }
            Assert-PreviewReleaseMatrix @($manifest.matrix) $Whitelist
        } else {
            if (!$summary.frozenBatch) { throw 'Historical validation must be a frozen batch.' }
            $expected=@($Whitelist.matrix | ForEach-Object {$_.profile+'|'+$_.mode+'|'+$_.architecture} | Sort-Object)
            $actual=@($manifest.matrix | Where-Object status -EQ 'passed' | ForEach-Object {$_.profile+'|'+$_.mode+'|'+$_.architecture} | Sort-Object)
            if(!$actual.Count -or (Compare-Object $expected $actual)){throw 'Sealed consumer matrix is incomplete.'}
        }
        $declared=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach($item in $manifest.packages){
            if($item.file -notmatch '^[A-Za-z0-9_.-]+\.(nupkg|snupkg)$' -or !$declared.Add('feed/'+$item.file)){throw 'Invalid or duplicate sealed package filename.'}
            $entry=$zip.GetEntry('feed/'+$item.file)
            if(!$entry -or $entry.Length -ne $item.bytes){throw "Missing/mismatched sealed package: $($item.file)"}
            $stream=$entry.Open();try{$hash=Get-PreviewStreamHash $stream}finally{$stream.Dispose()}
            if($hash -ne $item.sha256){throw "Sealed package hash mismatch: $($item.file)"}
        }
        foreach($entry in $zip.Entries | Where-Object FullName -Like 'feed/*') {if(!$declared.Contains($entry.FullName)){throw 'Undeclared sealed feed file.'}}
        $nupkgCount=@($manifest.packages | Where-Object file -Match '\.nupkg$').Count
        $symbolCount=@($manifest.packages | Where-Object file -Match '\.snupkg$').Count
        if($nupkgCount -ne $Evidence.packageCount -or $symbolCount -ne $Evidence.symbolCount){throw 'Sealed package/symbol count differs from reviewed evidence.'}
        foreach($item in $manifest.licenseEvidence){
            $entry=$zip.GetEntry('materials/'+$item.path)
            if(!$entry){throw 'Missing sealed license evidence.'}
            $stream=$entry.Open();try{$hash=Get-PreviewStreamHash $stream}finally{$stream.Dispose()}
            if($hash -ne $item.sha256){throw 'Sealed license evidence hash mismatch.'}
        }
        return $manifest
    }finally{$zip.Dispose()}
}
function Get-PreviewPublicationOrder([object[]]$Packages, [string]$Version) {
    $byId=@{};$visiting=@{};$visited=@{};$ordered=[Collections.Generic.List[object]]::new()
    foreach($package in $Packages){
        if($byId.ContainsKey($package.id)){throw 'Duplicate publication package ID.'}
        if($package.version -ne (Get-PreviewPackageVersion $package.id $Version)){throw 'Publication version mismatch.'}
        $byId[$package.id]=$package
    }
    function Visit-PublicationPackage([string]$Id) {
        if($visited[$Id]){return}
        if($visiting[$Id]){throw "Cyclic internal package dependency: $Id"}
        $visiting[$Id]=$true
        foreach($dependency in $byId[$Id].dependencies | Sort-Object id){
            if($dependency.id -notmatch '^(Mxui\.|MicroSugar\.Mxui\.)'){continue}
            if(!$byId.ContainsKey($dependency.id)){throw "Missing publication dependency: $Id -> $($dependency.id)"}
            if(!(Test-PreviewDependencyVersion $dependency $Version)){throw 'Publication dependency version mismatch.'}
            Visit-PublicationPackage $dependency.id
        }
        $visiting.Remove($Id);$visited[$Id]=$true;$ordered.Add($byId[$Id])
    }
    # SDK/template package references live in payload files rather than nuspec dependencies.
    # Publish these discovery entry points after the runtime set, while respecting real edges.
    $entryPoints=@('Mxui.Sdk','MicroSugar.Mxui.Templates')
    foreach($id in $byId.Keys | Where-Object {$_ -notin $entryPoints} | Sort-Object){Visit-PublicationPackage $id}
    foreach($id in $entryPoints){if($byId.ContainsKey($id)){Visit-PublicationPackage $id}}
    return $ordered.ToArray()
}

# Repository signing can change the outer ZIP. Compare all original members,
# including package metadata, allowing only the extra NuGet signature.
function Assert-PreviewRuntimeReuse([string]$Original, [string]$Published) {
    $digests = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($path in $Original,$Published) {
        $zip = [IO.Compression.ZipFile]::OpenRead($path)
        try {
            $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            foreach ($entry in $zip.Entries) {
                $name = $entry.FullName
                if (!$seen.Add($name)) { throw "Duplicate runtime member: $name" }
                if ($name -ceq '.signature.p7s') { continue }
                $stream = $entry.Open()
                try { $hash = Get-PreviewStreamHash $stream } finally { $stream.Dispose() }
                if ($path -eq $Original) { $digests.Add($name, $hash) }
                elseif (!$digests.ContainsKey($name) -or $digests[$name] -ne $hash -or !$digests.Remove($name)) {
                    throw "Published runtime differs: $name"
                }
            }
        } finally { $zip.Dispose() }
    }
    if ($digests.Count) { throw 'Published runtime is incomplete' }
}
