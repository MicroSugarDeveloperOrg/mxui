#!/usr/bin/env bash
# Android 桥接与 Sample 的构建包装脚本（Windows + Git Bash / msys2 环境，也可在 Linux、macOS 上运行）。
# 下面的 PATHEXT、.exe 与反斜杠路径只针对 Windows；其他系统要用 MXUI_ANDROID_SDK / MXUI_JAVA_HOME 指定路径。
#
# ─────────────────────────────────────────────────────────────────────────────
# 为什么需要这个脚本：XA5300 是误报，真凶是 PATHEXT
# ─────────────────────────────────────────────────────────────────────────────
#
# 在 Git Bash 里直接 `dotnet build Mxui.Android.csproj` 会失败：
#
#   error XA5300: The Android SDK directory could not be found.
#   error XA5300: To use a custom SDK path for a command line build,
#                 set the 'AndroidSdkDirectory' MSBuild property to the custom path.
#
# 这条报错**极具误导性** —— 它把人引向"去装 Android SDK"，
# 但本机 Android SDK 与 JDK 其实都是好的（见下方"本机实际环境"）。
#
# 用 `-v:diag` 抓 ResolveSdks 任务内部栈，真相才露出来：
#
#   System.ArgumentException: Could not find required file `jar` within
#     `C:\Program Files\Android\openjdk\jdk-21.0.8`; is this a valid JDK?
#       at Xamarin.Android.Tools.JdkInfo.ValidateFile(String name, String path)
#       at Xamarin.Android.Tools.JdkInfo.RequireExecutableInDirectory(String binPath, String fileName)
#       at Xamarin.Android.Tools.JdkInfo..ctor(String homePath, String locator, Action`2 logger)
#       at Xamarin.Android.Tools.JdkInfo.TryGetJdkInfo(String path, Action`2 logger, String locator)
#       at Xamarin.Android.Tasks.MonoAndroidHelper.GetJdkInfo(...)
#       at Xamarin.Android.Tasks.ResolveSdks.RunTask()
#
# 链条是这样的：
#
#   1. `JdkInfo.ValidateFile` 要在 <jdk>/bin 下确认存在名为 `jar` 的可执行文件。
#      在 Windows 上真名是 `jar.exe`，它靠 **`PATHEXT` 环境变量**把 `jar` 补全成 `jar.exe`
#      （这也是为什么本仓库 .gitignore 里那条 `jarsigner` 之外，
#        AndroidSdk.dll 的字符串表里有 `PATHEXT`、`adb`、`zipalign`、`keytool` 等名字，
#        它们全都只写短名、靠 PATHEXT 补扩展名）。
#
#   2. **Git Bash 启动的进程里 `PATHEXT` 是空的**（实测 `os.environ['PATHEXT']` 为 None）。
#      Windows 系统级 PATHEXT 是 `.COM;.EXE;.BAT;.CMD;.VBS;.VBE;.JS;.JSE;.WSF;.WSH;.MSC`，
#      用户级未设置 —— 但 msys2/PortableGit 不会把它注入到子进程环境。
#
#   3. 于是 ValidateFile 找不到 `jar` → 抛 ArgumentException
#      → JdkInfo 校验失败 → ResolveSdks 任务 FAILED
#      → 而 ResolveSdks 的失败**统一**报成 XA5300（"SDK directory could not be found"），
#        哪怕它其实是在校验 JDK 这一步挂的。这就是误报的来源。
#
# 修复：把 PATHEXT 显式补回来即可。本脚本做三件事：
#   1. 补 PATHEXT（核心修复）
#   2. 显式传 AndroidSdkDirectory / JAVA_HOME，避免依赖注册表探测
#   3. 预检路径，把"环境问题"和"代码问题"在构建前就区分开
#
# ─────────────────────────────────────────────────────────────────────────────
# 本机实际环境（2026-09-16 实测，均无需重装）
# ─────────────────────────────────────────────────────────────────────────────
#   Android SDK : C:\Program Files (x86)\Android\android-sdk
#                 ├─ platforms/android-35, android-36, android-36.1
#                 ├─ build-tools/35.0.0, 35.0.1, 36.0.0
#                 ├─ cmdline-tools / platform-tools / licenses
#                 └─ system-images
#   JDK         : C:\Program Files\Android\openjdk\jdk-21.0.8  (Microsoft OpenJDK 21.0.8 LTS)
#                 实测 java/jar 均可运行；那条 "Could not find required file `jar`"
#                 是 PATHEXT 缺失导致的**假警报**，不是 JDK 损坏。
#
# ─────────────────────────────────────────────────────────────────────────────
# 用法（在仓库根目录）
# ─────────────────────────────────────────────────────────────────────────────
#   # 默认：构建三个 Android 桥接（Mxui.Android / .Render / .WebView）
#   ./Scripts/build-android.sh
#
#   # 构建 + 打 APK 的完整 Sample（首次约 3~6 分钟）
#   ./Scripts/build-android.sh sample
#
#   # 构建全部（桥接 + Sample）
#   ./Scripts/build-android.sh all
#
#   # 只跑环境预检，不构建
#   ./Scripts/build-android.sh check
#
# 可用环境变量覆盖路径（默认即上面实测值）：
#   MXUI_ANDROID_SDK / MXUI_JAVA_HOME
#
# 退出码：
#   0 = 成功（或 check 全部通过）
#   1 = 环境预检失败（SDK/JDK 路径不对，需要人工处理后重跑）
#   2 = 构建失败（编译错误，属代码问题）
#
# ─────────────────────────────────────────────────────────────────────────────
# 注意：这些洞一旦被上游修掉就可以删掉本脚本
# ─────────────────────────────────────────────────────────────────────────────
# 若将来 Microsoft.Android.Sdk 的 JdkInfo 改为不依赖 PATHEXT（比如直接用
# `jar.exe` 短名 + File.Exists），或 Git Bash 开始透传 PATHEXT，
# 那么 `PATHEXT=... dotnet build` 就不再必需。届时可用下面的方式自查：
#   - 不设 PATHEXT 直接构建，若能过 → 本脚本可以退休了。
# 在此之前，请走本脚本或手动补 PATHEXT。

