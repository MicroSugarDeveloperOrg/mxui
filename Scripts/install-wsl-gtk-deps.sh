#!/usr/bin/env bash
# 一站式脚本：在 WSL Ubuntu 24.04 上让 Mxui.GTK / Mxui.GTK4 能跑起来。
#
# 干五件事：
#   1. 配置清华 apt 镜像源（国内网络必备）
#   2. 安装 .NET SDK 10.0 + 基础开发工具
#   3. 安装 GTK3 / GTK4 runtime + WebKitGTK + pkg-config + gobject-introspection
#   4. 安装中文字体（WSL base 镜像不带 CJK 字体，不装则界面乱码）
#   5. 验证安装结果
#
# 重复跑是幂等的：每一步都会先检测再装。
# 预计时间：3~10 分钟（取决于网速）。
#
# 用法（在 WSL 中，仓库已挂载到 /mnt/d/Source/MicroSugar/mxui）：
#   wsl -d Ubuntu -- bash -lc '/mnt/d/Source/MicroSugar/mxui/Scripts/install-wsl-gtk-deps.sh'
#
# 退出码：
#   0 = 成功
#   1 = 网络失败 / 装包失败
#
# 前置条件：
#   - WSL2 已安装 Ubuntu 24.04（运行 Scripts/setup-wsl.ps1）
#   - WSLg 可用（Windows 11 自带，DISPLAY=:0）

# 注意：不打开 `set -u`，理由同 install-gtk-deps.sh。
set -eo pipefail

trap '(echo "[ERROR] line=$LINENO cmd=$BASH_COMMAND" >&2) || true' ERR

say()  { printf '[%s] %s\n' "$(date +%H:%M:%S)" "$*" ; }
fail() { printf '[%s] ERROR: %s\n' "$(date +%H:%M:%S)" "$*" >&2 ; exit 1 ; }

# ---------- 1. 配置清华 apt 镜像源 ----------
SOURCES_FILE="/etc/apt/sources.list.d/ubuntu.sources"
if ! grep -q 'mirrors.tuna.tsinghua.edu.cn' "$SOURCES_FILE" 2>/dev/null; then
    say "配置清华 apt 镜像源..."
    # 先装 ca-certificates（base 镜像没有，HTTPS 不可用）
    apt-get update -qq 2>/dev/null || true
    apt-get install -y -qq ca-certificates 2>&1 | tail -3
    # 用 HTTP 装完 ca-certificates 后切 HTTPS
    sed -i 's|https://mirrors.tuna.tsinghua.edu.cn|http://mirrors.tuna.tsinghua.edu.cn|g' "$SOURCES_FILE" 2>/dev/null || true
    sed -i 's|http://archive.ubuntu.com|https://mirrors.tuna.tsinghua.edu.cn|g' "$SOURCES_FILE" 2>/dev/null || true
    sed -i 's|http://security.ubuntu.com|https://mirrors.tuna.tsinghua.edu.cn|g' "$SOURCES_FILE" 2>/dev/null || true
    apt-get update -qq 2>&1 | tail -3
    # 切回 HTTPS
    sed -i 's|http://mirrors.tuna.tsinghua.edu.cn|https://mirrors.tuna.tsinghua.edu.cn|g' "$SOURCES_FILE"
    apt-get update -qq 2>&1 | tail -3
    say "清华镜像源已配置。"
else
    say "清华镜像源已配置，跳过。"
fi

# ---------- 2. 安装基础开发工具 ----------
say "安装基础开发工具..."
apt-get install -y -qq curl wget sudo pkg-config build-essential dbus-x11 2>&1 | tail -3
say "基础工具已就绪。"

# ---------- 3. 安装 .NET SDK 10.0 ----------
if ! command -v dotnet &>/dev/null; then
    say "安装 .NET SDK 10.0（从 Microsoft apt 仓库）..."
    wget -q https://packages.microsoft.com/config/ubuntu/24.04/packages-microsoft-prod.deb -O /tmp/packages-microsoft-prod.deb
    dpkg -i /tmp/packages-microsoft-prod.deb
    apt-get update -qq 2>&1 | tail -3
    apt-get install -y -qq dotnet-sdk-10.0 2>&1 | tail -5
else
    DOTNET_VER=$(dotnet --version 2>/dev/null)
    say ".NET SDK 已安装：$DOTNET_VER，跳过。"
fi

# ---------- 4. 安装 GTK3 / GTK4 + WebKitGTK + 中文字体 ----------
# 解释每个包：
#   libgtk-3-dev            - libgtk-3.0.so（Mxui.GTK.Native 用）
#   libwebkit2gtk-4.1-dev   - Mxui.GTK.Native 直接加载 WebKit2GTK 4.1
#   libgtk-4-dev            - libgtk-4.so（GirCore / Mxui.GTK4 用）
#   libwebkitgtk-6.0-dev    - libwebkitgtk-6.0.so.4（Mxui.GTK4.WebView 用）
#   libadwaita-1-dev        - gtk4 的现代 adw 控件层
#   gobject-introspection   - gir-compiler / typelib，GTK4 binding 必备
#   libgirepository1.0-dev  - GIR 开发文件
#   fonts-noto-cjk          - 中日韩文字体，WSL base 镜像不带，不装则界面乱码
say "安装 GTK3/GTK4 + WebKitGTK + libadwaita + gobject-introspection + 中文字体..."
apt-get install -y -qq \
    libgtk-3-dev \
    libwebkit2gtk-4.1-dev \
    libgtk-4-dev \
    libwebkitgtk-6.0-dev \
    libadwaita-1-dev \
    gobject-introspection \
    libgirepository1.0-dev \
    fonts-noto-cjk \
    2>&1 | tail -5
say "GTK 依赖已安装。"

# ---------- 5. 验证 ----------
say "验证安装结果："
echo "  .NET SDK:   $(dotnet --version 2>/dev/null || echo 'NOT FOUND')"
echo "  GTK3:       $(pkg-config --modversion gtk+-3.0 2>/dev/null || echo 'NOT FOUND')"
echo "  GTK4:       $(pkg-config --modversion gtk4 2>/dev/null || echo 'NOT FOUND')"
echo "  libadwaita: $(pkg-config --modversion libadwaita-1 2>/dev/null || echo 'NOT FOUND')"
echo "  WebKitGTK3: $(pkg-config --modversion webkit2gtk-4.1 2>/dev/null || echo NOT FOUND)"
echo "  WebKitGTK4: $(pkg-config --modversion webkitgtk-6.0 2>/dev/null || echo NOT FOUND)"
echo "  CJK fonts:  $(fc-list 2>/dev/null | grep -c noto-cjk || echo '0') families"
echo "  WSLg:       $(ls /mnt/wslg/ >/dev/null 2>&1 && echo 'OK' || echo 'NOT FOUND')"

say "完成。运行 GTK3 Sample："
say "  dotnet run --project /mnt/d/Source/MicroSugar/mxui/Source/Samples/Sample/Sample.GTK/Sample.GTK.csproj"
say "运行 GTK4 Sample："
say "  dotnet run --project /mnt/d/Source/MicroSugar/mxui/Source/Samples/Sample/Sample.GTK4/Sample.GTK4.csproj"
