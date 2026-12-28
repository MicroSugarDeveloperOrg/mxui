# OpenSSL for Mxui apps on HarmonyOS

HarmonyOS has no OpenSSL that apps may load, while .NET hashes, random numbers, encryption and HTTPS all need one.
This package has the static OpenSSL libraries for `arm64-v8a` and `x86_64`. Mxui.Sdk adds the package by itself to
HarmonyOS NativeAOT builds and links them into the app library. Other platforms never download it.

OpenSSL is licensed under Apache 2.0. Include `licenses/OpenSSL/LICENSE.txt` in the notices of your app.

To link your own build, set `MxuiHarmonyOSOpenSslDirectory` to a folder with `<abi>/libssl.a` and `<abi>/libcrypto.a`.
It must be OpenSSL 3 and have the functions listed in `Scripts/harmonyos/native/ohos_openssl_symbols.h`.

`Scripts/harmonyos/openssl/build.py` in the Mxui repository builds the libraries from the official source archive.
