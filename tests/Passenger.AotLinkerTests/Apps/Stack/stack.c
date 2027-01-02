/* Frames of more than a page, before each of which Microsoft's compiler calls for the stack's probe (__chkstk): Windows grows a stack by a touch of the
   page below its lowest, so a frame whose far end is touched first ends the program where the probe leaves a page out. */
#include <malloc.h>
#define LARGE (3 * 1024 * 1024)

/* The arguments, in registers and beside them, are as they were behind the probe. */
__declspec(noinline) double large(int a, long long b, double c, float d, int e, double f) {
    volatile char frame[LARGE];
    frame[0] = (char)a;
    frame[LARGE - 1] = 1;
    return frame[0] + frame[LARGE - 1] + b + c + d + e + f;
}

/* Of every size about a page's bounds, each filled from its far end. */
__declspec(noinline) static int filled(int size) {
    volatile char* frame = (volatile char*)_alloca(size);
    int sum = 0;
    for (int i = 0; i < size; i++) frame[i] = 1;
    for (int i = 0; i < size; i += 512) sum += frame[i];
    return sum == (size + 511) / 512;
}
int sizes(void) {
    for (int pages = 1; pages < 40; pages++) for (int off = -48; off <= 48; off += 8) if (!filled(pages * 4096 + off)) return pages;
    return 0;
}
