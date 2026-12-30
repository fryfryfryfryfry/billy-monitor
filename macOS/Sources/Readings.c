#include "Readings.h"
#include <libproc.h>
#include <mach/mach.h>
#include <mach/mach_time.h>
#include <math.h>
#include <net/if.h>
#include <net/if_types.h>
#include <net/route.h>
#include <stdlib.h>
#include <string.h>
#include <sys/sysctl.h>
#include <unistd.h>

int bm_cpus(BMTicks *list, int capacity) {
    natural_t cores = 0;
    processor_info_array_t raw = NULL;
    mach_msg_type_number_t words = 0;
    host_t host = mach_host_self();
    kern_return_t result = host_processor_info(host, PROCESSOR_CPU_LOAD_INFO, &cores, &raw, &words);
    mach_port_deallocate(mach_task_self(), host);
    if (result != KERN_SUCCESS || !raw) return -1;
    processor_cpu_load_info_t loads = (processor_cpu_load_info_t)raw;
    int count = -1;
    if (cores > 0 && cores <= (unsigned)capacity && words >= cores * PROCESSOR_CPU_LOAD_INFO_COUNT) {
        count = (int)cores;
        for (int i = 0; i < count; ++i) {
            unsigned *t = loads[i].cpu_ticks;
            list[i] = (BMTicks){(uint64_t)t[CPU_STATE_USER] + t[CPU_STATE_SYSTEM] + t[CPU_STATE_NICE],
                                t[CPU_STATE_IDLE]};
        }
    }
    vm_deallocate(mach_task_self(), (vm_address_t)raw, words * sizeof(integer_t));
    return count;
}

double bm_memory(void) {
    vm_statistics64_data_t vm = {0};
    mach_msg_type_number_t count = HOST_VM_INFO64_COUNT;
    host_t host = mach_host_self();
    kern_return_t result = host_statistics64(host, HOST_VM_INFO64, (host_info64_t)&vm, &count);
    mach_port_deallocate(mach_task_self(), host);
    if (result != KERN_SUCCESS || vm.internal_page_count < vm.purgeable_count) return NAN;
    double pages = (double)vm.internal_page_count - vm.purgeable_count + vm.wire_count + vm.compressor_page_count;
    return pages * (double)vm_page_size;
}

// The legacy ifaddrs counters wrap at 4 GiB. Read 64 bit link statistics.
// Count en interfaces only so a VPN and its underlying link aren't added twice.
int bm_links(BMLink *list, int capacity) {
    int query[] = {CTL_NET, PF_ROUTE, 0, 0, NET_RT_IFLIST2, 0};
    size_t bytes = 0;
    if (sysctl(query, 6, NULL, &bytes, NULL, 0) != 0 || !bytes || bytes > 16777216) return -1;
    char *buffer = malloc(bytes);
    if (!buffer) return -1;
    int count = 0;
    if (sysctl(query, 6, buffer, &bytes, NULL, 0) != 0) {
        free(buffer);
        return -1;
    }
    for (size_t offset = 0; offset < bytes;) {
        if (bytes - offset < 4) { count = -1; break; }
        struct if_msghdr2 msg = {0};
        memcpy(&msg, buffer + offset, 4);
        if (msg.ifm_msglen < 4 || msg.ifm_msglen > bytes - offset) { count = -1; break; }
        if (msg.ifm_type == RTM_IFINFO2 && msg.ifm_msglen >= sizeof(msg)) {
            memcpy(&msg, buffer + offset, sizeof(msg));
            char name[IFNAMSIZ];
            if ((msg.ifm_flags & IFF_UP) && if_indextoname(msg.ifm_index, name) &&
                strncmp(name, "en", 2) == 0 && name[2] >= '0' && name[2] <= '9') {
                if (count >= capacity) { count = -1; break; }
                list[count++] = (BMLink){msg.ifm_index, msg.ifm_data.ifi_ibytes, msg.ifm_data.ifi_obytes};
            }
        }
        offset += msg.ifm_msglen;
    }
    free(buffer);
    return count;
}

// No arguments, environments, file paths or cross process memory are read.
int bm_tasks(BMTask *list, int capacity) {
    int n = proc_listallpids(NULL, 0);
    if (n <= 0 || n > 1000000) return -1;
    int slots = n + 128;
    pid_t *pids = calloc((size_t)slots, sizeof(pid_t));
    if (!pids) return -1;
    n = proc_listallpids(pids, (int)(slots * sizeof(pid_t)));
    mach_timebase_info_data_t base;
    if (n <= 0 || n >= slots || mach_timebase_info(&base) != KERN_SUCCESS || !base.denom) {
        free(pids);
        return -1;
    }
    double secondsPerTick = (double)base.numer / base.denom * 1e-9;
    int count = 0;
    for (int i = 0; i < n; ++i) {
        if (pids[i] <= 0) continue;
        struct proc_taskallinfo info = {0};
        if (proc_pidinfo(pids[i], PROC_PIDTASKALLINFO, 0, &info, sizeof(info)) != sizeof(info)) continue;
        if (count >= capacity) { count = -1; break; }
        BMTask *row = &list[count++];
        row->pid = pids[i];
        row->born = info.pbsd.pbi_start_tvsec * 1000000ULL + info.pbsd.pbi_start_tvusec;
        row->resident = info.ptinfo.pti_resident_size;
        row->seconds = (info.ptinfo.pti_total_user + info.ptinfo.pti_total_system) * secondsPerTick;
        size_t length = sizeof(info.pbsd.pbi_name);
        memcpy(row->name, info.pbsd.pbi_name, length);
        if (!row->name[0]) memcpy(row->name, info.pbsd.pbi_comm, sizeof(info.pbsd.pbi_comm));
        row->name[length] = 0;
    }
    free(pids);
    return count;
}
