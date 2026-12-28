"""
诊断 Mxui GTK4 自绘面中文（CJK）输入为什么在某些电脑上失败。

核心依据（实测得出，不是猜测）：
  GTK4 的 Win32 IME 后端走的是 **IMM**（imm32.dll: ImmGetContext /
  ImmGetCompositionStringW），**不是 TSF**。在本机 libgtk-4-1.dll 里
  `ITfThreadMgr` / `ITfContext` 全部 ABSENT，只有 Imm* 符号。

  而"部分电脑可以、部分不行"最常见的原因就是这个：
  新版中文输入法（微软拼音的某些版本、搜狗新版、微信输入法…）是 **TSF-only**，
  对 IMM 只保留受限兼容层 —— 组合串拿不到 ⇒ GTK 的 preedit/commit 全空。
  老式输入法（老的微软拼音/IME、Rime、fcitx-for-win）IMM 支持完整 ⇒ 能用。

用法：
  python gtk4-ime-diag.py                     # 只做静态探测（不需要跑 Mxui）
  python gtk4-ime-diag.py --probe-hwnd 0x1234  # 附带对指定 HWND 试 ImmGetContext

只读探测：不修改系统、不装任何东西。
"""
import argparse
import ctypes
import ctypes.wintypes as wt
import glob
import os
import re
import sys

user32 = ctypes.windll.user32
try:
    user32.SetProcessDPIAware()
except Exception:
    pass

# ctypes 默认把返回值当 32 位 int，不声明签名就会在 64 位上截断指针 ——
# 这正是本脚本最初段错误（GetKeyboardLayoutList 传 HKL* 数组）的原因。
user32.GetKeyboardLayoutList.argtypes = [ctypes.c_uint, ctypes.c_void_p]
user32.GetKeyboardLayoutList.restype = ctypes.c_int
# GetKeyboardLayout(id) 在 64 位上返回 64 位句柄；ctypes 会把它当 int 截断，
# 所以只能按无参形式调用（id=0 即当前线程布局），再 cast 回指针。
user32.GetKeyboardLayoutNameW.argtypes = [ctypes.c_wchar_p, ctypes.c_int]
user32.GetKeyboardLayoutNameW.restype = ctypes.c_int


IMM = ctypes.WinDLL("imm32.dll")
KERNEL32 = ctypes.WinDLL("kernel32", use_last_error=True)

# ---------------------------------------------------------------- helpers

def _find_libgtk():
    """按 Mxui ApplicationLifeCycle 的同一顺序找 libgtk-4-1.dll。"""
    name = "libgtk-4-1.dll"
    seen = []

    def probe(d):
        if not d:
            return None
        p = os.path.join(d, name)
        return p if os.path.isfile(p) else None

    for raw in (os.environ.get("PATH") or "").split(os.pathsep):
        d = raw.strip('" ')
        if not d:
            continue
        hit = probe(d)
        if hit:
            seen.append(hit)

    for d in (r"C:\msys64\ucrt64\bin", r"C:\msys64\mingw64\bin", r"C:\gtk\bin",
              os.path.join(os.environ.get("ProgramFiles", r"C:\Program Files"), "GTK4", "bin")):
        hit = probe(d)
        if hit:
            seen.append(hit)

    # de-dup, keep order
    out, keys = [], set()
    for s in seen:
        k = s.lower()
        if k not in keys:
            keys.add(k)
            out.append(s)
    return out


def _file_version(path):
    """读 PE 版本资源里的 FileVersion（不依赖 PowerShell）。"""
    try:
        with open(path, "rb") as fh:
            data = fh.read()
    except OSError:
        return None

    # 粗定位：找 "FileVersion" 后面的 UTF-16 字符串
    m = re.search(rb"F\x00i\x00l\x00e\x00V\x00e\x00r\x00s\x00i\x00o\x00n\x00", data)
    if not m:
        return None
    tail = data[m.end(): m.end() + 400]
    # UTF-16LE 形式的 "12.3.4.5"
    m2 = re.search(rb"(\d)\x00(\d)\x00\.\x00(\d)\x00\.\x00(\d)\x00\.\x00(\d)\x00", tail)
    if m2:
        return ".".join(x.decode() for x in m2.groups())
    return None


