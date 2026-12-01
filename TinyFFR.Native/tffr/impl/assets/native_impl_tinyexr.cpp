#include "pch.h"

#if defined(_WIN32) && !defined(NOMINMAX)
#define NOMINMAX
#endif

#define TINYEXR_USE_THREAD 0
#define TINYEXR_USE_MINIZ 0
#define TINYEXR_USE_OPENMP 0
#define TINYEXR_IMPLEMENTATION
#include "zlib/zlib.h"
#include "tinyexr/tinyexr.h"
