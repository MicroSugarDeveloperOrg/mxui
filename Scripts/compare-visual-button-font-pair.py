#!/usr/bin/env python3
"""Compare two captured M53 builds, or replay the fixed-size override on one build."""
import argparse
import json
from pathlib import Path

from PIL import Image


def image(path):
    with Image.open(path) as png:
        return png.convert("RGBA")


def changed(a, b):
    if a.size != b.size:
        raise ValueError("Physical image dimensions differ")
    return {i for i, (x, y) in enumerate(zip(a.getdata(), b.getdata()))
            if any(abs(p - q) > 2 for p, q in zip(x, y))}


def capture_dir(report, renderer, commit):
    data = json.loads((report / "visual-tier-summary.json").read_text(encoding="utf-8-sig"))
    if data["SourceCommit"] != commit:
        raise ValueError(f"{report} was built for {data['SourceCommit']}, expected {commit}")
    gate = f"button-font-{renderer}"
    if not any(row["Gate"] == gate and row["Verified"] for row in data["Runs"]):
        raise ValueError(f"No completed {gate} captured in {report}")
    return report / "captures" / gate


def compare(before, after, renderer, dpi, controlled, output):
    prefix = f"button-font-{renderer}-dpi{dpi}"
    old = before / (prefix + ("-16" if controlled else ""))
    new = after / (prefix + ("-14" if controlled else ""))
    load = lambda stem, suffix: image(stem.with_name(stem.name + suffix + ".png"))
    old_info = json.loads(old.with_name(old.name + "-actual.json").read_text(encoding="utf-8"))
    new_info = json.loads(new.with_name(new.name + "-actual.json").read_text(encoding="utf-8"))
    if [old_info["GlyphFontSize"], new_info["GlyphFontSize"]] != [16, 14]:
        raise ValueError(f"{dpi}% did not capture 16 and 14 DIP glyphs")
    if old_info["FontSha256"] != new_info["FontSha256"]:
        raise ValueError("The two passes used different font bytes")
    a, b = load(old, "-actual"), load(new, "-actual")
    ac, bc = load(old, "-chrome"), load(new, "-chrome")
    ink = changed(a, ac) | changed(b, bc)
    delta = changed(a, b)
    outside = delta - ink
    chrome = changed(ac, bc)
    geometry = {k: abs(old_info["Button"][k] - new_info["Button"][k]) for k in ("X", "Y", "Width", "Height")}
    diff = Image.new("RGBA", a.size)
    diff.putdata([(255, 40, 0, 255) if i in outside else (255, 0, 255, 255) if i in delta
                  else (0, 0, 0, 0) for i in range(a.width * a.height)])
    diff.save(output / (prefix + "-diff.png"))
    return {"dpi": dpi, "insideGlyphMask": len(delta & ink), "outsideGlyphMask": len(outside),
            "chromeDelta": len(chrome), "outerBoundsDips": geometry, "before": old_info, "after": new_info,
            "passes": bool(delta) and not outside and not chrome and max(geometry.values()) <= .05}


def main():
    options = argparse.ArgumentParser(description=__doc__)
    options.add_argument("--before", type=Path, required=True)
    options.add_argument("--after", type=Path, required=True)
    options.add_argument("--before-commit", required=True)
    options.add_argument("--after-commit", required=True)
    options.add_argument("--renderer", choices=("gdi", "skia"), required=True)
    options.add_argument("--output", type=Path, required=True)
    options.add_argument("--controlled", action="store_true")
    args = options.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    before = capture_dir(args.before, args.renderer, args.before_commit)
    after = capture_dir(args.after, args.renderer, args.after_commit)
    rows = [compare(before, after, args.renderer, dpi, args.controlled, args.output)
            for dpi in (100, 125, 150, 200)]
    summary = {"renderer": args.renderer, "controlledOverride": args.controlled, "beforeCommit": args.before_commit,
               "afterCommit": args.after_commit, "channelTolerance": 2, "results": rows}
    (args.output / "summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    return 0 if all(row["passes"] for row in rows) else 1


if __name__ == "__main__":
    raise SystemExit(main())
