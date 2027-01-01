# Why Billy's Monitor looks and works this way

The useful question for a slow PC is often what changed a moment ago. We compared public feature requests, accessibility reports, technical documentation and visualization research. We treated individual reports as examples to test. We did not run a population survey or a comparative usability trial.

## Make the busiest moment inspectable

A [PowerToys feature request](https://github.com/microsoft/PowerToys/issues/49010) asks to follow a high level number to its contributing apps. Billy's Monitor opens sorted process lists from CPU and memory. Timeline also retains the highest CPU share at the time of a peak. After an application exits, its current working set cannot explain that peak. The historical label identifies the observed leader and time. It cannot establish the cause. Per application network and GPU measurements remain outside this version.

## Choose when motion helps

A [controlled study of animated graphics](https://idl.uw.edu/papers/animated-transitions) found benefits for some transitions. Another [study of dynamic line charts](https://arxiv.org/abs/2408.04799) found task dependent effects for traces and staging. In a [comparison of trend displays](https://www.microsoft.com/en-us/research/publication/effectiveness-of-animation-in-trend-visualization/), static alternatives were faster for analysis, and small multiples were more accurate. These experiments used different tasks. They do not specify an ideal speed for monitoring a PC.

We kept the live sweep for watching a change and added aligned charts, pause, keyboard steps, a peak button and a switch for stepped updates. Sampling and drawing use separate clocks. The benchmark checks for movement, discontinuities, changes to the data and frozen frames in reduced motion mode. See [Windows motion preferences](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow) and [W3C guidance on moving and updating information](https://www.w3.org/WAI/WCAG22/Understanding/pause-stop-hide.html).

## Reduce the work of reading

An [NVDA community discussion](https://github.com/nvaccess/nvda/discussions/21145) describes the effort of reading basic CPU and RAM figures from a constantly changing table. F2 presents a stable, selectable snapshot, including the visible process rows in Processes. Keyboard access, named controls and numerical labels follow the [Windows accessibility checklist](https://learn.microsoft.com/en-us/windows/apps/design/accessibility/accessibility-checklist). Live testing with assistive technology users is still needed. Passing a keyboard test alone does not establish screen reader support.

## Keep the monitor from becoming the workload

A [System Informer report](https://github.com/winsiderss/systeminformer/issues/1608) and a [GPU sensor report](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/issues/1653) illustrate the potential cost of optional reads. A [reported polling stutter](https://github.com/amnweb/yasb/issues/519) could no longer be reproduced by the reporter. We retained the test idea and drew no conclusion about its cause. Billy's Monitor uses a shared process snapshot, bounded history and an option to skip GPU reads. It stops animation when minimized. A compact window reduces the area redrawn.

## Protect information on a shared screen

A [request about sharing windows](https://github.com/microsoft/PowerToys/issues/48566) and [Microsoft's documentation of command line exposure](https://learn.microsoft.com/en-gb/windows-server/identity/ad-ds/manage/component-updates/command-line-process-auditing) motivated a local display mask and excluding command lines. Billy's Monitor still shows system characteristics. Check what is on screen before sharing it.

## Make missing information visible

A [report about switching network adapters](https://github.com/zhongyang219/TrafficMonitor/issues/1161) illustrates why rates need a reliable baseline. [Windows counters](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhgetformattedcountervalue) can require two observations. Billy's Monitor leaves unavailable rates blank with a dash and starts over after a counter reset. The formulas and outstanding hardware limitations are in [measurements](measurements.md).

## Reproduce the motion test

Run `.\benchmark.ps1 -Frames 60` from the repository root. The benchmark renders synthetic activity with 24 logical processors and 128 processes. It checks CPU and process histories during fill and rollover, then times each view with 60 and 900 samples. It separates cached frames from the more expensive redraw at each measurement. Machine load, scaling and driver differences matter. Offscreen times do not measure screen presentation, battery life or frame rate on other PCs.
