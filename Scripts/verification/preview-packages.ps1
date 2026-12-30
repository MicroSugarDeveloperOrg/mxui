#requires -Version 7.2
. "$PSScriptRoot/package-paths.ps1"
function Get-PreviewExtensionsVersion($Release) {
    return $Release.extensionsVersion ?? $Release.packageVersion
}
function Write-PreviewPublishedPackages([string]$ReleaseDirectory, [string]$Path, [string]$RequiredVersion) {
    $releases = [Collections.Generic.SortedDictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($file in Get-ChildItem -LiteralPath $ReleaseDirectory -Filter '*-current.json' -File) {
        $release = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        $ids = [string[]]@($release.packages | Where-Object { !$_.versionProperty } | ForEach-Object id)
        if (!$release.packageVersion -or !$ids.Count) { throw "Invalid release package list: $($file.FullName)" }
        $ids += [string[]]@($release.extensionPackages | Where-Object { $_ })
        [Array]::Sort($ids, [StringComparer]::Ordinal)
        $versions = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
        foreach ($package in $release.packages) {
            # Independently pinned runtime packs are handled by their platform targets.
            if (!$package.versionProperty) { $versions.Add($package.id, ($package.version ?? $release.packageVersion)) }
        }
        $releases.Add($release.packageVersion, @{
            names = ';' + ($ids -join ';') + ';'
            extensions = Get-PreviewExtensionsVersion $release
            harmonyVulkan = $release.extensionVersions.'Mxui.HarmonyOS.Render3D.Vulkan'
            versions = $versions
        })
    }
    if (!$releases.ContainsKey($RequiredVersion)) { throw "No published package list for $RequiredVersion" }

    $settings = [Xml.XmlWriterSettings]::new()
    $settings.Indent = $true
    $settings.NewLineChars = "`n"
    $writer = [Xml.XmlWriter]::Create($Path, $settings)
    try {
        $writer.WriteStartElement('Project')
        foreach ($release in $releases.GetEnumerator()) {
            $writer.WriteStartElement('PropertyGroup')
            $condition = "'`$(MxuiVersion)' == '$($release.Key)'"
            $writer.WriteAttributeString('Condition', $condition)
            $writer.WriteElementString('_MxuiHasPublishedPackageList', 'true')
            $writer.WriteElementString('_MxuiPublishedPackages', $release.Value.names)
            $writer.WriteElementString('_MxuiDefaultExtensionsVersion', $release.Value.extensions)
            if ($release.Value.harmonyVulkan) {
                $writer.WriteElementString('_MxuiHarmonyVersion', $release.Value.harmonyVulkan)
            }
            $writer.WriteEndElement()
            $writer.WriteStartElement('ItemGroup')
            $writer.WriteAttributeString('Condition', $condition)
            foreach ($pair in $release.Value.versions.GetEnumerator()) {
                $writer.WriteStartElement('_MxuiFoundation')
                $writer.WriteAttributeString('Update', $pair.Key)
                $writer.WriteAttributeString('ResolvedVersion', $pair.Value)
                $writer.WriteEndElement()
            }
            $writer.WriteEndElement()
        }
        $writer.WriteEndElement()
    } finally { $writer.Dispose() }
    # Ship only the selected batch in Mxui.Core. Extension and independently
    # pinned runtime packages are deliberately absent from this check.
    $batch = $releases[$RequiredVersion].versions
    $values = foreach ($id in $batch.Keys) { "$id/$($batch[$id])" }
    $writer = [Xml.XmlWriter]::Create("$Path.core.props", $settings)
    try {
        $writer.WriteStartElement('Project')
        $writer.WriteStartElement('PropertyGroup')
        $writer.WriteElementString('_MxuiCoreRelease', $RequiredVersion)
        $writer.WriteElementString('_MxuiFoundationNames', ';' + ($batch.Keys -join ';') + ';')
        $writer.WriteElementString('_MxuiFoundationVersions', ';' + ($values -join ';') + ';')
        $writer.WriteEndElement()
        $writer.WriteEndElement()
    } finally { $writer.Dispose() }
}

function Read-PreviewPackage([string]$Path) {
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $files = @($archive.Entries.FullName)
        if (@($files | Where-Object { $_ -match '(^|[/\\])\.\.([/\\]|$)|^[\\/]|^[A-Za-z]:' }).Count) { throw "Unsafe package entry: $Path" }
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $archive.Entries) {
            if (!$names.Add($entry.FullName.Replace('\', '/'))) {
                throw "Duplicate package entry '$($entry.FullName)' in '$Path'"
            }
            if ($entry.Name -notlike '*.xml') { continue }
            $stream = $entry.Open()
            try {
                $settings = [System.Xml.XmlReaderSettings]::new()
                $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
                $reader = [System.Xml.XmlReader]::Create($stream, $settings)
                try { $null = [System.Xml.Linq.XDocument]::Load($reader) }
                finally { $reader.Dispose() }
            } catch {
                throw "Invalid package XML in '$Path' entry '$($entry.FullName)': $($_.Exception.Message)"
            } finally { $stream.Dispose() }
        }
        $nuspecs = @($archive.Entries | Where-Object FullName -Match '^[^/]+\.nuspec$')
        if ($nuspecs.Count -ne 1) { throw "Expected one nuspec: $Path" }
        $reader = [IO.StreamReader]::new($nuspecs[0].Open())
        try { $xml = [xml]::new(); $xml.XmlResolver = $null; $xml.LoadXml($reader.ReadToEnd()) } finally { $reader.Dispose() }
        $meta = $xml.SelectSingleNode('/*[local-name()="package"]/*[local-name()="metadata"]')
        function Value([string]$Name) { $node = $meta.SelectSingleNode('*[local-name()="' + $Name + '"]'); if ($node) { $node.InnerText } else { '' } }
        $readme = Value 'readme'
        if ($readme) {
            $entry = $archive.GetEntry($readme)
            if (!$entry) { throw "Missing packaged README: $Path" }
            # Disable BOM-based encoding detection so UTF-16 cannot bypass strict UTF-8 decoding.
            $reader = [IO.StreamReader]::new($entry.Open(), [Text.UTF8Encoding]::new($false, $true), $false)
            try { $text = $reader.ReadToEnd() }
            catch [Text.DecoderFallbackException] { throw "Invalid UTF-8 in '$readme' in '$Path'" }
            finally { $reader.Dispose() }
            if ($text -match '[\p{Cc}-[\t\r\n]]') { throw "Control character in '$readme' in '$Path'" }
        }
        $dependencies = @($meta.SelectNodes('*[local-name()="dependencies"]//*[local-name()="dependency"]') | ForEach-Object { @{ id=$_.GetAttribute('id'); version=$_.GetAttribute('version') } })
        function Attribute([string]$Element, [string]$Name) {
            $node = $meta.SelectSingleNode('*[local-name()="' + $Element + '"]')
            if ($node) { $node.GetAttribute($Name) } else { '' }
        }
        return [pscustomobject]@{
            id=(Value 'id'); version=(Value 'version'); authors=(Value 'authors'); description=(Value 'description')
            projectUrl=(Value 'projectUrl'); tags=(Value 'tags'); releaseNotes=(Value 'releaseNotes')
            repository=(Attribute 'repository' 'url'); repositoryType=(Attribute 'repository' 'type')
            repositoryBranch=(Attribute 'repository' 'branch'); repositoryCommit=(Attribute 'repository' 'commit')
            license=(Value 'license'); licenseType=(Attribute 'license' 'type'); readme=$readme
            dependencies=$dependencies; files=$files; path=$Path
            sha256=(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    } finally { $archive.Dispose() }
}
function Assert-PreviewPortableCompiler([string]$Path) {
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
            $entry = $archive.GetEntry("tools/net10.0/any/$assembly")
            $payload = $entry.Open()
            $memory = [IO.MemoryStream]::new()
            try {
                $payload.CopyTo($memory)
                $memory.Position = 0
                $reader = [Reflection.PortableExecutable.PEReader]::new($memory)
                try {
                    $headers = $reader.PEHeaders
                    $cor = $headers.CorHeader
                    if (!$cor -or $headers.CoffHeader.Machine -ne 'I386' -or $cor.ManagedNativeHeaderDirectory.Size -ne 0 -or ($cor.Flags -band 3) -ne 1) {
                        throw "The packaged Roslyn assembly must be portable IL: $assembly"
                    }
                } finally { $reader.Dispose() }
            } finally { $memory.Dispose(); $payload.Dispose() }
        }
    } finally { $archive.Dispose() }
}

function Test-Preview3DId([string]$Id) {
    return $Id -match '^Mxui\.((?:(?:Android|GTK4?|WinForms|WinUI|Wasm|macOS|iOS)\.)?Render3D(?:\..+)?|DrawControls\.3D|Render\.(Shaders|OpenGL)|(?:iOS|macOS)\.Render\.Metal)$'
}

function Assert-PreviewShaderResources([string]$Path) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $assemblies = @($zip.Entries | Where-Object FullName -Match '^lib/[^/]+/Mxui\.Render\.Shaders\.dll$')
        if (!$assemblies.Count) { throw 'Missing shader assembly' }
        foreach ($entry in $assemblies) {
            $bytes = [IO.MemoryStream]::new()
            $stream = $entry.Open()
            try { $stream.CopyTo($bytes) } finally { $stream.Dispose() }
            $bytes.Position = 0
            $pe = [System.Reflection.PortableExecutable.PEReader]::new($bytes)
            try {
                $reader = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
                $names = foreach ($handle in $reader.ManifestResources) {
                    $item = $reader.GetManifestResource($handle)
                    if ($item.Implementation.IsNil) { $reader.GetString($item.Name) }
                }
                foreach ($key in 'Mxui.BasicMesh.Vertex','Mxui.BasicMesh.Fragment','Mxui.BasicMesh.Metal',
                    'Mxui.VertexColor.D3D11.Vertex','Mxui.VertexColor.D3D11.Fragment',
                    'Mxui.Scene3D.D3D11.MeshVS','Mxui.Scene3D.D3D11.MeshPS',
                    'Mxui.Scene3D.Vulkan.MeshVert','Mxui.Scene3D.Vulkan.MeshFrag',
                    'Mxui.Scene3D.Vulkan.LinePointVert','Mxui.Scene3D.Vulkan.LinePointFrag') {
                    if ($key -cnotin $names) { throw "Missing embedded shader: $key" }
                }
            } finally { $pe.Dispose(); $bytes.Dispose() }
        }
    } finally { $zip.Dispose() }
}

