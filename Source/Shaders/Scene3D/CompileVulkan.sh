#!/usr/bin/env bash
set -euo pipefail

GLSLC="${GLSLC:-glslc}"
SPIRV_VAL="${SPIRV_VAL:-spirv-val}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

command -v "$GLSLC" >/dev/null 2>&1 || { echo "ERROR: '$GLSLC' not found in PATH (install Vulkan SDK / shaderc)." >&2; exit 1; }
command -v "$SPIRV_VAL" >/dev/null 2>&1 || { echo "ERROR: '$SPIRV_VAL' not found in PATH (install spirv-tools)." >&2; exit 1; }

sha256_file() {
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$1" | awk '{print toupper($1)}'
  else
    shasum -a 256 "$1" | awk '{print toupper($1)}'
  fi
}

for stage in scene_mesh.vert scene_mesh.frag line_point.vert line_point.frag; do
  src="$ROOT/$stage"
  out="$ROOT/$stage.spv"
  "$GLSLC" --target-env=vulkan1.0 -Werror "$src" -o "$out"
  "$SPIRV_VAL" --target-env vulkan1.0 "$out"
  hash="$(sha256_file "$out")"
  echo "Vulkan OK: $stage.spv SHA256=$hash"
done
