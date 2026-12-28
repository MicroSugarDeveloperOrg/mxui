"""Capture only the probe's window or the foreground simulator app."""
import tempfile
import ctypes
import functools
import http.server
import io
from pathlib import Path
import re
import subprocess as sp
import sys
import threading
import time

from PIL import Image


def run(*args):
    return sp.check_output(args, timeout=60)


def one(pattern):
    files = list(Path("bin/Release").glob(pattern))
    if len(files) != 1:
        raise RuntimeError(f"Expected one {pattern}, got {files}")
    return files[0].resolve()


def matches(image):
    # The red, fully ambient cube must cover the centre, with contrasting
    # background near the perimeter. Reject blank, uniform red and tiny icons.
    thumb = image.convert("RGB").resize((64, 64))
    red = [(x, y) for y in range(64) for x in range(64)
           for r, g, b in [thumb.getpixel((x, y))]
           if r > 110 and r > 1.6 * g and r > 1.6 * b]
    return (sum(24 <= x < 40 and 24 <= y < 40 for x, y in red) >= 64
            and sum(x < 3 or x > 60 or y < 3 or y > 60 for x, y in red) < 128)


def check(capture):
    end = time.monotonic() + 60
    while time.monotonic() < end:
        image = capture()
        if image is not None and matches(image):
            image.save("frame.png")
            print("PASS red mesh and surrounding background", image.size)
            return
        time.sleep(.25)
    raise RuntimeError("No matching frame within 60 s")


def png(data):
    return Image.open(io.BytesIO(data)).convert("RGB")


