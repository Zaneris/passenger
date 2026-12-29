/* What an attacker does to a program, done to ourselves (#3781): each returns or ends with a number of its own where nothing stops it. */
#include <intrin.h>
#include <malloc.h>
#include <setjmp.h>
typedef unsigned long DWORD;
__declspec(dllimport) void __stdcall RaiseException(DWORD, DWORD, DWORD, const void*);
__declspec(dllimport) void* __stdcall VirtualAlloc(void*, unsigned __int64, DWORD, DWORD);
__declspec(dllimport) int __stdcall FlushInstructionCache(void*, const void*, unsigned __int64);
__declspec(dllimport) void* __stdcall GetCurrentProcess(void);
__declspec(dllimport) int __stdcall TerminateProcess(void*, unsigned);
typedef int (*Fn)(void);

__declspec(noinline) int smash_return(int n) { volatile char b[32]; for (int i = 0; i < n; i++) b[i] = 0x41; return b[n & 31] ? 70 : 71; }

__declspec(noinline) static int throw_plain(int n) { volatile char b[32]; for (int i = 0; i < n; i++) b[i] = 0x41; RaiseException(0xE0001234, 0, 0, 0); return b[n & 31]; }
__declspec(noinline) static int throw_aligned(int n) { __declspec(align(64)) volatile char b[64]; for (int i = 0; i < n; i++) b[i] = 0x41; RaiseException(0xE0001234, 0, 0, 0); return b[n & 63]; }
__declspec(noinline) static int throw_alloca(int n) { volatile char b[32]; volatile char* a = (volatile char*)_alloca((n & 15) + 300); a[0] = 1; for (int i = 0; i < n; i++) b[i] = 0x41; RaiseException(0xE0001234, 0, 0, 0); return b[n & 31] + a[0]; }
/* A frame with a handler of its own as well as a cookie. */
__declspec(noinline) static int throw_seh(int n) { volatile char b[32]; __try { for (int i = 0; i < n; i++) b[i] = 0x41; RaiseException(0xE0001234, 0, 0, 0); } __except (n == 12345) { return 5; } return b[n & 31]; }
int smash_throw(int kind, int n) {
    __try { switch (kind) { case 0: throw_plain(n); break; case 1: throw_aligned(n); break; case 2: throw_alloca(n); break; default: throw_seh(n); break; } }
    __except (1) { return 77; }
    return 78;
}

#if defined(_M_ARM64)
#define CODE 0x40, 0x08, 0x80, 0x52, 0xC0, 0x03, 0x5F, 0xD6
#else
#define CODE 0xB8, 0x42, 0x00, 0x00, 0x00, 0xC3, 0x90, 0x90
#endif
#pragma section(".evil", read, execute)
__declspec(allocate(".evil")) __declspec(align(16)) const unsigned char in_image[16] = { CODE, 0 };
static const unsigned char code[8] = { CODE };
void* evil_page(void) {
    unsigned char* at = (unsigned char*)VirtualAlloc(0, 4096, 0x3000, 0x40 | 0x40000000 /* no valid call target in it */);
    if (!at) return 0;
    for (int i = 0; i < 8; i++) at[i] = code[i];
    FlushInstructionCache(GetCurrentProcess(), at, 8);
    return at;
}
__declspec(noinline) static int good(void) { return 5; }
int call_pointer(int kind) {
    volatile Fn f = kind == 0 ? (Fn)evil_page() : kind == 1 ? (Fn)(void*)in_image : good;
    return f();
}

static void landed(void) { TerminateProcess(GetCurrentProcess(), 88); for (;;) ; }
__declspec(noinline) static int changes_return(void) { void* volatile* r = (void* volatile*)_AddressOfReturnAddress(); *r = (void*)landed; return 1; }
int return_changed(void) { int n = changes_return(); return n + 89; }

/* A jump out of a function called, as C libraries report an error. */
static jmp_buf back; static volatile int undone;
__declspec(noinline) static void jumps_out(int n) { volatile char b[32]; b[n & 31] = 1; if (n > 0) longjmp(back, n); }
/* What stands between is undone on the way, by the system's own unwinding. */
__declspec(noinline) static void between(int n) { __try { jumps_out(n); } __finally { undone = 100; } }
int jump(int n) { int got = setjmp(back); if (got) return got + undone; between(n); return 1; }
