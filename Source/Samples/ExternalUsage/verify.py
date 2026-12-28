"""Run in a fresh external directory, without any repository build imports."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
from xml.etree import ElementTree as ET


def compile_batch():
    # Only this child runs the packaged compiler. Exclude MSBuild and restore.
    start = time.perf_counter()
    with subprocess.Popen(["dotnet", *sys.argv[2:]]) as child:
        code = child.wait()
        if code:
            sys.exit(code)
        if "--batch" not in sys.argv:
            return
        if os.name == "nt":
            import ctypes
            from ctypes import wintypes as w
            class Counters(ctypes.Structure):
                _fields_ = [("cb", w.DWORD), ("faults", w.DWORD), ("peak", ctypes.c_size_t),
                            ("rest", ctypes.c_size_t * 7)]
            counters = Counters()
            if not ctypes.windll.psapi.GetProcessMemoryInfo(
                    w.HANDLE(int(child._handle)), ctypes.byref(counters), ctypes.sizeof(counters)):
                raise ctypes.WinError()
            peak = counters.peak
        else:
            import resource
            rss = resource.getrusage(resource.RUSAGE_CHILDREN).ru_maxrss
            peak = rss if sys.platform == "darwin" else rss * 1024
        with open("compiler.jsonl", "a", encoding="utf-8") as log:
            print(json.dumps(dict(seconds=time.perf_counter() - start, peak=peak)), file=log)


def check_feed(root, feed, sdk):
    # NuGet reuses cached versions even when their source has changed.
    assets = json.loads(next((root / "obj").rglob("project.assets.json")).read_text(encoding="utf-8-sig"))
    packages = [Path(p) for p in assets["packageFolders"]]
    files = {p.name.lower(): p for p in feed.glob("*.nupkg")}
    names = ["Mxui.Sdk/" + sdk] + [name for name in assets["libraries"]
                                    if name.lower().startswith(("mxui.", "microsugar.mxui."))]
    for name in names:
        package, version = name.lower().split("/")
        filename = f"{package}.{version}.nupkg"
        cached = [folder / package / version / filename for folder in packages]
        actual = next((path for path in cached if path.is_file()), None)
        if not actual or filename not in files:
            raise SystemExit(f"Package not found in both feed and cache: {name}")
        if hashlib.sha256(actual.read_bytes()).digest() != hashlib.sha256(files[filename].read_bytes()).digest():
            raise SystemExit(f"Cached package differs from feed: {name}")
    print(f"Verified {len(names)} Mxui package hashes", flush=True)


def verify():
    parser = argparse.ArgumentParser()
    parser.add_argument("feed", type=Path)
    parser.add_argument("version")
    parser.add_argument("--sdk")
    parser.add_argument("--max-seconds", type=float)
    parser.add_argument("--max-mib", type=float)
    args = parser.parse_args()
    feed = args.feed.resolve(strict=True)
    source = Path(__file__).resolve().parent
    with tempfile.TemporaryDirectory(prefix="mxui-external-") as folder:
        root = Path(folder)
        for file in ["ExternalUsage.csproj", "Mxui.Platform.props", "Compat.mxaml", "Program.cs", "verify.py"]:
            shutil.copyfile(source / file, root / file)
        (root / "global.json").write_text(json.dumps({"msbuild-sdks": {"Mxui.Sdk": args.sdk or args.version}}))
        config = ET.Element("configuration")
        sources = ET.SubElement(config, "packageSources")
        ET.SubElement(sources, "clear")
        ET.SubElement(sources, "add", key="local", value=str(feed))
        ET.SubElement(sources, "add", key="public", value="https://api.nuget.org/v3/index.json")
        mapping = ET.SubElement(config, "packageSourceMapping")
        local = ET.SubElement(mapping, "packageSource", key="local")
        for pattern in ["Mxui.*", "MicroSugar.Mxui.*"]:
            ET.SubElement(local, "package", pattern=pattern)
        ET.SubElement(ET.SubElement(mapping, "packageSource", key="public"), "package", pattern="*")
        ET.ElementTree(config).write(root / "NuGet.Config", encoding="utf-8")
        for number in range(132):
            (root / f"Page{number:03}.mxaml").write_text(
                f'<DrawingScene xmlns="urn:mxui:drawing"><DrawingStack>'
                f'<DrawingTextBlock Text="Sample {number}"/><DrawingButton Content="OK"/>'
                '</DrawingStack></DrawingScene>', encoding="utf-8")
        props = ["-p:Configuration=Release", "-p:MxuiVersion=" + args.version, "-p:PythonExe=" + sys.executable]
        subprocess.run(["dotnet", "restore", *props], cwd=root, check=True)
        check_feed(root, feed, args.sdk or args.version)
        start = time.perf_counter()
        subprocess.run(["dotnet", "build", "--no-restore", *props], cwd=root, check=True)
        elapsed = time.perf_counter() - start
        count = len(list((root / "obj").rglob("*.mxaml.g.cs")))
        if count != 133:
            raise SystemExit(f"Expected 133 generated sources, got {count}")
        batches = [json.loads(line) for line in (root / "compiler.jsonl").read_text().splitlines()]
        peak = max(batch["peak"] for batch in batches) / 1048576
        print(f"C150 files={count} cold_s={elapsed:.3f} compiler_s={sum(b['seconds'] for b in batches):.3f} "
              f"compiler_peak_MiB={peak:.2f}", flush=True)
        subprocess.run(["dotnet", str(next((root / "bin").rglob("ExternalUsage.dll")))], cwd=root, check=True)
        if peak <= 0 or (args.max_mib is not None and peak > args.max_mib):
            raise SystemExit("Compiler peak working set outside budget")
        if args.max_seconds is not None and elapsed > args.max_seconds:
            raise SystemExit("Cold build exceeded budget")


if __name__ == "__main__":
    if sys.argv[1:2] == ["--compiler"]:
        compile_batch()
    else:
        verify()
