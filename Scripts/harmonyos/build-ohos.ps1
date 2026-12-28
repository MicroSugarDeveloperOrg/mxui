<#
.SYNOPSIS
    Unified Windows entry point for HarmonyOS 5.0 (API 12+) NativeAOT cross-build,
    HAP packaging, and hdc device deployment.

.PARAMETER Command
    doctor | aot | hap | deploy

.PARAMETER Project
    Path to the C# NativeAOT entry .csproj (defaults to Sample.HarmonyOS).

.PARAMETER HapDir
    Path to the HarmonyOS HAP project directory (defaults to hap/ or
    Platforms/HarmonyOS/hap/ next to the project).

.PARAMETER BundleName
    Bundle to start on deploy (defaults to bundleName in AppScope/app.json5).

.PARAMETER LogTag
    hilog tag to stream after deploy (defaults to TAG in entry/src/main/ets/Options.ets).

.PARAMETER Abi
    arm64-v8a (default) or x86_64.

.PARAMETER Configuration
    Release (default) or Debug.
#>
param(
    [Parameter(Position = 0)]
    [ValidateSet('doctor', 'aot', 'hap', 'deploy')]
    [string]$Command = 'doctor',

    [string]$Project = '',
    [string]$HapDir = '',
    [ValidateSet('arm64-v8a', 'x86_64')]
    [string]$Abi = 'arm64-v8a',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$BundleName = '',
    [string]$LogTag = '',
    [string]$AbilityName = 'EntryAbility'
)

$ErrorActionPreference = 'Stop'

# Defensive PATHEXT for Git Bash / stripped sub-process environments.
if ([string]::IsNullOrEmpty($env:PATHEXT)) {
    $env:PATHEXT = '.COM;.EXE;.BAT;.CMD;.VBS;.VBE;.JS;.JSE;.WSF;.WSH;.MSC'
}

function Resolve-CallerPath {
    param([string]$PathValue)
    if ([System.IO.Path]::IsPathRooted($PathValue)) {
        return [System.IO.Path]::GetFullPath($PathValue)
    }
    return [System.IO.Path]::GetFullPath((Join-Path (Get-Location).Path $PathValue))
}

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrEmpty($Project)) {
    $Project = Join-Path $RepoRoot 'Source\Samples\Sample\Sample.HarmonyOS\Sample.HarmonyOS.csproj'
} else {
    $Project = Resolve-CallerPath $Project
}
if ([string]::IsNullOrEmpty($HapDir)) {
    $ProjectDir = Split-Path $Project
    $HapDir = Join-Path $ProjectDir 'Platforms\HarmonyOS\hap'
    if (-not (Test-Path $HapDir)) { $HapDir = Join-Path $ProjectDir 'hap' }
} else {
    $HapDir = Resolve-CallerPath $HapDir
}

$Rid = if ($Abi -eq 'arm64-v8a') { 'linux-musl-arm64' } else { 'linux-musl-x64' }

function Read-HapSetting {
    param([string]$RelativePath, [string]$Pattern)
    $file = Join-Path $HapDir $RelativePath
    if ((Test-Path $file) -and ((Get-Content -Raw $file) -match $Pattern)) { return $Matches[1] }
    throw "Could not read the deploy setting from $file. Pass -BundleName and -LogTag."
}

function Resolve-OhosNativeDir {
    $ndk = $env:OHOS_NDK_HOME
    if ([string]::IsNullOrEmpty($ndk)) { return $null }
    if (Test-Path (Join-Path $ndk 'llvm\bin\clang.exe')) { return (Resolve-Path $ndk).Path }
    if (Test-Path (Join-Path $ndk 'native\llvm\bin\clang.exe')) { return (Resolve-Path (Join-Path $ndk 'native')).Path }
    return $null
}

