# Dot-sourced by verify-preview.ps1; use only generated consumers outside the repository.
. (Join-Path $PSScriptRoot 'preview-wasm.ps1')
if ($Mode -eq 'Dom') { throw 'DOM template consumption is not yet a declared template backend; package-only validation can use -SkipConsumers.' }
$tempDirectory = [IO.Path]::GetTempPath()
if ($IsMacOS) {
    # Use the same path spelling for the project and its NuGet restore graph.
    $canonicalTemp = & /bin/sh -c 'cd -P "$1" && pwd -P' sh $tempDirectory
    if ($LASTEXITCODE -ne 0 -or !$canonicalTemp) { throw 'Could not resolve the macOS temporary directory.' }
    $tempDirectory = $canonicalTemp
}
$consumerRoot = Join-Path $tempDirectory ('mxui-preview-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $consumerRoot -Force | Out-Null
$env:NUGET_PACKAGES = Join-Path $consumerRoot 'package-cache'
$report.consumerRoot = $consumerRoot
@{sdk=@{version=$consumerSdk;allowPrerelease=$false;rollForward='disable'}} | ConvertTo-Json | Set-Content (Join-Path $consumerRoot 'global.json') -Encoding utf8
function Xml-Escape([string]$Text) { [Security.SecurityElement]::Escape($Text) }

$effectiveSdk = (Invoke-DotNet 'consumer-sdk' @('--version') $consumerRoot -Capture).Trim()
if ($effectiveSdk -ne $consumerSdk) { throw "Wrong consumer SDK: $effectiveSdk" }

$requiresWin2D = $Profile -eq 'WinUI' -and $Mode -eq 'NativeGpu'
$previewBuildProperties = @('-p:PublishAot=false','-p:UseSharedCompilation=false','-m:1','-nr:false')
if ($Profile -eq 'Android' -and $ConsumerFramework -eq 'net11.0') {
    $previewBuildProperties += '-p:PublishReadyToRun=false'
} else {
    $previewBuildProperties += '-p:RunAOTCompilation=false'
}

function Set-PreviewMultiFramework([string[]]$Projects) {
    if ($ConsumerFramework -eq 'net10.0') { return }

    foreach ($projectPath in $Projects) {
        [xml]$document = Get-Content -LiteralPath $projectPath -Raw
        foreach ($framework in $document.SelectNodes('//TargetFramework | //TargetFrameworks')) {
            $framework.InnerText = $framework.InnerText -replace 'net10\.0(?=-|;|$)',$ConsumerFramework
        }
        $document.Save($projectPath)
    }
}
function Export-PreviewAppleBundle([string]$Project, [string[]]$Properties, [string]$Publish, [string]$Case) {
    if ($Profile -notin @('macOS','iOS')) { return }

    $arguments = @('msbuild',$Project,'-nologo','-p:Configuration=Release','-getProperty:OutputPath,TargetFramework') + $Properties
    $raw = Invoke-DotNet "$Case-output" $arguments $consumerRoot -Capture
    $output = ($raw.Substring($raw.IndexOf('{')) | ConvertFrom-Json).Properties
    $outputPath = [IO.Path]::GetFullPath($output.OutputPath,(Split-Path $Project))
    $bundles = @(Get-ChildItem -LiteralPath $outputPath -Directory -Filter '*.app')
    if ($bundles.Count -ne 1) { throw "Expected one final $Profile app bundle in $outputPath." }

    $app = Join-Path $Publish $bundles[0].Name
    if ($bundles[0].FullName -ne $app) {
        & /usr/bin/ditto $bundles[0].FullName $app
        if ($LASTEXITCODE -ne 0) { throw "Could not stage the final $Profile app bundle: $app" }
    }
    if ($Profile -eq 'macOS') {
        & /usr/bin/codesign --verify --deep --strict $app
        if ($LASTEXITCODE -ne 0) { throw "Final macOS app bundle signature failed: $app" }
    } else {
        $executable = Join-Path $app ([IO.Path]::GetFileNameWithoutExtension($bundles[0].Name))
        if (!(Test-Path -LiteralPath (Join-Path $app 'Info.plist') -PathType Leaf) -or
            !(Test-Path -LiteralPath $executable -PathType Leaf)) { throw "Incomplete iOS simulator bundle: $app" }
        $architecture = (& /usr/bin/xcrun lipo -archs $executable)
        $lipoExit = $LASTEXITCODE
        $expected = if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64') { 'arm64' } else { 'x86_64' }
        if ($lipoExit -ne 0 -or "$architecture".Trim() -ne $expected) {
            throw "Unexpected architecture in iOS simulator executable: $executable"
        }
    }
    $report.cases += @{name="$Case-$($Profile.ToLowerInvariant())-bundle";status='passed';path=$app}
    Save-Report
}
function Invoke-PreviewDelivery([string]$Project, [string[]]$Properties, [string]$Publish, [string]$Case) {
    if ($Profile -eq 'iOS') {
        # The device publish target requires a developer signing identity. Build
        # and stage the Release simulator bundle using the installed host SDK.
        $architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
        $Properties += "-p:RuntimeIdentifier=iossimulator-$architecture"
        Invoke-DotNet "$Case-simulator" (@('build',$Project,'-c','Release') + $Properties) $consumerRoot
    } else {
        Invoke-DotNet $Case (@('publish',$Project,'-c','Release','-o',$Publish) + $Properties) $consumerRoot
    }
    Export-PreviewAppleBundle $Project $Properties $Publish $Case
}
$thirdPartyFeed = Join-Path $consumerRoot 'third-party-feed'
New-Item -ItemType Directory -Path $thirdPartyFeed -Force | Out-Null
$nugetConfig = @"
<configuration>
  <fallbackPackageFolders><clear/></fallbackPackageFolders>
  <packageSources><clear/><add key="candidate" value="$(Xml-Escape $feed)"/><add key="third-party-fixture" value="$(Xml-Escape $thirdPartyFeed)"/><add key="nuget.org" value="$(Xml-Escape $manifest.publicSource)"/></packageSources>
  <packageSourceMapping>
    <packageSource key="candidate"><package pattern="Mxui.*"/><package pattern="MicroSugar.Mxui.*"/></packageSource>
    <packageSource key="third-party-fixture"><package pattern="Preview.Components"/></packageSource>
    <packageSource key="nuget.org"><package pattern="*"/></packageSource>
  </packageSourceMapping>
</configuration>
"@
$env:RestoreConfigFile = Join-Path $consumerRoot 'NuGet.Config'
$nugetConfig | Set-Content -LiteralPath $env:RestoreConfigFile -Encoding utf8
$fixture = Join-Path $consumerRoot 'ThirdParty'
New-Item -ItemType Directory -Path $fixture -Force | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFrameworks>netstandard2.0;net10.0</TargetFrameworks><LangVersion>latest</LangVersion><PackageId>Preview.Components</PackageId><Version>1.0.0-preview.1</Version><Nullable>enable</Nullable></PropertyGroup><ItemGroup><PackageReference Include="Mxui.DrawControls" Version="$version"/><PackageReference Include="MicroSugar.Mxui.Drawing.Style.Compiler" Version="$version" PrivateAssets="all"/><MxuiResource Include="Palette.mxaml"/><MxuiCompilerMetadata Include="Public.symbols.json"/></ItemGroup></Project>
"@ | Set-Content (Join-Path $fixture 'Preview.Components.csproj') -Encoding utf8
@('using MicroSugar.Mxui.DrawControls;', 'namespace Preview.Components;', 'public class ReleaseBadge : DrawingButton { public override global::System.Type StyleKey => typeof(DrawingButton); public string BadgeText { get; set; } = ""; }') | Set-Content (Join-Path $fixture 'ReleaseBadge.cs') -Encoding utf8
'<ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"><Brush x:Key="preview.accent">#1677ff</Brush></ResourceDictionary>' | Set-Content (Join-Path $fixture 'Palette.mxaml') -Encoding utf8
'{"resourceFactories":{"PreviewFactory":{"type":"global::MicroSugar.Mxui.DrawControls.DrawingControlTheme","factory":"global::Preview.Components.ThemeFactory.Create"}}}' | Set-Content (Join-Path $fixture 'Public.symbols.json') -Encoding utf8
'namespace Preview.Components; public static class ThemeFactory { public static global::MicroSugar.Mxui.DrawControls.DrawingControlTheme Create() => new(typeof(ReleaseBadge)); }' | Set-Content (Join-Path $fixture 'ThemeFactory.cs') -Encoding utf8
Invoke-DotNet 'pack-third-party-fixture' @('pack',(Join-Path $fixture 'Preview.Components.csproj'),'-c','Release','-o',$thirdPartyFeed,'-p:UseSharedCompilation=false','-m:1','-nr:false') $consumerRoot
$hive = Join-Path $consumerRoot 'template-hive'
Invoke-DotNet 'install-template' @('new','install',(Join-Path $feed "MicroSugar.Mxui.Templates.$version.nupkg"),'--debug:custom-hive',$hive) $consumerRoot
$backend = @{Software='software';NativeGpu='nativegpu';SkiaSoftware='skia';SkiaGpu='skiagpu'}[$Mode]
$multiHost = if ($Profile -eq 'GTK3') { 'GTK' } else { $Profile }
$platformArgument = if ($Profile -eq 'GTK3') { 'gtk' } else { $Profile.ToLowerInvariant() }
foreach ($kind in @('single','multi')) {
    $name = "Preview$kind"; $created = Join-Path $consumerRoot $name
    $createArguments = @('new',"mxui.$kind",'-n',$name,'-o',$created,'--backend',$backend,'--debug:custom-hive',$hive)
    $createArguments += @('--platform',$platformArgument)
    Invoke-DotNet ("create-$kind") $createArguments $consumerRoot
    $shared = if ($kind -eq 'single') { $created } else { Join-Path $created "$name.Shared" }
    $uiProject = if ($kind -eq 'single') { Join-Path $created "$name.csproj" } else { Join-Path $shared "$name.Shared.csproj" }
    $project = if ($kind -eq 'single') { $uiProject } else { Join-Path $created "$name.$multiHost/$name.$multiHost.csproj" }
    if ($kind -eq 'multi') { Set-PreviewMultiFramework @($uiProject,$project) }
    [xml]$projectXml = Get-Content $uiProject -Raw
    $group = $projectXml.CreateElement('ItemGroup'); $reference = $projectXml.CreateElement('PackageReference')
    $reference.SetAttribute('Include','Preview.Components'); $reference.SetAttribute('Version','1.0.0-preview.1'); [void]$group.AppendChild($reference); [void]$projectXml.Project.AppendChild($group); $projectXml.Save($uiProject)
    $markup = Join-Path $shared 'Views/MainView.mxaml'
    $markupText = [IO.File]::ReadAllText($markup).Replace('<DrawingUserControl ', '<DrawingUserControl xmlns:fixture="using:Preview.Components" ')
    $markupText = $markupText.Replace('</DrawingStack>','<fixture:ReleaseBadge Classes="preview-badge" BadgeText="Property discovered from a package" Content="Third-party package" /></DrawingStack>')
    [IO.File]::WriteAllText($markup, $markupText)
    $dictionary = '<ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"><ResourceDictionary.MergedDictionaries><ResourceInclude Source="mxuires://Preview.Components/Palette.mxaml"/></ResourceDictionary.MergedDictionaries><FactoryResource x:Key="preview.theme" Factory="PreviewFactory"/></ResourceDictionary>'
    $dictionary | Set-Content (Join-Path $shared 'PackageResources.mxaml') -Encoding utf8
    '.preview-badge { background: #1677ff; }' | Set-Content (Join-Path $shared 'Views/MainView.mxcss') -Encoding utf8
    $appPath=Join-Path $shared 'App.cs'; $appText=[IO.File]::ReadAllText($appPath)
    if(!$appText.Contains('builder.UseAntDesignTheme();')) { throw "Missing application style configuration: $kind" }
    $appText="using MicroSugar.Mxui.DrawControls;`n"+$appText.Replace('builder.UseAntDesignTheme();', "builder.UseAntDesignTheme().UseDrawingStyles(options => options.Register(`"preview.fixture`", _ => global::$name.Views.MainViewStyles.Create()));")
    [IO.File]::WriteAllText($appPath,$appText)

    $properties = $previewBuildProperties
    if ($Profile -eq 'Wasm') { $properties += '-p:WasmStripILAfterAOT=false' }
    if ($kind -eq 'single') { $properties += "-p:MxuiPlatform=$Profile" }
    # The HarmonyOS project of a solution uses Mxui.Sdk too, which takes the framework from this property.
    if ($kind -eq 'single' -or $Profile -eq 'HarmonyOS') { $properties += "-p:MxuiTargetFramework=$ConsumerFramework" }
    if ($Profile -in @('WinForms','WinUI')) {
        $consumerArchitecture = if ($Architecture) { $Architecture } else { 'x64' }
        $properties += "-p:PlatformTarget=$consumerArchitecture"
        if ($kind -eq 'single') { $properties += "-p:MxuiArchitecture=$consumerArchitecture" }
    }
    foreach ($configuration in @('Debug','Release')) {
        Invoke-DotNet ("build-$kind-$configuration") (@('build',$project,'-c',$configuration) + $properties) $consumerRoot
        $raw = Invoke-DotNet ("inspect-$kind-$configuration") (@('msbuild',$project,'-nologo',"-p:Configuration=$configuration",'-getProperty:MxuiVersion,MxuiCompilerVersion,RuntimeIdentifier,PlatformTarget,TargetFramework','-getItem:ProjectReference') + $properties) $consumerRoot -Capture
        $inspection = $raw.Substring($raw.IndexOf('{')) | ConvertFrom-Json
        if ($inspection.Properties.TargetFramework -notmatch ('^' + [regex]::Escape($ConsumerFramework) + '(?:-|$)')) { throw "Wrong consumer target framework: $($inspection.Properties.TargetFramework)" }
        if ($inspection.Properties.MxuiVersion -ne $version -or $inspection.Properties.MxuiCompilerVersion -ne $version) { throw "Generated $kind uses a different framework/compiler version." }
        if ($Profile -in @('WinForms','WinUI') -and ($inspection.Properties.PlatformTarget -ne $consumerArchitecture -or $inspection.Properties.RuntimeIdentifier -ne "win-$consumerArchitecture")) { throw "Wrong consumer architecture: $kind" }
        foreach ($projectReference in $inspection.Items.ProjectReference) { [void](Get-PreviewRelativePath $created $projectReference.FullPath) }
        $assets = @(Get-ChildItem $created -Recurse -Filter 'project.assets.json')
        if (!$assets.Count) { throw "No restored assets for $kind." }
        $hasWin2D = $false
        foreach ($asset in $assets) {
            $assetText = [IO.File]::ReadAllText($asset.FullName)
            $restore = $assetText | ConvertFrom-Json -AsHashtable
            if ($requiresWin2D -and $restore.libraries.Contains("Mxui.WinUI.Render.Win2D/$version") -and
                $restore.libraries.Contains("Mxui.Render.Win2D/$version")) {
                $hasWin2D = $true
            }
            foreach ($packageFolder in $restore.packageFolders.Keys) {
                if ([IO.Path]::GetFullPath($packageFolder).TrimEnd('\','/') -ne [IO.Path]::GetFullPath($env:NUGET_PACKAGES).TrimEnd('\','/')) { throw "Unexpected consumer package cache: $packageFolder" }
            }
            foreach ($library in $restore.libraries.GetEnumerator()) {
                if ($library.Value.type -eq 'project') {
                    $projectFolder = Split-Path $restore.project.restore.projectPath
                    [void](Get-PreviewRelativePath $created (Join-Path $projectFolder $library.Value.path))
                }
                if ($library.Value.type -eq 'package' -and $library.Key -match '^(Mxui\.|MicroSugar\.Mxui\.)' -and
                    $library.Key -cne ($library.Key.Split('/')[0] + '/' + (Get-PreviewPackageVersion $library.Key.Split('/')[0] $version))) { throw "Unexpected framework package version: $($library.Key)" }
            }
        }
        if ($requiresWin2D -and !$hasWin2D) { throw "Missing package references for WinUI NativeGpu: $kind" }
    }
    $generated = @(Get-ChildItem $created -Recurse -Filter '*MainView*.g.cs')
    if (!$generated.Count) { throw "No generated MXAML factory: $kind" }
    $generatedText=($generated | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
    if(!$generatedText.Contains('global::Preview.Components.ReleaseBadge') -or !$generatedText.Contains('.BadgeText = ')) { throw "Third-party control/property missing from generated factory: $kind" }

    $resourceCode = @(Get-ChildItem $created -Recurse -Filter '*PackageResources*.g.cs')
    if (!$resourceCode.Count) { throw "No generated package resource dictionary: $kind" }
    foreach ($resourceFile in $resourceCode) {
        $code = [IO.File]::ReadAllText($resourceFile.FullName)
        if (!$code.Contains('preview.accent') -or !$code.Contains('Preview.Components.ThemeFactory.Create')) { throw "Package resource/metadata imports did not resolve: $kind" }
    }
    $before = @{}; foreach ($file in $generated) { $before[$file.FullName] = $file.LastWriteTimeUtc }
    Invoke-DotNet ("incremental-$kind") (@('build',$project,'-c','Debug','--no-restore') + $properties) $consumerRoot
    foreach ($path in $before.Keys) { if ((Get-Item $path).LastWriteTimeUtc -ne $before[$path]) { throw "Unchanged markup regenerated: $path" } }
    Invoke-DotNet ("clean-$kind") (@('clean',$project,'-c','Debug') + $properties) $consumerRoot
    Invoke-DotNet ("rebuild-$kind") (@('build',$project,'-c','Debug') + $properties) $consumerRoot
    $publish = Join-Path $consumerRoot "$name-publish"
    Invoke-PreviewDelivery $project $properties $publish "publish-$kind"
    if (Get-ChildItem $publish -Recurse -File | Where-Object Name -Match '^(Mxui\.HotReload|Microsoft\.CodeAnalysis.*)\.dll$') { throw "Development tooling leaked into Release publish: $kind" }
    if ($requiresWin2D) {
        foreach ($assembly in @('Mxui.WinUI.Render.Win2D.dll','Mxui.Render.Win2D.dll')) {
            if (!(Test-Path -LiteralPath (Join-Path $publish $assembly) -PathType Leaf)) {
                throw "Missing published WinUI NativeGpu assembly: $kind / $assembly"
            }
        }
    }
    if ($Profile -eq 'WinUI') {
        $applicationName=if($kind -eq 'single'){$name}else{"$name.WinUI"}
        $pri=Join-Path $publish "$applicationName.pri"
        if(!(Test-Path -LiteralPath $pri) -or (Get-Item -LiteralPath $pri).Length -eq 0){throw "Missing WinUI application PRI in publish: $kind"}
        $report.cases += @{name="winui-publish-$kind";status='passed';applicationPri=[IO.Path]::GetFileName($pri);sha256=(Get-FileHash $pri -Algorithm SHA256).Hash.ToLowerInvariant()}; Save-Report
    }
    if ($Profile -eq 'Wasm') {
        $webCheck=Test-PreviewWasmPublish $publish $Mode
        $report.cases += @{name="wasm-publish-$kind";status='passed';checks=$webCheck}; Save-Report
    }
    $originalProject = [IO.File]::ReadAllText($uiProject)
    foreach ($automatic in @('true','false')) {
        [IO.File]::WriteAllText($uiProject, $originalProject.Replace('</Project>', "<PropertyGroup><MxuiAutoCollectIndexes>$automatic</MxuiAutoCollectIndexes></PropertyGroup></Project>"))
        $rawIndexes = Invoke-DotNet ("indexes-$kind-$automatic") (@('msbuild',$uiProject,'-nologo','-getItem:MxuiResourceIndex,MxuiCompilerMetadataIndex') + $properties) $consumerRoot -Capture
        $indexes = $rawIndexes.Substring($rawIndexes.IndexOf('{')) | ConvertFrom-Json
        foreach ($indexKind in @('MxuiResourceIndex','MxuiCompilerMetadataIndex')) {
            $paths = @($indexes.Items.$indexKind | ForEach-Object { $_.Identity.Replace('\','/') } | Where-Object { $_ -match '/preview.components/' })
            if ($automatic -eq 'true') {
                if ($paths.Count -ne 1 -or $paths[0] -notmatch '/buildTransitive/net10\.0/') { throw "Wrong selected package TFM/index: $kind / $indexKind" }
            } elseif ($paths.Count -ne 0) { throw "Automatic index opt-out ignored: $kind / $indexKind" }
        }
    }
    [IO.File]::WriteAllText($uiProject, $originalProject)
    $report.cases += @{name="pure-package-$kind";status='passed';sourceReferences=$false;thirdPartyPackage=$true;mxamlAndMxcss=$true;packageResourceAndMetadataIndexes=$true;applicationStylesRegistered=$true;debugAndRelease=$true;incrementalAndClean=$true;aot=$false;deviceRun=$false}
    Save-Report
}

. (Join-Path $PSScriptRoot 'preview-csharp-markup.ps1')
