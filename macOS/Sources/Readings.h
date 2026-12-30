#pragma once
#include <stdint.h>

typedef struct {
    uint64_t busy, idle;
} BMTicks;

typedef struct {
    uint32_t index;
    uint64_t input, output;
} BMLink;

typedef struct {
    int32_t pid;
    uint64_t born, resident;
    double seconds;
    char name[64];
} BMTask;

// A negative count indicates unavailable data.
int bm_cpus(BMTicks *list, int capacity);
int bm_links(BMLink *list, int capacity);
int bm_tasks(BMTask *list, int capacity);
double bm_memory(void);
