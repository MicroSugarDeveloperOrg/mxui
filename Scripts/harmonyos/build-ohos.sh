#!/usr/bin/env bash
# Unified Linux / macOS entry point for HarmonyOS 5.0 (API 12+) NativeAOT
# cross-build, HAP packaging, and hdc device deployment.

set -euo pipefail

COMMAND="${1:-doctor}"
shift || true

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
PROJECT="${REPO_ROOT}/Source/Samples/Sample/Sample.HarmonyOS/Sample.HarmonyOS.csproj"
HAP_DIR=""
ABI="arm64-v8a"
CONFIGURATION="Release"
BUNDLE_NAME=""
LOG_TAG=""
ABILITY_NAME="EntryAbility"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --project) PROJECT="$2"; shift 2 ;;
    --hap-dir) HAP_DIR="$2"; shift 2 ;;
    --abi) ABI="$2"; shift 2 ;;
    --configuration|-c) CONFIGURATION="$2"; shift 2 ;;
    --bundle) BUNDLE_NAME="$2"; shift 2 ;;
    --log-tag) LOG_TAG="$2"; shift 2 ;;
    --ability) ABILITY_NAME="$2"; shift 2 ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done

if [[ -z "${HAP_DIR}" ]]; then
  HAP_DIR="$(dirname "${PROJECT}")/Platforms/HarmonyOS/hap"
  if [[ ! -d "${HAP_DIR}" ]]; then HAP_DIR="$(dirname "${PROJECT}")/hap"; fi
fi

case "${ABI}" in
  arm64-v8a) RID="linux-musl-arm64" ;;
  x86_64)    RID="linux-musl-x64" ;;
  *) echo "Unsupported ABI: ${ABI} (expected arm64-v8a or x86_64)" >&2; exit 2 ;;
esac

HOST_OS="$(uname -s)"

resolve_native_dir() {
  local ndk="${OHOS_NDK_HOME:-}"
  if [[ -z "${ndk}" ]]; then return 1; fi
  if [[ -x "${ndk}/llvm/bin/clang" ]]; then echo "${ndk}"; return 0; fi
  if [[ -x "${ndk}/native/llvm/bin/clang" ]]; then echo "${ndk}/native"; return 0; fi
  return 1
}

resolve_tool() {
  local name="$1"; shift
  if command -v "${name}" >/dev/null 2>&1; then
    command -v "${name}"
    return 0
  fi
  if [[ -n "${OHOS_CLT_HOME:-}" ]]; then
    for rel in "$@"; do
      if [[ -x "${OHOS_CLT_HOME}/${rel}" ]]; then
        echo "${OHOS_CLT_HOME}/${rel}"
        return 0
      fi
    done
  fi
  return 1
}

cmd_doctor() {
  local ok=0
  echo "=== Mxui HarmonyOS 5.0 Toolchain Doctor (${HOST_OS}) ==="
  echo "RepoRoot: ${REPO_ROOT}"
  echo "ABI / RID: ${ABI} / ${RID}"

  if command -v dotnet >/dev/null 2>&1; then
    echo "[OK] dotnet: $(command -v dotnet)"
    dotnet --list-sdks | sed 's/^/     /'
  else
    echo "[FAIL] dotnet not found in PATH"
    ok=1
  fi

  local native_dir=""
  if native_dir="$(resolve_native_dir)"; then
    echo "[OK] OHOS_NDK_HOME native dir: ${native_dir}"
    for pair in \
      "clang:${native_dir}/llvm/bin/clang" \
      "ld.lld:${native_dir}/llvm/bin/ld.lld" \
      "llvm-readobj:${native_dir}/llvm/bin/llvm-readobj" \
      "sysroot:${native_dir}/sysroot"; do
      local label="${pair%%:*}"
      local path="${pair#*:}"
      if [[ -e "${path}" ]]; then
        echo "[OK]   ${label}: ${path}"
      else
        echo "[FAIL] ${label} missing: ${path}"
        ok=1
      fi
    done
    if [[ "${HOST_OS}" == "Darwin" ]] && command -v xattr >/dev/null 2>&1; then
      if xattr -p com.apple.quarantine "${native_dir}/llvm/bin/clang" >/dev/null 2>&1; then
        echo "[WARN] macOS quarantine attribute detected on clang. Run:"
        echo "       xattr -dr com.apple.quarantine \"${OHOS_NDK_HOME}\""
      fi
    fi
  else
    echo "[FAIL] OHOS_NDK_HOME is unset or invalid (expected <project-root>/mxenv/ohos-ndk-5.0)"
    ok=1
  fi

  local hvigor ohpm hdc
  if hvigor="$(resolve_tool hvigorw bin/hvigorw)"; then
    echo "[OK] hvigorw: ${hvigor}"
  else
    echo "[WARN] hvigorw not found (needed for 'hap')"
  fi
  if ohpm="$(resolve_tool ohpm bin/ohpm)"; then
    echo "[OK] ohpm: ${ohpm}"
  else
    echo "[WARN] ohpm not found (needed for 'hap')"
  fi
  if hdc="$(resolve_tool hdc sdk/default/openharmony/toolchains/hdc toolchains/hdc)"; then
    echo "[OK] hdc: ${hdc}"
    "${hdc}" list targets 2>&1 | sed 's/^/     /' || true
  else
    echo "[WARN] hdc not found (needed for 'deploy')"
  fi

  if [[ "${ok}" -ne 0 ]]; then
    echo ""
    echo "Doctor result: MISSING REQUIRED NATIVEAOT/NDK PREREQUISITES."
    exit 2
  fi
  echo ""
  echo "Doctor result: READY for NativeAOT cross-compile."
}