set -eo pipefail

trap '(printf "ERROR at line %s, last cmd: %s\n" "$LINENO" "$BASH_COMMAND" >&2) || true' ERR

say()  { printf '[%s] %s\n' "$(date +%H:%M:%S)" "$*" ; }
fail() { printf '[%s] ERROR: %s\n' "$(date +%H:%M:%S)" "$*" >&2 ; exit "${2:-1}" ; }

# ---------- 0. 定位仓库根 ----------
SELF_DIR="$(cd "$(dirname "$0")" && pwd)"
REPO_ROOT="$(cd "$SELF_DIR/.." && pwd)"
cd "$REPO_ROOT"
say "仓库根: $REPO_ROOT"

case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) HOST_WINDOWS=1; EXE='.exe' ;;
  *) HOST_WINDOWS=0; EXE='' ;;
esac

# ---------- 1. 补 PATHEXT（只有 Windows 需要） ----------
# Windows 默认值。用 -z 判空而非判等，避免用户已有自定义 PATHEXT 时被覆盖。
# 若在 msys2 上 PATHEXT 已存在，则原样保留。
DEFAULT_PATHEXT='.COM;.EXE;.BAT;.CMD;.VBS;.VBE;.JS;.JSE;.WSF;.WSH;.MSC'
if [[ "$HOST_WINDOWS" -eq 0 ]]; then
  :
elif [[ -z "${PATHEXT:-}" ]]; then
  export PATHEXT="$DEFAULT_PATHEXT"
  say "PATHEXT 为空（Git Bash 不注入）→ 已补为 Windows 默认值"
else
  say "PATHEXT 已存在，保留原值"
fi
# 必须 export 才能传给 dotnet → MSBuild → ResolveSdks 任务的进程。
if [[ "$HOST_WINDOWS" -eq 1 ]]; then export PATHEXT; fi

# ---------- 2. 解析 SDK / JDK 路径 ----------
ANDROID_SDK="${MXUI_ANDROID_SDK:-C:/Program Files (x86)/Android/android-sdk}"
JAVA_HOME_DIR="${MXUI_JAVA_HOME:-C:/Program Files/Android/openjdk/jdk-21.0.8}"