function Resolve-OhosTool {
    param([string]$ToolName, [string[]]$CltSubPaths)
    $cmd = Get-Command $ToolName -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    if (-not [string]::IsNullOrEmpty($env:OHOS_CLT_HOME)) {
        foreach ($sub in $CltSubPaths) {
            $candidate = Join-Path $env:OHOS_CLT_HOME $sub
            if (Test-Path $candidate) { return $candidate }
        }
    }
    return $null
}

function Invoke-Doctor {
    $ok = $true
    Write-Host "=== Mxui HarmonyOS 5.0 Toolchain Doctor (Windows) ==="
    Write-Host "RepoRoot: $RepoRoot"
    Write-Host "ABI / RID: $Abi / $Rid"

    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnet) {
        Write-Host "[OK] dotnet: $($dotnet.Source)"
        $sdks = & dotnet --list-sdks
        Write-Host "     SDKs: $($sdks -join '; ')"
    } else {
        Write-Host "[FAIL] dotnet not found in PATH"
        $ok = $false
    }

    $nativeDir = Resolve-OhosNativeDir
    if ($nativeDir) {
        $clang = Join-Path $nativeDir 'llvm\bin\clang.exe'
        $lld = Join-Path $nativeDir 'llvm\bin\ld.lld.exe'
        $readobj = Join-Path $nativeDir 'llvm\bin\llvm-readobj.exe'
        $sysroot = Join-Path $nativeDir 'sysroot'
        Write-Host "[OK] OHOS_NDK_HOME native dir: $nativeDir"
        foreach ($item in @(@('clang', $clang), @('ld.lld', $lld), @('llvm-readobj', $readobj), @('sysroot', $sysroot))) {
            if (Test-Path $item[1]) { Write-Host "[OK]   $($item[0]): $($item[1])" }
            else { Write-Host "[FAIL] $($item[0]) missing: $($item[1])"; $ok = $false }
        }
    } else {
        Write-Host "[FAIL] OHOS_NDK_HOME is unset or invalid (expected <project-root>\mxenv\ohos-ndk-5.0)"
        $ok = $false
    }

    $hvigor = Resolve-OhosTool -ToolName 'hvigorw' -CltSubPaths @('bin\hvigorw.bat', 'tools\hvigor\bin\hvigorw.bat', 'tools\hvigor\bin\hvigorw.js')
    $ohpm = Resolve-OhosTool -ToolName 'ohpm' -CltSubPaths @('bin\ohpm.bat', 'tools\ohpm\bin\ohpm.bat')
    $hdc = Resolve-OhosTool -ToolName 'hdc' -CltSubPaths @('sdk\default\openharmony\toolchains\hdc.exe', 'toolchains\hdc.exe')
    if ($hvigor) { Write-Host "[OK] hvigorw: $hvigor" } else { Write-Host "[WARN] hvigorw not found (needed for 'hap')" }
    if ($ohpm)   { Write-Host "[OK] ohpm: $ohpm" }     else { Write-Host "[WARN] ohpm not found (needed for 'hap')" }
    if ($hdc) {
        Write-Host "[OK] hdc: $hdc"
        $targets = & $hdc list targets 2>&1
        Write-Host "     targets: $($targets -join ', ')"
    } else {
        Write-Host "[WARN] hdc not found (needed for 'deploy')"
    }

    if (-not $ok) {
        Write-Host "`nDoctor result: MISSING REQUIRED NATIVEAOT/NDK PREREQUISITES."
        exit 2
    }
    Write-Host "`nDoctor result: READY for NativeAOT cross-compile."
}

