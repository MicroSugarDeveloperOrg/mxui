#!/usr/bin/env bash
# install-gtk-filechooser-schema.sh —— 修 msys2 的 GSettings schema 缓存，
# 让 GTK3 能找到 org.gtk.Settings.FileChooser。
#
# ═════════════════════════════════════════════════════════════════════════════
# 为什么需要它（2026-09-19 实测）
# ═════════════════════════════════════════════════════════════════════════════
# GTK3 的 win32 原生文件对话框（GtkFileChooserNative）在「保存」/「选择文件夹」
# 这两种形态下要读 org.gtk.Settings.FileChooser 这个 schema。若 msys2 的
#
#     <prefix>/share/glib-2.0/schemas/gschemas.compiled
#
# 是旧的 / 编漏的（XML 明明在，却没被编进缓存），GTK3 就会：
#
#     GLib-GIO-ERROR **: Settings schema 'org.gtk.Settings.FileChooser' is not installed
#
# 那是 g_error → abort()：**try/catch 拦不住，整个进程直接退出**。
# 典型症状：示例里点一下「选择文件夹」，窗口连同进程一起消失、对话框根本没弹。
#
# 实测触发点不是「呈现」，而是**把 action 改成 Save / SelectFolder 那一步本身**
# （构造函数与属性 setter 一样会读）；`Open` 形态从不读它 ——
# 所以只有「保存 / 选择文件夹」这两个形态会炸。
#
# 本脚本做的事就是 pacman 的 post_install 本该做的那一步：
#
#     glib-compile-schemas <prefix>/share/glib-2.0/schemas
#
# 幂等：缓存里已经有这条 schema 就跳过，不重复写。
#
# 本机实况：ucrt64 的缓存只有 3070 字节、**只含 GTK4 的 org.gtk.gtk4.* 六条
# schema**，GTK3 那组（org.gtk.Settings.*）整组缺席 —— 所以 GTK4 一直好用、
# GTK3 一碰上面两个形态就崩。重编后 6136 字节 / 12 条，两组的 FileChooser 都在。
#
# ═════════════════════════════════════════════════════════════════════════════
# 用法（Git Bash；在仓库根目录或任意位置都能跑）
# ═════════════════════════════════════════════════════════════════════════════
#   ./Scripts/install-gtk-filechooser-schema.sh                # 检测并修（默认）
#   ./Scripts/install-gtk-filechooser-schema.sh --check        # 只检测，不改任何东西
#   ./Scripts/install-gtk-filechooser-schema.sh --restore      # 回滚到备份
#   ./Scripts/install-gtk-filechooser-schema.sh --prefix C:/msys64/ucrt64
#   ./Scripts/install-gtk-filechooser-schema.sh --help
#
# `--prefix` 给定时**只处理指定的那几个 prefix**（不再自动发现）——
# 既好用（想修哪个修哪个），也避免 `--restore` 误伤别的安装。
#
# 退出码：
#   0 = 没问题（本来就正常，或已被本脚本修好）
#   1 = 有问题、但当前模式没去动它（`--check` 发现缺失）
#   2 = 干不下去（参数错 / 找不到 msys2 / 找不到 glib-compile-schemas / 编译失败）
#
# ═════════════════════════════════════════════════════════════════════════════
# 安全性 / 边界
# ═════════════════════════════════════════════════════════════════════════════
#   * 动手前先把原 gschemas.compiled 备份到**仓库外**的临时目录；只备份一次，
#     保留最初那份（路径会打印）。`--restore` 可原样放回。
#   * 只碰每个 prefix 的 share/glib-2.0/schemas/gschemas.compiled 这一个文件；
#     **不装包、不改 PATH、不动仓库、不碰用户的 ~/.config**。
#   * 若某个 schemas 目录里连一个 *.gschema.xml 都没有，**拒绝编译**
#     （否则会凭空生成一个空缓存，把原本好好的环境弄坏）。
#   * 编译失败会自动把备份放回去。
#
# 已知注意点：
#   * msys2 升级 / 装包之后可能复发（post_install 没跑到）。复发就再跑一次。
#   * Linux / macOS 上通常**不需要**本脚本（发行版与 Homebrew 都自带编好的
#     缓存），直接跑 `--check` 看结论即可。
#   * 验证环节会**临时忽略** GSETTINGS_SCHEMA_DIR —— 因为要验的正是
#     "用户双击 exe、不设任何环境变量"那条路。若你另挂了 GSETTINGS_SCHEMA_DIR，
#     那只是把问题盖住了，不代表缓存已被修好。
#   * 若报 `$'\r': command not found`，说明这份脚本被 checkout 成了 CRLF
#     （本仓 core.autocrlf=true）。本机 Git Bash 实测 CRLF 也能跑（bash / ./
#     / sh 三种调用都试过）；在 Linux / macOS 上跑请先去 CR：
#       sed -i 's/\r$//' Scripts/install-gtk-filechooser-schema.sh

