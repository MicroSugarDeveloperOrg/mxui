param(
    [string]$Package,
    [switch]$BuildWinForms,
    [string]$ScratchRoot,
    [switch]$BuildNaming,
    [ValidateSet('WinForms', 'GTK3', 'GTK4')]
    [string[]]$NamingBuildPlatforms = @('WinForms', 'GTK3'),
    [string]$NamingMxuiVersion = '0.1.0-preview.3'
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if (!$Package) { $templateVersion = ([xml](Get-Content -LiteralPath "$PSScriptRoot/Mxui.Templates.csproj" -Raw)).Project.PropertyGroup.Version.InnerText; $Package = Join-Path $repo "Binary/packages/MicroSugar.Mxui.Templates.$templateVersion.nupkg" }
if (!$ScratchRoot) { $ScratchRoot = Join-Path $repo 'Binary/ide/checks/templates' }
$run = Join-Path $ScratchRoot ('run-' + [Guid]::NewGuid().ToString('N'))
$hive = Join-Path $run 'hive'
New-Item -ItemType Directory -Force -Path $run | Out-Null
$results = [Collections.Generic.List[object]]::new()
function Invoke-Template([string[]]$Arguments) {
    $output = & dotnet new @Arguments --debug:custom-hive $hive 2>&1
    if ($LASTEXITCODE -ne 0) { throw ($output -join "`n") }
    return $output
}
function Test-MultiProjectVersions {
    . (Join-Path $repo 'Scripts/verification/preview-packages.ps1')
    $release = @{ packageVersion = '1.0.0-rc.2'; extensionsVersion = '1.0.0-rc.2' }
    $root = Join-Path $run 'versions'
    $hive = Join-Path $root 'hive'
    $feed = Join-Path $root 'feed'
    $null = New-Item -ItemType Directory -Path $feed
    # Match a standalone consumer outside the repository central package hierarchy.
    Set-Content "$root/Directory.Packages.props" "<Project />"
    [IO.Compression.ZipFile]::ExtractToDirectory([IO.Path]::GetFullPath($Package), "$root/template")
    $app = "$root/template/content/app"
    Set-PreviewMultiProjectDefaults "$app/Directory.Build.props" $release
    $null = Invoke-Template @('install', $app)
    $null = Invoke-Template @('mxui.multi', '-n', 'Versions', '--platform', 'linuxdrm', '--mxui-version', $release.packageVersion, '-o', "$root/app")
    $expected = @{
        'Mxui.Controls' = $release.packageVersion
        'Mxui.DrawControls.Styles' = $release.packageVersion
        'MicroSugar.Mxui.Drawing.Style.Compiler' = $release.packageVersion
        'Mxui.Linux.Drm' = $release.extensionsVersion
    }
    foreach ($id in $expected.Keys) {
        $version = $expected[$id]
        $zip = [IO.Compression.ZipFile]::Open("$feed/$id.$version.nupkg", 'Create')
        try {
            $writer = [IO.StreamWriter]::new($zip.CreateEntry("$id.nuspec").Open())
            try { $writer.Write("<package><metadata><id>$id</id><version>$version</version><authors>Test</authors><description>Restore fixture</description></metadata></package>") }
            finally { $writer.Dispose() }
            $null = $zip.CreateEntry('lib/net10.0/_._')
        } finally { $zip.Dispose() }
    }
    & dotnet restore "$root/app/Versions.LinuxDrm" --source $feed --packages "$root/cache" -p:Configuration=Release -p:IsAotCompatible=false -p:NuGetAudit=false -warnaserror
    if ($LASTEXITCODE) { throw 'LinuxDrm template restore failed.' }
    $actual = foreach ($file in Get-ChildItem "$root/app" -Recurse -Filter project.assets.json) {
        (Get-Content $file.FullName -Raw | ConvertFrom-Json -AsHashtable).libraries.Keys
    }
    foreach ($id in $expected.Keys) {
        $key = "$id/$($expected[$id])"
        if ($actual -notcontains $key) { throw "Missing $key in restored libraries: $actual" }
        Write-Host "Resolved $key"
    }
}
Test-MultiProjectVersions

$null = Invoke-Template @('install', [IO.Path]::GetFullPath($Package))
$platforms = [ordered]@{ winforms='WinForms'; winui='WinUI'; gtk='GTK'; gtk4='GTK4'; android='Android'; ios='iOS'; macos='macOS'; wasm='Wasm' }
# HarmonyOS is generated on request only; 'all' leaves it out.
$selectable = $platforms + [ordered]@{ harmonyos='HarmonyOS' }
# The default is the platform of the computer that creates the application.
$currentHost = if ($IsWindows) { 'WinForms' } elseif ($IsMacOS) { 'macOS' } else { 'GTK3' }
foreach ($kind in 'single','multi') {
    $standard = @('WinForms','WinUI','GTK3','GTK4','Android','iOS','macOS','Wasm')
    foreach ($case in @(
        @{ Key='default'; Options=@(); Hosts=@($currentHost) },
        @{ Key='mixed'; Options=@('current','wasm','harmonyos'); Hosts=@($currentHost,'Wasm','HarmonyOS') },
        @{ Key='gtk'; Options=@('gtk'); Hosts=@('GTK3') },
        @{ Key='pair'; Options=@('gtk','gtk4'); Hosts=@('GTK3','GTK4') },
        @{ Key='all'; Options=@('all'); Hosts=$standard },
        @{ Key='drm'; Options=@('linuxdrm'); Hosts=@('LinuxDrm') },
        @{ Key='harmony'; Options=@('harmonyos'); Hosts=@('HarmonyOS') }
    )) {
        $directory = Join-Path $run "$kind-$($case.Key)"
        $options = @("mxui.$kind", '-n', 'Matrix', '-o', $directory)
        foreach ($value in $case.Options) { $options += @('--platform', $value) }
        $null = Invoke-Template $options
        [xml]$xml = Get-Content (Join-Path $directory Matrix.slnx) -Raw
        $names = @($xml.Solution.Configurations.Platform.Name)
        foreach ($entry in $xml.Solution.Project) {
            if (!(Test-Path (Join-Path $directory $entry.Path))) { throw "Missing $($entry.Path)" }
        }
        if ($kind -eq 'single') {
            $folders = @(Get-ChildItem (Join-Path $directory Platforms) -Directory -Name)
            $expected = foreach ($id in $case.Hosts) {
                $id; "$id-Software"; if ($id -eq "LinuxDrm") { continue }; "$id-NativeGpu"
                if ($id -ne 'HarmonyOS') { "$id-SkiaSoftware"; "$id-SkiaGpu" }
                if ($id -eq 'Wasm') { 'Wasm-Dom' }
            }
            [xml]$props = Get-Content (Join-Path $directory Mxui.Platform.props) -Raw
            $declared = @($props.Project.PropertyGroup.MxuiPlatforms | Where-Object { $_ -match ';[a-zA-Z0-9]+$' } | ForEach-Object { $_.Split(';')[-1] })
            if (Compare-Object $case.Hosts $declared -CaseSensitive) { throw "Wrong MxuiPlatforms in $directory" }
        } else {
            $folders = @(Get-ChildItem $directory -Directory -Name -Filter 'Matrix.*' | Where-Object { $_ -ne 'Matrix.Shared' } | ForEach-Object { $_.Substring(7) -replace '^GTK$', 'GTK3' })
            $expected = @('Any CPU') + $case.Hosts
        }
        if (Compare-Object $case.Hosts $folders -CaseSensitive) { throw "Unexpected hosts in $directory" }
        if (Compare-Object $expected $names -CaseSensitive) { throw "Wrong platforms in $directory ($names)" }
        $results.Add(@{ Kind='selection'; Template=$kind; Selection=$case.Key; Passed=$true })
    }
}

foreach ($platform in $selectable.Keys) {
    $name = 'Created' + $selectable[$platform]
    $directory = Join-Path $run $name
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $null = Invoke-Template @('mxui.app', '--platform', $platform, '--name', $name, '--output', $directory)
    [xml]$solution = Get-Content -LiteralPath (Join-Path $directory "$name.slnx") -Raw
    if (@($solution.Solution.Project).Count -ne 2) { throw 'Template must contain the shared project plus one selected host.' }
    foreach ($project in $solution.Solution.Project) {
        $file = Join-Path $directory $project.Path
        if (!(Test-Path -LiteralPath $file)) { throw "Broken solution project path: $file" }
        [xml]$xml = Get-Content -LiteralPath $file -Raw
        if ($xml.InnerXml.Contains('MxuiProject') -or $xml.InnerXml.Contains('MxuiVersionParameter')) { throw 'Unexpanded project template token.' }
        foreach ($reference in $xml.Project.ItemGroup.ProjectReference | Where-Object { $_ -and $_.Include.StartsWith('$(MxuiSourceRoot)') }) {
            $referencePath = $reference.Include.Replace('$(MxuiSourceRoot)', $repo)
            if (!(Test-Path -LiteralPath $referencePath)) { throw "Unknown framework project reference: $referencePath" }
        }
    }
    $app = [IO.File]::ReadAllText((Join-Path $directory "$name.Shared/App.cs"))
    if (!$app.Contains(': MxuiApplication') -or !$app.Contains('#if MXUI_HOT_RELOAD') -or !$app.Contains('UseHotReload()')) { throw 'App creation damaged the API name or Debug guards.' }
    if ((Test-Path -LiteralPath (Join-Path $directory "$name.HarmonyOS")) -ne ($platform -eq 'harmonyos')) { throw "Wrong HarmonyOS host for $platform." }
    $results.Add(@{ Kind='project'; Platform=$platform; Milliseconds=$timer.Elapsed.TotalMilliseconds; Passed=$true })
}
$appRoot = Join-Path $run 'CreatedWinForms'
$shared = Join-Path $appRoot 'CreatedWinForms.Shared'
$project = Join-Path $shared 'CreatedWinForms.Shared.csproj'
$envBefore = $env:MXUI_SOURCE_ROOT
try {
    $env:MXUI_SOURCE_ROOT = $repo
    foreach ($kind in @('usercontrol','styles','css','resources','theme')) {
        $name = 'Custom' + $kind
        $arguments = @(('mxui.'+$kind), '--name', $name, '--output', (Join-Path $shared 'Views'))
        if ($kind -eq 'usercontrol') { $arguments += @('--namespace', 'CreatedWinForms.Views') }
        $null = Invoke-Template $arguments
        $extension = if ($kind -eq 'css') { '.mxcss' } else { '.mxaml' }
        if (!(Test-Path -LiteralPath (Join-Path $shared "Views/$name$extension"))) { throw 'Missing named item.' }
        if ($kind -eq 'usercontrol') {
            $text = [IO.File]::ReadAllText((Join-Path $shared "Views/$name.cs"))
            if (!$text.Contains('namespace CreatedWinForms.Views;') -or !$text.Contains('class Customusercontrol')) { throw 'Code-behind name or namespace mismatch.' }
        }
        $results.Add(@{ Kind='item'; Template=$kind; Passed=$true })
    }
    # Default names, binding to the restored SDK project and overwrite refusal.
    if ($BuildWinForms) {
        $compiler = (& dotnet msbuild (Join-Path $repo 'Source/Tools/Mxui.Drawing.Css.Compiler/Mxui.Drawing.Css.Compiler.csproj') -getProperty:TargetPath -v:q).Trim()
        $compilerArguments = @()
        if (Test-Path -LiteralPath $compiler) {
            # Reuse the built compiler instead of overwriting a DLL loaded by
            # an existing debugger/watch session while checking Release guards.
            $compilerArguments = @('-p:MxuiStyleCompilerBatching=true', ('-p:DrawingStyleCompilerCommand=dotnet "' + $compiler + '"'))
        }
        & dotnet build (Join-Path $appRoot 'CreatedWinForms.WinForms/CreatedWinForms.WinForms.csproj') @compilerArguments -p:NuGetAudit=false --ignore-failed-sources -v:q -m:1 *> (Join-Path $run 'build-debug.log')
        if ($LASTEXITCODE -ne 0) { throw "Generated WinForms build failed: $run/build-debug.log" }
        $results.Add(@{ Kind='build'; Configuration='Debug'; Passed=$true })
        & dotnet build (Join-Path $appRoot 'CreatedWinForms.WinForms/CreatedWinForms.WinForms.csproj') @compilerArguments -c Release -p:NuGetAudit=false --ignore-failed-sources -v:q -m:1 *> (Join-Path $run 'build-release.log')
        if ($LASTEXITCODE -ne 0) { throw "Generated Release build failed: $run/build-release.log" }
        if (Get-ChildItem (Join-Path $shared 'bin/Release') -Recurse -Filter '*HotReload*.dll') { throw 'Hot Reload leaked into Release.' }
        $results.Add(@{ Kind='build'; Configuration='Release'; Passed=$true })
        foreach ($mode in @('Debug','Release','PublishAot','RunAOTCompilation')) {
            $configuration = if ($mode -eq 'Release') { 'Release' } else { 'Debug' }
            $options = @(); if ($mode -in @('PublishAot','RunAOTCompilation')) { $options += "-p:${mode}=true" }
            $raw = & dotnet msbuild $project -nologo "-p:Configuration=$configuration" @options -getProperty:DefineConstants -getItem:ProjectReference
            if ($LASTEXITCODE -ne 0) { throw "Configuration evaluation failed: $mode" }
            $value = $raw | ConvertFrom-Json
            $active = @($value.Items.ProjectReference | Where-Object { $_.Identity -like '*Mxui.HotReload*' }).Count -gt 0
            if ($active -ne ($mode -eq 'Debug') -or $value.Properties.DefineConstants.Contains('MXUI_HOT_RELOAD') -ne $active) { throw "Hot Reload configuration boundary failed: $mode" }
            $results.Add(@{ Kind='boundary'; Configuration=$mode; HotReload=$active; Passed=$true })
        }
    }
    $defaultFolder = Join-Path $shared 'Defaults'; New-Item -ItemType Directory -Path $defaultFolder | Out-Null
    $null = Invoke-Template @('mxui.usercontrol', '--output', $defaultFolder, '--project', $project)
    if (!(Test-Path (Join-Path $defaultFolder 'UserControl.mxaml')) -or !(Test-Path (Join-Path $defaultFolder 'UserControl.cs'))) { throw 'Wrong default filenames.' }
    $expectedNamespace = if ($BuildWinForms) { 'CreatedWinForms' } else { 'MxuiApp' }
    $code = [IO.File]::ReadAllText((Join-Path $defaultFolder 'UserControl.cs'))
    if (!$code.Contains("namespace $expectedNamespace;")) { throw 'Default CLI project namespace binding failed.' }
    $results.Add(@{ Kind='default-names'; Namespace=$expectedNamespace; Passed=$true })
    $before = (Get-FileHash (Join-Path $defaultFolder 'UserControl.cs')).Hash
    & dotnet new mxui.usercontrol --output $defaultFolder --project $project --debug:custom-hive $hive *> (Join-Path $run 'existing-item.log')
    if ($LASTEXITCODE -eq 0 -or (Get-FileHash (Join-Path $defaultFolder 'UserControl.cs')).Hash -ne $before) { throw 'CLI must refuse to overwrite an existing item without --force.' }
    $results.Add(@{ Kind='overwrite-refusal'; Passed=$true })
} finally { $env:MXUI_SOURCE_ROOT = $envBefore }

# Verify identity paths separately from the namespace and bundle identifier forms.
$nameCases = @(
    @{ Name = 'my-app';   Namespace = 'my_app'; PackageStem = 'myapp' },
    @{ Name = 'My-App';   Namespace = 'My_App'; PackageStem = 'myapp' },
    @{ Name = 'my.app';   Namespace = 'my.app'; PackageStem = 'myapp' },
    @{ Name = 'my_app';   Namespace = 'my_app'; PackageStem = 'myapp' },
    @{ Name = 'nohyphen'; Namespace = 'nohyphen'; PackageStem = 'nohyphen' }
)
$namingHosts = @{ WinForms = 'winforms'; GTK3 = 'gtk'; GTK4 = 'gtk4' }
$hostSuffixes = @{ WinForms = 'WinForms'; GTK3 = 'GTK'; GTK4 = 'GTK4' }
$singleItemProject = $null

function Test-NamedProject {
    param([string]$Directory, [hashtable]$NameCase, [string[]]$Suffixes)
    $name = $NameCase.Name
    [xml]$solution = Get-Content -LiteralPath (Join-Path $Directory "$name.slnx") -Raw
    $solutionPaths = @($solution.Solution.Project | ForEach-Object { $_.Path })
    if ($solutionPaths.Count -ne $Suffixes.Count) { throw "Wrong solution project count for $name." }

    foreach ($suffix in $Suffixes) {
        $projectName = if ($suffix) { "$name.$suffix" } else { $name }
        $relativePath = if ($suffix) { "$projectName/$projectName.csproj" } else { "$projectName.csproj" }
        if ($solutionPaths -cnotcontains $relativePath) { throw "Missing solution project path $relativePath." }
        $project = Get-Item -LiteralPath (Join-Path $Directory $relativePath)
        if ($project.Name -cne "$projectName.csproj" -or ($suffix -and $project.Directory.Name -cne $projectName)) {
            throw "Project file or directory casing changed for $relativePath."
        }
        [xml]$xml = Get-Content -LiteralPath $project.FullName -Raw
        $namespace = if ($suffix -and $suffix -ne 'Shared') { "$($NameCase.Namespace).$suffix" } else { $NameCase.Namespace }
        if ($xml.Project.PropertyGroup.RootNamespace -cne $namespace) { throw "Wrong RootNamespace for $relativePath." }
        if ($suffix -and $suffix -ne 'Shared') {
            $sharedReference = "../$name.Shared/$name.Shared.csproj"
            $referencePaths = @($xml.Project.ItemGroup.ProjectReference | ForEach-Object { $_.Include })
            if ($referencePaths -cnotcontains $sharedReference -or !(Test-Path -LiteralPath (Join-Path $project.DirectoryName $sharedReference))) {
                throw "Broken shared ProjectReference from $relativePath."
            }
        }
    }
    $appFile = if ($Suffixes -contains 'Shared') { "$name.Shared/App.cs" } else { 'App.cs' }
    $appCode = Get-Content -LiteralPath (Join-Path $Directory $appFile) -Raw
    if ($appCode -cnotmatch "(?m)^\s*namespace $([regex]::Escape($NameCase.Namespace));") {
        throw "Wrong C# namespace for $name."
    }
}

function Test-HapProject {
    param([string]$Directory, [string]$BundleName)
    $app = Get-Content -LiteralPath (Join-Path $Directory 'AppScope/app.json5') -Raw
    if (!$app.Contains('"bundleName": "' + $BundleName + '"')) { throw "Wrong HarmonyOS bundle name in $Directory." }
    foreach ($file in 'build-profile.json5', 'hvigorfile.ts', 'entry/hvigorfile.ts', 'entry/src/main/module.json5', 'entry/src/main/cpp/CMakeLists.txt',
        'entry/src/main/ets/pages/Index.ets', 'entry/src/main/resources/base/element/color.json', 'entry/src/main/resources/dark/element/color.json',
        'entry/src/main/resources/base/media/app_icon.png', 'AppScope/resources/base/media/app_icon.png') {
        if (!(Test-Path -LiteralPath (Join-Path $Directory $file))) { throw "Missing HarmonyOS file: $file" }
    }
    if ((Get-Content -LiteralPath (Join-Path $Directory 'build-profile.json5') -Raw) -notmatch '"signingConfigs": \[\]') { throw 'The template must not contain signing material.' }
    if (Test-Path -LiteralPath (Join-Path $Directory 'mxui')) { throw 'The host is copied by the build and must not be part of the template.' }
    foreach ($file in Get-ChildItem -LiteralPath $Directory -Recurse -File | Where-Object Extension -NE '.png') {
        $text = Get-Content -LiteralPath $file.FullName -Raw
        if ($text -match 'MxuiProject|MxuiSingleProject|mxuiappidstem|\.\./\.\./\.\./\.\./\.\./') { throw "Unexpanded token or repository path in $($file.FullName)." }
    }
}

function Invoke-NamingBuild {
    param([string]$Path, [string]$Platform, [string]$Log)
    $arguments = @('-c', 'Release', '--disable-build-servers', '-p:UseSharedCompilation=false', '-v:q')
    if ($Platform) { $arguments += "-p:Platform=$Platform" }
    & dotnet build $Path @arguments *> $Log
    if ($LASTEXITCODE -ne 0) { throw "Generated naming build failed. See $Log" }
}

for ($caseIndex = 0; $caseIndex -lt $nameCases.Count; $caseIndex++) {
    $nameCase = $nameCases[$caseIndex]
    $name = $nameCase.Name
    $id = "com.example.$($nameCase.PackageStem)"
    # Windows folder names compare case-insensitively, so separate cases by index.
    $caseRoot = Join-Path $run "name-$caseIndex"
    $singleRoot = Join-Path $caseRoot 'single'
    $allRoot = Join-Path $caseRoot 'all'
    $nameArguments = @('--name', $name, '--mxui-version', $NamingMxuiVersion)
    $null = Invoke-Template (@('mxui.single', '--platform', 'all', '--platform', 'harmonyos', '--output', $singleRoot) + $nameArguments)
    Test-NamedProject -Directory $singleRoot -NameCase $nameCase -Suffixes @('')
    $singleProject = Join-Path $singleRoot "$name.csproj"
    [xml]$singleXml = Get-Content -LiteralPath $singleProject -Raw
    if ($singleXml.Project.PropertyGroup.ApplicationId -cne $id) { throw "Wrong single-project ApplicationId for $name." }
    Test-HapProject (Join-Path $singleRoot 'Platforms/HarmonyOS/hap') $id
    $harmonyRoot = Join-Path $caseRoot 'harmonyos'
    $null = Invoke-Template (@('mxui.app', '--platform', 'harmonyos', '--output', $harmonyRoot) + $nameArguments)
    Test-NamedProject -Directory $harmonyRoot -NameCase $nameCase -Suffixes @('Shared', 'HarmonyOS')
    Test-HapProject (Join-Path $harmonyRoot "$name.HarmonyOS/hap") $id
    $results.Add(@{ Kind='name'; Template='mxui.single'; Name=$name; Namespace=$nameCase.Namespace; ApplicationId=$id; Passed=$true })

    $null = Invoke-Template (@('mxui.app', '--platform', 'all', '--output', $allRoot) + $nameArguments)
    Test-NamedProject -Directory $allRoot -NameCase $nameCase -Suffixes (@('Shared') + @($platforms.Values))
    if (Test-Path -LiteralPath (Join-Path $allRoot "$name.HarmonyOS")) { throw "'all' must not contain HarmonyOS." }
    [xml]$android = Get-Content -LiteralPath (Join-Path $allRoot "$name.Android/$name.Android.csproj") -Raw
    if ($android.Project.PropertyGroup.ApplicationId -cne $id) { throw "Wrong Android ApplicationId for $name." }
    foreach ($hostName in 'iOS', 'macOS') {
        [xml]$plist = Get-Content -LiteralPath (Join-Path $allRoot "$name.$hostName/Info.plist") -Raw
        $bundleId = $plist.SelectSingleNode('/plist/dict/key[.="CFBundleIdentifier"]/following-sibling::*[1]').InnerText
        $expectedId = if ($hostName -eq 'macOS') { "$id.macos" } else { $id }
        if ($bundleId -cne $expectedId) { throw "Wrong $hostName bundle identifier for $name." }
    }
    $runtimeConfig = Get-Content -LiteralPath (Join-Path $allRoot "$name.Wasm/runtimeconfig.template.json") -Raw | ConvertFrom-Json
    if ($runtimeConfig.wasmHostProperties.mainAssembly -cne "$name.Wasm.dll") { throw "Wrong Wasm main assembly for $name." }
    $results.Add(@{ Kind='name'; Template='mxui.app'; Name=$name; Namespace=$nameCase.Namespace; ApplicationId=$id; MacOSBundleId="$id.macos"; Passed=$true })

    if ($BuildNaming) {
        foreach ($platform in $NamingBuildPlatforms) {
            Invoke-NamingBuild (Join-Path $singleRoot "$name.slnx") $platform (Join-Path $caseRoot "single-$platform-solution.log")
            Invoke-NamingBuild $singleProject $platform (Join-Path $caseRoot "single-$platform-project.log")
            $results.Add(@{ Kind='name-build'; Template='mxui.single'; Name=$name; Platform=$platform; Solution=$true; Project=$true })

            $appRoot = Join-Path $caseRoot $platform
            $suffix = $hostSuffixes[$platform]
            $null = Invoke-Template (@('mxui.app', '--platform', $namingHosts[$platform], '--output', $appRoot) + $nameArguments)
            Test-NamedProject -Directory $appRoot -NameCase $nameCase -Suffixes @('Shared', $suffix)
            Invoke-NamingBuild (Join-Path $appRoot "$name.slnx") '' (Join-Path $caseRoot "app-$platform-solution.log")
            Invoke-NamingBuild (Join-Path $appRoot "$name.$suffix/$name.$suffix.csproj") '' (Join-Path $caseRoot "app-$platform-project.log")
            $results.Add(@{ Kind='name-build'; Template='mxui.app'; Name=$name; Platform=$platform; Solution=$true; Project=$true })
        }
    }
    if ($caseIndex -eq 0) { $singleItemProject = $singleProject }
}

$namedItems = Join-Path (Split-Path -Parent $singleItemProject) 'GeneratedItems'
foreach ($kind in 'usercontrol', 'resources', 'css', 'styles', 'theme') {
    $name = "Named$kind"
    $arguments = @("mxui.$kind", '--name', $name, '--output', $namedItems, '--project', $singleItemProject)
    if ($kind -eq 'usercontrol') { $arguments += @('--namespace', 'my_app') }
    $null = Invoke-Template $arguments
    $extension = if ($kind -eq 'css') { '.mxcss' } else { '.mxaml' }
    if (!(Test-Path -LiteralPath (Join-Path $namedItems "$name$extension"))) { throw "Missing $kind item in my-app." }
    if ($kind -eq 'usercontrol') {
        $code = Get-Content -LiteralPath (Join-Path $namedItems "$name.cs") -Raw
        if ($code -cnotmatch '(?m)^\s*namespace my_app;' -or $code -cnotmatch '\bclass Namedusercontrol\b') {
            throw 'Wrong user control type in my-app.'
        }
    }
    $results.Add(@{ Kind='named-item'; Template=$kind; Project='my-app'; Passed=$true })
}


if ($BuildNaming) {
    Invoke-NamingBuild $singleItemProject $NamingBuildPlatforms[0] (Join-Path $run 'named-items-build.log')
    $results.Add(@{ Kind='named-item-build'; Platform=$NamingBuildPlatforms[0]; Project='my-app'; Passed=$true })
}

$results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'results.json') -Encoding utf8
Write-Output "Template checks: $run/results.json"
