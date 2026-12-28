# The 3D cases consume a single validated producer feed, without ProjectReference.
function Get-Preview3DBackends([string]$Platform) {
    switch ($Platform) {
        WinForms { 'D3D11','OpenGL' }
        WinUI { 'D3D11' }
        GTK3 { 'OpenGL' }
        GTK4 { 'OpenGL' }
        Android { 'OpenGL' }
        macOS { 'Metal' }
        iOS { 'Metal' }
        Wasm { 'WebGL2' }
        default { throw "Unknown platform $Platform" }
    }
}

function New-Preview3DProject($root, $platform, $backend, $framework, $arch, $version) {
    if ($backend -notin @(Get-Preview3DBackends $platform)) { throw "Unsupported 3D case $platform/$backend" }
    $templates = Join-Path $PSScriptRoot 'preview-3d'
    $bridge = if ($platform -eq 'GTK3') { 'GTK' } else { $platform }
    $startup = switch ($platform) { macOS { 'MacOS' } iOS { 'IOS' } default { $bridge } }
    $refs = @("Mxui.Controls","Mxui.$bridge.Render","Mxui.$bridge.Render3D")
    $imports = ''
    $register = 'builder.UseRender3D();'
    if ($platform -eq 'WinForms' -and $backend -eq 'OpenGL') {
        $register = 'builder.UseRender3D(new Render3DBackendRegistration("Probe:WGL", _ => new NativeRender3DRenderer(), _ => new WinFormsGlSurfaceHost()));'
    }

    $sdk = 'Microsoft.NET.Sdk'
    $symbol = 'DESKTOP'
    $properties = ''
    $extra = ''
    $identifier = 'org.mxui.probe.p' + [guid]::NewGuid().ToString('N')
    switch ($platform) {
        WinForms {
            $framework += '-windows10.0.19041.0'
            # Same opt-in as Source/Samples/Sample/Sample.WinForms.Aot: Mxui supports WinForms NativeAOT.
            $properties = "<UseWindowsForms>true</UseWindowsForms><RuntimeIdentifier>win-$arch</RuntimeIdentifier><_SuppressWinFormsTrimError>true</_SuppressWinFormsTrimError>"
        }
        WinUI {
            $symbol = 'WINUI'
            $framework += '-windows10.0.19041.0'
            $refs += 'Mxui.WinUI.Render.Win2D'
            $properties = @"
    <UseWinUI>true</UseWinUI><WinUISDKReferences>false</WinUISDKReferences>
    <WindowsPackageType>None</WindowsPackageType><WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>
    <RuntimeIdentifier>win-$arch</RuntimeIdentifier><PlatformTarget>$arch</PlatformTarget>
    <ApplicationManifest>app.manifest</ApplicationManifest>
"@
            $extra = '<PackageReference Include="Microsoft.WindowsAppSDK" Version="2.5.1"/><PackageReference Include="Microsoft.Windows.SDK.BuildTools" Version="10.0.28000.2705"/>'
            Copy-Item "$templates/app.manifest" $root
            '<Application x:Class="Probe.App" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"/>' | Set-Content "$root/App.xaml"
        }
        Android {
            $symbol = 'ANDROID'
            $framework += '-android'
            $properties = "<ApplicationId>$identifier</ApplicationId><SupportedOSPlatformVersion>26</SupportedOSPlatformVersion><AndroidPackageFormats>apk</AndroidPackageFormats>"
        }
        { $_ -in 'iOS','macOS' } {
            $framework += '-' + $platform.ToLowerInvariant()
            (Get-Content "$templates/$platform.plist" -Raw).Replace('@Identifier@', $identifier) | Set-Content "$root/Info.plist"
            if ($platform -eq 'iOS') {
                $symbol = 'IOS'
                $properties = "<RuntimeIdentifier>iossimulator-$arch</RuntimeIdentifier><SupportedOSPlatformVersion>15.0</SupportedOSPlatformVersion>"
                Copy-Item "$templates/iOS.cs.in" "$root/iOS.cs"
            } else {
                $properties = "<RuntimeIdentifier>osx-$arch</RuntimeIdentifier><SupportedOSPlatformVersion>14.0</SupportedOSPlatformVersion>"
            }
        }
        Wasm {
            $symbol = 'WASM'
            $sdk += '.WebAssembly'
            $framework += '-browser'
            New-Item -ItemType Directory "$root/wwwroot" | Out-Null
            '<!doctype html><meta charset="utf-8"><body style="margin:0"><script type="module" src="main.js"></script></body>' | Set-Content "$root/wwwroot/index.html"
            "import { dotnet } from './_framework/dotnet.js'; await dotnet.run();" | Set-Content "$root/wwwroot/main.js"
        }
    }

    Copy-Item "$templates/Scene.cs.in" "$root/Scene.cs"
    (Get-Content "$templates/Entry.cs.in" -Raw).Replace('@Bridge@',$bridge).Replace('@Platform@',$startup).Replace('@Imports@',$imports).Replace('@Register@',$register) | Set-Content "$root/Entry.cs"
    $references = $refs | ForEach-Object { '<PackageReference Include="' + $_ + '" Version="[' + (Get-PreviewPackageVersion $_ $version) + ']"/>' }
    @"
<Project Sdk="$sdk">
  <PropertyGroup>
    <TargetFramework>$framework</TargetFramework><OutputType>Exe</OutputType>
    <Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <DefineConstants>`$(DefineConstants);$symbol</DefineConstants>
    $properties
  </PropertyGroup>
  <ItemGroup>$references $extra</ItemGroup>
</Project>
"@ | Set-Content "$root/Probe.csproj"
    'global using System; global using System.Collections.Generic; global using System.Threading.Tasks;' | Set-Content "$root/Global.cs"
    return $identifier
}

function Invoke-Preview3D {
    if ($ThreeDBackend -notin @(Get-Preview3DBackends $Profile)) { throw "Unsupported 3D case $Profile/$ThreeDBackend" }
    if ($ThreeDAot -and $Profile -notin 'WinForms','WinUI','GTK3','GTK4','macOS') { throw "Unsupported NativeAOT platform $Profile" }
    $root = Join-Path $run ("3d-$ThreeDBackend-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $root | Out-Null
    $result = [ordered]@{profile=$Profile;backend=$ThreeDBackend;sourceCommit=$report.sourceCommit;framework=$ConsumerFramework;nativeAot=[bool]$ThreeDAot;feedSha256=$report.feedSha256;status='failed'}
    Write-Host "3D result directory $root"
    try {
        $identifier = New-Preview3DProject $root $Profile $ThreeDBackend $ConsumerFramework $Architecture $version
        $env:NUGET_PACKAGES = Join-Path $root 'obj/nuget-cache'
        $env:RestoreConfigFile = Join-Path $root 'NuGet.Config'
        @{sdk=@{version=$consumerSdk;rollForward='disable'}} | ConvertTo-Json | Set-Content "$root/global.json"
        @"
<configuration>
  <fallbackPackageFolders><clear/></fallbackPackageFolders>
  <packageSources><clear/><add key="candidate" value="$([Security.SecurityElement]::Escape($feed))"/><add key="public" value="$([Security.SecurityElement]::Escape($manifest.publicSource))"/></packageSources>
  <packageSourceMapping>
    <packageSource key="candidate"><package pattern="Mxui.*"/><package pattern="MicroSugar.Mxui.*"/></packageSource>
    <packageSource key="public"><package pattern="*"/></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content $env:RestoreConfigFile
        Push-Location $root
        try {
            $target = if ($Profile -in 'Wasm','Android') { 'publish' } else { 'build' }
            $arguments = @($target,'Probe.csproj','-c','Release','-m:1','-nr:false','-p:UseSharedCompilation=false')
            if ($ThreeDAot) { $arguments += '-p:PublishAot=true'; $arguments[0]='publish' }
            & dotnet @arguments *> build.log
            if ($LASTEXITCODE) { throw "Build failed. See $root/build.log" }
            $python = if ($IsWindows) { 'python' } else { 'python3' }
            & $python (Join-Path $PSScriptRoot 'preview-3d/readback.py') $Profile $ThreeDBackend $identifier *> readback.log
            $code = $LASTEXITCODE
            Get-Content readback.log | Out-Host
            if ($code -or !(Test-Path frame.png)) { throw "Frame verification failed. See $root/readback.log" }
            $result.status = 'passed'
            $result.frameSha256 = (Get-FileHash frame.png).Hash
            return 0
        } finally { Pop-Location }
    } finally { $result | ConvertTo-Json | Set-Content "$root/result.json" }
}