set -eo pipefail
# 有意不开 `set -u`：外层若以 `bash -u ...` 触发，未赋值的变量会在这里误报
# （与 Scripts/install-gtk-deps.sh 同一约定）。

# 出错时打印"行号 + 命令"，下次再炸能直接定位。
# trap 体包一层 subshell + `|| true`，免得 trap 自己再触发一次 ERR。
trap '(say "trap EXIT=$? at line $LINENO, last cmd: $BASH_COMMAND" >&2) || true' ERR

say()  { printf '[%s] %s\n' "$(date +%H:%M:%S)" "$*"; }
warn() { printf '[%s] WARN: %s\n' "$(date +%H:%M:%S)" "$*" >&2; }
fail() { printf '[%s] ERROR: %s\n' "$(date +%H:%M:%S)" "$*" >&2; exit 2; }

# GTK3 要的那条 —— 注意**不能**匹配到 org.gtk.gtk4.Settings.FileChooser
# （GTK4 那条在旧缓存里本来就有；用 -F 全名匹配，正好区分开）。
GTK3_SCHEMA='org.gtk.Settings.FileChooser'
GTK4_SCHEMA='org.gtk.gtk4.Settings.FileChooser'
DB_NAME='gschemas.compiled'

usage() {
  # 头部那段注释就是"帮助"：从第 2 行打印到 `set -eo pipefail` 的前一行。
  # 动态算边界，免得以后改头部还要同步改行号。
  local last
  last="$(grep -n '^set -eo pipefail' "$0" | head -1 | cut -d: -f1)"
  if [ -z "$last" ]; then last=60; fi
  sed -n "2,$((last - 1))p" "$0" | sed 's/^# \{0,1\}//'
}

# ---------- 0. 参数 ----------
MODE="fix"            # fix | check | restore
EXPLICIT_PREFIXES=()  # --prefix 给的（给了就不再自动发现）

while [ $# -gt 0 ]; do
  case "$1" in
    --check)     MODE="check" ;;
    --restore)   MODE="restore" ;;
    --prefix)    shift; if [ $# -eq 0 ]; then fail "--prefix 后面要跟一个路径"; fi
                 EXPLICIT_PREFIXES+=("$1") ;;
    --prefix=*)  EXPLICIT_PREFIXES+=("${1#--prefix=}") ;;
    -h|--help)   usage; exit 0 ;;
    *)           fail "不认识的参数：$1（--help 看用法）" ;;
  esac
  shift
done

