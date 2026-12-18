/*
 * Takes the O_DIRECT flag off each call that opens a file, and changes nothing else (SK2 R29).
 *
 * SQL Server opens its files with O_DIRECT, which tmpfs refuses. Loaded before every other library
 * (LD_PRELOAD), this lets a test server keep all of its files on tmpfs, in memory. Microsoft does not support
 * this. It holds test data only, on a developer's machine, and is never used in CI or for a database that is
 * kept.
 */
#define _GNU_SOURCE
#include <dlfcn.h>
#include <fcntl.h>
#include <stdarg.h>

typedef int (*open_call)(const char *path, int flags, ...);
typedef int (*openat_call)(int dir, const char *path, int flags, ...);
typedef int (*open_checked_call)(const char *path, int flags);
typedef int (*openat_checked_call)(int dir, const char *path, int flags);

/* A mode is passed only when the call may create a file. */
static int takes_mode(int flags)
{
    return (flags & O_CREAT) != 0 || (flags & O_TMPFILE) == O_TMPFILE;
}

#define NEXT(name) ((name##_type)dlsym(RTLD_NEXT, #name))

#define OPEN_WRAPPER(name)                                         \
    typedef open_call name##_type;                                 \
    int name(const char *path, int flags, ...)                     \
    {                                                              \
        int mode = 0;                                              \
        if (takes_mode(flags)) {                                   \
            va_list args;                                          \
            va_start(args, flags);                                 \
            mode = va_arg(args, int);                              \
            va_end(args);                                          \
        }                                                          \
        return NEXT(name)(path, flags & ~O_DIRECT, mode);          \
    }

#define OPENAT_WRAPPER(name)                                       \
    typedef openat_call name##_type;                               \
    int name(int dir, const char *path, int flags, ...)            \
    {                                                              \
        int mode = 0;                                              \
        if (takes_mode(flags)) {                                   \
            va_list args;                                          \
            va_start(args, flags);                                 \
            mode = va_arg(args, int);                              \
            va_end(args);                                          \
        }                                                          \
        return NEXT(name)(dir, path, flags & ~O_DIRECT, mode);     \
    }

#define OPEN_CHECKED_WRAPPER(name)                                 \
    typedef open_checked_call name##_type;                         \
    int name(const char *path, int flags)                          \
    {                                                              \
        return NEXT(name)(path, flags & ~O_DIRECT);                \
    }

#define OPENAT_CHECKED_WRAPPER(name)                               \
    typedef openat_checked_call name##_type;                       \
    int name(int dir, const char *path, int flags)                 \
    {                                                              \
        return NEXT(name)(dir, path, flags & ~O_DIRECT);           \
    }

OPEN_WRAPPER(open)
OPEN_WRAPPER(open64)
OPENAT_WRAPPER(openat)
OPENAT_WRAPPER(openat64)
OPEN_CHECKED_WRAPPER(__open_2)
OPEN_CHECKED_WRAPPER(__open64_2)
OPENAT_CHECKED_WRAPPER(__openat_2)
OPENAT_CHECKED_WRAPPER(__openat64_2)
