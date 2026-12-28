"""Verify ScopedThemeChecks window PNGs at GTK scale 1 and Pixel Fold 420 dpi.

Run with Python and Pillow, passing the capture directory and before/after.
Use the GTK client window (no decorations), the Pixel Fold 2208x1840 display
and a 1x Chromium viewport. Coordinates are inside the label, away from text.
"""
import sys
from pathlib import Path
from PIL import Image


def pixel(name, x, y):
    with Image.open(directory / (name + ".png")) as image:
        return image.convert("RGB").getpixel((x, y))


directory = Path(sys.argv[1])
stage = sys.argv[2]
failures = []
for platform in ("GTK", "GTK4", "android", "browser"):
    prefix = f"{platform}-{stage}"
    gtk = platform.startswith("GTK")
    name = prefix + "-normal" if gtk else prefix
    x, y = (525, 130) if platform == "android" else (200, 22)
    sample = pixel(name, x, y)
    print(platform, "label", x, y, sample)
    if sample != (0, 0, 255):
        failures.append(platform + " obscures the blue surface")
    if gtk:
        for mode, y in (("dark", 68), ("light", 208)):
            states = ["normal", mode, mode + "-active"]
            if stage == "after":
                states.append("disabled")
            colors = [pixel(prefix + "-" + state, 40, y) for state in states]
            print(platform, mode, list(zip(states, colors)))
            if len(set(colors)) != len(states):
                failures.append(platform + " indistinct " + mode + " button states")
            if stage == "after":
                entry = [pixel(prefix + "-" + state, 200, y + 42)
                         for state in ("normal", "disabled")]
                print(platform, mode, "entry", entry)
                if entry[0] == entry[1]:
                    failures.append(platform + " indistinct disabled " + mode + " entry")
if failures:
    raise SystemExit("\n".join(failures))
