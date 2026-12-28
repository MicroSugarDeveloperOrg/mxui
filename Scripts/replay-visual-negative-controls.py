#!/usr/bin/env python3
"""Replay the fixed Windows M37 and M47 archives with the original comparators."""
import argparse
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from PIL import Image, ImageChops


def digest(data):
    return sha256(data).hexdigest()


def rgba(data):
    with Image.open(BytesIO(data)) as png:
        return png.convert("RGBA")


def pixel_count(before, after):
    a, b = rgba(before), rgba(after)
    if a.size != b.size:
        raise ValueError(f"The original physical size changed: {a.size} to {b.size}")
    bands = ImageChops.difference(a, b).split()
    maximum = bands[0]
    for channel in bands[1:]:
        maximum = ImageChops.lighter(maximum, channel)
    return sum(maximum.histogram()[3:])


def geometry(before, after):
    a, b = json.loads(before), json.loads(after)
    if a.keys() != b.keys() or any(a[name].keys() != b[name].keys() for name in a):
        raise ValueError("Geometry keys changed")
    return max((abs(a[name][key] - b[name][key]) for name in a for key in ("X", "Y", "Width", "Height")), default=0)


def replay(name, relative, expected, baseline_png, baseline_json, candidate_png, candidate_json):
    count = pixel_count(baseline_png, candidate_png)
    delta = geometry(baseline_json, candidate_json)
    return {"case": name, "path": relative, "referencePngSha256": digest(baseline_png),
            "negativePngSha256": digest(candidate_png), "referenceGeometrySha256": digest(baseline_json),
            "negativeGeometrySha256": digest(candidate_json), "positiveMatchesApproved": baseline_png == expected,
            "changedPixels": count, "geometryDeltaDip": delta, "oldPixelGateRejects": count > 8,
            "oldGeometryGateRejects": delta > .05}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--m37", type=Path, required=True)
    parser.add_argument("--m47", type=Path, required=True)
    parser.add_argument("--references", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    rows = []
    with ZipFile(args.m37) as m37:
        for name in sorted(n for n in m37.namelist() if n.startswith("components/") and n.endswith("-date.png")):
            reference = args.references / name
            png = reference.read_bytes()
            rows.append(replay("M37", name, png, png, reference.with_suffix(".json").read_bytes(),
                               m37.read(name), m37.read(PurePosixPath(name).with_suffix(".json").as_posix())))
    with ZipFile(args.m47) as m47:
        for before in sorted(n for n in m47.namelist() if n.startswith("before/") and n.endswith(".png")):
            name = before.removeprefix("before/")
            after = "after/" + name
            rows.append(replay("M47", name, (args.references / name).read_bytes(), m47.read(before),
                               m47.read(PurePosixPath(before).with_suffix(".json").as_posix()),
                               m47.read(after), m47.read(PurePosixPath(after).with_suffix(".json").as_posix())))
    counts = {name: sum(row["case"] == name for row in rows) for name in ("M37", "M47")}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    evidence = {"archiveM37Sha256": digest(args.m37.read_bytes()), "archiveM47Sha256": digest(args.m47.read_bytes()),
                "counts": counts, "channelTolerance": 2, "pixelLimit": 8, "geometryToleranceDip": .05, "rows": rows}
    args.output.write_text(json.dumps(evidence, indent=2) + "\n", encoding="utf-8")
    return 0 if counts == {"M37": 32, "M47": 64} and all(row["positiveMatchesApproved"] and
        row["oldPixelGateRejects"] and not row["oldGeometryGateRejects"] for row in rows) else 1


if __name__ == "__main__":
    raise SystemExit(main())
