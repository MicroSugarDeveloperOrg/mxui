# Reviewed code and binaries inside the published packages. Build/Release/embedded-payloads.json lists every one of them.
# Third-party files must match a recorded digest: the file name alone does not show where the bytes came from.

# Text and metadata that cannot carry executable third-party code. Any other file type needs a review entry.
$script:PreviewInertExtensions = [Collections.Generic.HashSet[string]]::new([string[]]@(
    '.nuspec','.rels','.psmdcp','.xml','.pdb','.props','.targets','.json','.md','.txt','.tsv','.png','.pri','.html','.css',
    '.cs','.csproj','.config','.slnx','.xaml','.mxaml','.mxcss','.manifest','.plist','.h','.modulemap','._'), [StringComparer]::OrdinalIgnoreCase)

function Read-PreviewPayloadRules([string]$Repo) {
    $document = Get-Content -LiteralPath (Join-Path $Repo 'Build/Release/embedded-payloads.json') -Raw | ConvertFrom-Json -AsHashtable
    if ($document.schemaVersion -ne 1) { throw 'Unsupported embedded payload schema.' }
    $rules = @{}
    foreach ($component in $document.components) {
        $digests = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
        if ($component.lock) {
            $lock = Join-Path $Repo $component.lock
            if ($component.lock -like '*.tsv') { foreach ($row in Import-Csv -LiteralPath $lock -Delimiter "`t") { $digests.Add($row.path, $row.sha256) } }
            else { foreach ($asset in (Get-Content -LiteralPath $lock -Raw | ConvertFrom-Json).Assets) { $digests.Add($asset.Path, $asset.Sha256) } }
        }
        foreach ($id in $component.payloads.Keys) {
            if (!$rules.ContainsKey($id)) { $rules[$id] = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal) }
            $files = $component.payloads[$id]
            foreach ($path in @(if ($files -is [Collections.IDictionary]) { $files.Keys } else { $files })) {
                # Files built from this repository change with every commit, and so do those that its build compiles from
                # packages, such as a WebAssembly runtime (built: true). Only files made elsewhere have a fixed digest.
                $digest = if ($files -isnot [Collections.IDictionary]) { $null }
                    elseif (!$component.lock) { $files[$path] }
                    elseif ($digests.ContainsKey($files[$path])) { $digests[$files[$path]] }
                    else { throw "No digest for $($files[$path]) in $($component.lock)" }
                if (($null -eq $digest) -ne ($component.name -ceq 'Mxui' -or $component.built) -or ($digest -and $digest -notmatch '^[0-9a-fA-F]{64}$')) {
                    throw "Third-party payloads need a SHA-256 digest: $id / $path"
                }
                $rules[$id].Add($path, @{ component="$($component.name) / $($component.license)"; sha256=$digest; notices=@($component.notices) })
            }
        }
    }
    return $rules
}

function Test-PreviewInertEntry([string]$Path) {
    $name = $Path.Substring($Path.LastIndexOf('/') + 1)
    # Assemblies and platform archives that this repository compiles.
    if ($Path -match '^(lib|ref)/' -and $name -match '^(Mxui|MicroSugar\.Mxui)\..*\.(dll|aar)$') { return $true }
    if ($name -in 'LICENSE','') { return $true }
    # nuget.org signs every package that it serves. A retained runtime package comes from there.
    if ($Path -ceq '.signature.p7s') { return $true }
    # Vendored notices such as RaTeX.LICENSE have no extension of their own.
    if ($Path -like 'licenses/*' -and $name -like '*LICENSE') { return $true }
    return $script:PreviewInertExtensions.Contains([IO.Path]::GetExtension($name)) -or $name -ceq '_._'
}

# The SDK puts a fingerprint of the content into the names of WebAssembly files. The list has * in its place.
function Get-PreviewPayloadName([string]$Path) { $Path -creplace '(?<=^staticwebassets/_framework/.+\.)[a-z0-9]{10}(?=\.(wasm|js)$)', '*' }

# Entries: objects with the path and SHA-256 of every file in one package.
function Get-PreviewEmbeddedPayloads([string]$Id, [object[]]$Entries, [hashtable]$Rules) {
    $expected = $Rules[$Id]
    $paths = [Collections.Generic.HashSet[string]]::new([string[]]@($Entries | ForEach-Object path), [StringComparer]::Ordinal)
    $found = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($entry in $Entries) {
        $rule = $null; $name = Get-PreviewPayloadName $entry.path
        if (!$expected -or !$expected.TryGetValue($name, [ref]$rule)) {
            if (Test-PreviewInertEntry $entry.path) { continue }
            throw "Unreviewed embedded payload: $Id / $($entry.path). Record its source, license and digest in Build/Release/embedded-payloads.json."
        }
        if (!$found.Add($name)) { throw "Two files of one embedded payload: $Id / $name" }
        if ($rule.sha256 -and $rule.sha256 -ne $entry.sha256) { throw "Embedded payload differs from its reviewed source: $Id / $($entry.path)" }
        foreach ($notice in $rule.notices) { if (!$paths.Contains($notice)) { throw "Missing notice $notice for $Id / $($entry.path)" } }
        @{ path=$entry.path; component=$rule.component; sha256=$entry.sha256; digestReviewed=[bool]$rule.sha256 }
    }
    foreach ($path in @(if ($expected) { $expected.Keys })) {
        if (!$found.Contains($path)) { throw "Reviewed embedded payload is missing: $Id / $path" }
    }
}

function Get-PreviewArchiveEntries([IO.Compression.ZipArchive]$Archive) {
    foreach ($entry in $Archive.Entries) {
        $stream = $entry.Open()
        try { $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant() } finally { $stream.Dispose() }
        [pscustomobject]@{ path=$entry.FullName; sha256=$digest }
    }
}
