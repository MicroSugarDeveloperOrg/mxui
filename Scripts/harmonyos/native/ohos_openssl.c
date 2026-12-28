/*
 * ohos_openssl.c
 *
 * HarmonyOS has no OpenSSL that apps may load. The cryptography library of .NET looks for libssl with dlopen and ends
 * the process when there is none, on the first hash, random key or HTTPS request. Apps link OpenSSL statically
 * (Build/HarmonyOS/openssl); with -Wl,--wrap=dlopen and -Wl,--wrap=dlsym that lookup finds these functions.
 * All other libraries go to the system unchanged.
 */

#include <stddef.h>
#include <string.h>

extern void* __real_dlopen(const char* name, int flags);
extern void* __real_dlsym(void* library, const char* name);

#define X(name) extern void name(void);
#include "ohos_openssl_symbols.h"
#undef X

static const struct { const char* name; void (*function)(void); } functions[] = {
#define X(name) { #name, name },
#include "ohos_openssl_symbols.h"
#undef X
};

/* Only its address is used, as the library handle. */
static char openssl_library;

void* __wrap_dlopen(const char* name, int flags)
{
    /* .NET asks for this name first and closes nothing it got. */
    if (name != NULL && strcmp(name, "libssl.so.3") == 0) {
        return &openssl_library;
    }
    return __real_dlopen(name, flags);
}

void* __wrap_dlsym(void* library, const char* name)
{
    if (library != &openssl_library) {
        return __real_dlsym(library, name);
    }
    for (size_t i = 0; i < sizeof(functions) / sizeof(functions[0]); i++) {
        if (strcmp(functions[i].name, name) == 0) {
            return (void*)functions[i].function;
        }
    }
    return NULL;
}