def windows_capture(pid):
    from ctypes import wintypes as w
    from PIL import ImageGrab
    user = ctypes.windll.user32
    images = []

    @ctypes.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
    def visit(hwnd, _):
        owner = w.DWORD()
        handle = w.HWND(hwnd)
        user.GetWindowThreadProcessId(handle, ctypes.byref(owner))
        if owner.value == pid and user.IsWindowVisible(handle):
            rect, point = w.RECT(), w.POINT()
            if (user.GetClientRect(handle, ctypes.byref(rect)) and rect.right > 100 and rect.bottom > 100
                    and user.ClientToScreen(handle, ctypes.byref(point))):
                images.append((rect.right * rect.bottom, hwnd))
        return True

    user.EnumWindows(visit, 0)
    if images:
        # PrintWindow alone often returns black for swap chains. Sample the
        # desktop only when the probe owns the client region at a grid of points.
        hwnd = w.HWND(max(images)[1])
        rect, pt = w.RECT(), w.POINT()
        user.GetClientRect(hwnd, ctypes.byref(rect))
        user.ClientToScreen(hwnd, ctypes.byref(pt))
        user.WindowFromPoint.restype = w.HWND
        user.GetAncestor.restype = w.HWND
        if all(user.GetAncestor(w.HWND(user.WindowFromPoint(
                w.POINT(pt.x + rect.right * x // 10, pt.y + rect.bottom * y // 10))), 2) == hwnd.value
               for x in range(1, 10) for y in range(1, 10)):
            return ImageGrab.grab((pt.x, pt.y, pt.x + rect.right, pt.y + rect.bottom), all_screens=True)
        return ImageGrab.grab(window=max(images)[1])


def linux_capture(pid):
    for line in run("xwininfo", "-root", "-tree").decode(errors="replace").splitlines():
        if '"Mxui C143"' in line:
            window = line.split()[0]
            if run("xprop", "-id", window, "_NET_WM_PID").strip().endswith(f"= {pid}".encode()):
                # GTK can expose the title and PID before X11 maps the window.
                info = run("xwininfo", "-id", window)
                if re.search(rb"(?m)^\s*Map State:\s*IsViewable\s*$", info):
                    return png(run("import", "-window", window, "png:-"))


def mac_capture(pid):
    import Quartz as q
    for window in q.CGWindowListCopyWindowInfo(q.kCGWindowListOptionOnScreenOnly, 0):
        if window["kCGWindowOwnerPID"] == pid and window.get("kCGWindowName") == "Mxui C143":
            with tempfile.TemporaryDirectory(dir=".") as directory:
                target = Path(directory) / "window.png"
                run("screencapture", "-x", "-o", "-l", str(window["kCGWindowNumber"]), str(target))
                return png(target.read_bytes())


def desktop(platform):
    if platform == "macOS":
        exe, capture = one("**/Probe.app/Contents/MacOS/Probe"), mac_capture
    else:
        windows = platform.startswith("Win")
        if windows:
            ctypes.windll.user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
        name = "Probe.exe" if windows else "Probe"
        published = list(Path("bin/Release").glob("**/publish/" + name))
        exe = published[0].resolve() if len(published) == 1 else one("**/" + name)
        capture = windows_capture if windows else linux_capture
    with sp.Popen([str(exe)], cwd=exe.parent) as process:
        def frame():
            if process.poll() is not None:
                raise RuntimeError(f"Probe exited {process.returncode}")
            return capture(process.pid)
        try:
            check(frame)
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except sp.TimeoutExpired:
                    process.kill()


def android_frame(adb, identifier):
    # Android 16 reports focus in the display section, not the window list.
    windows = adb("shell", "dumpsys", "window", "displays").decode(errors="replace")
    sections = re.split(r"(?m)^[ \t]*Display: mDisplayId=", windows)
    default = next((part for part in sections[1:] if re.match(r"0\b", part)), "")
    if not re.search(r"(?m)^[ \t]*mCurrentFocus=Window\{[^\n]*\s" + re.escape(identifier) + "/", default):
        return None

    # Without a physical ID, screencap can prepend a warning to the PNG on foldables.
    displays = adb("shell", "dumpsys", "display").decode(errors="replace")
    primary = re.search(r"(?m)^[ \t]*mDisplayId=0\s+mPrimaryDisplayDevice=.*\(local:(\d+)\)", displays)
    if not primary:
        raise RuntimeError("Cannot identify Android display 0 for the focused probe")
    return png(adb("exec-out", "screencap", "-d", primary[1], "-p"))


def android(identifier):
    adb = functools.partial(run, "adb", "-e")
    apk = one("**/publish/*-Signed.apk")
    if b"Success" not in adb("install", str(apk)):
        raise RuntimeError("Could not install probe")
    try:
        component = adb("shell", "cmd", "package", "resolve-activity", "--brief", identifier).decode().splitlines()[-1]
        if not component.startswith(identifier + "/"):
            raise RuntimeError("Probe activity missing")
        adb("shell", "am", "start", "-W", "-n", component)

        check(lambda: android_frame(adb, identifier))
    finally:
        adb("uninstall", identifier)


def ios_capture(sim):
    # simctl writes a literal file named "-" on Xcode 26.0.
    with tempfile.TemporaryDirectory(dir=".") as directory:
        target = Path(directory).resolve() / "screen.png"
        sim("io", "booted", "screenshot", "--type=png", str(target))
        return png(target.read_bytes())


def ios(identifier):
    sim = functools.partial(run, "xcrun", "simctl")
    sim("install", "booted", str(one("**/Probe.app")))
    try:
        sim("launch", "booted", identifier)
        check(lambda: ios_capture(sim))
    finally:
        sim("uninstall", "booted", identifier)


def wasm():
    from playwright.sync_api import sync_playwright
    handler = functools.partial(http.server.SimpleHTTPRequestHandler, directory=str(one("**/publish/wwwroot")))
    with http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler) as server, sync_playwright() as pw:
        threading.Thread(target=server.serve_forever, daemon=True).start()
        try:
            browser = pw.chromium.launch()
            page = browser.new_page(viewport={"width": 512, "height": 512})
            page.on("pageerror", lambda error: print(error))
            page.goto(f"http://127.0.0.1:{server.server_port}/")
            check(lambda: png(page.screenshot()))
            browser.close()
        finally:
            server.shutdown()


if __name__ == "__main__":
    platform, backend, identifier = sys.argv[1:]
    if platform == "Android":
        android(identifier)
    elif platform == "iOS":
        ios(identifier)
    elif platform == "Wasm":
        wasm()
    else:
        desktop(platform)