# Windows 上 msbuild 属性用反斜杠风格更稳（路径含空格时由 MSBuild 自行处理）
ANDROID_SDK_ARG="$ANDROID_SDK"
JAVA_HOME_ARG="$JAVA_HOME_DIR"
if [[ "$HOST_WINDOWS" -eq 1 ]]; then
  ANDROID_SDK_ARG="$(printf '%s' "$ANDROID_SDK" | tr '/' '\\')"
  JAVA_HOME_ARG="$(printf '%s' "$JAVA_HOME_DIR" | tr '/' '\\')"
fi

export JAVA_HOME="$JAVA_HOME_DIR"
export ANDROID_HOME="$ANDROID_SDK"
export ANDROID_SDK_ROOT="$ANDROID_SDK"

# ---------- 3. 环境预检 ----------
# 把"环境不对"与"代码编不过"分开报，免得后续又把 XA5300 当成缺 SDK。
say "Android SDK : $ANDROID_SDK"
say "JDK         : $JAVA_HOME_DIR"

PRECHECK_FAILED=0

if [[ ! -d "$ANDROID_SDK" ]]; then
  printf '  [x] Android SDK 目录不存在\n' >&2
  PRECHECK_FAILED=1
else
  [[ -d "$ANDROID_SDK/platforms"   ]] || { printf '  [!] 缺 platforms/ 目录\n'   >&2; }
  [[ -d "$ANDROID_SDK/build-tools" ]] || { printf '  [!] 缺 build-tools/ 目录\n' >&2; }
  printf '  [v] Android SDK 就绪\n'
fi

if [[ ! -x "$JAVA_HOME_DIR/bin/java$EXE" ]]; then
  printf '  [x] 找不到 %s/bin/java%s\n' "$JAVA_HOME_DIR" "$EXE" >&2
  PRECHECK_FAILED=1
elif [[ ! -x "$JAVA_HOME_DIR/bin/jar$EXE" ]]; then
  printf '  [x] 找不到 %s/bin/jar%s\n' "$JAVA_HOME_DIR" "$EXE" >&2
  PRECHECK_FAILED=1
else
  printf '  [v] JDK 就绪（java%s + jar%s 均在）\n' "$EXE" "$EXE"
fi

if [[ "$PRECHECK_FAILED" -ne 0 ]]; then
  fail "环境预检未通过；请确认 MXUI_ANDROID_SDK / MXUI_JAVA_HOME，或检查上面标 [x] 的项。" 1
fi

if [[ "${1:-}" == "check" ]]; then
  say "预检通过（check 模式，不执行构建）"
  exit 0
fi

# ---------- 4. 组装 MSBuild 参数 ----------
# SourceLinkEnabled=false：CI / 命令行构建不必探测 git 远端（与 .vscode/tasks.json 一致）。
MSBUILD_ARGS=(
  "--nologo"
  "-p:SourceLinkEnabled=false"
  "-p:AndroidSdkDirectory=$ANDROID_SDK_ARG"
  "-p:JavaSdkDirectory=$JAVA_HOME_ARG"
)

build() {
  local proj="$1"
  say "构建 $proj"
  if dotnet build "$proj" "${MSBUILD_ARGS[@]}"; then
    say "OK: $proj"
  else
    fail "构建失败: $proj（若报错是 CS**** 则为代码问题；XA5300 请先跑 check 复核环境）" 2
  fi
}

# ---------- 5. 按模式执行 ----------
MODE="${1:-bridges}"

BRIDGES=(
  "Source/Bridges/Mxui.Android/Mxui.Android.csproj"
  "Source/Bridges/Mxui.Android.Render/Mxui.Android.Render.csproj"
)
SAMPLE="Source/Samples/Sample/Sample.Android/Sample.Android.csproj"

case "$MODE" in
  bridges)
    for p in "${BRIDGES[@]}"; do build "$p"; done
    ;;
  sample)
    build "$SAMPLE"
    ;;
  all)
    for p in "${BRIDGES[@]}"; do build "$p"; done
    build "$SAMPLE"
    ;;
  *)
    fail "未知模式 '$MODE'；可用：bridges | sample | all | check" 1
    ;;
esac

say "全部完成。"
if [[ "$MODE" != "sample" ]]; then say "桥接产物在 Binary/library/<项目名>/<配置>/net10.0-android/"; fi
if [[ "$MODE" != "bridges" ]]; then say "样例 APK 在 Binary/samples/Sample.Android/<配置>/net10.0-android/"; fi
say "提示：APK 安装到设备后若锁住 Controls.dll，重新构建前先 am force-stop 目标应用。"
