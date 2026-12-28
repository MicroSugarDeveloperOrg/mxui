#!/usr/bin/env bash
# 构建 Mxui 仓库 —— 换机器 / 换目录 / 首次克隆后的确定性入口。
#
# 为什么需要这个脚本（2026-10-04）：
#   本仓库的输出与中间产物集中在两个目录（Directory.Build.props）：
#     · 输出   → <repo>/Binary/<category>/<project>/<configuration>/<tfm>[/rid]/
#     · 中间件 → <repo>/.vs/Intermediate/<ProjectName>/
#   `project.assets.json` / `*.nuget.dgspec.json` 里烘的是**绝对路径**。把仓库拷到
#   新机器或改目录名后，NuGet 的"是否最新"判定只看工程文件与构建逻辑的**内容**哈希，
#   看不见"路径变了"这件事 ⇒ 沿用旧 assets ⇒ ResolvePackageAssets 解不出真程序集，
#   级联成一串与代码无关的报错（NU1008 → "cannot resolve System_Object" →
#   "Unknown drawing XAML root" → "Could not find file ... .dll" → build canceled）。
#   本脚本按"确定顺序 + 显式还原"驱动构建，不依赖上一台机器留下的任何状态。
#
# 用法：
#   ./Scripts/build.sh                 # 构建整个解决方案（默认）
#   ./Scripts/build.sh clean           # 先清掉全部中间产物与输出，再构建（换机器首选）
#   ./Scripts/build.sh restore         # 只还原（dotnet restore）
#   ./Scripts/build.sh core            # 只构建核心库 + 契约测试（最快的编译反馈）
#   ./Scripts/build.sh project <路径>   # 构建单个工程，路径相对仓库根
#   ./Scripts/build.sh doctor          # 只做环境预检，不编译
#
# 选项：
#   -c|--configuration <cfg>   默认 Debug
#   -v|--verbose               打印完整命令与完整日志
#   --no-restore               跳过显式还原（调试用；不保证跨机器可用）
#
# 退出码：0 成功；非 0 失败（并已打印诊断段）。

set -uo pipefail

# ── Git Bash（Windows）下 `ls` 找不到系统工具是已知问题，统一补 PATH ────────────
if [ -z "${MSYSTEM:-}" ] && [ "${OSTYPE:-}" != "msys" ]; then
  case ":${PATH}:" in
    *:/usr/bin:*) ;;
    *) export PATH="/usr/bin:/bin:$PATH" ;;
  esac
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
cd "$REPO_ROOT" || { echo "无法进入仓库根目录：$REPO_ROOT" >&2; exit 2; }

CONFIGURATION="Debug"
VERBOSE=0
DO_RESTORE=1
ACTION="all"
PROJECT=""
CLEAN_FIRST=0

die() { printf '\033[31m[错误] %s\033[0m\n' "$*" >&2; exit 1; }
info() { printf '\033[36m[信息] %s\033[0m\n' "$*"; }
ok()   { printf '\033[32m[成功] %s\033[0m\n' "$*"; }
warn() { printf '\033[33m[警告] %s\033[0m\n' "$*"; }

while [ $# -gt 0 ]; do
  case "$1" in
    clean)          ACTION="clean"; CLEAN_FIRST=1; shift ;;
    restore)        ACTION="restore"; shift ;;
    core)           ACTION="core"; shift ;;
    project)        ACTION="project"
                    # 先取出路径再 shift：否则 shift 之后 $2 已经变成下一个参数。
                    [ $# -ge 2 ] || die "project 后面需要给出工程路径"
                    PROJECT="$2"; shift 2 ;;
    doctor)         ACTION="doctor"; shift ;;
    all)            ACTION="all"; shift ;;
    -c|--configuration) shift
                    [ $# -ge 2 ] || die "$1 后面需要给出配置名"
                    CONFIGURATION="$2"; shift 2 ;;
    -v|--verbose)   VERBOSE=1; shift ;;
    --no-restore)   DO_RESTORE=0; shift ;;
    -h|--help)      sed -n '2,40p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *)              die "未知参数：$1（--help 看用法）" ;;
  esac
done

run() {
  # 命令总是回显（非 verbose 只收起 stdout，命令本身保留）—— 排查时需要知道到底跑了什么。
  if [ "$VERBOSE" -eq 1 ]; then
    printf '\033[90m$ %s\033[0m\n' "$*"
  else
    printf '\033[90m$ %s\033[0m\n' "$*" >/dev/stderr
  fi
  "$@"
}

# Git Bash 里部分子进程拿不到 PATHEXT，会让 JDK 校验误报 XA5300（见 README）。
# 构建 Android 时必须补上；其它平台无害。
if [ -z "${PATHEXT:-}" ]; then
  export PATHEXT='.COM;.EXE;.BAT;.CMD;.VBS;.VBE;.JS;.JSE;.WSF;.WSH;.MSC'
fi

# GTK 安装步骤在无 GTK 的机器上会失败；仓库既有的开关就是 SkipGtkInstall。
COMMON_PROPS=(-p:SkipGtkInstall=true -p:NuGetAudit=false)