# ---------- 1. 找出要处理的 <prefix> ----------
# 候选来源（去重）：
#   ① --prefix 显式给的 —— 给了就**只用**这些
#   ② msys2 自己的 shell 里设的 $MSYSTEM_PREFIX
#   ③ 常见安装位置 × 常见子环境
PREFIX_CANDIDATES=()
if [ ${#EXPLICIT_PREFIXES[@]} -gt 0 ]; then
  PREFIX_CANDIDATES=("${EXPLICIT_PREFIXES[@]}")
else
  if [ -n "${MSYSTEM_PREFIX:-}" ]; then
    PREFIX_CANDIDATES+=("$MSYSTEM_PREFIX")
  fi
  if [ -n "${MXUI_MSYS2_ROOT:-}" ]; then
    ROOTS=("$MXUI_MSYS2_ROOT")
  else
    ROOTS=(/c/msys64 /c/msys2 /c/msys32)
  fi
  for root in "${ROOTS[@]}"; do
    for sub in ucrt64 clang64 mingw64 clangarm64 mingw32; do
      PREFIX_CANDIDATES+=("$root/$sub")
    done
  done
fi

declare -A SEEN=()
SCHEMA_DIRS=()
for p in "${PREFIX_CANDIDATES[@]}"; do
  [ -n "$p" ] || continue
  # 允许 --prefix 写成 C:\msys64\ucrt64 或 C:/msys64/ucrt64；统一成 MSYS 形式再判断
  if command -v cygpath >/dev/null 2>&1; then
    p="$(cygpath -u "$p" 2>/dev/null || printf '%s' "$p")"
  fi
  d="$p/share/glib-2.0/schemas"
  if [ ! -d "$d" ]; then continue; fi
  # 解析成物理路径再比，防止 /c/msys64/ucrt64 与 /ucrt64 重复计入
  real="$(cd "$d" && pwd -P)" || continue
  if [ -n "${SEEN[$real]:-}" ]; then continue; fi
  SEEN[$real]=1
  SCHEMA_DIRS+=("$real")
done

if [ ${#SCHEMA_DIRS[@]} -eq 0 ]; then
  if [ ${#EXPLICIT_PREFIXES[@]} -gt 0 ]; then
    fail "--prefix 给的位置里没有 share/glib-2.0/schemas：${EXPLICIT_PREFIXES[*]}"
  fi
  fail "没找到任何 msys2 的 glib-2.0/schemas 目录。常见位置 /c/msys64/{ucrt64,clang64,mingw64}。
       装了 msys2 但装在别处？用 --prefix <你的 prefix> 指定，或设 MXUI_MSYS2_ROOT=<msys64 根目录>。"
fi

# ---------- 2. 小工具 ----------
# $1 = prefix → 打印它的 glib-compile-schemas 路径；找不到返回非 0
find_compiler() {
  local c
  for c in "$1/bin/glib-compile-schemas.exe" "$1/bin/glib-compile-schemas"; do
    if [ -x "$c" ]; then printf '%s' "$c"; return 0; fi
  done
  return 1
}

# $1 = 编译好的缓存路径，$2 = 要找的 schema 名 → 在就直接返回 0
db_has() {
  if [ ! -f "$1" ]; then return 1; fi
  # -a：当文本搜（缓存的 magics 里可能有 NUL 字节）；-F：全名精确匹配
  grep -aqF -e "$2" "$1"
}

# $1 = 目录 → 该目录里 *.gschema.xml 的个数
count_xml() { find "$1" -maxdepth 1 -name '*.gschema.xml' 2>/dev/null | wc -l | tr -d ' '; }

# $1 = 文件 → 字节数；文件不存在则打印空串（不要用 `wc -c < 不存在`，
# 那种重定向失败会在 stderr 留一行难看的东西）
file_size() {
  if [ -f "$1" ]; then wc -c <"$1" | tr -d ' '; fi
}

# ★ 关键：glib-compile-schemas.exe 是**原生 Windows 程序**，不认 Git Bash 的
# /c/... 这种 MSYS 路径 —— 直接传会被它拒成 "Error opening directory ...:
# No such file or directory"。有 cygpath 就转成 C:/... 形式（实测可用）；
# Linux / macOS 上没有 cygpath，也不需要转。
to_native_path() {
  if command -v cygpath >/dev/null 2>&1; then
    cygpath -m "$1" 2>/dev/null || printf '%s' "$1"
  else
    printf '%s' "$1"
  fi
}

# $1 = prefix → 该 prefix 的备份目录（仓库外，按 prefix 物理路径取名）
backup_dir_for() {
  local tag
  tag="$(printf '%s' "$1" | sed 's#^/##; s#[:/\\]#_#g')"
  printf '%s/%s' "$BACKUP_ROOT" "$tag"
}

BACKUP_ROOT="${MXUI_SCHEMA_BACKUP_DIR:-${TMPDIR:-/tmp}/mxui-gtk3-schema-backup}"
if command -v cygpath >/dev/null 2>&1; then
  BACKUP_ROOT_WIN="$(cygpath -w "$BACKUP_ROOT" 2>/dev/null || printf '%s' "$BACKUP_ROOT")"
else
  BACKUP_ROOT_WIN="$BACKUP_ROOT"
fi

# 若外面挂了 GSETTINGS_SCHEMA_DIR，先提醒一句 —— 它会盖住真实缺失。
if [ -n "${GSETTINGS_SCHEMA_DIR:-}" ]; then
  warn "检测到 GSETTINGS_SCHEMA_DIR=${GSETTINGS_SCHEMA_DIR}"
  warn "它只是把缺失「盖住」，不是修好了；本脚本的验证会临时忽略它。"
fi

say "备份目录：$BACKUP_ROOT_WIN"
say "待检查的 schemas 目录：${#SCHEMA_DIRS[@]} 个"
for d in "${SCHEMA_DIRS[@]}"; do say "  - $d"; done
echo

# ---------- 3. 扫描 ----------
PROBLEM_PREFIXES=()

scan_one() {  # $1 = schemas 目录
  local d="$1" prefix db xmln size
  prefix="${d%/share/glib-2.0/schemas}"
  db="$d/$DB_NAME"
  xmln="$(count_xml "$d")"

  size="$(file_size "$db")"
  if [ -z "$size" ]; then size='（无缓存文件）'; else size="$size 字节"; fi

  local has3='缺' has4='缺'
  if db_has "$db" "$GTK3_SCHEMA"; then has3='在'; fi
  if db_has "$db" "$GTK4_SCHEMA"; then has4='在'; fi

  # 两行：第一行给"这是哪个 prefix"，第二行给读数。basename 可能重名
  # （两个根目录下都有 ucrt64），所以第一行把完整 prefix 也带上。
  printf '  %s  (%s)\n' "$(basename "$prefix")" "$prefix"
  printf '      XML %s 个 · 缓存 %s · GTK3 FileChooser %s · GTK4 FileChooser %s\n' \
         "$xmln" "$size" "$has3" "$has4"
}

echo "── 当前状态 ────────────────────────────────────────────────────────"
for d in "${SCHEMA_DIRS[@]}"; do
  scan_one "$d"
  prefix="${d%/share/glib-2.0/schemas}"
  if ! db_has "$d/$DB_NAME" "$GTK3_SCHEMA"; then
    PROBLEM_PREFIXES+=("$prefix")
  fi
done
echo

# ---------- 4. --check：只报不动 ----------
if [ "$MODE" = "check" ]; then
  if [ ${#PROBLEM_PREFIXES[@]} -eq 0 ]; then
    say "全部正常：GTK3 的 $GTK3_SCHEMA 在缓存里能查到，不需要修。"
    exit 0
  fi
  warn "以下 prefix 缺少 $GTK3_SCHEMA（GTK3 的保存/选择文件夹形态会直接 abort）："
  for p in "${PROBLEM_PREFIXES[@]}"; do warn "  - $p"; done
  say "去掉 --check 即可修复。"
  exit 1
fi

# ---------- 5. --restore：把备份放回去 ----------
if [ "$MODE" = "restore" ]; then
  restored=0
  for p in "${SCHEMA_DIRS[@]}"; do
    p="${p%/share/glib-2.0/schemas}"
    bdir="$(backup_dir_for "$p")"
    bak="$bdir/$DB_NAME.bak"
    if [ ! -f "$bak" ]; then
      say "跳过 $p：没有备份（$bdir）"
      continue
    fi
    if [ ! -s "$bak" ]; then
      warn "跳过 $p：备份是空文件，不敢放回（$bak）"
      continue
    fi
    cp -p "$bak" "$p/share/glib-2.0/schemas/$DB_NAME"
    say "已回滚 $p/share/glib-2.0/schemas/$DB_NAME  ← $bak"
    restored=$((restored + 1))
  done
  if [ "$restored" -eq 0 ]; then
    fail "没有任何回滚动作。备份目录：$BACKUP_ROOT_WIN"
  fi
  echo
  say "回滚完成。注意：回滚是恢复到**最初那份**缓存；如果它本来就是坏的，"
  say "       GTK3 的保存/选择文件夹形态会重新开始崩。想再修好就跑不带参数的本脚本。"
  exit 0
fi

# ---------- 6. 默认：修 ----------
if [ ${#PROBLEM_PREFIXES[@]} -eq 0 ]; then
  say "全部正常：GTK3 的 $GTK3_SCHEMA 在缓存里能查到，不需要修。"
  say "（若你仍遇到点「选择文件夹」就退出，请到项目仓库提交问题，并附上本脚本的输出。）"
  exit 0
fi

for p in "${PROBLEM_PREFIXES[@]}"; do
  d="$p/share/glib-2.0/schemas"
  echo "══ 修 $p ══════════════════════════════════════════════════════════"

  xmln="$(count_xml "$d")"
  if [ "$xmln" -eq 0 ]; then
    fail "$d 里一个 *.gschema.xml 都没有 —— 拒绝编译（会凭空生成空缓存）。"
  fi

  compiler="$(find_compiler "$p")" || fail "$p 下找不到 glib-compile-schemas（msys2 里属于 glib2 包）。"
  say "编译器：$compiler（$("$compiler" --version 2>/dev/null || echo '版本未知')）"

  # --- 备份（只备份一次，保留最初那份） ---
  bdir="$(backup_dir_for "$p")"
  bak="$bdir/$DB_NAME.bak"
  if [ -f "$d/$DB_NAME" ]; then
    if [ -f "$bak" ]; then
      say "已有备份，保留不动：$bak"
    else
      mkdir -p "$bdir"
      cp -p "$d/$DB_NAME" "$bak"
      say "已备份原缓存 → $bak（$(file_size "$bak") 字节）"
    fi
  else
    say "本来就没有缓存文件，无需备份。"
  fi

  # --- 重编 ---
  # 注意：这里必须把路径转成 C:/... 再喂给 glib-compile-schemas.exe
  #（它是原生 Windows 程序，不认 MSYS 的 /c/... —— 见 to_native_path 注释）。
  before="$(file_size "$d/$DB_NAME")"
  [ -n "$before" ] || before=0
  native_d="$(to_native_path "$d")"
  say "跑：$compiler '$native_d'"
  if ! "$compiler" "$native_d" 2>&1 | sed 's/^/      /'; then
    warn "glib-compile-schemas 失败。"
    if [ -f "$bak" ]; then
      cp -p "$bak" "$d/$DB_NAME"
      warn "已自动把备份放回：$d/$DB_NAME"
    elif [ "$before" = "0" ]; then
      # 本来没有缓存，是这次跑出来的（可能是半成品）—— 删掉，恢复原状。
      rm -f "$d/$DB_NAME"
      warn "本来没有缓存，已删掉这次生成的半成品。"
    fi
    fail "编译失败，未完成：$p"
  fi
  after="$(file_size "$d/$DB_NAME")"
  [ -n "$after" ] || after=0

  # --- 验证（两层判据） ---
  ok=1
  if db_has "$d/$DB_NAME" "$GTK3_SCHEMA"; then
    say "✓ 缓存里能查到 $GTK3_SCHEMA"
  else
    warn "✗ 缓存里**仍然**查不到 $GTK3_SCHEMA"
    ok=0
  fi

  # 运行时判据：该 prefix 自己的 gsettings，且**不带** GSETTINGS_SCHEMA_DIR
  gs="$p/bin/gsettings.exe"
  if [ ! -x "$gs" ]; then gs="$p/bin/gsettings"; fi
  if [ -x "$gs" ]; then
    if env -u GSETTINGS_SCHEMA_DIR "$gs" list-schemas 2>/dev/null | grep -qxF "$GTK3_SCHEMA"; then
      say "✓ ${p##*/}/bin/gsettings list-schemas 里也能看到（不设任何环境变量）"
    else
      warn "✗ 该 prefix 的 gsettings **看不到**这条 schema —— 可能加载的不是这个 prefix 的库"
      ok=0
    fi
  else
    warn "该 prefix 下没有 gsettings，跳过运行时判据。"
  fi

  say "缓存：$before 字节 → $after 字节"
  if [ "$ok" -ne 1 ]; then
    fail "修完仍不达标：$p"
  fi
  echo
done

echo "════════════════════════════════════════════════════════════════════"
say "修好了 ${#PROBLEM_PREFIXES[@]} 个 prefix：${PROBLEM_PREFIXES[*]}"
say "备份在（只备份过一次，保留最初那份）：$BACKUP_ROOT_WIN"
say "回滚：./Scripts/install-gtk-filechooser-schema.sh --restore --prefix <prefix>"
say "复查：./Scripts/install-gtk-filechooser-schema.sh --check"
echo
say "接下来跑一次示例确认真好用（Git Bash，仓库根目录）："
say "  dotnet run Source/Samples/Sample/Sample.GTK/Sample.GTK.csproj"
say "  → 点「选择文件夹」再点「呈现一次」，应当弹出对话框且进程不退出。"
say "提示：msys2 升级/装包后可能复发，复发就再跑一次本脚本。"
exit 0
