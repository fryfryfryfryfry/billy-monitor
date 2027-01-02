# Reading the numbers on Windows

For Apple silicon, see [Mac measurements](../macOS/README.md).

## Sampling and history

In Smooth mode, a display thread waits for the [vertical blanking interval](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/d3dkmthk/nf-d3dkmthk-d3dkmtwaitforverticalblankevent) on the current monitor. When unavailable, Billy's Monitor tries [Windows desktop composition](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/nf-dwmapi-dwmflush) and then a timed wait. The app follows the active display refresh rate when available. Drawing time and system load can reduce the actual frame rate. Only one frame request can be outstanding. If painting falls behind, the next frame follows elapsed time. The app never changes the monitor refresh setting.

Only changed readings blend between old and new glyphs. A shared stroke keeps its full opacity. After 380 milliseconds the new value is fully visible. Missing readings, high contrast text, paused values and text snapshots update immediately. A change of units, view or masking clears the transition. Moving to a different process never blends another process's data into its row.

The sampler runs on a background thread. Choose one, two or five seconds. Rendering follows a separate elapsed time clock. A smooth chart travels from the previous reading to the latest over a single interval. The endpoint can trail the number by up to that interval. Pause, hover over a main chart or switch to Steps for measured points. The app creates no intermediate observations. Quick events between samples can be missed.

The lines use cubic Bézier curves. Each segment stays within the range of its two readings. At a turn the tangent becomes horizontal, so the peak or valley is still at the sample that produced it. A gap ends the curve. The moving marker, the filled area and the stroke follow the same path. Dense charts retain the low and high values in each pixel column. Averages, peak selection and the process at a given time all come from the original measurements.

The history selector uses sample timestamps. Points are spaced by sample order, so irregular sampling can distort distance on the time axis. The left time label shows how much history is available. There is room for 15 minutes at one second plus an extra point for the sweep. Process charts keep about one minute, use an individual vertical scale with a 5% minimum and reset on process identity changes. Small core charts show at most one minute. The full CPU cores view pages through 24 logical processors at a time. Dense charts preserve the top and bottom crossing of each pixel column. Very short gaps can be narrower than a pixel.

A delay beyond 2.5 sampling intervals or a clock reversal clears history and invalidates rates that would span the gap. Minimized windows keep sampling. Pause stops sampling. Resuming starts a new rate baseline. The first reading can have missing values. Averages and peaks ignore unavailable values.

## What each panel counts

* **CPU** measures the busy share of logical processor time. The process column divides CPU time by elapsed time and logical processor count. Windows can show different performance weighted figures. Clock speed is an estimate from nominal frequency and a performance counter.
* **CPU temperature** comes from an existing HWiNFO64 gadget registry feed. Billy's Monitor accepts a recent key write within eight seconds and recognizes the primary CPU's Tctl/Tdie, CPU Package or CPU Die (average) in that order. A recent write to the key cannot establish when an individual sensor refreshed. This is an optional, locally writable source.
* **GPU** prefers device zero through the NVIDIA Management Library in the Windows system directory. When that source cannot be selected, the Windows counter path sums process usage for each engine and shows the busiest engine across adapters. A device reading and an engine reading have different meanings. The GPU column shows the busiest engine each process is using, from Windows counters, whichever source the panel uses. Engines can overlap, so the column does not add up to the panel. It is read only while a process table is showing. [Microsoft explains engine accounting.](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/)
* **Memory** is physical memory in use, based on total minus available. Per process memory is working set. Several working sets may share pages. Adding them does not yield physical usage.
* **Storage** shows used and free capacity on the Windows volume. Active time is derived from the idle time of the matching physical disk if unambiguous. Read and write rates on this panel are totals across physical disks. Process I/O includes other devices and cached activity. [Windows process I/O counters](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getprocessiocounters).
* **Network** counts bytes on active hardware interfaces. Virtual adapters and tunnels are excluded to reduce double counting. This can leave no qualifying interface on virtual machines. Counter resets and link changes require a new baseline. Traffic includes local network transfers.
* **Timeline** retains the highest measurable CPU share for each sample even after the process exits. It does not record every process at each historical time. A process can be the busiest while total CPU is low. Use aligned charts to test a hunch before drawing conclusions.

## Limits

Binary MiB and GiB use powers of 1024. Decimal network rates use powers of 1000. Hardware counters and driver availability differ across PCs. Processes with restricted information, virtualized systems and sensor tools may expose only partial data. The x64 process reader validates the bounds of the Windows snapshot. [Microsoft documents that the underlying native interface can change.](https://learn.microsoft.com/en-us/windows/win32/api/winternl/nf-winternl-ntquerysysteminformation) If you see a discrepancy, include the exact metric, sampling interval and comparison source in your report.
