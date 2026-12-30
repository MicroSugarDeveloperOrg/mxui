#requires -Version 7.2
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'verification/preview-packages.ps1')
$root = Join-Path ([IO.Path]::GetTempPath()) ('mxui-preview-tests-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Join-Path $PSScriptRoot 'verification/preview-batch.ps1')
$batch = Read-CurrentPreviewBatch $repo
$version = $batch.packageVersion
$passed = 0
function Package([string]$Feed, [string]$Id, [string]$Dependency='', [string]$DependencyVersion=$version, [string]$PackageVersion=$version, [string[]]$Extra=@(), [switch]$NoReadme) {
    New-Item -ItemType Directory -Path $Feed -Force | Out-Null
    $archive = [IO.Compression.ZipFile]::Open((Join-Path $Feed "$Id.$PackageVersion.nupkg"), [IO.Compression.ZipArchiveMode]::Create)
    try {
        $dependencies = if ($Dependency) { "<dependencies><group targetFramework='net10.0'><dependency id='$Dependency' version='$DependencyVersion'/></group></dependencies>" } else { '' }
        $entry = $archive.CreateEntry("$Id.nuspec"); $writer = [IO.StreamWriter]::new($entry.Open())
        try { $writer.Write("<package xmlns='http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd'><metadata><id>$Id</id><version>$PackageVersion</version><authors>Test</authors><license type='expression'>MIT</license><readme>README.md</readme>$dependencies</metadata></package>") } finally { $writer.Dispose() }
        $files = @($Extra) + 'LICENSE'; if (!$NoReadme) { $files += 'README.md' }
        foreach ($file in $files) { $entry = $archive.CreateEntry($file); $writer = [IO.StreamWriter]::new($entry.Open()); try { $writer.Write('fixture') } finally { $writer.Dispose() } }
    } finally { $archive.Dispose() }
}
function Rejects([string]$Name, [scriptblock]$Action, [string]$Expected) {
    $caught = $null; try { & $Action | Out-Null } catch { $caught = $_.Exception.Message }
    if (!$caught -or $caught -notlike "*$Expected*") { throw "$Name did not reject as expected: $caught" }
    $script:passed++; Write-Host "PASS $Name"
}
# Public exports omit the internal plan. Omitting the switch must be explicit
# and must still reach the normal candidate checks.
$sealScript = Join-Path $PSScriptRoot 'seal-shared-preview-candidate.ps1'
$sealWarnings = [Collections.Generic.List[string]]::new()
$sealError = $null
try {
    & $sealScript -CandidateDirectory $root -ValidationDirectories @($root) -OutputDirectory (Join-Path $root 'sealed') 3>&1 |
        ForEach-Object { if ($_ -is [System.Management.Automation.WarningRecord]) { $sealWarnings.Add($_.Message) } }
} catch { $sealError = $_ }
if ($sealWarnings -notcontains '没有检查发布计划' -or $sealError.TargetObject -notlike '*summary.json') {
    throw "Expected an explicit plan warning and a missing candidate summary. Warnings: $sealWarnings. Error: $sealError"
}
$passed++; Write-Host 'PASS public sealing reports the omitted release plan and checks the candidate'

# SDK minimums select the newest installed stable SDK of the same release line.
foreach ($case in @(
    @('11.0.100','latestFeature',$true), @('11.0.101','latestFeature',$true), @('11.0.200','latestFeature',$true),
    @('11.0.99','latestFeature',$false), @('11.1.100','latestFeature',$false), @('12.0.100','latestFeature',$false),
    @('11.0.101-preview.1','latestFeature',$false), @('11.0.100','disable',$true), @('11.0.101','disable',$false), @('11.0.101','',$false))) {
    if ((Test-PreviewSdk $case[0] '11.0.100' $case[1]) -ne $case[2]) { throw "Wrong SDK policy result: $($case -join ' / ')" }
    $passed++; Write-Host "PASS SDK policy $($case -join ' / ')"
}
$installed = Resolve-PreviewSdk $batch.dotnetSdk $batch.sdkRollForward
if (!(Test-PreviewSdk $installed $batch.dotnetSdk $batch.sdkRollForward)) { throw "Resolved an SDK outside the policy: $installed" }
$passed++; Write-Host "PASS resolved installed SDK $installed"
Rejects 'SDK release line that is not installed' { Resolve-PreviewSdk '99.0.100' 'latestFeature' } 'No installed stable .NET SDK'
Rejects 'unsupported SDK policy' { Test-PreviewSdk '11.0.100' '11.0.100' 'latestMajor' } 'Unsupported SDK rollForward'
$packs = Join-Path $root 'packs'
foreach ($item in @(@('net10.0_26.0','26.0.11017','_RecommendedXcodeVersion','26.0'), @('net11.0_27.2','27.2.9','RecommendedXcodeVersion','27.1'), @('net11.0_27.2','27.2.11039','RecommendedXcodeVersion','27.2'))) {
    $targets = Join-Path $packs "Microsoft.iOS.Sdk.$($item[0])/$($item[1])/targets"
    New-Item -ItemType Directory -Path $targets -Force | Out-Null
    "<Project><PropertyGroup><$($item[2])>$($item[3])</$($item[2])></PropertyGroup></Project>" | Set-Content (Join-Path $targets 'Microsoft.iOS.Sdk.Versions.props')
}
if ((Get-PreviewRequiredXcode iOS net10.0 $packs) -ne '26.0' -or (Get-PreviewRequiredXcode iOS net11.0 $packs) -ne '27.2') { throw 'Wrong Xcode for the installed workload.' }
$passed++; Write-Host 'PASS Xcode follows the newest installed workload'
Rejects 'Apple workload that is not installed' { Get-PreviewRequiredXcode macOS net11.0 $packs } 'workload for net11.0 is not installed'
# A newly packed runtime must match the current release identity.
$identity = @{
    id=$PreviewRuntimeId; version=(Get-PreviewPackageVersion $PreviewRuntimeId $version); authors='test'; projectUrl='https://example.org/project'
    tags='app ui'; releaseNotes='notes'; repositoryType='git'; repository='https://example.org/repo'
    repositoryBranch='refs/heads/test'; repositoryCommit=(& git -C $repo rev-parse HEAD)
}
$reference = $identity.Clone()
$reference.repositoryCommit = 'different'
Assert-PreviewRuntimeMetadata $identity $reference
# Only exact published artifacts can carry historical metadata and an absent commit.
$policy = Get-PreviewRuntimePolicy
foreach ($format in 'Original','Public') {
    $published = $identity.Clone()
    $published.sha256 = $policy."_MxuiOpenSsl${format}Sha256"
    $published.version = $policy._MxuiPublishedOpenSslVersion
    $published.repositoryCommit = 'a' * 40
    $published.authors = 'previous author'
    $published.tags = 'previous tags'
    $published.releaseNotes = 'previous release'
    if ($published.version -cne $identity.version) {
        Rejects 'old publication after version change' { Assert-PreviewRuntimeMetadata $published -RequirePublished } 'identity'
        continue
    }
    Assert-PreviewRuntimeMetadata $published -RequirePublished
    Assert-PreviewRuntimeMetadata $published $reference
    $passed++; Write-Host "PASS published runtime $format without producer history"
    foreach ($field in 'id','version') {
        $wrong = $published.Clone(); $wrong[$field] += '.1'
        Rejects "published runtime wrong $field" { Assert-PreviewRuntimeMetadata $wrong -RequirePublished } 'identity'
    }
    foreach ($field in 'authors','tags','releaseNotes') {
        $wrong = $published.Clone(); $wrong[$field] = ' '
        Rejects "published runtime missing $field" { Assert-PreviewRuntimeMetadata $wrong $reference } "release field $field "
    }
    $wrong = $published.Clone(); $wrong.repositoryCommit = 'HEAD'
    Rejects 'published runtime malformed commit' { Assert-PreviewRuntimeMetadata $wrong $reference } 'repository commit'
    $wrong = $published.Clone(); $wrong.sha256 = '0' * 64
    Rejects 'published runtime changed bytes' { Assert-PreviewRuntimeMetadata $wrong -RequirePublished } 'SHA-256'
    Rejects 'unrecognized bytes cannot inherit historical metadata' { Assert-PreviewRuntimeMetadata $wrong $reference } 'release field authors'
}
# Packed on another branch for an earlier release: still the same runtime.
$retained = $identity.Clone()
$retained.releaseNotes = 'earlier notes'
$retained.repositoryBranch = 'refs/heads/main'
Assert-PreviewRuntimeMetadata $retained $reference
$script:passed++; Write-Host 'PASS runtime retained across release notes and branch'
foreach ($field in 'authors','projectUrl','tags','releaseNotes','repositoryType','repository','repositoryBranch') {
    $changed = $identity.Clone()
    if ($field -notin 'releaseNotes','repositoryBranch') {
        $changed[$field] = 'changed'
        Rejects "runtime mismatched $field" { Assert-PreviewRuntimeMetadata $changed $reference } "release field $field "
    }
    $changed[$field] = ' '
    Rejects "runtime missing $field" { Assert-PreviewRuntimeMetadata $changed } "release field $field "
}
foreach ($invalid in 'HEAD', ('0' * 40), (& git -C $repo rev-parse 'HEAD^{tree}')) {
    $changed = $identity.Clone()
    $changed.repositoryCommit = $invalid
    Rejects 'runtime invalid commit' { Assert-PreviewRuntimeMetadata $changed $reference } 'repository commit'
}
$threeD = @($batch.packages | Where-Object { Test-Preview3DId $_.id })
if (!$threeD.Count) { throw 'The release has no 3D packages' }
$passed++; Write-Host 'PASS 3D inventory'
$fixture = @{ id='Mxui.Render.OpenGL'; description='OpenGL'; repository='https://github.com/MicroSugarDeveloperOrg/mxui'
    dependencies=@(@{id='Mxui.Render'}); files=@('lib/net10.0/Mxui.Render.OpenGL.dll','lib/net10.0/Mxui.Render.OpenGL.xml') }
Assert-Preview3DPackage $fixture $batch.packages.id
$noXml = $fixture.Clone(); $noXml.files = @($fixture.files[0])
Rejects 'missing 3D XML' { Assert-Preview3DPackage $noXml $batch.packages.id } 'Missing 3D XML documentation'
$noDll = $fixture.Clone(); $noDll.files = @($fixture.files[1])
Rejects 'missing 3D assembly' { Assert-Preview3DPackage $noDll $batch.packages.id } 'Missing 3D library'
$passed++; Write-Host 'PASS 3D dependency'
foreach ($key in 'description','repository') {
    $broken = $fixture.Clone(); $broken[$key] = ''
    Rejects "missing 3D $key" { Assert-Preview3DPackage $broken $batch.packages.id } 'Missing 3D release metadata'
}
foreach ($file in 'tools/Mxui.Shader.Compiler.dll','lib/Mxui.Render3D.Tests.dll','Samples/Scene.cs','native/libMoltenVK.dylib') {
    $broken = $fixture.Clone(); $broken.files = @($file)
    Rejects "forbidden $file" { Assert-Preview3DPackage $broken $batch.packages.id } 'Forbidden 3D payload'
}
foreach ($id in 'Mxui.Shader.Compiler','Unapproved.Dependency','Mxui.Render3D.Unlisted') {
    $broken = $fixture.Clone(); $broken.dependencies = @(@{id=$id})
    Rejects "forbidden $id" { Assert-Preview3DPackage $broken $batch.packages.id } 'Unexpected 3D dependency'
}
$published = Join-Path $root 'PublishedPackages.props'
Write-PreviewPublishedPackages (Join-Path $repo 'Build/Release') $published $version
$list = ([xml](Get-Content $published -Raw)).Project.PropertyGroup | Where-Object Condition -Like "*'$version'*"
foreach ($id in 'Mxui.HarmonyOS','Mxui.WinForms.Render.Skia','Mxui.Wasm.Render.SkiaSoftware','Mxui.HarmonyOS.Render3D.Vulkan') {
    if (!$list._MxuiPublishedPackages.Contains(";$id;")) { throw "Mxui.Sdk would reject the published package $id" }
}
if ($list._MxuiPublishedPackages.Contains(';Mxui.HarmonyOS.Render.Skia;')) { throw 'Mxui.Sdk would accept an unpublished package' }
$passed++; Write-Host 'PASS SDK accepts the packages of both repositories'
# One release has packages with versions of their own.
foreach ($case in @(@('1.0.0',$true), @('1.0.0-rc.1',$true), @('0.1.0-preview.9',$true), @('1.0.0-rc.0',$false), @('1.0.0-beta.1',$false), @('1.0.0-rc',$false), @('01.0.0',$false), @('1.0.0+x',$false), @('1.0',$false))) {
    if ((Test-PreviewReleaseVersion $case[0]) -ne $case[1]) { throw "Wrong release version result: $($case[0])" }
}
$passed++; Write-Host 'PASS release version forms'
$harmony = $batch.packages | Where-Object id -EQ 'Mxui.HarmonyOS'
$extension = $batch.extensionPackages[0]
foreach ($case in @(@('Mxui.Core',$version), @('Mxui.HarmonyOS',($harmony.version ?? $version)), @($extension,(Get-PreviewExtensionsVersion $batch)))) {
    if ((Get-PreviewPackageVersion $case[0] $version) -cne $case[1]) { throw "Wrong version of $($case[0])" }
}
if ((Get-PreviewPackageVersion 'Mxui.HarmonyOS' '0.1.0-preview.7') -cne '0.1.0-preview.7') { throw 'A published release changed its versions.' }
$passed++; Write-Host 'PASS package versions of the current and a published release'
$projectVersions = Join-Path $root 'ProjectVersions.props'
Write-PreviewProjectVersions $batch $projectVersions
foreach ($package in $batch.packages) {
    $name = [IO.Path]::GetFileNameWithoutExtension($package.project)
    $lines = @(([xml](Get-Content $projectVersions -Raw)).Project.PropertyGroup.Version | Where-Object { $_ -is [string] -or $_.Condition -eq "'`$(MSBuildProjectName)' == '$name'" })
    $last = $lines[-1]; if ($last -isnot [string]) { $last = $last.'#text' }
    if ($last -cne ($package.version ?? $version)) { throw "Wrong project version for ${name}: $last" }
}
$passed++; Write-Host 'PASS every project gets the version of its package'
$stable = @{ id='Mxui.Fixture'; version='1.0.0-rc.1'; dependencies=@(@{id='Mxui.Core';version='1.0.0-rc.1'}, @{id='Other';version='2.0.0'}) }
$null = Assert-PreviewStableDependencies $stable '1.0.0-rc.1'
foreach ($dependency in @{id='Other';version='2.0.0-beta.1'}, @{id='Other';version='[1.0.0, 2.0.0-beta.1)'}, @{id='Mxui.HarmonyOS';version='0.1.0-preview.8'}, @{id=$extension;version='0.1.0-preview.9'}) {
    $broken = $stable.Clone(); $broken.dependencies = @($dependency)
    Rejects "prerelease dependency $($dependency.id) $($dependency.version)" { Assert-PreviewStableDependencies $broken '1.0.0-rc.1' } 'Prerelease dependency'
}
$preview = $broken.Clone(); $preview.version = '0.1.0-preview.8'
$null = Assert-PreviewStableDependencies $preview '1.0.0-rc.1'
$passed++; Write-Host 'PASS only preview packages may depend on previews'
$graph=@(@{id='Mxui.One';project='Source/One.csproj'})
Assert-FrozenPreviewGraph $graph $graph; $passed++;Write-Host 'PASS frozen exact graph'
Rejects 'frozen unexpected package' { Assert-FrozenPreviewGraph ($graph+@{id='Mxui.Two';project='Source/Two.csproj'}) $graph } 'differs from frozen'
Rejects 'frozen changed project' { Assert-FrozenPreviewGraph @(@{id='Mxui.One';project='Source/Other.csproj'}) $graph } 'differs from frozen'
Rejects 'frozen duplicate ID' { Assert-FrozenPreviewGraph ($graph+$graph) $graph } 'Duplicate frozen'
$markupFeed=Join-Path $root 'markup-no-generator';Package $markupFeed 'Mxui.CSharpMarkup'
Rejects 'markup missing analyzer' { Test-PreviewPackageSet $markupFeed $version @('Mxui.CSharpMarkup') } 'Missing C# Markup generator'
$feed = Join-Path $root 'valid'
Package $feed 'Mxui.One' 'Mxui.Two'; Package $feed 'Mxui.Two'
$result = @(Test-PreviewPackageSet $feed $version @('Mxui.One','Mxui.Two'))
if ($result.Count -ne 2) { throw 'Valid closure did not preserve both packages.' }; $passed++; Write-Host 'PASS closed dependency set'
Rejects 'missing expected package' { Test-PreviewPackageSet $feed $version @('Mxui.Missing') } 'Missing candidate package'
$missing = Join-Path $root 'missing'; Package $missing 'Mxui.One' 'Mxui.Two'
Rejects 'missing internal dependency' { Test-PreviewPackageSet $missing $version @('Mxui.One') } 'Missing internal dependency'
# This synthetic producer only needs a dependency on a real cross-cell package.
$compat = 'Mxui.Fixture.CrossCell'
$ios = 'Mxui.macOS'
$windows = @{Batch=$batch; ProducerCell='WinForms-Software'}
$appleFeed = Join-Path $root 'missing-apple'
Package $appleFeed $compat $ios "[$version]"
$null = Test-PreviewPackageSet $appleFeed $version @($compat) @windows
$passed++; Write-Host 'PASS dependency assigned to another producer'
Rejects 'missing own runtime' { Test-PreviewPackageSet $appleFeed $version @($compat) -Batch $batch -ProducerCell 'macOS-Software' } 'Missing internal dependency'
Rejects 'missing unlisted dependency' { Test-PreviewPackageSet $missing $version @('Mxui.One') @windows } 'Missing internal dependency'
Rejects 'missing expected cross-cell package' { Test-PreviewPackageSet $appleFeed $version @($compat,$ios) @windows } 'Missing candidate package'
$badApple = Join-Path $root 'wrong-apple-version'
Package $badApple $compat $ios '1.0.0'
Rejects 'wrong cross-cell version' { Test-PreviewPackageSet $badApple $version @($compat) @windows } 'Mismatched internal version'

# Keep the feed hash and graph valid so the shared validator reaches the missing package.
$files = @(Get-PreviewFeedFiles $appleFeed)
$candidate = @{schemaVersion=2; packageStructure='passed'; sourceCommit='fixture'; version=$version
    sdk=$batch.dotnetSdk; whitelistSha256=$batch.sha256; feedFiles=$files; feedSha256=(Get-PreviewFeedHash $files)}
$subset = $batch.Clone()
$subset.packages = @(@{id=$compat;project='Source/Fixture.CrossCell.csproj'}) + @($batch.packages | Where-Object id -EQ $ios)
$candidate.projects = $subset.packages
Rejects 'shared missing listed runtime' { Assert-SharedPreviewCandidate $candidate $subset $appleFeed 'fixture' } "Missing candidate package: $ios"
$subset.packages = @($subset.packages | Where-Object id -EQ $compat)
$candidate.projects = $subset.packages
Rejects 'shared missing unlisted runtime' { Assert-SharedPreviewCandidate $candidate $subset $appleFeed 'fixture' } 'Missing internal dependency'
$mismatch = Join-Path $root 'mismatch'; Package $mismatch 'Mxui.One' 'Mxui.Two' '1.0.0'; Package $mismatch 'Mxui.Two'
Rejects 'internal version mismatch' { Test-PreviewPackageSet $mismatch $version @() } 'Mismatched internal version'
$wrong = Join-Path $root 'version'; Package $wrong 'Mxui.One' -PackageVersion '1.0.0'
Rejects 'wrong candidate version' { Test-PreviewPackageSet $wrong $version @() } 'Wrong version'
$readme = Join-Path $root 'readme'; Package $readme 'Mxui.One' -NoReadme
Rejects 'missing README' { Test-PreviewPackageSet $readme $version @() } 'Missing packaged README'
foreach ($case in @(
    @{ name='invalid UTF-8'; bytes=[byte[]](0xC3,0x28); expected='Invalid UTF-8' },
    @{ name='control character'; bytes=[byte[]](65,0,66); expected='Control character' },
    @{ name='duplicate entry'; expected='Duplicate package entry' }
)) {
    $bad = Join-Path $root $case.name
    if ($case.bytes) {
        Package $bad 'Mxui.One' -NoReadme
        $zip = [IO.Compression.ZipFile]::Open((Get-ChildItem $bad -Filter '*.nupkg').FullName, 'Update')
        try {
            $stream = $zip.CreateEntry('README.md').Open()
            try { $stream.Write($case.bytes, 0, $case.bytes.Length) } finally { $stream.Dispose() }
        } finally { $zip.Dispose() }
    } else {
        Package $bad 'Mxui.One' -Extra @('lib/repeated.dll','lib/repeated.dll')
    }
    Rejects $case.name { Test-PreviewPackageSet $bad $version @() } $case.expected
}
$unsafe = Join-Path $root 'unsafe'; Package $unsafe 'Mxui.One' -Extra '../outside.dll'
Rejects 'unsafe archive path' { Test-PreviewPackageSet $unsafe $version @() } 'Unsafe package entry'
$development = Join-Path $root 'development'; Package $development 'Mxui.One' -Extra 'Tests/Test.cs'
Rejects 'test payload' { Test-PreviewPackageSet $development $version @() } 'Development-only payload'
$roslyn = Join-Path $root 'roslyn'; Package $roslyn 'Mxui.One' -Extra 'lib/net10.0/Microsoft.CodeAnalysis.dll'
Rejects 'runtime compiler payload' { Test-PreviewPackageSet $roslyn $version @() } 'Roslyn leaked into runtime'
$tool = Join-Path $root 'tool'; Package $tool 'Mxui.Sdk'
Rejects 'incomplete SDK tools' { Test-PreviewPackageSet $tool $version @() } 'Missing tool payload'
$duplicate = Join-Path $root 'duplicate'; Package $duplicate 'Mxui.One'; Copy-Item (Join-Path $duplicate "Mxui.One.$version.nupkg") (Join-Path $duplicate 'duplicate.nupkg')
Rejects 'duplicate package ID' { Test-PreviewPackageSet $duplicate $version @() } 'Duplicate package ID'
Rejects 'escaped source project' { Get-PreviewRelativePath $root (Join-Path $root '../other.csproj') } 'Project escaped source snapshot'
$properties = Join-Path $root 'Directory.Build.props'
'<Project><PropertyGroup><MxuiRenderMode>Software</MxuiRenderMode><MxuiCompilerVersion Condition="true">old</MxuiCompilerVersion></PropertyGroup></Project>' | Set-Content $properties
Set-PreviewPropertyDefault $properties 'MxuiCompilerVersion' $version
[xml]$changed = Get-Content $properties -Raw
if ($changed.Project.PropertyGroup.MxuiCompilerVersion.InnerText -ne $version -or $changed.Project.PropertyGroup.MxuiCompilerVersion.Condition -ne 'true' -or $changed.Project.PropertyGroup.MxuiRenderMode -ne 'Software') { throw 'Default replacement changed adjacent XML or attributes.' }
$passed++; Write-Host 'PASS version default preserves valid XML and adjacent properties'
Rejects 'missing version default' { Set-PreviewPropertyDefault $properties 'Missing' $version } 'Ambiguous property default'
'<Project><PropertyGroup><Version>one</Version><Version>two</Version></PropertyGroup></Project>' | Set-Content $properties
Rejects 'ambiguous version default' { Set-PreviewPropertyDefault $properties 'Version' $version } 'Ambiguous property default'
$winuiMissing = Join-Path $root 'winui-missing'; Package $winuiMissing 'Mxui.WinUI'
Rejects 'missing WinUI publish rules' { Test-PreviewPackageSet $winuiMissing $version @() } 'Missing WinUI publish targets'
# WinUI's target rule requires the real ID. Use a pre-inventory version for the
# structure-only fixture and verify the current version rejects a missing DLL.
$fixtureVersion = '0.0.0-fixture'
$winuiValid = Join-Path $root 'winui-valid'
Package $winuiValid 'Mxui.WinUI' -PackageVersion $fixtureVersion -Extra 'buildTransitive/Mxui.WinUI.targets'
$null = Test-PreviewPackageSet $winuiValid $fixtureVersion @('Mxui.WinUI')
$passed++; Write-Host 'PASS WinUI publish rules packaged'
$winuiEmpty = Join-Path $root 'winui-missing-assembly'
Package $winuiEmpty 'Mxui.WinUI' -Extra 'buildTransitive/Mxui.WinUI.targets'
Rejects 'registered package lost its assembly' { Test-PreviewPackageSet $winuiEmpty $version @('Mxui.WinUI') } 'API inventory mismatch'
function Pdb-Fixture([string]$Feed, [string]$Document, [string]$SourceLinkKey) {
    # Minimal portable PDB: one document plus an optional module-level SourceLink record.
    $metadata = [System.Reflection.Metadata.Ecma335.MetadataBuilder]::new()
    $language = [guid]'3F5162F8-07C6-11D3-9053-00C04FA302A1'
    $null = $metadata.AddDocument($metadata.GetOrAddDocumentName($Document), $metadata.GetOrAddGuid([guid]::Empty), $metadata.GetOrAddBlob([byte[]]@()), $metadata.GetOrAddGuid($language))
    if ($SourceLinkKey) {
        $json = [Text.Encoding]::UTF8.GetBytes('{"documents":{"' + $SourceLinkKey.Replace('\','\\') + '":"https://raw.githubusercontent.com/MicroSugarDeveloperOrg/mxui/0/*"}}')
        $null = $metadata.AddCustomDebugInformation([System.Reflection.Metadata.EntityHandle]::ModuleDefinition, $metadata.GetOrAddGuid([guid]'CC110556-A091-4D38-9FEC-25AB9A351A6A'), $metadata.GetOrAddBlob($json))
    }
    $rows = [System.Collections.Immutable.ImmutableArray]::Create([int[]]::new([System.Reflection.Metadata.Ecma335.MetadataTokens]::TableCount))
    $builder = [System.Reflection.Metadata.Ecma335.PortablePdbBuilder]::new($metadata, $rows, [System.Reflection.Metadata.MethodDefinitionHandle]::new())
    $blob = [System.Reflection.Metadata.BlobBuilder]::new(); $null = $builder.Serialize($blob)
    New-Item -ItemType Directory -Path $Feed -Force | Out-Null
    $archive = [IO.Compression.ZipFile]::Open((Join-Path $Feed "Mxui.Pdb.$version.snupkg"), [IO.Compression.ZipArchiveMode]::Create)
    try { $stream = $archive.CreateEntry('lib/net10.0/Mxui.Pdb.pdb').Open(); try { $blob.WriteContentTo($stream) } finally { $stream.Dispose() } } finally { $archive.Dispose() }
    Package $Feed 'Mxui.Pdb'
}
$pdbMapped = Join-Path $root 'pdb-mapped'; Pdb-Fixture $pdbMapped '/_/Source/Core/Core/Rect.cs' '/_/*'
$null = Test-PreviewPackageSet $pdbMapped $version @('Mxui.Pdb') -RequireMappedPdb; $passed++; Write-Host 'PASS mapped PDB documents and SourceLink roots'
$pdbHost = Join-Path $root 'pdb-host'; Pdb-Fixture $pdbHost 'D:\Mxui\mxwt\cell\source\Source\Core\Core\Rect.cs' '/_/*'
Rejects 'build-host PDB document' { Test-PreviewPackageSet $pdbHost $version @('Mxui.Pdb') -RequireMappedPdb } 'Unmapped PDB document'
$pdbLink = Join-Path $root 'pdb-link'; Pdb-Fixture $pdbLink '/_/Source/Core/Core/Rect.cs' '/home/builder/mxwt/cell/source/*'
Rejects 'build-host SourceLink root' { Test-PreviewPackageSet $pdbLink $version @('Mxui.Pdb') -RequireMappedPdb } 'Unmapped SourceLink root'
. (Join-Path $PSScriptRoot 'verification/preview-wasm.ps1')
function Wasm-Fixture([string]$Name,[string]$Mode='Software',[string[]]$ExtraAssemblies=@(),
    [ValidateSet('integrity','hash')][string]$DigestField='integrity',[switch]$CoreAssemblies) {
    $publish=Join-Path $root $Name;$web=Join-Path $publish 'wwwroot';$framework=Join-Path $web '_framework'
    New-Item -ItemType Directory -Path $framework -Force | Out-Null
    foreach($path in @('main.js','Mxui.Wasm/mxui.js','Mxui.Wasm.Render/render.js','Mxui.Wasm.Render/drawing.js')){
        $file=Join-Path $web $path;New-Item -ItemType Directory -Path (Split-Path $file) -Force | Out-Null;'fixture' | Set-Content $file
    }
    '<meta name="color-scheme" content="light dark"><div id="mxui-startup-screen"></div>' | Set-Content (Join-Path $web 'index.html')
    $assemblyNames=@('Preview','Mxui.Wasm.Render')+$ExtraAssemblies
    if($Mode -eq 'NativeGpu'){
        $assemblyNames+='Mxui.Wasm.Render.WebGL2';$file=Join-Path $web 'Mxui.Wasm.Render.WebGL2/gpu2d.js'
        New-Item -ItemType Directory -Path (Split-Path $file) -Force | Out-Null;'fixture' | Set-Content $file
    }
    if($Mode -eq 'SkiaGpu'){
        $assemblyNames+='Mxui.Wasm.Render.Skia';$dir=Join-Path $web 'Mxui.Wasm.Render.Skia/canvaskit';New-Item -ItemType Directory -Path $dir -Force | Out-Null
        foreach($file in @('canvaskit.js','canvaskit.wasm','LICENSE')){'fixture' | Set-Content (Join-Path $dir $file)}
    }
    $assemblies=@(foreach($name in $assemblyNames){
        $file=Join-Path $framework "$name.wasm";'assembly fixture' | Set-Content $file
        $hash=[Convert]::ToBase64String([Convert]::FromHexString((Get-FileHash $file).Hash))
        @{name="$name.wasm";virtualPath="$name.wasm";$DigestField="sha256-$hash"}
    })
    $wasm=Join-Path $framework 'dotnet.native.wasm';[IO.File]::WriteAllBytes($wasm,[byte[]]@(0,97,115,109,1,0,0,0))
    $hash=[Convert]::ToBase64String([Convert]::FromHexString((Get-FileHash $wasm).Hash))
    $resources=@{assembly=$assemblies;wasmNative=@(@{name='dotnet.native.wasm';$DigestField="sha256-$hash"})}
    if($CoreAssemblies){$resources.coreAssembly=$assemblies;$resources.assembly=@()}
    $config=@{mainAssemblyName='Preview';resources=$resources;runtimeConfig=@{runtimeOptions=@{configProperties=@{'System.Reflection.Metadata.MetadataUpdater.IsSupported'=$false}}}} | ConvertTo-Json -Depth 10
    ('/*json-start*/'+$config+'/*json-end*/') | Set-Content (Join-Path $framework 'dotnet.js')
    return $publish
}
foreach($renderMode in @('Software','NativeGpu','SkiaGpu')){
    $publish=Wasm-Fixture "wasm-$renderMode" $renderMode
    $checks=Test-PreviewWasmPublish $publish $renderMode
    if($checks.integrityResources -lt 3 -or !$checks.rendererClosure){throw 'Valid Wasm fixture rejected.'}
    $passed++;Write-Host "PASS Wasm $renderMode closure and integrity"
}
$coreAssembly=Wasm-Fixture 'wasm-core-assembly' -DigestField hash -CoreAssemblies
$checks=Test-PreviewWasmPublish $coreAssembly Software
if($checks.integrityResources -ne 3){throw 'Wasm core assemblies were not checked.'};$passed++;Write-Host 'PASS Wasm core assemblies and native runtime checked'
foreach($digestField in @('integrity','hash')){
    $wasmChanged=Wasm-Fixture "wasm-changed-$digestField" -DigestField $digestField
    'changed' | Set-Content (Join-Path $wasmChanged 'wwwroot/_framework/Preview.wasm')
    Rejects "Wasm altered resource with $digestField" { Test-PreviewWasmPublish $wasmChanged Software } 'integrity mismatch'
}
$missingAsset=Wasm-Fixture 'wasm-missing'
Move-Item -LiteralPath (Join-Path $missingAsset 'wwwroot/Mxui.Wasm/mxui.js') -Destination (Join-Path $missingAsset 'wwwroot/Mxui.Wasm/absent.js')
Rejects 'Wasm missing platform asset' { Test-PreviewWasmPublish $missingAsset Software } 'Missing Wasm publish asset'
$toolLeak=Wasm-Fixture 'wasm-tool-leak' -ExtraAssemblies @('Mxui.HotReload')
Rejects 'Wasm WebCIL development assembly' { Test-PreviewWasmPublish $toolLeak Software } 'Development tooling leaked'
$mixedRender=Wasm-Fixture 'wasm-mixed-render' -ExtraAssemblies @('Mxui.Wasm.Render.WebGL2')
Rejects 'Wasm renderer mixing' { Test-PreviewWasmPublish $mixedRender Software } 'Wrong Wasm renderer closure'
$external=Wasm-Fixture 'wasm-external';$loader=Join-Path $external 'wwwroot/_framework/dotnet.js'
[IO.File]::WriteAllText($loader,[IO.File]::ReadAllText($loader).Replace('dotnet.native.wasm','https://example.invalid/dotnet.native.wasm'))
Rejects 'Wasm external boot asset' { Test-PreviewWasmPublish $external Software } 'Unexpected external/absolute'
$escape=Wasm-Fixture 'wasm-escape';$loader=Join-Path $escape 'wwwroot/_framework/dotnet.js'
[IO.File]::WriteAllText($loader,[IO.File]::ReadAllText($loader).Replace('dotnet.native.wasm','../../outside.wasm'))
Rejects 'Wasm escaped boot resource' { Test-PreviewWasmPublish $escape Software } 'Project escaped source snapshot'
function Write-WasmCompressedFixture([string]$Path,[byte[]]$Bytes){
    $target=[IO.File]::Create($Path)
    $encoder=if($Path.EndsWith('.gz')){[IO.Compression.GZipStream]::new($target,[IO.Compression.CompressionLevel]::Fastest)}else{[IO.Compression.BrotliStream]::new($target,[IO.Compression.CompressionLevel]::Fastest)}
    try{$encoder.Write($Bytes)}finally{$encoder.Dispose();$target.Dispose()}
}
foreach($digestField in @('integrity','hash')){
    $compressed=Wasm-Fixture "wasm-compressed-$digestField" -DigestField $digestField
    $original=Join-Path $compressed 'wwwroot/_framework/Preview.wasm'
    $bytes=[IO.File]::ReadAllBytes($original)
    foreach($extension in @('.gz','.br')){Write-WasmCompressedFixture ($original+$extension) $bytes}
    $checks=Test-PreviewWasmPublish $compressed Software
    if($checks.compressedVariants -ne 2){throw 'Compressed companions were not checked.'}
    $passed++;Write-Host "PASS Wasm gzip and Brotli bytes verified with $digestField"
    foreach($extension in @('.gz','.br')){
        Write-WasmCompressedFixture ($original+$extension) ([byte[]]@(1,2,3))
        Rejects "Wasm stale $extension companion with $digestField" { Test-PreviewWasmPublish $compressed Software } "integrity mismatch: _framework/Preview.wasm$extension"
        Write-WasmCompressedFixture ($original+$extension) $bytes
    }
}
# Embedded payload review: every code file is listed, third-party bytes match their recorded digest, notices are packaged.
. (Join-Path $PSScriptRoot 'verification/preview-payloads.ps1')
$payloadRules = Read-PreviewPayloadRules $repo
foreach ($id in $payloadRules.Keys) { if ($id -notin $batch.packages.id) { throw "Payload rules name an unknown package: $id" } }
$passed++; Write-Host 'PASS embedded payload rules name release packages'
function PayloadEntries([string]$Id, [hashtable]$Change=@{}, [string[]]$Without=@()) {
    $files = @{}
    foreach ($path in $payloadRules[$Id].Keys) {
        $rule = $payloadRules[$Id][$path]
        $files[$path] = if ($rule.sha256) { $rule.sha256.ToLowerInvariant() } else { '0' * 64 }
        foreach ($notice in $rule.notices) { $files[$notice] = '0' * 64 }
    }
    $files["$Id.nuspec"] = $files["lib/net10.0/$Id.dll"] = '0' * 64
    foreach ($path in $Change.Keys) { $files[$path] = $Change[$path] }
    foreach ($path in $Without) { $files.Remove($path) }
    @($files.Keys | ForEach-Object { [pscustomobject]@{ path=$_; sha256=$files[$_] } })
}
foreach ($id in $payloadRules.Keys) {
    if (@(Get-PreviewEmbeddedPayloads $id (PayloadEntries $id) $payloadRules).Count -ne $payloadRules[$id].Count) { throw "Incomplete payload review: $id" }
}
if (@(Get-PreviewEmbeddedPayloads 'Mxui.Core' @([pscustomobject]@{path='lib/net10.0/Mxui.Core.dll';sha256='0' * 64}) $payloadRules).Count) { throw 'An ordinary package has no embedded payloads.' }
if (@(Get-PreviewEmbeddedPayloads 'Mxui.Core' @([pscustomobject]@{path='.signature.p7s';sha256='0' * 64}) $payloadRules).Count) { throw 'The nuget.org signature of a retained package is no payload.' }
$passed++; Write-Host 'PASS embedded payload rules accept reviewed packages'
$canvas = 'Mxui.Wasm.Render.Skia'; $canvasFile = 'staticwebassets/canvaskit/canvaskit.wasm'
Rejects 'embedded payload with other bytes' { Get-PreviewEmbeddedPayloads $canvas (PayloadEntries $canvas @{$canvasFile='1' * 64}) $payloadRules } 'differs from its reviewed source'
Rejects 'embedded payload without its notice' { Get-PreviewEmbeddedPayloads $canvas (PayloadEntries $canvas -Without 'staticwebassets/canvaskit/LICENSE') $payloadRules } 'Missing notice'
Rejects 'missing reviewed payload' { Get-PreviewEmbeddedPayloads $canvas (PayloadEntries $canvas -Without $canvasFile) $payloadRules } 'is missing'
foreach ($path in 'native/x86/libother.so','native/apple/Other.a','lib/net10.0/Vendor.dll','build/tool.exe','staticwebassets/other.mjs','tools/data.bin','lib/net10.0/.signature.p7s','licenses/Other.NOTICE') {
    Rejects "unlisted payload $path" { Get-PreviewEmbeddedPayloads 'Mxui.Core' @([pscustomobject]@{path=$path;sha256='0' * 64}) $payloadRules } 'Unreviewed embedded payload'
}
$wasmRules = @{ Sample = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal) }
$wasmRules.Sample.Add('staticwebassets/_framework/System.Linq.*.wasm', @{ component='.NET runtime / MIT'; sha256=$null; notices=@('licenses/dotnet.LICENSE.txt') })
function WasmEntries([string[]]$Files) { @($Files | ForEach-Object { [pscustomobject]@{ path=$_; sha256='0' * 64 } }) }
$wasmFile = 'staticwebassets/_framework/System.Linq.udr5ph57j6.wasm'; $wasmNotice = 'licenses/dotnet.LICENSE.txt'
if (@(Get-PreviewEmbeddedPayloads 'Sample' (WasmEntries $wasmFile,$wasmNotice) $wasmRules).Count -ne 1) { throw 'A fingerprint in a file name hides a reviewed payload.' }
$passed++; Write-Host 'PASS fingerprinted WebAssembly payload'
Rejects 'compiled payload without its notice' { Get-PreviewEmbeddedPayloads 'Sample' (WasmEntries $wasmFile) $wasmRules } 'Missing notice'
Rejects 'two files of one payload' { Get-PreviewEmbeddedPayloads 'Sample' (WasmEntries $wasmFile,'staticwebassets/_framework/System.Linq.aaaaaaaaaa.wasm',$wasmNotice) $wasmRules } 'Two files'
Rejects 'unlisted WebAssembly payload' { Get-PreviewEmbeddedPayloads 'Sample' (WasmEntries $wasmFile,'staticwebassets/_framework/Other.udr5ph57j6.wasm',$wasmNotice) $wasmRules } 'Unreviewed embedded payload'
. (Join-Path $PSScriptRoot 'verification/preview-3d.ps1')
$caseCount = 0
foreach ($platform in 'WinForms','WinUI','GTK3','GTK4','Wasm','macOS','iOS','Android') {
    foreach ($backend in Get-Preview3DBackends $platform) {
        $caseRoot = Join-Path $root "$platform-$backend"
        New-Item -ItemType Directory $caseRoot | Out-Null
        $null = New-Preview3DProject $caseRoot $platform $backend net11.0 x64 $version
        $project = [xml](Get-Content "$caseRoot/Probe.csproj" -Raw)
        $ids = @($project.Project.ItemGroup.PackageReference.Include)
        $bridge = if ($platform -eq 'GTK3') { 'GTK' } else { $platform }
        $expected = "Mxui.$bridge.Render3D"
        if ($expected -notin $ids -or $project.SelectNodes('//ProjectReference').Count -or
            @($ids | Where-Object { $_ -like 'Mxui.*' -and $_ -notin $batch.packages.id }).Count -or
            (Get-Content "$caseRoot/Entry.cs" -Raw) -match '@[A-Za-z]+@') {
            throw "Invalid 3D consumer $platform/$backend"
        }
        $passed++; $caseCount++; Write-Host "PASS generated package-only $platform/$backend"
    }
}
if ($caseCount -ne 9) { throw "Expected 9 3D cases, got $caseCount" }
Rejects '3D unsupported platform backend' { New-Preview3DProject $root Wasm OpenGL net11.0 x64 $version } 'Unsupported 3D case'
Write-Output "PASS $passed preview validation checks. $root"