# A third-party runtime keeps its own version and is published once; later releases reuse the same package.
$PreviewRuntimeId = 'Mxui.Runtime.OpenSSL.HarmonyOS'
$PreviewRuntimeVersionProperty = 'MxuiHarmonyOSOpenSslVersion'

# The version of each listed package that differs from its release, by release version.
$PreviewReleaseVersions = @{}
function Get-PreviewReleaseVersions([string]$Version) {
    if ($PreviewReleaseVersions.ContainsKey($Version)) { return $PreviewReleaseVersions[$Version] }
    $versions = @{}
    $found = 0
    foreach ($file in Get-ChildItem -LiteralPath "$PSScriptRoot/../../Build/Release" -Filter '*-current.json' -File) {
        $release = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        if ($release.packageVersion -cne $Version) { continue }
        if (++$found -gt 1) { throw "More than one release list for $Version" }
        foreach ($package in $release.packages) { if ($package.version) { $versions[$package.id] = $package.version } }
        foreach ($id in $release.extensionPackages) { $versions[$id] = $release.extensionVersions.$id ?? (Get-PreviewExtensionsVersion $release) }
    }
    return $PreviewReleaseVersions[$Version] = $versions
}

function Get-PreviewRuntimePolicy {
    $props = [xml](Get-Content -LiteralPath "$PSScriptRoot/../../Build/HarmonyOS/openssl/Version.props" -Raw)
    return $props.Project.PropertyGroup
}

