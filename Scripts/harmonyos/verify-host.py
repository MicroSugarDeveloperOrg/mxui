"""Check a shared-host HAP without installing it on an emulator or device."""

import argparse
import re
from pathlib import Path
from xml.etree import ElementTree
from zipfile import BadZipFile, ZipFile


OPENSSL_SYMBOLS = Path(__file__).parent / "native/ohos_openssl_symbols.h"


def verify_openssl(library: bytes) -> None:
    """.NET ends the process when a function it needs from OpenSSL is missing. A new .NET version can need more."""
    needed = {name.decode() for name in re.findall(rb"Cannot get required symbol (\w+) from libssl", library)}
    if not needed:
        if b"CryptoNative_" in library or b"libssl.so.1.1" in library:
            raise ValueError("The OpenSSL lookup of .NET changed; check Scripts/harmonyos/native/ohos_openssl.c")
        return  # The linker removed the cryptography library: the application does not use it.
    unknown = needed - set(re.findall(r"\w+", OPENSSL_SYMBOLS.read_text(encoding="utf-8")))
    if unknown:
        raise ValueError(f"OpenSSL functions missing from {OPENSSL_SYMBOLS.name}: {', '.join(sorted(unknown))}. "
                         "Run Scripts/harmonyos/openssl/symbols.py for this .NET version")


def verify(project: Path, hap: Path, abi: str | None) -> None:
    # MSBuild uses the project file name when AssemblyName is not set.
    assembly = ElementTree.parse(project).findtext(".//AssemblyName") or project.stem
    library = f"lib{assembly}.so"
    with ZipFile(hap) as package:
        # Hvigor can package native code successfully even when it found no ArkTS entry.
        bytecode = package.read("ets/modules.abc")
        bindings = (b"attachNodeContent", b"updateConfig", b"setHostBridgeHandler",
                    b"foreground", b"background", b"destroyStage", b"destroyAbility",
                    b"updateAccessibility", b"updateFocus", b"updateWindowSize", b"backPressed")
        for name in bindings:
            if name not in bytecode:
                raise ValueError(f"Missing host binding {name!r} in ets/modules.abc")
        for arch in ("arm64-v8a", "x86_64"):
            host = package.read(f"libs/{arch}/libmxui_sample_host.so")
            for name in bindings:
                if name not in host:
                    raise ValueError(f"Missing host binding {name!r} for {arch}")
            if library.encode() not in host or b"mxui_ohos_bootstrap" not in host:
                raise ValueError(f"Unexpected bootstrap or library name for {arch}, expected {library}")
        if abi:
            application = package.getinfo(f"libs/{abi}/{library}")
            if not application.file_size:
                raise ValueError(f"Empty {application.filename}")
            verify_openssl(package.read(application))
    print(f"{project.stem} passed shared host checks ({abi or 'shell only'})")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    parser.add_argument("hap", type=Path)
    parser.add_argument("--abi", choices=("arm64-v8a", "x86_64"), help="Also require this NativeAOT library")
    args = parser.parse_args()
    try:
        verify(args.project, args.hap, args.abi)
    except (BadZipFile, ElementTree.ParseError, KeyError, OSError, ValueError) as error:
        parser.exit(1, f"{args.project.stem} failed shared host checks: {error}\n")
