"""Measure a clean external Mxui.Sdk build. Use the same empty work path across runs."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import time


def generate(root, version):
    (root / "Probe.csproj").write_text(
        f'<Project Sdk="Mxui.Sdk/{version}">\n'
        '  <PropertyGroup><RootNamespace>Probe</RootNamespace><OutputType>Library</OutputType></PropertyGroup>\n'
        '</Project>\n', encoding="utf-8")
    for i in range(133):
        (root / f"Page{i:03}.mxaml").write_text(
            '<DrawingScene xmlns="http://www.microsugar.com/mxui">\n'
            f'  <DrawingStack><DrawingTextBlock Text="Page {i}"/><DrawingButton Content="Open {i}"/></DrawingStack>\n'
            '</DrawingScene>\n', encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="New isolated directory outside the repository")
    parser.add_argument("--version", default="0.1.0-preview.5", choices=["0.1.0-preview.4", "0.1.0-preview.5"])
    parser.add_argument("--compiler", type=Path, help="Override only the compiler DLL for a source comparison")
    parser.add_argument("--serial", action="store_true")
    parser.add_argument("--compare", type=Path, help="Prior hashes.json from the identical absolute work path")
    parser.add_argument("--max-ms", type=int, help="Approved host budget, excluding restore")
    args = parser.parse_args()
    root = args.directory.resolve()
    root.mkdir(parents=True)
    generate(root, args.version)
    env = os.environ.copy()
    for key in ("MxuiSourceRoot", "MXUI_SOURCE_ROOT", "DrawingStyleCompilerCommand", "MxuiStyleCompilerBatching"):
        env.pop(key, None)
    if args.compiler:
        compiler = args.compiler.resolve(strict=True)
        env.update(DrawingStyleCompilerCommand=f'dotnet "{compiler}"', MxuiStyleCompilerBatching="true")
    if args.serial:
        env["DOTNET_PROCESSOR_COUNT"] = "1"
    with (root / "build.log").open("wb") as log:
        def run(*command):
            subprocess.run(command, cwd=root, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
        run("dotnet", "restore", "-p:Configuration=Release")
        start = time.perf_counter_ns()
        run("dotnet", "build", "-c", "Release", "--no-restore", "-clp:PerformanceSummary", "-v:n")
        ms = (time.perf_counter_ns() - start) / 1e6
    files = sorted((root / "obj").rglob("Page*.mxaml.g.cs"))
    if [p.name for p in files] != [f"Page{i:03}.mxaml.g.cs" for i in range(133)]:
        raise SystemExit("Expected exactly 133 generated pages")
    hashes = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in files}
    (root / "hashes.json").write_text(json.dumps(hashes, indent=2), encoding="utf-8")
    result = dict(version=args.version, serial=args.serial, pages=len(files), build_ms=ms,
                  compiler_sha256=hashlib.sha256(compiler.read_bytes()).hexdigest() if args.compiler else None)
    print(json.dumps(result), flush=True)
    (root / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    if args.compare:
        reference = json.loads(args.compare.read_text(encoding="utf-8"))
        changed = sorted(k for k in hashes.keys() | reference.keys() if hashes.get(k) != reference.get(k))
        if changed:
            raise SystemExit(f"Generated output changed: {changed}")
    if args.max_ms is not None and ms > args.max_ms:
        raise SystemExit(f"Cold build exceeded {args.max_ms} ms")


if __name__ == "__main__":
    main()