function Get-PreviewPackageVersion([string]$Id, [string]$Version) {
    if ($Id -cne $PreviewRuntimeId) { return (Get-PreviewReleaseVersions $Version)[$Id] ?? $Version }
    $pin = (Get-PreviewRuntimePolicy).$PreviewRuntimeVersionProperty
    if ($pin -notmatch '^\d+\.\d+\.\d+(\.[1-9]\d*)?$') { throw "Invalid runtime version: $Id" }
    return $pin
}

function Test-PreviewDependencyVersion($Dependency, [string]$Version) {
    $pin = Get-PreviewPackageVersion $Dependency.id $Version
    if ($Dependency.id -ceq $PreviewRuntimeId) { return $Dependency.version -eq "[$pin]" }
    return $Dependency.version -in @($pin,"[$pin]","[$pin, )","[$pin,)")
}

# Each project gets the version of its own package. A global Version would also reach the projects it references, and
# their packages would be named with the wrong version in the dependencies.
function Write-PreviewProjectVersions($Batch, [string]$Path) {
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('<Project>')
    $lines.Add('  <PropertyGroup>')
    $lines.Add("    <Version>$($Batch.packageVersion)</Version>")
    foreach ($package in $Batch.packages) {
        if (!$package.version) { continue }
        $name = [IO.Path]::GetFileNameWithoutExtension($package.project)
        $lines.Add("    <Version Condition=`"'`$(MSBuildProjectName)' == '$name'`">$($package.version)</Version>")
    }
    $lines.Add('  </PropertyGroup>')
    $lines.Add('</Project>')
    [IO.File]::WriteAllLines($Path, $lines)
}

function Test-PreviewReleaseVersion([string]$Version) {
    return $Version -cmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-(preview|rc)\.[1-9]\d*)?$'
}

# A package of the foundation is stable, or a candidate for that: only packages of its own release may be prereleases.
function Assert-PreviewStableDependencies($Package, [string]$Version) {
    if ($Package.version -like '0.*') { return }
    foreach ($dependency in $Package.dependencies) {
        if ($dependency.version -notmatch '-') { continue }
        $own = $dependency.id -match '^(Mxui\.|MicroSugar\.Mxui\.)' -and (Get-PreviewPackageVersion $dependency.id $Version) -ceq $Version
        if (!$own) { throw "Prerelease dependency: $($Package.id) -> $($dependency.id) $($dependency.version)" }
    }
}

function Assert-PreviewRuntimeMetadata($Package, $Reference, [switch]$RequirePublished) {
    # A feed supplied by the caller must match the registered artifact. At later
    # checks identify the same bytes without relying on the producer environment.
    $policy = Get-PreviewRuntimePolicy
    $version = $policy.$PreviewRuntimeVersionProperty
    if ($Package.id -cne $PreviewRuntimeId -or $Package.version -cne $version) {
        throw "Wrong runtime identity: $($Package.id) $($Package.version)"
    }
    $published = $version -ceq $policy._MxuiPublishedOpenSslVersion -and
        $Package.sha256 -cmatch '^[a-f0-9]{64}$' -and
        $Package.sha256 -cin @($policy._MxuiOpenSslOriginalSha256, $policy._MxuiOpenSslPublicSha256)
    if ($RequirePublished -and !$published) { throw "Unrecognized published runtime SHA-256: $($Package.id)" }

    # Rebuilt packages must still match the producer and a local commit.
    $identity = 'authors','projectUrl','tags','repositoryType','repository'
    foreach ($field in $identity + 'releaseNotes','repositoryBranch') {
        if ([string]::IsNullOrWhiteSpace($Package.$field) -or
            (!$published -and $Reference -and $field -in $identity -and $Package.$field -cne $Reference.$field)) {
            throw "Invalid runtime release field $field for $($Package.id)"
        }
    }
    $commit = $Package.repositoryCommit
    if ($commit -cnotmatch '^[0-9a-f]{40}$' -or
        (!$published -and (& git -C "$PSScriptRoot/../.." cat-file -t $commit 2>$null) -cne 'commit')) {
        throw "Invalid runtime repository commit for $($Package.id)"
    }
}

function Assert-Preview3DPackage($Package, [string[]]$ManifestIds) {
    if ([string]::IsNullOrWhiteSpace($Package.description) -or
        $Package.repository -notmatch '^https://github\.com/MicroSugarDeveloperOrg/mxui(?:\.git)?/?$') {
        throw "Missing 3D release metadata: $($Package.id)"
    }
    if ($Package.files -match '(^|[/\\.])(Tests?|Samples?|Examples?|Shader\.Compiler|(?:lib)?MoltenVK)([/\\.]|$)') {
        throw "Forbidden 3D payload: $($Package.id)"
    }
    $libraries = @($Package.files -like "lib/*/$($Package.id).dll")
    if (!$libraries.Count) { throw "Missing 3D library: $($Package.id)" }
    foreach ($library in $libraries) {
        if ([IO.Path]::ChangeExtension($library, 'xml') -cnotin $Package.files) {
            throw "Missing 3D XML documentation: $library"
        }
    }
    foreach ($dependency in $Package.dependencies) {
        if ($dependency.id -notin $ManifestIds -and $dependency.id -notin @(
            'NETStandard.Library','System.Text.Json','Microsoft.Graphics.Win2D',
            'Microsoft.WindowsAppSDK','Microsoft.Windows.SDK.BuildTools')) {
            throw "Unexpected 3D dependency: $($Package.id) -> $($dependency.id)"
        }
    }
    if ($Package.id -eq 'Mxui.Render.Shaders') { Assert-PreviewShaderResources $Package.path }
}

# Release PDBs must not reveal the build host. DeterministicSourcePaths maps every source root to /_/
# (/_1/ and so on for additional roots), and SourceLink keys must use the same mapped roots.
function Assert-PreviewPdbPaths([string]$Path) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        foreach ($entry in @($zip.Entries | Where-Object FullName -Match '\.pdb$')) {
            $bytes = [IO.MemoryStream]::new()
            $stream = $entry.Open()
            try { $stream.CopyTo($bytes) } finally { $stream.Dispose() }
            $data = $bytes.ToArray()
            # Only portable PDBs carry document paths in metadata; native Windows PDBs are not produced here.
            if ($data.Length -lt 4 -or [Text.Encoding]::ASCII.GetString($data, 0, 4) -ne 'BSJB') { throw "Non-portable PDB: $([IO.Path]::GetFileName($Path)) $($entry.FullName)" }
            $provider = [System.Reflection.Metadata.MetadataReaderProvider]::FromPortablePdbImage([System.Collections.Immutable.ImmutableArray]::Create([byte[]]$data))
            try {
                $reader = $provider.GetMetadataReader()
                foreach ($handle in $reader.Documents) {
                    $name = $reader.GetString($reader.GetDocument($handle).Name)
                    if ($name -notmatch '^/_\d*/') { throw "Unmapped PDB document: $([IO.Path]::GetFileName($Path)) $($entry.FullName) $name" }
                }
                $sourceLink = [guid]'CC110556-A091-4D38-9FEC-25AB9A351A6A'
                foreach ($handle in $reader.CustomDebugInformation) {
                    $info = $reader.GetCustomDebugInformation($handle)
                    if ($reader.GetGuid($info.Kind) -ne $sourceLink) { continue }
                    $json = [Text.Encoding]::UTF8.GetString($reader.GetBlobBytes($info.Value)) | ConvertFrom-Json -AsHashtable
                    foreach ($key in $json.documents.Keys) {
                        if ($key -notmatch '^/_\d*/\*$') { throw "Unmapped SourceLink root: $([IO.Path]::GetFileName($Path)) $($entry.FullName) $key" }
                    }
                }
            } finally { $provider.Dispose() }
        }
    } finally { $zip.Dispose() }
}

function Test-PreviewPackageSet([string]$Feed, [string]$Version, [string[]]$ExpectedIds, [switch]$RequirePortableCompiler, [switch]$RequireMappedPdb,
    $Batch, [string]$ProducerCell) {
    # Only an individual producer can defer dependencies to another release cell.
    $externalIds = @{}
    if ($ProducerCell) {
        $cells = @($Batch.matrix | ForEach-Object { Get-PreviewCellKey $_ })
        if ($ProducerCell -notin $cells -or $Batch.packageVersion -ne $Version) { throw "Invalid preview producer context: $ProducerCell" }
        foreach ($entry in $Batch.packages) {
            if ($entry.producer -in $cells -and $entry.producer -ne $ProducerCell) { $externalIds[$entry.id] = $true }
        }
    }
    foreach ($archive in Get-ChildItem -LiteralPath $Feed -File | Where-Object Extension -In '.nupkg','.snupkg') {
        Assert-PackagePaths $archive.FullName
    }
    $packages = @(Get-ChildItem -LiteralPath $Feed -Filter '*.nupkg' | ForEach-Object { Read-PreviewPackage $_.FullName })
    $ids = @{}
    foreach ($package in $packages) {
        if ($ids.ContainsKey($package.id)) { throw "Duplicate package ID: $($package.id)" }
        $ids[$package.id] = $package
        if ($package.version -ne (Get-PreviewPackageVersion $package.id $Version)) { throw "Wrong version: $($package.id) $($package.version)" }
        if ($package.id -ceq $PreviewRuntimeId) {
            if ($package.id -notin $ExpectedIds) { throw "Unlisted runtime package: $($package.id)" }
            $reference = $packages | Where-Object id -CEQ 'Mxui.Core' | Select-Object -First 1
            if (!$reference) { throw 'Cannot check runtime release metadata without Mxui.Core' }
            Assert-PreviewRuntimeMetadata $package $reference
        }
        if (Test-Preview3DId $package.id) {
            $manifestIds = if ($Batch) { $Batch.packages.id } else { $ExpectedIds }
            if ($package.id -notin $manifestIds) { throw "Unlisted 3D package: $($package.id)" }
            Assert-Preview3DPackage $package $manifestIds
        }
        if (!$package.license -or !$package.authors) { throw "Missing release metadata: $($package.id)" }
        if ('LICENSE' -notin $package.files) { throw "Missing packaged LICENSE: $($package.id)" }
        if (!$package.readme -or $package.readme -notin $package.files) { throw "Missing packaged README: $($package.id)" }
        if ($package.files | Where-Object { $_ -match '(^|/)(\.vs|TestResults|node_modules)/|(^|/)(Samples|Tests)/' }) { throw "Development-only payload: $($package.id)" }
        if ($package.files | Where-Object { $_ -match '^(lib|ref)/.+/Microsoft\.CodeAnalysis.*\.dll$' }) { throw "Roslyn leaked into runtime: $($package.id)" }
    }
    foreach ($id in $ExpectedIds) { if (!$ids.ContainsKey($id)) { throw "Missing candidate package: $id" } }
    foreach ($package in $packages) {
        Assert-PreviewStableDependencies $package $Version
        foreach ($dependency in $package.dependencies) {
            if ($dependency.id -notmatch '^(Mxui\.|MicroSugar\.Mxui\.)') { continue }
            if (!$ids.ContainsKey($dependency.id) -and !$externalIds.ContainsKey($dependency.id)) { throw "Missing internal dependency: $($package.id) -> $($dependency.id)" }
            if (!(Test-PreviewDependencyVersion $dependency $Version)) { throw "Mismatched internal version: $($package.id) -> $($dependency.id) $($dependency.version)" }
        }
    }
    foreach ($tool in @{
        'Mxui.Sdk'=@('Sdk/Sdk.props','Sdk/Sdk.targets','tools/net10.0/Mxui.Wasm.Launcher.dll','tools/net10.0/Mxui.Wasm.Launcher.deps.json','tools/net10.0/Mxui.Wasm.Launcher.runtimeconfig.json');
        'MicroSugar.Mxui.Templates'=@('content/singleproject/MxuiSingleProject.csproj','content/app/Directory.Build.props','content/app/MxuiProject.HarmonyOS/MxuiProject.HarmonyOS.csproj');
        'MicroSugar.Mxui.Drawing.Style.Compiler'=@('buildTransitive/MicroSugar.Mxui.Drawing.Style.Compiler.targets','buildTransitive/MicroSugar.Mxui.Drawing.Style.Compiler.props','buildTransitive/Mxui.Drawing.Style.targets','buildTransitive/Mxui.Drawing.Style.props','buildTransitive/Mxui.Drawing.Style.DefaultItems.targets','buildTransitive/Tasks/MxuiReadMarkupClasses.cs','buildTransitive/ShaderEffects.targets','buildTransitive/Tasks/MxuiCompileShader.cs','tools/net10.0/any/Microsoft.CodeAnalysis.dll','tools/net10.0/any/Microsoft.CodeAnalysis.CSharp.dll','tools/net10.0/any/Mxui.Drawing.Css.Compiler.dll','tools/net10.0/any/Mxui.Drawing.Css.Compiler.deps.json','tools/net10.0/any/Mxui.Drawing.Css.Compiler.runtimeconfig.json','licenses/Roslyn/Roslyn-LICENSE.txt')
    }.GetEnumerator()) {
        if (!$ids.ContainsKey($tool.Key)) { continue }
        foreach ($file in $tool.Value) { if ($file -notin $ids[$tool.Key].files) { throw "Missing tool payload: $($tool.Key) $file" } }
        if ($ids[$tool.Key].files | Where-Object { $_ -match '^(lib|ref)/' }) { throw "Tool has runtime assemblies: $($tool.Key)" }
    }
    if ($RequirePortableCompiler -and $ids.ContainsKey('MicroSugar.Mxui.Drawing.Style.Compiler')) {
        Assert-PreviewPortableCompiler $ids['MicroSugar.Mxui.Drawing.Style.Compiler'].path
    }
    if ($ids.ContainsKey('Mxui.Render')) {
        foreach($notice in @('APACHE-2.0.txt','LICENSE.txt','NOTICE.md','UNICODE-LICENSE.txt')) {
            if("licenses/Render/Bidi/$notice" -notin $ids['Mxui.Render'].files){throw "Missing embedded Bidi notice: $notice"}
        }
    }
    if ($ids.ContainsKey('Mxui.Wasm.Render.Skia') -and 'staticwebassets/canvaskit/LICENSE' -notin $ids['Mxui.Wasm.Render.Skia'].files) { throw 'Missing CanvasKit license.' }
    if ($ids.ContainsKey('Mxui.CSharpMarkup') -and 'analyzers/dotnet/cs/Mxui.CSharpMarkup.Generator.dll' -notin $ids['Mxui.CSharpMarkup'].files) { throw 'Missing C# Markup generator.' }
    if ($ids.ContainsKey('Mxui.WinUI') -and 'buildTransitive/Mxui.WinUI.targets' -notin $ids['Mxui.WinUI'].files) { throw 'Missing WinUI publish targets.' }
    if ($RequireMappedPdb) { foreach ($file in @(Get-ChildItem -LiteralPath $Feed -File | Where-Object Extension -In '.nupkg','.snupkg')) { Assert-PreviewPdbPaths $file.FullName } }
    # Frozen 0.x releases predate the rc.1 API decisions and are intentionally incompatible. The tool skips single 0.x packages.
    if ($Version -notlike '0.*') {
        & (Join-Path $PSScriptRoot '../check-public-api.ps1') -Packages $Feed -Mode ($ProducerCell ? 'registered' : 'check')
    }
    return $packages
}
function Get-PreviewRelativePath([string]$Root, [string]$Path) {
    $absolute = [IO.Path]::GetFullPath($Path)
    $relative = [IO.Path]::GetRelativePath([IO.Path]::GetFullPath($Root), $absolute).Replace('\','/')
    if ($relative -eq '..' -or $relative.StartsWith('../') -or [IO.Path]::IsPathRooted($relative)) { throw "Project escaped source snapshot: $Path" }
    return $relative
}

function Set-PreviewMultiProjectDefaults($Path, $Release) {
    Set-PreviewPropertyDefault $Path 'MxuiCompilerVersion' $Release.packageVersion
    Set-PreviewPropertyDefault $Path 'MxuiExtensionsVersion' (Get-PreviewExtensionsVersion $Release)
}
function Set-PreviewPropertyDefault([string]$Path, [string]$Name, [string]$Value) {
    if ($Name -notmatch '^[A-Za-z_][A-Za-z0-9_]*$') { throw 'Invalid property name.' }
    [xml]$xml = Get-Content -LiteralPath $Path -Raw
    $nodes = @($xml.SelectNodes('//PropertyGroup/' + $Name))
    if ($nodes.Count -ne 1) { throw "Ambiguous property default: $Name" }
    $nodes[0].InnerText = $Value
    $xml.Save($Path)
}
function Assert-FrozenPreviewGraph([object[]]$Actual, [object[]]$Expected) {
    foreach($set in @(@{name='actual';items=$Actual},@{name='expected';items=$Expected})) {
        $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach($entry in $set.items){if(!$seen.Add($entry.id)){throw "Duplicate frozen package ID in $($set.name): $($entry.id)"}}
    }
    $left=@($Actual | ForEach-Object { $_.id+'|'+$_.project } | Sort-Object)
    $right=@($Expected | ForEach-Object { $_.id+'|'+$_.project } | Sort-Object)
    if(!$left.Count -or !$right.Count -or (Compare-Object $left $right)){throw 'Evaluated dependency graph differs from frozen whitelist.'}
}
