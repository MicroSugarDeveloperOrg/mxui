param([switch]$BuildSamples, [string]$CompilerCommand, [switch]$VerifyNet11, [string]$PublishedSdkTestDirectory)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$project = Join-Path $repo 'Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj'
$results = [Collections.Generic.List[object]]::new()
$paths = [Collections.Generic.HashSet[string]]::new()
$platforms = @('WinForms','WinUI','GTK3','GTK4','Android','iOS','macOS','Wasm','HarmonyOS')
$modes = @('Software','NativeGpu','SkiaSoftware','SkiaGpu')
function Check([bool]$Condition, [string]$Message) { if (!$Condition) { throw $Message } }
function Probe([string[]]$Properties) {
    $raw = & dotnet msbuild $project -nologo @Properties '-getProperty:MxuiPlatform,MxuiArchitecture,MxuiRenderMode,TargetFramework,DefineConstants,BaseIntermediateOutputPath,MSBuildProjectExtensionsPath,IntermediateOutputPath,ProjectAssetsFile,OutputPath,PlatformTarget,RuntimeIdentifier,Platforms,UsingMicrosoftNETSdkWebAssembly,UseWinUI,AppBundleManifest' '-getItem:Compile,ProjectReference,EmbeddedResource,ApplicationDefinition,MxuiXaml,AndroidResource,AndroidAsset,BundleResource,Content,None,ProjectCapability' 2>&1
    if ($LASTEXITCODE -ne 0) { throw ($raw -join "`n") }
    return ($raw -join "`n" | ConvertFrom-Json -AsHashtable)
}
if ($PublishedSdkTestDirectory) {
    $testDirectory = (Resolve-Path -LiteralPath $PublishedSdkTestDirectory).Path
    $sdkDirectory = Join-Path $testDirectory 'Sdk'
    Check (Test-Path (Join-Path $sdkDirectory 'PublishedPackages.props')) 'Extract the packaged SDK, including its generated PublishedPackages.props, into PublishedSdkTestDirectory.'
    $consumer = Join-Path $testDirectory 'PublishedConsumer.csproj'
    @'
<Project>
  <Import Project="Sdk/Sdk.props" />
  <PropertyGroup><TargetFramework>$(_MxuiExpectedFramework)</TargetFramework></PropertyGroup>
  <Import Project="Sdk/Sdk.targets" />
</Project>
'@ | Set-Content -LiteralPath $consumer -Encoding utf8
    foreach ($case in @(@('1.0.0-rc.2','0.1.0-preview.10'), @('1.0.0-rc.3','1.0.0-rc.3'))) {
        $raw = & dotnet msbuild $consumer -nologo -p:MxuiVersion=1.0.0-rc.2 -p:MxuiPlatform=HarmonyOS -p:MxuiRenderMode=NativeGpu -p:MxuiEnableVulkan=true "-p:MxuiExtensionsVersion=$($case[0])" -getItem:PackageReference 2>&1
        Check ($LASTEXITCODE -eq 0) "HarmonyOS Vulkan evaluation failed: $raw"
        $references = ($raw -join "`n" | ConvertFrom-Json -AsHashtable).Items.PackageReference
        $vulkan = @($references | Where-Object Identity -EQ 'Mxui.HarmonyOS.Render3D.Vulkan')
        Check ($vulkan.Count -eq 1 -and $vulkan[0].Version -ceq $case[1]) "HarmonyOS Vulkan with $($case[0]) resolved to '$($vulkan.Version)', expected $($case[1])."
        Write-Host "HarmonyOS Vulkan with $($case[0]) resolved to $($vulkan.Version)"
    }

    foreach ($case in @(
        @('1.0.0-rc.2','1.0.0-rc.2','0.1.0-preview.10'),
        @('1.0.0-rc.3','','0.1.0-preview.11'),
        @('1.0.0-rc.3','1.0.0-rc.3','0.1.0-preview.11'),
        @('1.0.0-rc.3','1.0.0-rc.4','1.0.0-rc.4'),
        @('1.0.0-rc.4','','0.1.0-preview.12'),
        @('1.0.0-rc.4','1.0.0-rc.4','0.1.0-preview.12'),
        @('1.0.0-rc.4','1.0.0-rc.5','1.0.0-rc.5'),
        @('1.0.0-rc.5','','1.0.0-rc.5'),
        @('1.0.0-rc.5','1.0.0-rc.5','1.0.0-rc.5'),
        @('1.0.0-rc.5','1.0.0-rc.6','1.0.0-rc.6'),
        @('1.0.0-rc.6','','1.0.0-rc.6'),
        @('1.0.0-rc.6','1.0.0-rc.6','1.0.0-rc.6'),
        @('1.0.0-rc.6','1.0.0-rc.7','1.0.0-rc.7'))) {
        $options = @("-p:MxuiVersion=$($case[0])",'-p:MxuiPlatform=HarmonyOS','-p:MxuiRenderMode=NativeGpu','-p:MxuiEnableVulkan=true')
        if ($case[1]) { $options += "-p:MxuiExtensionsVersion=$($case[1])" }
        $raw = & dotnet msbuild $consumer -nologo @options -getItem:PackageReference 2>&1
        Check ($LASTEXITCODE -eq 0) "HarmonyOS Vulkan evaluation failed: $raw"
        $references = ($raw -join "`n" | ConvertFrom-Json -AsHashtable).Items.PackageReference
        $vulkan = @($references | Where-Object Identity -EQ 'Mxui.HarmonyOS.Render3D.Vulkan')
        Check ($vulkan.Count -eq 1 -and $vulkan[0].Version -ceq $case[2]) "HarmonyOS Vulkan resolved to '$($vulkan.Version)', expected $($case[2])."
        Write-Host "HarmonyOS Vulkan $($case[0]) override '$($case[1])' resolved to $($vulkan.Version)"
    }
    foreach ($version in @('0.1.0-preview.2','0.1.0-preview.3')) {
        foreach ($platform in @('GTK3','GTK4')) {
            foreach ($mode in @('SkiaSoftware','SkiaGpu')) {
                $raw = & dotnet msbuild $consumer -nologo -t:Restore "-p:MxuiVersion=$version" "-p:MxuiPlatform=$platform" "-p:MxuiRenderMode=$mode" 2>&1
                Check ($LASTEXITCODE -ne 0 -and ($raw -join "`n") -match 'MXUISDK012' -and ($raw -join "`n") -notmatch 'NU1101') "Expected MXUISDK012 before NuGet resolution for $version / $platform / $mode. $raw"
            }
        }
        $raw = & dotnet msbuild $consumer -nologo -t:MxuiDescribeTarget "-p:MxuiVersion=$version" -p:MxuiPlatform=Wasm -p:MxuiRenderMode=SkiaGpu 2>&1
        Check ($LASTEXITCODE -eq 0) "Published Wasm Skia GPU was rejected: $raw"
    }
    # GTK and Android NativeGpu packages are published since preview.7.
    foreach ($platform in @('GTK3','GTK4','Android')) {
        foreach ($version in @('0.1.0-preview.6','0.1.0-preview.7')) {
            $raw = & dotnet msbuild $consumer -nologo -t:MxuiDescribeTarget "-p:MxuiVersion=$version" "-p:MxuiPlatform=$platform" -p:MxuiRenderMode=NativeGpu 2>&1
            $rejected = $LASTEXITCODE -ne 0 -and ($raw -join "`n") -match 'MXUISDK012'
            Check ($rejected -eq ($version -eq '0.1.0-preview.6')) "Wrong NativeGpu availability for $version / $platform. $raw"
        }
    }
    $raw = & dotnet msbuild $consumer -nologo -t:MxuiDescribeTarget -p:MxuiVersion=0.1.0-preview.3 -p:MxuiPlatform=GTK4 -p:MxuiRenderMode=SkiaSoftware "-p:MxuiSourceRoot=$repo" 2>&1
    Check ($LASTEXITCODE -eq 0) "Local GTK4 Skia project references were rejected: $raw"
    # One SDK resolves the packages of a published release and of the current one, each with the versions of its list.
    foreach ($case in @(
        @('0.1.0-preview.7','WinForms','SkiaGpu','Mxui.WinForms.Render','0.1.0-preview.7','Mxui.WinForms.Render.Skia','0.1.0-preview.7'),
        @('0.1.0-preview.7','HarmonyOS','NativeGpu','Mxui.Controls','0.1.0-preview.7','Mxui.HarmonyOS.Render','0.1.0-preview.7'),
        @('1.0.0-rc.1','WinForms','SkiaGpu','Mxui.WinForms.Render','1.0.0-rc.1','Mxui.WinForms.Render.Skia','0.1.0-preview.9'),
        @('1.0.0-rc.1','HarmonyOS','NativeGpu','Mxui.Controls','1.0.0-rc.1','Mxui.HarmonyOS.Render','0.1.0-preview.8'),
        @('1.0.0-rc.2','WinForms','SkiaGpu','Mxui.WinForms.Render','1.0.0-rc.2','Mxui.WinForms.Render.Skia','1.0.0-rc.2'),
        @('1.0.0-rc.2','HarmonyOS','NativeGpu','Mxui.Controls','1.0.0-rc.2','Mxui.HarmonyOS.Render','0.1.0-preview.10'),
        @('1.0.0-rc.3','HarmonyOS','NativeGpu','Mxui.Controls','1.0.0-rc.3','Mxui.HarmonyOS.Render','0.1.0-preview.11'),
        @('1.0.0-rc.4','HarmonyOS','NativeGpu','Mxui.Controls','1.0.0-rc.4','Mxui.HarmonyOS.Render','0.1.0-preview.12'),
        @('1.0.0-rc.5','WinForms','SkiaGpu','Mxui.WinForms.Render','1.0.0-rc.5','Mxui.WinForms.Render.Skia','1.0.0-rc.5'),
        @('1.0.0-rc.5','HarmonyOS','NativeGpu','Mxui.Controls','1.0.0-rc.5','Mxui.HarmonyOS.Render','1.0.0-rc.5'),
        @('1.0.0-rc.6','WinForms','SkiaGpu','Mxui.WinForms.Render','1.0.0-rc.6','Mxui.WinForms.Render.Skia','1.0.0-rc.6'),
        @('1.0.0-rc.6','HarmonyOS','NativeGpu','Mxui.Controls','1.0.0-rc.6','Mxui.HarmonyOS.Render','1.0.0-rc.6'))) {
        $raw = & dotnet msbuild $consumer -nologo "-p:MxuiVersion=$($case[0])" "-p:MxuiPlatform=$($case[1])" "-p:MxuiRenderMode=$($case[2])" -getProperty:_MxuiHasPublishedPackageList -getItem:PackageReference 2>&1
        Check ($LASTEXITCODE -eq 0) "Package versions of $($case[0]) failed: $raw"
        $eval = ($raw -join "`n") | ConvertFrom-Json -AsHashtable
        Check ($eval.Properties._MxuiHasPublishedPackageList -eq 'true') "Published package list missing for $($case[0])."
        $references = $eval.Items.PackageReference
        foreach ($index in 3,5) {
            $found = @($references | Where-Object Identity -EQ $case[$index])
            Check ($found.Count -eq 1 -and $found[0].Version -ceq $case[$index + 1]) "$($case[0]) / $($case[1]): $($case[$index]) resolved to '$($found.Version)' instead of $($case[$index + 1])."
        }
    }
    # OpenSSL has its own package, which only HarmonyOS NativeAOT builds restore.
    foreach ($case in @(@('HarmonyOS','true','false'), @('HarmonyOS','true','true'), @('HarmonyOS','false','false'), @('WinForms','true','false'))) {
        $raw = & dotnet msbuild $consumer -nologo -p:MxuiVersion=0.1.0-preview.7 "-p:MxuiPlatform=$($case[0])" "-p:MxuiHarmonyOSAot=$($case[1])" "-p:ManagePackageVersionsCentrally=$($case[2])" -getItem:PackageReference,PackageVersion 2>&1
        Check ($LASTEXITCODE -eq 0) "OpenSSL reference evaluation failed: $raw"
        $items = (($raw -join "`n") | ConvertFrom-Json -AsHashtable).Items
        $references = @($items.PackageReference | Where-Object Identity -EQ 'Mxui.Runtime.OpenSSL.HarmonyOS')
        $expected = $case[0] -eq 'HarmonyOS' -and $case[1] -eq 'true'
        Check ($references.Count -eq [int]$expected) "Wrong OpenSSL package reference for $($case -join ' / ')."
        if ($expected) {
            $versions = @(if ($case[2] -eq 'true') { $items.PackageVersion | Where-Object Identity -EQ 'Mxui.Runtime.OpenSSL.HarmonyOS' } else { $references })
            Check ($versions.Count -eq 1 -and $versions[0].Version -match '^\[\d+(\.\d+){2,3}\]$') "The OpenSSL package version is not pinned for $($case -join ' / ')."
        }
    }
    Write-Host 'Published SDK scope: 8 early Skia restore rejections, 2 Wasm selections, 3 unpublished and 3 published GPU backends, 12 version lists and 1 source selection passed.'
}
# Restore against a private synthetic feed. Read NuGet's graph, not just evaluated MSBuild items.
function Test-IndependentPackageVersions {
    . (Join-Path $repo 'Scripts/verification/preview-packages.ps1')
    $root = Join-Path ([IO.Path]::GetTempPath()) "mxui-version-$([guid]::NewGuid())"
    $foundation = '1.0.0-rc.2'
    $extension = '1.0.0-rc.2'
    $harmony = '0.1.0-preview.10'
    $upgrade = '1.0.0-rc.3'
    $ids = 'Mxui.Render3D','Mxui.Controls','Mxui.DrawControls.Styles','Mxui.GTK','Mxui.GTK.Render','Mxui.Wasm','Mxui.Wasm.Render','Mxui.HarmonyOS','Mxui.HarmonyOS.Render'
    $extras = 'Mxui.GTK.Render.Skia','Mxui.GTK.Render3D.Vulkan','Mxui.Wasm.Render.SkiaSoftware','Mxui.Linux.Drm'
    function Add-TestPackage($id, $version) {
        $zip = [IO.Compression.ZipFile]::Open("$root/feed/$id.$version.nupkg", 'Create')
        try {
            $writer = [IO.StreamWriter]::new($zip.CreateEntry("$id.nuspec").Open())
            try { $writer.Write("<package><metadata><id>$id</id><version>$version</version><authors>Test</authors><description>Restore fixture</description></metadata></package>") }
            finally { $writer.Dispose() }
            $null = $zip.CreateEntry('lib/net10.0/_._')
        } finally { $zip.Dispose() }
    }
    try {
        $null = New-Item -ItemType Directory "$root/feed"
        Copy-Item "$PSScriptRoot/Sdk" "$root/Sdk" -Recurse
        $packages = foreach ($id in $ids) {
            $entry = @{ id = $id }
            if ($id -like 'Mxui.HarmonyOS*') { $entry.version = $harmony }
            Add-TestPackage $id ($entry.version ?? $foundation)
            $entry
        }
        Add-TestPackage 'Mxui.Render3D' '1.0.0-rc.3'
        Add-TestPackage 'MicroSugar.Mxui.Drawing.Style.Compiler' $foundation
        foreach ($id in $extras) { Add-TestPackage $id $extension; Add-TestPackage $id $upgrade }
        @{ packageVersion=$foundation; extensionsVersion=$extension; packages=$packages; extensionPackages=$extras } |
            ConvertTo-Json -Depth 4 | Set-Content "$root/test-current.json"
        Write-PreviewPublishedPackages $root "$root/Sdk/PublishedPackages.props" $foundation
        foreach ($central in 'false','true') {
            "<Project><PropertyGroup><ManagePackageVersionsCentrally>$central</ManagePackageVersionsCentrally></PropertyGroup></Project>" |
                Set-Content "$root/Directory.Packages.props"
            foreach ($case in 'HarmonyOS','LinuxDrm','Skia','Override','Direct','Wasm','Vulkan','Higher','Central') {
                if ($case -eq 'Central' -and $central -eq 'false') { continue }
                $bridge = switch ($case) { 'HarmonyOS' {'Mxui.HarmonyOS'} 'Wasm' {'Mxui.Wasm'} default {'Mxui.GTK'} }
                $platform = if ($case -in 'HarmonyOS','LinuxDrm','Wasm') { $case } else { 'GTK3' }
                $mode = if ($case -in 'HarmonyOS','LinuxDrm','Vulkan','Higher') { 'Software' } else { 'SkiaSoftware' }
                $expected = switch ($case) { 'HarmonyOS' {$ids[-1]} 'LinuxDrm' {$extras[3]} {$_ -in 'Vulkan','Higher'} {$extras[1]} 'Wasm' {$extras[2]} default {$extras[0]} }
                $wanted = switch ($case) { 'HarmonyOS' {$harmony} {$_ -in 'Direct','Override','Central'} {$upgrade} default {$extension} }
                $extra = if ($case -eq 'Direct' -and $central -eq 'false') { "<PackageReference Include='$expected' Version='$upgrade' />" }
                    elseif ($case -eq 'Direct') { "<PackageReference Include='$expected' /><PackageVersion Include='$expected' Version='$upgrade' />" }
                    elseif ($case -eq 'Central') { "<PackageVersion Include='$expected' Version='$upgrade' />" }
                if ($case -eq 'Higher') {
                    $extra = $central -eq 'true' ? "<PackageVersion Include='Mxui.Render3D' Version='1.0.0-rc.3' />" : "<PackageReference Include='Mxui.Render3D' Version='1.0.0-rc.3' />"
                }
                $override = if ($case -in 'Override','Central') { $case -eq 'Central' ? $extension : $upgrade }
                @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <MxuiPlatform>$platform</MxuiPlatform>
    <_MxuiBridge>$bridge</_MxuiBridge>
    <MxuiVersion>$foundation</MxuiVersion>
    <MxuiExtensionsVersion>$override</MxuiExtensionsVersion>
    <MxuiCompilerVersion>$foundation</MxuiCompilerVersion>
    <MxuiRenderMode>$mode</MxuiRenderMode>
    <MxuiEnableVulkan>$($case -in 'Vulkan','Higher')</MxuiEnableVulkan>
  </PropertyGroup>
  <ItemGroup>$extra</ItemGroup>
  <Import Project="Sdk/References.targets" />
</Project>
"@ | Set-Content "$root/App.csproj"
                $raw = & dotnet restore "$root/App.csproj" --source "$root/feed" --packages "$root/cache" -p:NuGetAudit=false -warnaserror 2>&1
                Check ($LASTEXITCODE -eq 0) "$case CPM=$central restore failed: $raw"
                $resolved = (Get-Content "$root/obj/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable).libraries.Keys
                Check ($resolved -contains "$expected/$wanted" -and $resolved -contains "Mxui.Controls/$foundation") "$case CPM=$central selected $resolved"
                if ($case -in 'Vulkan','Higher') {
                    $chosen = $case -eq 'Higher' ? '1.0.0-rc.3' : $foundation
                    Check ($resolved -contains "Mxui.Render3D/$chosen") "Unexpected Render3D version in $case CPM=$central"
                }
                Write-Host "Resolved $case CPM=$central $($resolved -join ', ')"
            }
        }
    } finally { Remove-Item $root -Recurse -Force }
}
Test-IndependentPackageVersions

# The checks above use an invented list. This one reads the list of each candidate, which is what applications get.
# Mxui.Sdk refuses a default package that the list does not have (MXUISDK012).
function Test-PublishedLists {
    . (Join-Path $repo 'Scripts/verification/preview-packages.ps1')
    $root = Join-Path ([IO.Path]::GetTempPath()) "mxui-lists-$([guid]::NewGuid())"
    $settings = Get-Content "$repo/Build/Release/preview.json" -Raw | ConvertFrom-Json -AsHashtable
    $current = $settings.packageVersion
    $cases = @(foreach ($platform in $platforms + 'LinuxDrm') {
        $profile = $settings.profiles[$platform] ?? @{ bridge = 'Mxui.LinuxDrm'; gpu = ''; modes = @('Software') }
        foreach ($mode in $profile.modes | Where-Object { $_ -ne 'Dom' }) {
            foreach ($vulkan in $mode -eq 'NativeGpu' -and $platform -ne 'Wasm' ? @('false','true') : @('false')) {
                foreach ($version in $platform -eq 'LinuxDrm' ? @('1.0.0-rc.1','1.0.0-rc.2',$current) : @($current)) {
                    [pscustomobject]@{ Version=$version; Platform=$platform; Mode=$mode; Vulkan=$vulkan; Bridge=$profile.bridge; Gpu=$profile.gpu }
                }
            }
        }
    })
    try {
        $null = New-Item -ItemType Directory $root
        Copy-Item "$PSScriptRoot/Sdk" "$root/Sdk" -Recurse
        Write-PreviewPublishedPackages "$repo/Build/Release" "$root/Sdk/PublishedPackages.props" $current
        '<Project />' | Set-Content "$root/Directory.Packages.props"
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><Import Project="Sdk/References.targets" /></Project>' |
            Set-Content "$root/App.csproj"
        $missing = @($cases | ForEach-Object -ThrottleLimit 6 -Parallel {
            $name = "$($_.Version) $($_.Platform) $($_.Mode) Vulkan=$($_.Vulkan)"
            $raw = & dotnet msbuild "$using:root/App.csproj" -nologo -nr:false "-p:MxuiVersion=$($_.Version)" "-p:MxuiPlatform=$($_.Platform)" "-p:MxuiRenderMode=$($_.Mode)" "-p:MxuiEnableVulkan=$($_.Vulkan)" "-p:_MxuiBridge=$($_.Bridge)" "-p:_MxuiGpuSuffix=$($_.Gpu)" -getProperty:_MxuiPublishedPackages '-getItem:_MxuiExtension,_MxuiFoundation' 2>&1
            if ($LASTEXITCODE) { "${name}: $raw"; return }
            $result = $raw -join "`n" | ConvertFrom-Json -AsHashtable
            $listed = $result.Properties._MxuiPublishedPackages.Split(';')
            $wanted = @($result.Items._MxuiExtension.Identity) + @($result.Items._MxuiFoundation.Identity) | Where-Object { $_ }
            if ($wanted.Count -lt 3) { "${name}: only $wanted" }
            $absent = @($wanted | Where-Object { $_ -cnotin $listed })
            if ($absent) { "${name}: $($absent -join ', ')" }
        })
        Check ($missing.Count -eq 0) "Default packages are missing from the published lists:`n$($missing -join "`n")"
        Write-Host "The published lists have the default packages of $($cases.Count) selections."
    } finally { Remove-Item $root -Recurse -Force }
}
Test-PublishedLists

$extensionsRoot = (& dotnet msbuild $project -nologo -getProperty:MxuiExtensionsSourceRoot 2>&1 | Out-String).Trim()
Check ($LASTEXITCODE -eq 0) "Could not evaluate MxuiExtensionsSourceRoot: $extensionsRoot"
Check (![string]::IsNullOrWhiteSpace($extensionsRoot)) 'MxuiExtensionsSourceRoot is not set. Set MxuiExtensionsSourceRoot to a checkout of mxui-extensions before running Test-Sdk.ps1.'

# VS chooses its project system from the project body, before SDK evaluation.
# Directory.Build.props supplies the root; the SDK only adds isolation below it.
$defaultPaths = Probe @('-p:Platform=WinForms-x64-Software')
$expectedRoot = [IO.Path]::GetFullPath((Join-Path $repo '.vs/Intermediate/SingleProjectSample'))
Check ($defaultPaths.Properties.BaseIntermediateOutputPath.TrimEnd('\','/') -eq $expectedRoot) 'SDK overwrote the repository intermediate root.'
foreach ($root in @('custom obj/', (Join-Path $repo 'Binary/SingleProject/custom obj'))) {
    $seen = [Collections.Generic.HashSet[string]]::new()
    foreach ($target in @('WinForms-x64-Software','WinForms-x86-SkiaGpu','Wasm-NativeGpu')) {
        $custom = (Probe @("-p:Platform=$target", "-p:BaseIntermediateOutputPath=$root")).Properties
        $absoluteRoot = if ([IO.Path]::IsPathRooted($root)) { $root } else { Join-Path (Split-Path $project) $root }
        $absoluteRoot = [IO.Path]::GetFullPath($absoluteRoot).TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
        foreach ($name in @('MSBuildProjectExtensionsPath','IntermediateOutputPath','ProjectAssetsFile')) {
            $path = $custom[$name]
            if (![IO.Path]::IsPathRooted($path)) { $path = Join-Path (Split-Path $project) $path }
            Check ([IO.Path]::GetFullPath($path).StartsWith($absoluteRoot, [StringComparison]::OrdinalIgnoreCase)) "$target $name escaped the custom intermediate root."
        }
        Check ($seen.Add($custom.MSBuildProjectExtensionsPath)) 'Custom restore directories collide across targets.'
    }
}
# An application's OutputPath/BaseOutputPath is the root of the SDK layout; MxuiOutputRoot wins.
# Mxui.Sdk applications are not packable unless the project says so.
$layoutDirectory = Join-Path ([IO.Path]::GetTempPath()) "mxui-sdk-layout-$PID"
try {
    $sdkProps = Join-Path $repo 'Source/Tools/Mxui.Sdk/Sdk/Sdk.props'
    $sdkTargets = Join-Path $repo 'Source/Tools/Mxui.Sdk/Sdk/Sdk.targets'
    function Test-Layout([string]$Name, [string]$DirectoryProps, [string]$Body, [string]$Expected, [string]$Packable = 'false') {
        $directory = Join-Path $layoutDirectory $Name
        New-Item -ItemType Directory -Force $directory | Out-Null
        Set-Content -LiteralPath (Join-Path $directory 'Directory.Build.props') "<Project><PropertyGroup>$DirectoryProps</PropertyGroup></Project>"
        $consumer = Join-Path $directory 'App.csproj'
        Set-Content -LiteralPath $consumer "<Project><Import Project=`"$sdkProps`" /><PropertyGroup><TargetFramework>`$(_MxuiExpectedFramework)</TargetFramework>$Body</PropertyGroup><Import Project=`"$sdkTargets`" /></Project>"
        $raw = & dotnet msbuild $consumer -nologo -p:Configuration=Release -p:MxuiPlatform=WinForms -getProperty:OutputPath,MxuiOutputRoot,IsPackable 2>&1
        Check ($LASTEXITCODE -eq 0) "$Name layout evaluation failed: $raw"
        $properties = (($raw -join [Environment]::NewLine) | ConvertFrom-Json).Properties
        $output = $properties.OutputPath
        if (![IO.Path]::IsPathRooted($output)) { $output = Join-Path $directory $output }
        $output = [IO.Path]::GetFullPath($output).Replace('\','/')
        $expectedPrefix = [IO.Path]::GetFullPath((Join-Path $directory $Expected)).Replace('\','/').TrimEnd('/') + '/WinForms/Release/Software/'
        Check ($output.StartsWith($expectedPrefix, [StringComparison]::OrdinalIgnoreCase)) "$Name layout wrote to $output instead of $expectedPrefix."
        Check ($properties.IsPackable -eq $Packable) "$Name layout has IsPackable=$($properties.IsPackable)."
    }
    Test-Layout 'default' '' '' 'bin'
    Test-Layout 'directory-output' '<OutputPath>$(MSBuildThisFileDirectory)Binary/Sample/</OutputPath>' '' 'Binary/Sample'
    Test-Layout 'directory-base' '<BaseOutputPath>$(MSBuildThisFileDirectory)artifacts/</BaseOutputPath>' '' 'artifacts'
    Test-Layout 'relative-output' '<OutputPath>out/</OutputPath>' '' 'out'
    Test-Layout 'body-output' '<OutputPath>$(MSBuildThisFileDirectory)Binary/Library/</OutputPath>' '<OutputPath>$(MSBuildProjectDirectory)/Binary/App/</OutputPath>' 'Binary/App'
    Test-Layout 'explicit-root' '<OutputPath>$(MSBuildThisFileDirectory)Binary/Sample/</OutputPath>' '<MxuiOutputRoot>$(MSBuildProjectDirectory)/Root/</MxuiOutputRoot>' 'Root'
    Test-Layout 'packable' '' '<IsPackable>true</IsPackable>' 'bin' 'true'
    $raw = & dotnet msbuild (Join-Path $layoutDirectory 'directory-output/App.csproj') -nologo -p:Configuration=Release -p:MxuiPlatform=WinForms -p:MxuiUseSdkOutputPaths=false -getProperty:OutputPath 2>&1
    Check ($LASTEXITCODE -eq 0 -and ($raw -join '').Replace('\','/').Contains('Binary/Sample/')) "MxuiUseSdkOutputPaths=false did not keep OutputPath: $raw"
    Write-Host 'SDK output layout: 7 layouts and the opt-out passed.'
} finally {
    Remove-Item -LiteralPath $layoutDirectory -Recurse -Force -ErrorAction SilentlyContinue
}
# This source-mode sample must be recognisable even when opened without a solution.
[xml]$projectXml = Get-Content -LiteralPath $project -Raw
Check ($null -ne $projectXml.SelectSingleNode('/Project/PropertyGroup/TargetFramework')) 'Source SDK imports need a project-body TargetFramework for VS C# project-system selection.'
foreach ($platform in @('WinForms','Android')) {
    $design = Probe @("-p:Platform=$platform", '-p:DesignTimeBuild=true', '-p:BuildingInsideVisualStudio=true')
    Check (@($design.Items.Compile | Where-Object { $_.Identity.Replace('\','/') -eq 'App.cs' }).Count -eq 1) "VS $platform design-time build lost the application source."
    Check (@($design.Items.Compile | Where-Object { $_.Identity.Replace('\','/') -eq "Platforms/$platform/PlatformStartup.cs" }).Count -eq 1) "VS $platform design-time build lost its active platform source."
    Check (@($design.Items.None | Where-Object { $_.Identity -like '*PlatformStartup.cs' }).Count -eq ($platforms.Count - 1)) "VS $platform project tree lost inactive platform sources."
}
foreach ($platform in $platforms) {
    foreach ($mode in $modes) {
        if ($platform -eq 'HarmonyOS' -and $mode.StartsWith('Skia')) {
            $raw = & dotnet msbuild $project -nologo -t:MxuiValidateHarmonyOS "-p:MxuiPlatform=$platform" "-p:MxuiRenderMode=$mode" 2>&1
            Check ($LASTEXITCODE -ne 0 -and ($raw -join "`n").Contains('MXUISDK013')) "HarmonyOS accepted $mode without a Skia backend."
            continue
        }
        $wasmSkiaSoftware = $platform -eq 'Wasm' -and $mode -eq 'SkiaSoftware'
        $probe = Probe @("-p:MxuiPlatform=$platform", "-p:MxuiRenderMode=$mode")
        $properties = $probe.Properties
        if ($platform -eq 'WinForms') {
            Check ($properties.TargetFramework -eq 'net10.0-windows') 'WinForms must not require a versioned Windows SDK target for drawing.'
            Check (@($probe.Items.ProjectReference | Where-Object Identity -match 'WinForms.Render.Win2D').Count -eq 0) 'WinForms still selects Win2D.'
            Check (@($probe.Items.ProjectReference | Where-Object Identity -match 'WinForms.Render.Direct2D').Count -eq $(if ($mode -eq 'NativeGpu') { 1 } else { 0 })) 'Direct2D reference isolation failed.'
        }
        if ($platform -eq 'WinUI' -and $mode -eq 'NativeGpu') {
            Check (@($probe.Items.ProjectReference | Where-Object Identity -match 'WinUI.Render.Win2D').Count -eq 1) 'WinUI must retain its Win2D backend.'
        }
        Check ($properties.DefineConstants.Split(';').Contains('MXUI_' + $platform.ToUpperInvariant())) "Missing $platform macro."
        foreach ($other in $platforms | Where-Object { $_ -ne $platform }) {
            Check (!$properties.DefineConstants.Split(';').Contains('MXUI_' + $other.ToUpperInvariant())) "Leaked $other macro into $platform."
        }
        $foreign = @($probe.Items.Compile | Where-Object { $_.Identity.Replace('\','/').StartsWith('Platforms/') -and !$_.Identity.Replace('\','/').StartsWith("Platforms/$platform/") })
        Check ($foreign.Count -eq 0) "Foreign platform source in $platform / $mode."
        Check (@($probe.Items.Compile | Where-Object { $_.Identity -like '*PlatformStartup.cs' }).Count -eq 1) "Expected exactly one platform startup."
        Check (@($probe.Items.MxuiXaml | Where-Object { $_.Identity.Replace('\','/') -eq 'Views/MainView.mxaml' }).Count -eq 1) 'Shared MXAML was lost.'
        $bridges = @($probe.Items.ProjectReference | Where-Object { $_.Source -and $_.Source.StartsWith('Bridges/') })
        $bridge = if ($platform -eq 'GTK3') { 'Mxui.GTK' } else { 'Mxui.' + $platform }
        Check (@($bridges | Where-Object { !$_.Source.StartsWith("Bridges/$bridge/") -and !$_.Source.StartsWith("Bridges/$bridge.Render/") -and !$_.Source.StartsWith("Bridges/$bridge.Render.") }).Count -eq 0) 'Foreign platform reference.'
        Check (@($bridges | Where-Object Source -like '*.Skia/*').Count -eq $(if ($mode.StartsWith('Skia') -and !$wasmSkiaSoftware) { 1 } else { 0 })) 'Skia reference isolation failed.'
        Check (@($bridges | Where-Object Source -like '*.SkiaSoftware/*').Count -eq $(if ($wasmSkiaSoftware) { 1 } else { 0 })) 'Wasm CPU Skia reference isolation failed.'
        Check ($properties.MSBuildProjectExtensionsPath.Replace('\','/').Contains("/$platform/$mode/")) 'Restore paths are not mode/platform isolated.'
        Check ($paths.Add($properties.OutputPath)) 'Two target outputs collide.'
        Check (@($probe.Items.EmbeddedResource | Where-Object LogicalName -eq 'MxuiSingleApp.Resources.Raw.readme.txt').Count -eq 1) 'Portable resource logical identity changed.'
        if ($platform -eq 'Wasm') { Check ($properties.UsingMicrosoftNETSdkWebAssembly -eq 'true') 'The WebAssembly SDK was not selected.' }
        if ($platform -eq 'WinUI') { Check (@($probe.Items.ApplicationDefinition | Where-Object { $_.Identity.Replace('\','/') -eq 'Platforms/WinUI/App.xaml' }).Count -eq 1) 'WinUI entry declaration missing.' }
        if ($platform -eq 'Android') {
            Check (@($probe.Items.ProjectCapability | Where-Object Identity -eq 'Android').Count -eq 1) 'Android device/debugger capability is missing.'
            Check (@($probe.Items.ProjectCapability | Where-Object Identity -eq 'LaunchProfiles').Count -eq 0) 'Android must use its native device debugger, not the desktop Project launch profile.'
            Check (@($probe.Items.AndroidResource | Where-Object Identity -like '*strings.xml').Count -eq 1) 'Android native resource is missing or duplicated.'
            Check (@($probe.Items.AndroidAsset | Where-Object Identity -like '*platform.txt').Count -eq 1) 'Android asset mapping failed.'
        }
        if ($platform -eq 'HarmonyOS') {
            Check (@($probe.Items.Compile | Where-Object Identity -like '*ProjectHarmonyOSHostShared*HarmonyOSEntryPoint.cs').Count -eq 1) 'The shared HarmonyOS host is missing or duplicated.'
            Check ($properties.Platforms.Split(';') -notcontains 'HarmonyOS-SkiaGpu' -and $properties.Platforms.Split(';') -contains 'HarmonyOS-NativeGpu') 'HarmonyOS IDE targets do not match its renderers.'
            foreach ($abi in @(@('arm64-v8a','linux-musl-arm64'), @('x86_64','linux-musl-x64'))) {
                $raw = & dotnet msbuild $project -nologo "-p:MxuiPlatform=$platform" "-p:MxuiRenderMode=$mode" -p:MxuiHarmonyOSAot=true "-p:OhosAbi=$($abi[0])" -getProperty:PublishAot,NativeLib,OutputType,RuntimeIdentifier,OhosHapProjectDir 2>&1
                Check ($LASTEXITCODE -eq 0) "HarmonyOS AOT evaluation failed: $raw"
                $aotProperties = ($raw -join "`n" | ConvertFrom-Json).Properties
                Check ($aotProperties.PublishAot -eq 'true' -and $aotProperties.NativeLib -eq 'Shared' -and $aotProperties.OutputType -eq 'Library' -and $aotProperties.RuntimeIdentifier -eq $abi[1]) "HarmonyOS $($abi[0]) does not publish a shared NativeAOT library."
                Check ($aotProperties.OhosHapProjectDir.Replace('\','/').EndsWith('/Platforms/HarmonyOS/hap')) 'The HarmonyOS HAP project was not found.'
            }
        }
        if ($platform -in @('iOS','macOS')) {
            Check ($properties.AppBundleManifest.Replace('\','/') -eq "Platforms/$platform/Info.plist") 'Apple SDK did not receive the active platform manifest.'
            Check (@($probe.Items.BundleResource | Where-Object Identity -like '*platform.txt').Count -eq 1) 'Apple native resource is missing or duplicated.'
        }
        if ($platform -eq 'Wasm') {
            $webAsset = @($probe.Items.Content | Where-Object Link -eq 'wwwroot/platform.txt')
            Check ($webAsset.Count -eq 1) 'Wasm platform web resource was not linked.'
            Check ($webAsset[0].ContentRoot.Replace('\','/').EndsWith('/Platforms/Wasm/wwwroot/')) 'Linked Wasm assets must retain their physical content root for development serving.'
            Check (@($probe.Items.Content | Where-Object Link -eq 'wwwroot/index.html').Count -eq 1) 'The Wasm sample has no browser entry page.'
            Check (@($probe.Items.Content | Where-Object Link -eq 'wwwroot/main.js').Count -eq 1) 'The Wasm sample has no runtime bootstrap.'
        }
        Check (@($probe.Items.None | Where-Object { $_.Identity -like '*PlatformStartup.cs' -and $_.CopyToOutputDirectory -eq 'Never' }).Count -eq ($platforms.Count - 1)) 'Inactive platform files must remain visible without being published.'
        $results.Add(@{ Platform=$platform; Mode=$mode; EvaluationPassed=$true })
    }
}
if ($VerifyNet11) {
    $net11Frameworks = @{
        WinForms = 'net11.0-windows'
        WinUI = 'net11.0-windows10.0.19041.0'
        GTK3 = 'net11.0'
        GTK4 = 'net11.0'
        Android = 'net11.0-android'
        iOS = 'net11.0-ios'
        macOS = 'net11.0-macos'
        Wasm = 'net11.0-browser'
        HarmonyOS = 'net11.0'
    }
    foreach ($platform in $platforms) {
        $default = (Probe @("-p:MxuiPlatform=$platform")).Properties
        $net11 = (Probe @("-p:MxuiPlatform=$platform", '-p:MxuiTargetFramework=net11.0')).Properties
        Check ($default.TargetFramework -eq $net11Frameworks[$platform].Replace('net11.0', 'net10.0')) "The default TFM changed for $platform."
        Check ($net11.TargetFramework -eq $net11Frameworks[$platform]) "Unexpected .NET 11 TFM for $platform."
        Check ($net11.ProjectAssetsFile -ne $default.ProjectAssetsFile) "$platform shares a restore cache across frameworks."
        Check ($net11.OutputPath -ne $default.OutputPath) "$platform shares an output directory across frameworks."
        Check ($net11.DefineConstants.Split(';').Contains('NETSTANDARD2_1_OR_GREATER') -eq $default.DefineConstants.Split(';').Contains('NETSTANDARD2_1_OR_GREATER')) "$platform lost the repository compatibility macro on .NET 11."
    }

    $raw = & dotnet msbuild $project -nologo -t:MxuiDescribeTarget -p:MxuiPlatform=WinForms -p:MxuiTargetFramework=net11.0 -p:TargetFramework=net11.0-windows10.0.19041.0 2>&1
    Check ($LASTEXITCODE -eq 0) "WinForms rejected a versioned .NET 11 target: $raw"
    $raw = & dotnet msbuild $project -nologo -t:MxuiDescribeTarget -p:MxuiPlatform=WinForms -p:MxuiTargetFramework=net11.0 -p:TargetFramework=net10.0-windows10.0.19041.0 2>&1
    Check ($LASTEXITCODE -ne 0 -and ($raw -join "`n").Contains('MXUISDK004')) 'WinForms accepted a Windows target for the wrong framework.'
    $raw = & dotnet msbuild $project -nologo -t:MxuiValidateWasmCompilation -p:MxuiPlatform=Wasm -p:MxuiTargetFramework=net11.0 -p:Configuration=Release -p:MxuiWasmCompilation=NativeAotLlvm 2>&1
    Check ($LASTEXITCODE -ne 0 -and ($raw -join "`n").Contains('MXUISDK027')) 'NativeAotLlvm accepted .NET 11 without a matching compiler/runtime.'
}
foreach ($applePlatform in @('iOS','macOS')) {
    $legacy = Probe @("-p:MxuiPlatform=$applePlatform", '-p:ApplicationManifest=custom/Legacy.plist')
    Check ($legacy.Properties.AppBundleManifest -eq 'custom/Legacy.plist') 'Apple manifest compatibility override was lost.'
    $explicit = Probe @("-p:MxuiPlatform=$applePlatform", '-p:ApplicationManifest=custom/Legacy.plist', '-p:AppBundleManifest=custom/Explicit.plist')
    Check ($explicit.Properties.AppBundleManifest -eq 'custom/Explicit.plist') 'Explicit Apple bundle manifest override was lost.'
}
$ide = Probe @('-p:Platform=Android')
Check ($ide.Properties.MxuiPlatform -eq 'Android' -and $ide.Properties.TargetFramework -eq 'net10.0-android') 'VS Platform selection did not select Android.'
[xml]$solutionXml = Get-Content -LiteralPath (Join-Path $repo 'SingleProjectSample.slnx') -Raw
foreach ($target in @('Android','Android-Software','Android-NativeGpu','Android-SkiaSoftware','Android-SkiaGpu')) {
    Check ($null -ne $solutionXml.SelectSingleNode("/Solution/Project/Deploy[@Solution='*|$target']")) "VS F5 must deploy $target before starting its Activity."
}
foreach ($designTime in @('false','true')) {
    $raw = & dotnet msbuild $project -nologo -p:Platform=Android-SkiaGpu -p:BuildingInsideVisualStudio=true -p:ExcludeRestorePackageImports=true "-p:DesignTimeBuild=$designTime" -getProperty:BuildDependsOn,AndroidFragmentType 2>&1
    Check ($LASTEXITCODE -eq 0) 'Could not model missing AndroidX IDE imports.'
    $missing = $raw -join "`n" | ConvertFrom-Json -AsHashtable
    Check ($missing.Properties.AndroidFragmentType -eq 'Android.App.Fragment') 'Fixture unexpectedly imported AndroidX rules.'
    Check (($missing.Properties.BuildDependsOn -eq 'MxuiRestoreIdeBuild') -eq ($designTime -eq 'false')) 'Only the real IDE build should re-evaluate missing package rules.'
}
foreach ($hostPlatform in @('WinForms','WinUI')) {
    foreach ($cpu in @('x64','x86','ARM64')) {
        foreach ($mode in $modes) {
            $target = "$hostPlatform-$cpu-$mode"
            $selected = Probe @("-p:Platform=$target")
            $properties = $selected.Properties
            Check ($properties.Platforms.Split(';').Contains($target)) "Missing VS target $target."
            Check ($properties.MxuiPlatform -eq $hostPlatform -and $properties.MxuiRenderMode -eq $mode) "VS selected the wrong host or renderer for $target."
            Check ($properties.PlatformTarget -eq $cpu -and $properties.RuntimeIdentifier -eq "win-$($cpu.ToLowerInvariant())") "CPU/RID mismatch for $target."
            Check ($paths.Add($properties.MSBuildProjectExtensionsPath)) "CPU restore paths collide for $target."
            Check (@($selected.Items.ProjectReference | Where-Object Source -like '*.Skia/*').Count -eq $(if ($mode.StartsWith('Skia')) { 1 } else { 0 })) "Renderer references leaked for $target."
        }
    }
}
# Assets add transitive references after evaluation; these also need isolation.
$raw = & dotnet msbuild $project -nologo -p:Platform=WinForms-x64-Software -p:BuildProjectReferences=false -t:AssignProjectConfiguration -getItem:ProjectReferenceWithConfiguration 2>&1
Check ($LASTEXITCODE -eq 0) 'Could not inspect resolved Gallery references.'
$resolved = $raw -join "`n" | ConvertFrom-Json -AsHashtable
$unmapped = @($resolved.Items.ProjectReferenceWithConfiguration | Where-Object { !$_.SetPlatform })
Check ($unmapped.Count -gt 0) 'Expected unmapped Gallery references.'
Check (@($unmapped | Where-Object { $_.GlobalPropertiesToRemove -notmatch '(^|;)Platform(;|$)' }).Count -eq 0) 'A transitive Gallery reference inherited the application Platform.'
foreach ($target in @('WinForms-x86-SkiaGpu','WinUI-x64-NativeGpu','Android-SkiaGpu','Wasm-SkiaSoftware','Wasm-SkiaGpu')) {
    $raw = & dotnet msbuild (Join-Path $repo 'SingleProjectSample.slnx') -nologo -t:SingleProjectSample:MxuiDescribeTarget "-p:Platform=$target" -v:minimal 2>&1
    Check ($LASTEXITCODE -eq 0) "Solution mapping failed for $target."
}
foreach ($platform in @('WinForms','Android','Wasm','HarmonyOS')) {
    $solution = Join-Path $repo 'SingleProjectSample.slnx'
    $raw = & dotnet msbuild $solution -nologo -t:SingleProjectSample:MxuiDescribeTarget "-p:Platform=$platform" -v:minimal 2>&1
    Check ($LASTEXITCODE -eq 0 -and ($raw -join "`n").Contains("Mxui ${platform}:")) "Solution Platform mapping selected the wrong host for $platform."
}
$arm = Probe @('-p:MxuiPlatform=WinUI','-p:RuntimeIdentifier=win-arm64')
Check ($arm.Properties.PlatformTarget -eq 'ARM64') 'ARM64 RID/CPU selection mismatch.'
$debug = Probe @('-p:MxuiPlatform=WinForms','-p:MxuiEnableHotReload=true','-p:Configuration=Debug')
$release = Probe @('-p:MxuiPlatform=WinForms','-p:MxuiEnableHotReload=true','-p:Configuration=Release')
$aot = Probe @('-p:MxuiPlatform=WinForms','-p:MxuiEnableHotReload=true','-p:PublishAot=true')
Check ($debug.Properties.MSBuildProjectExtensionsPath -ne $release.Properties.MSBuildProjectExtensionsPath) 'Debug and Release restore caches collide.'
Check (@($debug.Items.ProjectReference | Where-Object Source -like '*Mxui.HotReload.csproj').Count -eq 1) 'Debug Hot Reload opt-in was lost.'
Check (@($release.Items.ProjectReference | Where-Object Source -like '*Mxui.HotReload.csproj').Count -eq 0) 'Release includes Hot Reload.'
Check (@($aot.Items.ProjectReference | Where-Object Source -like '*Mxui.HotReload.csproj').Count -eq 0) 'AOT includes Hot Reload.'
foreach ($invalid in @(@('-p:MxuiPlatform=Missing','MXUISDK001'), @('-p:MxuiPlatform=WinForms','-p:MxuiRenderMode=Missing','MXUISDK005'))) {
    $code = $invalid[-1]; $arguments = $invalid[0..($invalid.Count-2)]
    $raw = & dotnet msbuild $project -nologo -t:MxuiDescribeTarget @arguments 2>&1
    Check ($LASTEXITCODE -ne 0 -and ($raw -join "`n").Contains($code)) "Expected $code diagnostic."
}
foreach ($hostPlatform in $platforms | Where-Object { $_ -ne 'Wasm' }) {
    $plain = Probe @("-p:MxuiPlatform=$hostPlatform", '-p:MxuiRenderMode=SkiaGpu')
    $vulkan = Probe @("-p:MxuiPlatform=$hostPlatform", '-p:MxuiRenderMode=SkiaGpu', '-p:MxuiEnableVulkan=true')
    Check ($vulkan.Properties.DefineConstants.Contains('MXUI_RENDER_VULKAN')) 'Vulkan opt-in macro missing.'
    Check (@($vulkan.Items.ProjectReference | Where-Object Source -like '*Render3D.Vulkan*').Count -eq 1) 'Vulkan bridge must match the selected native host.'
    Check ($plain.Properties.MSBuildProjectExtensionsPath -ne $vulkan.Properties.MSBuildProjectExtensionsPath -and $plain.Properties.OutputPath -ne $vulkan.Properties.OutputPath) 'Vulkan opt-in collided with ordinary 2D caches/output.'
}
$raw = & dotnet msbuild $project -nologo -t:MxuiDescribeTarget -p:MxuiPlatform=Wasm -p:MxuiEnableVulkan=true -v:q 2>&1
Check ($LASTEXITCODE -ne 0 -and ($raw -join "`n").Contains('MXUISDK009')) 'Wasm Vulkan needs an explicit unsupported diagnostic.'
foreach ($hostPlatform in @('WinForms','WinUI','GTK3','GTK4','Android','iOS','macOS','Wasm')) {
    $off3d = Probe @("-p:MxuiPlatform=$hostPlatform", '-p:MxuiRenderMode=Software')
    Check (!$off3d.Properties.DefineConstants.Contains('MXUI_RENDER_3D')) "Render3D macro leaked when disabled on $hostPlatform."
    Check (@($off3d.Items.ProjectReference | Where-Object Source -like '*.Render3D.csproj').Count -eq 0) "Render3D bridge leaked when disabled on $hostPlatform."
    $on3d = Probe @("-p:MxuiPlatform=$hostPlatform", '-p:MxuiRenderMode=Software', '-p:MxuiEnableRender3D=true')
    Check ($on3d.Properties.DefineConstants.Contains('MXUI_RENDER_3D')) "Render3D macro missing on $hostPlatform."
    Check (@($on3d.Items.ProjectReference | Where-Object Source -like '*.Render3D.csproj').Count -eq 1) "Render3D bridge missing on $hostPlatform."
    Check (@($on3d.Items.ProjectReference | Where-Object Source -like '*Render3D.Vulkan*').Count -eq 0) "Unexpected Vulkan bridge when only MxuiEnableRender3D is enabled on $hostPlatform."
    if ($hostPlatform -ne 'Wasm') {
        $both = Probe @("-p:MxuiPlatform=$hostPlatform", '-p:MxuiRenderMode=NativeGpu', '-p:MxuiEnableRender3D=true', '-p:MxuiEnableVulkan=true')
        Check ($both.Properties.DefineConstants.Contains('MXUI_RENDER_3D') -and $both.Properties.DefineConstants.Contains('MXUI_RENDER_VULKAN')) "Combined Render3D+Vulkan macros missing on $hostPlatform."
        Check (@($both.Items.ProjectReference | Where-Object Source -like '*Render3D.Vulkan*').Count -eq 1) "Vulkan must take precedence when both MxuiEnableRender3D and MxuiEnableVulkan are enabled on $hostPlatform."
        Check (@($both.Items.ProjectReference | Where-Object Source -like '*.Render3D.csproj').Count -eq 0) "Non-Vulkan Render3D bridge must not duplicate Vulkan on $hostPlatform."
    }
}
$harmonyBoth = Probe @('-p:MxuiPlatform=HarmonyOS', '-p:MxuiRenderMode=NativeGpu', '-p:MxuiEnableRender3D=true', '-p:MxuiEnableVulkan=true')
Check (@($harmonyBoth.Items.ProjectReference | Where-Object Source -like '*Mxui.HarmonyOS.Render3D.Vulkan.csproj').Count -eq 1) 'HarmonyOS Vulkan precedence failed when MxuiEnableRender3D=true.'
foreach ($unsupported3d in @(
    @('-p:MxuiPlatform=LinuxDrm','-p:MxuiRenderMode=Software','-p:MxuiEnableRender3D=true'),
    @('-p:MxuiPlatform=HarmonyOS','-p:MxuiRenderMode=Software','-p:MxuiEnableRender3D=true'),
    @('-p:MxuiPlatform=Wasm','-p:MxuiRenderMode=Dom','-p:MxuiEnableRender3D=true'))) {
    $raw = & dotnet msbuild $project -nologo -t:MxuiDescribeTarget @unsupported3d -v:q 2>&1
    Check ($LASTEXITCODE -ne 0 -and ($raw -join "`n").Contains('MXUISDK043')) "Expected MXUISDK043 for $($unsupported3d -join ' ')."
}
$raw = & dotnet msbuild $project -nologo -t:MxuiDescribeTarget -p:Platform=WinForms-x86-SkiaGpu -p:RuntimeIdentifier=win-x64 -v:q 2>&1
Check ($LASTEXITCODE -ne 0 -and ($raw -join "`n").Contains('MXUISDK008')) 'Conflicting IDE CPU/RID selection needs MXUISDK008.'
# Model NuGet buildTransitive timing: its compiler targets import from the base
# SDK, before the outer Mxui SDK finishes filtering native source items.
$fixture = Join-Path $repo ('Binary/SingleProject/checks/package-timing-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path (Join-Path $fixture 'Platforms/Android'),(Join-Path $fixture 'Views') | Out-Null
$wasmConfigDirectory = (Join-Path $fixture 'wasm-config') + '/'
$raw = & dotnet msbuild $project -nologo -p:Platform=Wasm-Software -p:AssemblyName=RenamedBrowserApp "-p:IntermediateOutputPath=$wasmConfigDirectory" -t:MxuiWasmRuntimeConfig -getProperty:UserRuntimeConfig 2>&1
Check ($LASTEXITCODE -eq 0) 'Wasm default host configuration generation failed.'
$wasmConfigPath = ($raw -join "`n").Trim()
$wasmConfig = Get-Content -LiteralPath $wasmConfigPath -Raw | ConvertFrom-Json -AsHashtable
Check ($wasmConfig.wasmHostProperties.mainAssembly -eq 'RenamedBrowserApp.dll') 'Wasm host must select this application manifest after assembly rename.'
$customConfigPath = Join-Path $fixture 'custom.runtimeconfig.json'
'{"wasmHostProperties":{"mainAssembly":"CustomHost.dll"}}' | Set-Content -LiteralPath $customConfigPath
$customHash = (Get-FileHash -LiteralPath $customConfigPath).Hash
& dotnet msbuild $project -nologo -p:Platform=Wasm-Software "-p:UserRuntimeConfig=$customConfigPath" -t:MxuiWasmRuntimeConfig -v:q
Check ($LASTEXITCODE -eq 0 -and (Get-FileHash -LiteralPath $customConfigPath).Hash -eq $customHash) 'SDK replaced a user-provided Wasm host configuration.'
'<DrawingStack />' | Set-Content -LiteralPath (Join-Path $fixture 'Platforms/Android/Only.mxaml')
'<DrawingStack />' | Set-Content -LiteralPath (Join-Path $fixture 'Views/Shared.mxaml')
"<Project><Import Project='$repo/Build/Mxui.Drawing.Style.targets'/></Project>" | Set-Content -LiteralPath (Join-Path $fixture 'Directory.Build.targets')
"<Project><Import Project='$repo/Source/Tools/Mxui.Sdk/Sdk/Sdk.props'/><PropertyGroup><MxuiEnableDefaultReferences>false</MxuiEnableDefaultReferences></PropertyGroup><Import Project='$repo/Source/Tools/Mxui.Sdk/Sdk/Sdk.targets'/></Project>" | Set-Content -LiteralPath (Join-Path $fixture 'Timing.csproj')
$raw = & dotnet msbuild (Join-Path $fixture 'Timing.csproj') -nologo -p:MxuiPlatform=WinForms '-p:MxuiSourceRoot=' -getItem:Compile,DrawingStyleSource 2>&1
Check ($LASTEXITCODE -eq 0) 'Package compiler import timing evaluation failed.'
$timing = $raw -join "`n" | ConvertFrom-Json -AsHashtable
Check (@($timing.Items.DrawingStyleSource | Where-Object { $_.Identity -like '*Android*' }).Count -eq 0) 'Inactive package-mode markup entered code generation.'
Check (@($timing.Items.Compile | Where-Object { $_.Identity -like '*Android*' }).Count -eq 0) 'Inactive package-mode generated code entered Compile.'
# Isolate VS dependency scheduling: only references outside the solution build;
# design-time evaluation must never build a library or run its targets.
foreach ($kind in @('outside','inside','disabled')) {
    $directory = Join-Path $fixture $kind
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    '<Project><Target Name="Build"><WriteLinesToFile File="$(MSBuildThisFileDirectory)$(MarkerName).marker" Lines="built" /></Target></Project>' | Set-Content -LiteralPath (Join-Path $directory 'Library.proj')
}
$scheduling = @'
<Project>
  <Import Project="SDKROOT/Source/Tools/Mxui.Sdk/Sdk/Sdk.props" />
  <PropertyGroup><MxuiEnableDefaultReferences>false</MxuiEnableDefaultReferences></PropertyGroup>
  <Import Project="SDKROOT/Source/Tools/Mxui.Sdk/Sdk/Sdk.targets" />
  <Target Name="PrepareProjectReferences">
    <ItemGroup>
      <_MSBuildProjectReferenceExistent Include="outside/Library.proj" BuildReference="true" />
      <_MSBuildProjectReferenceExistent Include="inside/Library.proj" BuildReference="true" FullConfiguration="Debug|AnyCPU" />
      <_MSBuildProjectReferenceExistent Include="disabled/Library.proj" BuildReference="false" />
    </ItemGroup>
  </Target>
</Project>
'@
$scheduleProject = Join-Path $fixture 'Scheduling.csproj'
$scheduling.Replace('SDKROOT', $repo) | Set-Content -LiteralPath $scheduleProject
foreach ($context in @(@('runtime','true','false'),@('design','true','true'),@('cli','false','false'))) {
    & dotnet msbuild $scheduleProject -nologo -t:MxuiBuildExternalProjectReferences -p:BuildingProject=true "-p:MarkerName=$($context[0])" "-p:BuildingInsideVisualStudio=$($context[1])" "-p:DesignTimeBuild=$($context[2])" -v:q
    Check ($LASTEXITCODE -eq 0) "VS external reference scheduling failed in $($context[0])."
}
Check (Test-Path -LiteralPath (Join-Path $fixture 'outside/runtime.marker')) 'VS skipped its out-of-solution library.'
Check (@(Get-ChildItem -LiteralPath $fixture -Recurse -Filter '*.marker').Count -eq 1) 'VS rebuilt a solution-owned/disabled reference, or ran a build during design-time/CLI evaluation.'
if ($BuildSamples) {
    foreach ($platform in @('WinForms','Android')) {
        & dotnet restore $project "-p:MxuiPlatform=$platform" -p:NuGetAudit=false --ignore-failed-sources -m:1 -nr:false -v:q
        Check ($LASTEXITCODE -eq 0) "$platform restore failed."
        $arguments = @('build',$project,'--no-restore',"-p:MxuiPlatform=$platform",'-p:NuGetAudit=false','-m:1','-nr:false','-v:q')
        if ($CompilerCommand) { $arguments += @('-p:BuildProjectReferences=false',"-p:DrawingStyleCompilerCommand=$CompilerCommand") }
        & dotnet @arguments
        Check ($LASTEXITCODE -eq 0) "$platform full sample build failed."
    }
}
$output = Join-Path $repo 'Binary/SingleProject/checks'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'sdk-matrix.json')
Write-Output "Passed $($results.Count) host/mode and 24 VS CPU/mode evaluations, transitive Gallery reference isolation, solution mappings, resources, Debug/Release/AOT references and diagnostic checks."
