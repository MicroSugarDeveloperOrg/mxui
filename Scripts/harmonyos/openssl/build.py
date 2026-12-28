#!/usr/bin/env python3
"""Build the static OpenSSL libraries that HarmonyOS NativeAOT apps link.

HarmonyOS has no OpenSSL that apps may load, so .NET cryptography and HTTPS need their own copy.
Only maintainers run this, when the OpenSSL version changes. App builds use the committed output.

    python Scripts/harmonyos/openssl/build.py --source openssl-3.5.10.tar.gz --work C:/work/openssl

Needs OHOS_NDK_HOME, perl, a POSIX sh and GNU make on PATH (on Windows: Git Bash plus the make.exe of
the Android NDK, passed with --make). The work folder must be new or empty and have no space in its path.
"""
import argparse
import hashlib
import os
import pathlib
import shutil
import subprocess
import sys
import tarfile

VERSION = "3.5.10"
SHA256 = "809c73022dfbda5dc7c6c6908cb838d59cbbace61c02f4e6b5cbf0b3c456ca03"
TARGETS = {"arm64-v8a": ("linux-aarch64", "aarch64-linux-ohos"), "x86_64": ("linux-x86_64", "x86_64-linux-ohos")}
# Everything .NET calls stays. Left out: features that need files or services the app sandbox does not have
# (loadable modules, engines, ucontext-based async jobs) and algorithms and protocols .NET has no API for.
OPTIONS = """no-shared no-module no-dso no-engine no-async no-tests no-apps no-docs no-makedepend no-ui-console
no-comp no-legacy no-quic no-dtls no-sctp no-srp no-srtp no-ssl3 no-weak-ssl-ciphers no-cmp no-ts no-ct
no-aria no-bf no-camellia no-cast no-idea no-mdc2 no-rc5 no-seed no-whirlpool no-gost""".split()
# The default also has a fallback for old kernels, which uses shared memory and a libc function that API 12 may not have.
OPTIONS.append("--with-rand-seed=getrandom")
FLAGS = ["-O2", "-fPIC", "-fvisibility=hidden", "-ffunction-sections", "-fdata-sections"]
# Git for Windows ships perl without two modules. Configure asks IPC::Cmd whether a program exists and uses
# Pod::Usage for its help text.
PERL_MODULES = {"IPC/Cmd.pm": """package IPC::Cmd;
use strict; use warnings; use File::Spec; use Exporter 'import'; our @EXPORT_OK = qw(can_run);
sub can_run { my $n = shift; return $n if $n =~ m{[/\\\\]} && -x $n;
  for my $d (File::Spec->path) { for my $e ('', '.exe') { my $f = "$d/$n$e"; return $f if -f $f && -x _; } } return; }
1;
""", "Pod/Usage.pm": """package Pod::Usage;
use strict; use warnings; use Exporter 'import'; our @EXPORT = qw(pod2usage);
sub pod2usage { die "Wrong Configure arguments\\n"; }
1;
"""}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--source", required=True, type=pathlib.Path)
    parser.add_argument("--work", required=True, type=pathlib.Path)
    parser.add_argument("--make", default="make")
    parser.add_argument("--abi", choices=sorted(TARGETS), action="append")
    args = parser.parse_args()

    if hashlib.sha256(args.source.read_bytes()).hexdigest() != SHA256:
        sys.exit(f"{args.source} is not the published openssl-{VERSION}.tar.gz")
    work = args.work.resolve()
    if " " in str(work):
        sys.exit("OpenSSL cannot build in a path with a space")
    if work.exists() and any(work.iterdir()):
        sys.exit(f"{work} is not empty")
    ndk = pathlib.Path(os.environ["OHOS_NDK_HOME"])
    ndk = ndk if (ndk / "llvm").is_dir() else ndk / "native"
    tools = ndk / "llvm/bin"
    for name, text in PERL_MODULES.items():
        (work / "perl" / name).parent.mkdir(parents=True)
        (work / "perl" / name).write_text(text, newline="\n")
    with tarfile.open(args.source) as archive:
        archive.extractall(work, filter="data")
    source = work / f"openssl-{VERSION}"
    output = pathlib.Path(__file__).resolve().parents[3] / "Build/HarmonyOS/openssl"

    for abi in args.abi or TARGETS:
        target, triple = TARGETS[abi]
        build = work / abi
        build.mkdir()
        env = dict(os.environ, PERL="perl", PERL5LIB="../perl", CC=f"clang --target={triple} --sysroot={(ndk / 'sysroot').as_posix()}",
                   AR="llvm-ar", RANLIB="llvm-ranlib", PATH=str(tools) + os.pathsep + os.environ["PATH"])
        env.pop("MAKEFLAGS", None)
        # .NET reads its certificate folders from SSL_CERT_DIR, which the host sets.
        subprocess.run(["perl", f"../{source.name}/Configure", target, "--prefix=/usr", "--openssldir=/etc/ssl", *OPTIONS, *FLAGS],
                       cwd=build, env=env, check=True)
        subprocess.run([args.make, f"-j{os.cpu_count()}", "build_libs"], cwd=build, env=env, check=True)
        libraries = output / abi
        libraries.mkdir(parents=True, exist_ok=True)
        for name in ("libssl.a", "libcrypto.a"):
            subprocess.run([tools / "llvm-objcopy", "--strip-debug", build / name, libraries / name], check=True)
    shutil.copyfile(source / "LICENSE.txt", output / "LICENSE.txt")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