cmd_aot() {
  local native_dir=""
  native_dir="$(resolve_native_dir)" || { echo "OHOS_NDK_HOME is unset or invalid. Run doctor first." >&2; exit 2; }
  echo "Publishing HarmonyOS NativeAOT (${ABI} / ${RID} / ${CONFIGURATION})..."
  PATH="${native_dir}/llvm/bin:${PATH}" dotnet publish "${PROJECT}" \
    -c "${CONFIGURATION}" \
    -r "${RID}" \
    -p:MxuiHarmonyOSAot=true \
    -p:OhosAbi="${ABI}" \
    -p:OhosHapProjectDir="${HAP_DIR}"
}

cmd_hap() {
  local hvigor ohpm
  hvigor="$(resolve_tool hvigorw bin/hvigorw tools/hvigor/bin/hvigorw)" || { echo "hvigorw not found. Set OHOS_CLT_HOME." >&2; exit 2; }
  ohpm="$(resolve_tool ohpm bin/ohpm tools/ohpm/bin/ohpm || true)"
  local build_mode
  build_mode="$(echo "${CONFIGURATION}" | tr '[:upper:]' '[:lower:]')"
  # hvigor finds the SDK of the installed tools only through this variable.
  if [[ -z "${DEVECO_SDK_HOME:-}" && -n "${OHOS_CLT_HOME:-}" && -d "${OHOS_CLT_HOME}/sdk" ]]; then
    export DEVECO_SDK_HOME="${OHOS_CLT_HOME}/sdk"
  fi
  # The packaging step starts java. DevEco Studio carries its own runtime.
  if ! command -v java >/dev/null 2>&1; then
    local java_dir
    for java_dir in jbr/bin jbr/Contents/Home/bin; do
      if [[ -x "${OHOS_CLT_HOME:-}/${java_dir}/java" ]]; then export PATH="${OHOS_CLT_HOME}/${java_dir}:${PATH}"; break; fi
    done
  fi
  (
    cd "${HAP_DIR}"
    if [[ -n "${ohpm}" && ( ! -d oh_modules || ! -d entry/oh_modules ) ]]; then
      "${ohpm}" install --all
    fi
    "${hvigor}" assembleHap --mode module -p product=default -p buildMode="${build_mode}" --no-daemon
  )
}

cmd_deploy() {
  local hdc
  hdc="$(resolve_tool hdc sdk/default/openharmony/toolchains/hdc toolchains/hdc)" || { echo "hdc not found. Set OHOS_CLT_HOME." >&2; exit 2; }
  local hap
  hap="$(find "${HAP_DIR}/entry/build" -name '*.hap' -type f 2>/dev/null | head -n 1 || true)"
  if [[ -z "${hap}" ]]; then
    echo "No built .hap found under ${HAP_DIR}/entry/build. Run hap first." >&2
    exit 2
  fi
  if [[ -z "${BUNDLE_NAME}" ]]; then
    BUNDLE_NAME="$(sed -n 's/.*"bundleName"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "${HAP_DIR}/AppScope/app.json5" | head -n 1)"
  fi
  if [[ -z "${LOG_TAG}" ]]; then
    LOG_TAG="$(sed -n "s/.*TAG[[:space:]]*=[[:space:]]*'\([^']*\)'.*/\1/p" "${HAP_DIR}/entry/src/main/ets/Options.ets" | head -n 1)"
  fi
  if [[ -z "${BUNDLE_NAME}" || -z "${LOG_TAG}" ]]; then
    echo "Could not read bundleName or TAG from ${HAP_DIR}. Pass --bundle and --log-tag." >&2
    exit 2
  fi
  echo "Installing ${hap}..."
  "${hdc}" install -r "${hap}"
  echo "Starting ${BUNDLE_NAME}/${ABILITY_NAME}..."
  "${hdc}" shell aa start -a "${ABILITY_NAME}" -b "${BUNDLE_NAME}"
  echo "Streaming ${LOG_TAG} hilog (Ctrl+C to stop)..."
  "${hdc}" hilog -T "${LOG_TAG}"
}

case "${COMMAND}" in
  doctor) cmd_doctor ;;
  aot)    cmd_aot ;;
  hap)    cmd_hap ;;
  deploy) cmd_deploy ;;
  *) echo "Usage: $0 <doctor|aot|hap|deploy> [--abi arm64-v8a|x86_64] [-c Debug|Release] [--project PATH] [--hap-dir PATH]" >&2; exit 2 ;;
esac
