#!/usr/bin/env bash
# 一站式脚本：在 macOS 上让 Mxui.GTK / Mxui.GTK4 能跑起来。
#
# 干三件事：
#   1. 装 Homebrew（Apple Silicon 走 /opt/homebrew；需要一次 GUI 弹窗喂 sudo 密码）
#   2. 装 macOS 上的 GTK3 / GTK4 runtime + pkg-config + gobject-introspection
#      （Mxui.GTK 走 Mxui.GTK.Native，需要 libgtk-3；Mxui.GTK4 走 GirCore.Gtk-4.0，需要 libgtk-4 + gir typelib）
#   3. 把 brew shellenv 追加到 ~/.zshrc，让新 Terminal 默认能找到 brew 与 GTK 库
#
# 重复跑是幂等的：每一步都会先检测再装。
# 预计时间：5~25 分钟（首次装 Homebrew + brew install gtk+3/gtk4）。
#
# 用法（在仓库根目录）：
#   chmod +x Scripts/install-gtk-deps.sh
#   ./Scripts/install-gtk-deps.sh
#
# 退出码：
#   0 = 成功
#   1 = 用户取消 GUI 弹窗 / 网络失败 / 装包失败

# 注意：不打开 `set -u`（treat unset variables as error）。
# 原因：本脚本也常被以 `bash -u Scripts/...` 之类方式触发，外层 -u 会让
# line 21 之前尚未定义的局部变量（ARCH / BREW_PREFIX / GTK3_LIB / GTK4_LIB 等）
# 在第一次引用时炸出 "BREW_PREFIX: unbound variable" 等误报，而我们想要的是
# 这个脚本自己控制 BREW_PREFIX 何时被赋值；改在每个阶段开头显式确认变量。
#
# `-e` 与 `-o pipefail` 仍保留：管线里任一非零退出都算失败。
set -eo pipefail

# 出错时打印"line + 命令"，下次再炸能直接定位。
# trap 体里任何失败都可能由 set -e 二次触发 ERR trap，
# 用子 subshell 包裹 + 最后 `|| true` 让 trap 永远正常退出。
trap '(say "trap EXIT=$? at line $LINENO, last cmd: $BASH_COMMAND" >&2) || true' ERR

say()  { printf '[%s] %s\n' "$(date +%H:%M:%S)" "$*" ; }
fail() { printf '[%s] ERROR: %s\n' "$(date +%H:%M:%S)" "$*" >&2 ; exit 1 ; }

# ---------- 1. 选 brew 前缀 ----------
ARCH="$(uname -m)"
if [[ "$ARCH" == "arm64" ]]; then
  BREW_PREFIX="/opt/homebrew"
  if [[ ! -d "$BREW_PREFIX" ]] && [[ -d /usr/local/Homebrew ]]; then
    say "检测到 Intel 风格 /usr/local/Homebrew；按 Intel 路径走"
    BREW_PREFIX="/usr/local"
  fi
else
  BREW_PREFIX="/usr/local"
fi
say "brew prefix = $BREW_PREFIX（机器 $ARCH）"

# ---------- 2. 创建 brew 前缀目录（一次性 GUI sudo） ----------
if [[ ! -d "$BREW_PREFIX" ]]; then
  say "$BREW_PREFIX 不存在；通过 macOS GUI 弹窗触发 sudo（会弹一个密码框）"
  if ! /usr/bin/osascript -e "do shell script \"mkdir -p '$BREW_PREFIX' && chown -R '$(id -un)':'$(id -gn)' '$BREW_PREFIX' && chmod -R u+rwX,go-w '$BREW_PREFIX'\" with administrator privileges" 2>&1; then
    fail "GUI 弹窗失败或被取消；退出"
  fi
fi

# ---------- 3. 装 Homebrew（如未装） ----------
# 注意：curl 下来的 install.sh 默认会调 `softwareupdate` 拉最新 Xcode CLT，
# 而最新 CLT 可能与本机 Xcode 26.1 不兼容并安装失败。本仓库已经预先把
# `Scripts/brew-install.sh` patch 成永远 return 1 跳过 CLT 检查，
# 复用 git 是本机 /usr/bin/git（Apple 自带）。
SELF_DIR="$(cd "$(dirname "$0")" && pwd)"
BREW_INSTALL_SH="$SELF_DIR/brew-install.sh"
if [[ ! -f "$BREW_INSTALL_SH" ]]; then
  say "$BREW_INSTALL_SH 不存在；本仓库脚本必须 patch CLT 检查后才安全"
  fail "请先 curl https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh 到 $BREW_INSTALL_SH 再 patch"
fi
if [[ ! -x "$BREW_PREFIX/bin/brew" ]]; then
  say "跑本地已 patch 的 Homebrew 安装脚本（NONINTERACTIVE 模式，不再问密码、不再装 CLT）"
  NONINTERACTIVE=1 /bin/bash "$BREW_INSTALL_SH" \
    || fail "Homebrew 安装失败"
fi

# brew shellenv 让 brew 在 PATH / MANPATH / INFOPATH 出现
eval "$("$BREW_PREFIX/bin/brew" shellenv)"
say "Homebrew 已就绪：$(brew --version | head -1)"

# ---------- 4. 装 GTK3 / GTK4 运行依赖 ----------
# 解释每个包：
#   pkg-config           - 检查 GTK 原生开发库版本
#   gtk+3                - libgtk-3.0.dylib（Mxui.GTK.Native / Mxui.GTK 用）
#   gtk4                 - libgtk-4 / libgtk-4.1.dylib（GirCore / Mxui.GTK4 用）
#   libadwaita           - gtk4 的现代 adw 控件层
#   gobject-introspection- gir-compiler / typelib，GTK4 binding 必备
say "brew install pkg-config gtk+3 gtk4 libadwaita gobject-introspection（5-15min）"
brew install pkg-config gtk+3 gtk4 libadwaita gobject-introspection \
  || fail "brew install 失败；执行 \`brew doctor\` 或 \`brew install <pkg>\` 单跑查看"

# ---------- 5. 验证 native dylib ----------
GTK3_LIB="$(brew --prefix gtk+3 2>/dev/null)/lib/libgtk-3.0.dylib"
GTK4_LIB="$(brew --prefix gtk4    2>/dev/null)/lib/libgtk-4.1.dylib"
[[ -f "$GTK3_LIB" ]] || fail "找不到 GTK3 dylib: $GTK3_LIB"
[[ -f "$GTK4_LIB" ]] || fail "找不到 GTK4 dylib: $GTK4_LIB"
say "GTK3 dylib: $GTK3_LIB"
say "GTK4 dylib: $GTK4_LIB"

# ---------- 6. 把 brew shellenv 追加到 ~/.zshrc（幂等） ----------
ZSHRC="$HOME/.zshrc"
touch "$ZSHRC"
MARK="# mxui: GTK deps via Homebrew"
if ! grep -qF "$MARK" "$ZSHRC" 2>/dev/null; then
  cat >> "$ZSHRC" <<EOF

$MARK
if [[ -x "$BREW_PREFIX/bin/brew" ]]; then
  eval "\$("$BREW_PREFIX/bin/brew" shellenv)"
fi
EOF
  say "已追加 brew shellenv 到 $ZSHRC"
else
  say "$ZSHRC 已包含 $MARK，跳过"
fi

say "完成。重新打开 Terminal 后跑：dotnet run Source/Samples/Sample/Sample.GTK/Sample.GTK.csproj"
say "或在 agent 里跑：eval \"\$($BREW_PREFIX/bin/brew shellenv)\" && dotnet run ..."