function Invoke-Aot {
    $nativeDir = Resolve-OhosNativeDir
    if (-not $nativeDir) {
        throw "OHOS_NDK_HOME is unset or invalid. Run 'build-ohos.ps1 doctor' first."
    }
    if (-not (Test-Path $Project)) {
        throw "Project not found: $Project"
    }

    Write-Host "Publishing HarmonyOS NativeAOT ($Abi / $Rid / $Configuration)..."
    $llvmBin = Join-Path $nativeDir 'llvm\bin'
    $savedPath = $env:PATH
    $env:PATH = "$llvmBin;$savedPath"
    try {
        & dotnet publish $Project `
            -c $Configuration `
            -r $Rid `
            -p:MxuiHarmonyOSAot=true `
            -p:OhosAbi=$Abi `
            -p:OhosHapProjectDir=$HapDir
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    } finally {
        $env:PATH = $savedPath
    }
}

function Invoke-Hap {
    $hvigor = Resolve-OhosTool -ToolName 'hvigorw' -CltSubPaths @('bin\hvigorw.bat', 'tools\hvigor\bin\hvigorw.bat')
    if (-not $hvigor) {
        throw "hvigorw not found. Set OHOS_CLT_HOME or add hvigorw to PATH."
    }
    $ohpm = Resolve-OhosTool -ToolName 'ohpm' -CltSubPaths @('bin\ohpm.bat', 'tools\ohpm\bin\ohpm.bat')
    # hvigor finds the SDK of a DevEco Studio or Command Line Tools installation only through this variable.
    if (-not $env:DEVECO_SDK_HOME -and $env:OHOS_CLT_HOME -and (Test-Path (Join-Path $env:OHOS_CLT_HOME 'sdk'))) {
        $env:DEVECO_SDK_HOME = Join-Path $env:OHOS_CLT_HOME 'sdk'
    }
    # The packaging step starts java. DevEco Studio carries its own runtime.
    if (-not (Get-Command java -ErrorAction SilentlyContinue) -and $env:OHOS_CLT_HOME -and
        (Test-Path (Join-Path $env:OHOS_CLT_HOME 'jbr\bin\java.exe'))) {
        $env:PATH = "$(Join-Path $env:OHOS_CLT_HOME 'jbr\bin');$env:PATH"
    }
    Push-Location $HapDir
    try {
        if ($ohpm -and (-not (Test-Path 'oh_modules') -or -not (Test-Path 'entry\oh_modules'))) {
            Write-Host "Restoring ohpm packages..."
            & $ohpm install --all
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
        if ($hvigor.EndsWith('.js', [System.StringComparison]::OrdinalIgnoreCase)) {
            $node = Resolve-OhosTool -ToolName 'node' -CltSubPaths @('tools\node\node.exe')
            & $node $hvigor assembleHap --mode module -p product=default -p buildMode=$($Configuration.ToLowerInvariant()) --no-daemon
        } else {
            & $hvigor assembleHap --mode module -p product=default -p buildMode=$($Configuration.ToLowerInvariant()) --no-daemon
        }
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    } finally {
        Pop-Location
    }
}

function Invoke-Deploy {
    $hdc = Resolve-OhosTool -ToolName 'hdc' -CltSubPaths @('sdk\default\openharmony\toolchains\hdc.exe', 'toolchains\hdc.exe')
    if (-not $hdc) {
        throw "hdc not found. Set OHOS_CLT_HOME or add hdc to PATH."
    }
    $hap = Get-ChildItem -Path (Join-Path $HapDir 'entry\build') -Recurse -Filter '*.hap' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $hap) {
        throw "No built .hap found under $HapDir\entry\build. Run 'build-ohos.ps1 hap' first."
    }
    if (-not $BundleName) { $BundleName = Read-HapSetting 'AppScope\app.json5' '"bundleName"\s*:\s*"([^"]+)"' }
    if (-not $LogTag) { $LogTag = Read-HapSetting 'entry\src\main\ets\Options.ets' "TAG\s*=\s*'([^']+)'" }
    Write-Host "Installing $($hap.FullName)..."
    & $hdc install -r $hap.FullName
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host "Starting $BundleName/$AbilityName..."
    & $hdc shell aa start -a $AbilityName -b $BundleName
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host "Streaming $LogTag hilog (Ctrl+C to stop)..."
    & $hdc hilog -T $LogTag
}

switch ($Command) {
    'doctor' { Invoke-Doctor }
    'aot'    { Invoke-Aot }
    'hap'    { Invoke-Hap }
    'deploy' { Invoke-Deploy }
}