# ---------------------------------------------------------------- probes

def probe_runtime():
    print("=" * 68)
    print("1) GTK4 runtime 探测（Mxui 实际加载的那份）")
    print("=" * 68)
    libs = _find_libgtk()
    if not libs:
        print("  [!] 找不到 libgtk-4-1.dll —— Mxui 启动时会直接报缺少原生库。")
        print("      Mxui 的查找顺序: PATH -> msys64/ucrt64 -> msys64/mingw64 -> C:\\gtk\\bin")
        print("                      -> %ProgramFiles%\\GTK4\\bin")
        return None
    for p in libs:
        print(f"  找到: {p}")
        print(f"     mtime: {os.path.getmtime(p):.0f}")
        print(f"     FileVersion: {_file_version(p) or '(读不到)'}")
    if len(libs) > 1:
        print("  [!] 注意: PATH 与常见安装目录里有多份 libgtk-4-1.dll，")
        print("      实际生效的是 PATH 里**排在最前**的那份 → 不同电脑行为可能不同。")
    return libs[0]


def probe_ime_backend(libpath):
    print()
    print("=" * 68)
    print("2) IME 后端能力（Mxui 能不能拿到组合串，取决于这个）")
    print("=" * 68)
    if not libpath or not os.path.isfile(libpath):
        print("  (跳过：没有库文件)")
        return
    with open(libpath, "rb") as fh:
        data = fh.read()

    imm_syms = [b"ImmGetContext", b"ImmGetCompositionStringW", b"ImmSetCandidateWindow"]
    tsf_syms = [b"ITfThreadMgr", b"ITfContext", b"ITfComposition"]
    print("  GTK 用的是哪套 IME API：")
    print(f"    IMM (imm32)   : {sum(1 for s in imm_syms if s in data)}/{len(imm_syms)} "
          f"{'← 使用中' if any(s in data for s in imm_syms) else ''}")
    print(f"    TSF (msctf)   : {sum(1 for s in tsf_syms if s in data)}/{len(tsf_syms)} "
          f"{'← 使用中' if any(s in data for s in tsf_syms) else ''}")
    if any(s in data for s in imm_syms) and not any(s in data for s in tsf_syms):
        print()
        print("  ★ GTK4 走 IMM、不走 TSF。这意味着：")
        print("    只有「对 IMM 提供完整兼容」的中文输入法能被 GTK4 用上。")
        print("    TSF-only 的新输入法（部分版本的微软拼音/搜狗/微信输入法等）组合串取不到")
        print("    ⇒ 表现就是：ASCII 能打、中文完全没反应。")
        print("    同一台机器上「原生 Gtk.Entry 能输中文」是不成立的对照 ——")
        print("    若那种情况下 Entry 也不行，差别就只可能来自 IMM/TSF 这一层。")


