<#
.SYNOPSIS
    一站式 PowerShell 脚本：在 Windows 上安装 WSL + Ubuntu 24.04，为 mxui GTK3/GTK4 开发做准备。
    需以管理员权限运行（脚本会自动提权）。

    干三件事：
      1. 启用 WSL + VirtualMachinePlatform 两个 Windows 功能
      2. 更新 WSL 内核到 WSL2
      3. 从清华镜像下载 Ubuntu 24.04 base rootfs（~30MB）并 import 到 WSL

    重复跑是幂等的：每一步都会先检测再执行。
    预计时间：1~5 分钟（不含系统重启）。

    用法（在仓库根目录）：
      PowerShell -ExecutionPolicy Bypass -File Scripts/setup-wsl.ps1

    退出码：
      0 = 成功
      1 = 用户取消 UAC / 网络失败 / 导入失败

    注意：
      - 首次启用 Windows 功能后需要重启系统，脚本会提示。
      - 重启后再次运行本脚本即可继续下载和导入。
      - 国内网络环境下从清华镜像下载，不走 GitHub / Microsoft Store。
#>

#Requires -Version 5.1

$ErrorActionPreference = 'Stop'
$env:WSL_UTF8 = '1'

function Say  { Write-Host "[$(Get-Date -Format 'HH:mm:ss')] $args" }
function Fail { Write-Host "[$(Get-Date -Format 'HH:mm:ss')] ERROR: $args" -ForegroundColor Red; exit 1 }

# ---------- 0. 自动提权 ----------
if (-not ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Say "当前非管理员，正在提权..."
    Start-Process powershell -ArgumentList "-ExecutionPolicy Bypass -File `"$PSCommandPath`"" -Verb RunAs -Wait
    exit $LASTEXITCODE
}

# ---------- 1. 检查并启用 Windows 功能 ----------
$wslFeature = Get-WindowsOptionalFeature -Online -FeatureName Microsoft-Windows-Subsystem-Linux
$vmFeature  = Get-WindowsOptionalFeature -Online -FeatureName VirtualMachinePlatform
$needReboot = $false

if ($wslFeature.State -ne 'Enabled') {
    Say "启用 Microsoft-Windows-Subsystem-Linux..."
    Enable-WindowsOptionalFeature -Online -FeatureName Microsoft-Windows-Subsystem-Linux -NoRestart -All | Out-Null
    $needReboot = $true
}
if ($vmFeature.State -ne 'Enabled') {
    Say "启用 VirtualMachinePlatform..."
    Enable-WindowsOptionalFeature -Online -FeatureName VirtualMachinePlatform -NoRestart -All | Out-Null
    $needReboot = $true
}

if ($needReboot) {
    Say "Windows 功能已启用，需要重启系统才能生效。"
    Say "请重启后再次运行本脚本继续安装 Ubuntu。"
    exit 0
}

Say "Windows 功能均已启用。"

# ---------- 2. 更新 WSL 内核 ----------
$wslStatus = & wsl --status 2>&1
if ($LASTEXITCODE -ne 0) {
    Say "更新 WSL 内核..."
    & wsl --update 2>&1 | Out-Null
    Say "WSL 内核已更新。"
} else {
    Say "WSL 内核已是最新。"
}

# 设置默认版本为 2
& wsl --set-default-version 2 2>&1 | Out-Null

# ---------- 3. 检查是否已有 Ubuntu ----------
$distros = & wsl -l -v 2>&1
if ($distros -match 'Ubuntu') {
    Say "Ubuntu 已安装，跳过下载和导入。"
    & wsl -l -v
    Say "完成。在 WSL 中运行 Scripts/install-wsl-gtk-deps.sh 安装 GTK 依赖。"
    exit 0
}

# ---------- 4. 下载 Ubuntu rootfs ----------
$rootfsUrl = 'https://mirrors.tuna.tsinghua.edu.cn/ubuntu-cdimage/ubuntu-base/releases/24.04/release/ubuntu-base-24.04.5-base-amd64.tar.gz'
$tarball   = Join-Path $env:TEMP 'ubuntu-base-24.04.5-base-amd64.tar.gz'
$wslDir    = Join-Path $env:LOCALAPPDATA 'WSL\Ubuntu'

if (-not (Test-Path $tarball) -or (Get-Item $tarball).Length -lt 1MB) {
    Say "从清华镜像下载 Ubuntu 24.04.5 rootfs（~30MB）..."
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $ProgressPreference = 'SilentlyContinue'
    try {
        Invoke-WebRequest -Uri $rootfsUrl -OutFile $tarball -UseBasicParsing -TimeoutSec 120
    } catch {
        Say "Invoke-WebRequest 失败，尝试 curl..."
        & curl.exe -L -o $tarball $rootfsUrl --connect-timeout 15 --max-time 300 2>&1 | Out-Null
    }
    $size = (Get-Item $tarball).Length
    Say "下载完成：$([math]::Round($size / 1MB, 2)) MB"
} else {
    Say "rootfs 已存在，跳过下载。"
}

# ---------- 5. 导入到 WSL ----------
if (-not (Test-Path $wslDir)) {
    New-Item -ItemType Directory -Path $wslDir -Force | Out-Null
}

Say "导入 Ubuntu 到 WSL..."
& wsl --import Ubuntu $wslDir $tarball --version 2 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) {
    Fail "WSL 导入失败。"
}

# ---------- 6. 验证 ----------
$distros = & wsl -l -v 2>&1
if ($distros -match 'Ubuntu') {
    Say "Ubuntu 安装成功！"
    & wsl -l -v
} else {
    Fail "Ubuntu 导入后未出现在 WSL 列表中。"
}

Say "完成。下一步在 WSL 中运行 GTK 依赖安装脚本："
Say "  wsl -d Ubuntu -- bash -lc '/mnt/d/Source/MicroSugar/mxui/Scripts/install-wsl-gtk-deps.sh'"
