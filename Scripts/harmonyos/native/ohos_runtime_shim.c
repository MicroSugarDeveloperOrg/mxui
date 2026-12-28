/*
 * ohos_runtime_shim.c
 *
 * Lightweight native runtime shim for running .NET 10 NativeAOT shared libraries
 * inside HarmonyOS 5.0 (API 12+) application sandboxes.
 *
 * Responsibilities:
 *   1. Intercept Linux NUMA memory-policy syscalls (__NR_get_mempolicy, __NR_mbind)
 *      via linker -Wl,--wrap=syscall and return -1 with errno=ENOSYS.
 *      HarmonyOS seccomp filters terminate processes with SIGSYS on these calls
 *      instead of returning ENOSYS.
 *   2. Provide mxui_ohos_set_sandbox_env() so the C++ host can populate TMPDIR
 *      before .NET runtime initialization (/tmp is read-only inside the sandbox).
 *
 * Remove this shim once official dotnet/runtime linux-ohos NativeAOT packs ship.
 */

#define _GNU_SOURCE
#include <errno.h>
#include <stdarg.h>
#include <stddef.h>
#include <stdlib.h>
#include <sys/syscall.h>
#include <unistd.h>

/* Resolved by lld when linking with -Wl,--wrap=syscall. */
extern long __real_syscall(long number, ...);

static int is_blocked_seccomp_syscall(long number)
{
#ifdef __NR_get_mempolicy
    if (number == __NR_get_mempolicy) {
        return 1;
    }
#endif
#ifdef __NR_mbind
    if (number == __NR_mbind) {
        return 1;
    }
#endif
#ifdef __NR_set_mempolicy
    if (number == __NR_set_mempolicy) {
        return 1;
    }
#endif
    return 0;
}

long __wrap_syscall(long number, ...)
{
    if (is_blocked_seccomp_syscall(number)) {
        errno = ENOSYS;
        return -1;
    }

    /* Forward up to 6 syscall arguments (Linux ABI maximum). */
    va_list args;
    va_start(args, number);
    long a1 = va_arg(args, long);
    long a2 = va_arg(args, long);
    long a3 = va_arg(args, long);
    long a4 = va_arg(args, long);
    long a5 = va_arg(args, long);
    long a6 = va_arg(args, long);
    va_end(args);

    return __real_syscall(number, a1, a2, a3, a4, a5, a6);
}

int mxui_ohos_set_sandbox_env(const char* temp_dir_utf8, const char* home_dir_utf8)
{
    if (temp_dir_utf8 != NULL && temp_dir_utf8[0] != '\0') {
        if (setenv("TMPDIR", temp_dir_utf8, 1) != 0) {
            return -1;
        }
    }
    if (home_dir_utf8 != NULL && home_dir_utf8[0] != '\0') {
        if (setenv("HOME", home_dir_utf8, 1) != 0) {
            return -2;
        }
    }
    /* Match HarmonyOS W^X sandbox policy (no executable anonymous mappings). */
    setenv("DOTNET_EnableWriteXorExecute", "0", 0);
    return 0;
}
