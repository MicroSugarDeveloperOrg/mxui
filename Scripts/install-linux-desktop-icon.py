#!/usr/bin/env python3
"""Install or update a Linux application's launcher icon for the current user."""

import argparse
import os
from pathlib import Path
import re
import tempfile


def data_home():
    configured = Path(os.environ.get("XDG_DATA_HOME", ""))
    return configured if configured.is_absolute() else Path.home() / ".local" / "share"


def find_desktop(user_path):
    configured = os.environ.get("XDG_DATA_DIRS") or "/usr/local/share:/usr/share"
    roots = (Path(directory) for directory in configured.split(os.pathsep))
    paths = (root / "applications" / user_path.name for root in roots if root.is_absolute())
    return next((path for path in (user_path, *paths) if path.is_file()), None)


def desktop_string(value):
    return value.replace("\\", "\\\\").replace("\n", "\\n").replace("\r", "\\r").replace("\t", "\\t")


def exec_value(path):
    path = path.expanduser().absolute()
    if not path.is_file() or not os.access(path, os.X_OK):
        raise ValueError(f"not an executable file: {path}")
    if "=" in str(path):
        raise ValueError("a desktop entry executable path cannot contain '='")
    escaped = re.sub(r'(["\\$\x60])', r'\\\1', str(path)).replace("%", "%%")
    return desktop_string(f'"{escaped}"')


def update_desktop(source, name, executable, icon):
    lines = source.splitlines()
    try:
        start = next(index for index, line in enumerate(lines) if line.strip() == "[Desktop Entry]") + 1
    except StopIteration:
        raise ValueError("desktop entry has no [Desktop Entry] group") from None
    end = next((index for index in range(start, len(lines)) if lines[index].lstrip().startswith("[")), len(lines))
    positions = {}
    for index in range(start, end):
        key, separator, _ = lines[index].partition("=")
        if separator and not key.lstrip().startswith("#"):
            positions[key.strip()] = index

    values = {key: lines[index].split("=", 1)[1].strip() for key, index in positions.items()}
    if values.get("Type") != "Application":
        raise ValueError("desktop entry is not Type=Application")

    changes = {"Icon": desktop_string(str(icon))}
    if name is not None:
        changes["Name"] = desktop_string(name)
    if executable is not None:
        changes["Exec"] = exec_value(executable)
        if values.get("DBusActivatable") == "true":
            changes["DBusActivatable"] = "false"
        if "TryExec" in positions:
            changes["TryExec"] = desktop_string(str(executable.expanduser().absolute()))
    values.update(changes)
    if not values.get("Name") or (not values.get("Exec") and values.get("DBusActivatable") != "true"):
        raise ValueError("a new launcher requires --name and --exec")

    new_fields = []
    for key, value in changes.items():
        if key in positions:
            lines[positions[key]] = f"{key}={value}"
        else:
            new_fields.append(f"{key}={value}")
    lines[end:end] = new_fields
    return "\n".join(lines) + "\n"


def write_atomic(destination, data):
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=destination.parent, delete=False) as output:
        temporary = Path(output.name)
        try:
            output.write(data)
            output.close()
            temporary.chmod(0o644)
            temporary.replace(destination)
        finally:
            temporary.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--app-id", required=True, help="desktop ID without .desktop; on Wayland match the running app ID")
    parser.add_argument("--icon", required=True, type=Path, help="PNG, SVG, or XPM image")
    parser.add_argument("--desktop", type=Path, help="optional .desktop file to use as a template")
    parser.add_argument("--name", help="launcher name, required when creating an entry without a template")
    parser.add_argument("--exec", dest="executable", type=Path, help="optional executable path replacing the launcher command")
    args = parser.parse_args()

    if not re.fullmatch(r"[A-Za-z0-9_][A-Za-z0-9_.-]*", args.app_id) or args.app_id.endswith(".desktop"):
        parser.error("--app-id must be a desktop ID without the .desktop suffix")
    suffix = args.icon.suffix.lower()
    if suffix not in {".png", ".svg", ".xpm"}:
        parser.error("--icon must be a PNG, SVG, or XPM image")

    root = data_home()
    desktop = root / "applications" / f"{args.app_id}.desktop"
    icon = root / "icons" / "mxui-launchers" / f"{args.app_id}{suffix}"
    try:
        template = args.desktop.expanduser() if args.desktop else find_desktop(desktop)
        source = template.read_text(encoding="utf-8-sig") if template else "[Desktop Entry]\nType=Application\nTerminal=false\n"
        entry = update_desktop(source, args.name, args.executable, icon)
        image = args.icon.expanduser().read_bytes()
        write_atomic(icon, image)
        write_atomic(desktop, entry.encode("utf-8"))
    except (OSError, ValueError) as error:
        parser.error(str(error))

    print(desktop)
    print(icon)


if __name__ == "__main__":
    main()
