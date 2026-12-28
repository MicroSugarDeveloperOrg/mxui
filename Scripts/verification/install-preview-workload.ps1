#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Profile,
    [Parameter(Mandatory)][ValidateSet('net10.0','net11.0')][string]$Framework
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'preview-sdk.ps1')
$workload = @{Android='android';iOS='ios';macOS='macos';Wasm='wasm-tools'}[$Profile]
if (!$workload) { return }
$manifest = Get-Content (Join-Path $PSScriptRoot '../../Build/Release/preview.json') -Raw | ConvertFrom-Json
$minimum = if ($Framework -eq 'net10.0') { $manifest.dotnet10ConsumerSdk } else { $manifest.dotnetSdk }
$Sdk = Resolve-PreviewSdk $minimum $manifest.sdkRollForward

$toolchain = Join-Path ([IO.Path]::GetTempPath()) "mxui-preview-workload-$Sdk"
New-Item -ItemType Directory -Path $toolchain -Force | Out-Null
@{sdk=@{version=$Sdk;allowPrerelease=$false;rollForward='disable'}} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $toolchain 'global.json') -Encoding utf8
Push-Location $toolchain
try {
    $arguments = @('workload','install',$workload)
    # Apple manifests shipped inside an SDK can predate its workload set, so take the newest set.
    if ($Profile -notin @('macOS','iOS')) { $arguments += '--skip-manifest-update' }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw "Could not install $workload for SDK $Sdk." }
} finally { Pop-Location }

if ($Profile -eq 'Android') {
    # The bridge packages target Android API 36. The generated .NET 11 apps also use API 37.
    $sdkRoot = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { $env:ANDROID_SDK_ROOT }
    if (!$sdkRoot) { throw 'Set ANDROID_HOME to the Android SDK directory.' }
    $sdkManager = Join-Path $sdkRoot ('cmdline-tools/latest/bin/sdkmanager' + $(if ($IsWindows) { '.bat' } else { '' }))
    $requiredApis = @('36')
    if ($Sdk.StartsWith('11.')) { $requiredApis += '37.0' }
    $packages = @('build-tools;36.0.0') + @($requiredApis | ForEach-Object { "platforms;android-$_" })
    if ($Sdk.StartsWith('11.')) { $packages += 'build-tools;37.0.0' }
    & $sdkManager "--sdk_root=$sdkRoot" @packages
    if ($LASTEXITCODE -ne 0) { throw 'Could not install the required Android SDK packages.' }
    foreach ($api in $requiredApis) {
        if (!(Test-Path -LiteralPath (Join-Path $sdkRoot "platforms/android-$api/android.jar") -PathType Leaf)) {
            throw "Android SDK API $api was not installed."
        }
    }
}

# The SDK performs its own Xcode validation during build. Select the Xcode named by the
# installed workload on hosted runners, leaving that validation enabled.
if ($IsMacOS -and $Profile -in @('macOS','iOS')) {
    $sdkLine = & dotnet --list-sdks | Where-Object { $_ -match "^$([regex]::Escape($Sdk)) \[(.+)\]$" } | Select-Object -First 1
    if (!$sdkLine) { throw "Cannot locate the .NET SDK $Sdk." }
    $packs = Join-Path (Split-Path ([regex]::Match($sdkLine,'\[(.+)\]$').Groups[1].Value)) 'packs'
    $required = Get-PreviewRequiredXcode $Profile $Framework $packs
    $xcode = Get-ChildItem /Applications -Directory -Filter "Xcode_$required*.app" |
        Sort-Object Name | Select-Object -First 1
    if ($xcode) {
        $env:DEVELOPER_DIR = Join-Path $xcode.FullName 'Contents/Developer'
        # Later workflow steps run in new processes.
        if ($env:GITHUB_ENV) { "DEVELOPER_DIR=$env:DEVELOPER_DIR" >> $env:GITHUB_ENV }
    } else {
        Write-Warning "The $Profile workload for SDK $Sdk needs Xcode $required, which is not in /Applications."
    }
}