# ── doctor ────────────────────────────────────────────────────────────────────
doctor() {
  info "仓库根：$REPO_ROOT"
  command -v dotnet >/dev/null 2>&1 || { warn "找不到 dotnet —— 请先安装 .NET SDK（见 README）"; return 1; }
  local sdk; sdk="$(dotnet --version 2>/dev/null)"
  info ".NET SDK：$sdk"
  if [ -f global.json ]; then
    info "global.json：$(tr -d '\r\n' < global.json | tr -s ' ')"
  fi
  [ -f Microsugar.Mxui.slnx ] && ok "找到 Microsugar.Mxui.slnx" || warn "未找到 Microsugar.Mxui.slnx"
  # 共享输出目录：拷目录过来时最容易带上旧内容
  if [ -d Binary ]; then
    warn "存在构建输出目录 Binary/ —— 若来自另一台机器，强烈建议先跑 './Scripts/build.sh clean'"
  fi
  if [ -d .vs ]; then
    warn "存在中间目录 .vs/ —— 若来自另一台机器，强烈建议先跑 './Scripts/build.sh clean'"
  fi
  return 0
}

# ── clean ─────────────────────────────────────────────────────────────────────
# 只删**生成物**：.vs/Intermediate 与 Binary/。不碰任何已跟踪文件。
do_clean() {
  info "清理生成物（.vs/ 与 Binary/）……"
  # 逐个删并**逐个验证**：删除被系统策略/只读/占用拦下时 rm 可能静默不生效，
  # 那样后面就会接着一次"什么都没删"的构建，报错还指向别处 —— 必须在这里就失败。
  local failed=0 target
  for target in .vs Binary; do
    [ -e "$target" ] || continue
    rm -rf "$target"
    if [ -e "$target" ]; then
      warn "未能删除 $target/（被占用、只读，或被系统安全策略拦下）"
      failed=1
    else
      ok "已删除 $target/"
    fi
  done
  if [ "$failed" -ne 0 ]; then
    die "清理未完成。请先关闭占用这些目录的程序（IDE / 正在运行的示例 / 模拟器），
     或手动删除后再试。目录确认消失之前，本脚本不会继续构建。"
  fi
  ok "清理完成。下一次构建会从零重新还原与编译。"
}

# ── restore ───────────────────────────────────────────────────────────────────
# 显式还原是关键：不让 NuGet 的"是否最新"判定替我们做决定。
do_restore() {
  info "还原整个解决方案（--force）……"
  # --force：忽略"全部最新"的判定，强制重新收集。这一步是"换机器必编译成功"的关键。
  if run dotnet restore Microsugar.Mxui.slnx --force "${COMMON_PROPS[@]}"; then
    ok "还原完成"
  else
    die "还原失败。请检查网络 / NuGet.Config 里的包源。"
  fi
}

build_one() {
  local target="$1"; shift
  # 日志落在仓库自己的生成物目录里（.vs/logs/），不用 mktemp：
  # Git Bash 下 mktemp 给的是 /tmp/...，跨工具删除时会被当成非法路径而失败、留下垃圾。
  local log_dir="$REPO_ROOT/.vs/logs" log
  mkdir -p "$log_dir" 2>/dev/null
  log="$log_dir/$(echo "$target" | tr '/\\\\' '__').log"
  info "构建 $target ……"
  if [ "$VERBOSE" -eq 1 ]; then
    dotnet build "$target" -c "$CONFIGURATION" "${COMMON_PROPS[@]}" "$@" 2>&1 | tee "$log"
    local code=${PIPESTATUS[0]}
  else
    dotnet build "$target" -c "$CONFIGURATION" "${COMMON_PROPS[@]}" "$@" >"$log" 2>&1
    local code=$?
    tail -5 "$log"
  fi
  if [ "$code" -ne 0 ]; then
    printf '\n\033[31m── 诊断 ──\033[0m\n'
    grep -E 'error |错误' "$log" | sort -u | head -20
    printf '\n完整日志：%s\n' "$log"
    cat <<'EOF'

若错误形如（与工程代码无关，是跨机器的还原状态问题）：
  · "PackageReference items do not define a corresponding PackageVersion"
  · "Incomplete XAML type-discovery references: cannot resolve ..."
  · "Unknown drawing XAML root" / "Unknown or invalid factory resource symbol"
  · "Could not find file ... Binary\...dll" / "Cannot resolve Assembly"
  · "NU1008 / NU1010"
按顺序照做：
  1) ./Scripts/build.sh clean        # 删掉 .vs/ 与 Binary/（都是生成物，可随时重建）
  2) ./Scripts/build.sh restore      # 强制重新还原
  3) ./Scripts/build.sh              # 重新构建
仓库已内置自愈（Directory.Build.targets 会比对"构建逻辑内容 + 仓库位置 + SDK 身份"的
印章，不一致就自动废弃过期还原缓存）；上面三步是它之外的兜底，用于自愈也没能生效时。
EOF
  fi
  return "$code"
}

case "$ACTION" in
  doctor)  doctor ;;
  clean)   doctor || true; do_clean ;;
  restore) doctor || true; do_restore ;;
  core)
    doctor || true
    [ "$DO_RESTORE" -eq 1 ] && do_restore
    build_one "Source/Core/Core/Core.csproj" || exit 1
    build_one "Source/Tests/Core.ContractTests/Core.ContractTests.csproj" || exit 1
    ok "核心库与契约测试构建完成"
    ;;
  project)
    doctor || true
    [ "$DO_RESTORE" -eq 1 ] && do_restore
    [ -f "$PROJECT" ] || die "找不到工程：$PROJECT"
    build_one "$PROJECT" || exit 1
    ok "$PROJECT 构建完成"
    ;;
  all)
    doctor || true
    [ "$DO_RESTORE" -eq 1 ] && do_restore
    build_one "Microsugar.Mxui.slnx" || exit 1
    ok "解决方案构建完成（配置 $CONFIGURATION）"
    info "产物在 $REPO_ROOT/Binary/<category>/<project>/<configuration>/<tfm>/"
    ;;
esac