def probe_loaded_ime():
    print()
    print("=" * 68)
    print("3) 当前活动输入法（IMM 视角）")
    print("=" * 68)
    hkl = ctypes.c_void_p(user32.GetKeyboardLayout())
    if not hkl or not hkl.value:
        print("  GetKeyboardLayout 返回 NULL —— 当前进程/线程没有交互式输入上下文。")
        print("  在无桌面的会话（服务、计划任务、某些 CI）里就是这种状态。")
        print("  ⇒ 这种环境下任何输入法都不可用，与 GTK 无关。")
    else:
        lid = ctypes.cast(hkl, ctypes.POINTER(wt.LCID)).contents.value
        buf = ctypes.create_unicode_buffer(64)
        name = buf.value if user32.GetKeyboardLayoutNameW(buf, 64) else "(读不到)"
        print(f"  当前键盘布局 LCID: 0x{lid:04X}  {name}")

    print("  系统已安装键盘布局:")
    found_zh = False
    try:
        n = user32.GetKeyboardLayoutList(0, None)
    except Exception as ex:
        print(f"    (枚举失败: {ex})")
        n = 0
    if n:
        arr = (ctypes.c_void_p * n)()
        got = user32.GetKeyboardLayoutList(n, ctypes.cast(arr, ctypes.c_void_p))
        for i in range(got):
            lid2 = ctypes.cast(arr[i], ctypes.POINTER(wt.LCID)).contents.value
            tag = "  ← 含中文布局" if (lid2 & 0xFFFF) in (0x0804, 0x1004, 0x0404, 0x0C04, 0x1404) else ""
            if tag:
                found_zh = True
            print(f"    - 0x{lid2:04X}{tag}")
    if not found_zh:
        print("    (未发现中文布局 —— 系统里可能没装/没启用中文输入法)")
    else:
        print()
        print("  注意：有中文布局 ≠ 有 IMM 兼容。IMM 能否用由具体输入法决定，")
        print("  上面的第 2 节只说明 GTK 走 IMM，不保证当前输入法提供 IMM。")




def probe_imm_on_hwnd(hwnd):
    print()
    print("=" * 68)
    print(f"4) 对 HWND 0x{hwnd:X} 试 ImmGetContext（最直接的判定）")
    print("=" * 68)
    himc = IMM.ImmGetContext(ctypes.c_void_p(hwnd))
    if not himc:
        print("  ImmGetContext 返回 NULL ⇒ 这个窗口拿不到 IME 上下文。")
        print("  典型原因：窗口不是 active / 焦点在别的控件 / 该输入法不提供 IMM。")
        return
    print(f"  ImmGetContext OK: himc=0x{himc:X}")

    # 试着取当前组合串（不在组合期时长度应为 0）
    for name, flag in (("IMR_GETCOMPOSITIONSTRING", 0x0002),):
        n = IMM.ImmGetCompositionStringW(ctypes.c_void_p(himc), ctypes.c_uint(flag), None, ctypes.c_int(0))
        print(f"  {name} 长度 = {n}  (0 = 当前不在组合中；非 0 说明能读到 preedit)")

    desc = (wt.LPWSTR * 64)()
    if IMM.ImmGetDescriptionW(ctypes.c_void_p(himc), desc, 64):
        print(f"  IME 名称: {desc.value}")
    else:
        print("  ImmGetDescriptionW 失败（该输入法未提供 IMM 描述 ⇒ 典型的 TSF-only）")
    IMM.ImmReleaseContext(ctypes.c_void_p(hwnd), ctypes.c_void_p(himc))


# ---------------------------------------------------------------- main

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--probe-hwnd", type=lambda s: int(s, 0), default=None,
                    help="对该 HWND 试 ImmGetContext（从 Mxui 诊断日志里取）")
    args = ap.parse_args()

    lib = probe_runtime()
    probe_ime_backend(lib)
    probe_loaded_ime()
    if args.probe_hwnd:
        probe_imm_on_hwnd(args.probe_hwnd)
    else:
        print()
        print("=" * 68)
        print("下一步（在「中文不工作」的那台电脑上跑）：")
        print("=" * 68)
        print("  a) 先跑本脚本 —— 若第 2 节显示 GTK 走 IMM、第 3 节无中文布局，")
        print("     那就是输入法/系统层面没给 IMM，换一个支持 IMM 的输入法即可验证。")
        print("  b) 若第 3 节有中文布局但仍打不出，→ 把 Mxui 侧加一行日志")
        print("     打印 libgtk 的实际路径与版本，再对比「能工作」那台电脑。")
    return 0


if __name__ == "__main__":
    sys.exit(main())
