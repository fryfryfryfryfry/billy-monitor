# Billy Monitor

Billy Monitor shows CPU, graphics, memory, storage, network traffic and running processes on your own computer. Select a CPU peak to find the busiest process at that moment. Your readings stay on the device.

**Windows 2.2.0 preview 1** has a new emblem, Billy taking the PC's pulse, and an icon drawn at nine sizes from 16 to 256 pixels. It keeps what 2.1.0 brought: it repaints only what changed and draws at most 30 frames a second. In one test of 2.1.0 on a 144 Hz display, a 1,294 by 1,392 window used about 12 seconds of processor time a minute, down from about 45 in 2.0.0. The Apple silicon app in this source tree remains at RC 4. Both use local system counters. The two systems measure resources differently.

Download the [Windows 2.2.0 preview](https://github.com/fryfryfryfryfry/billy-monitor/releases/download/v2.2.0-windows.1/BillyMonitor.exe) ([release page](https://github.com/fryfryfryfryfry/billy-monitor/releases/tag/v2.2.0-windows.1)), the earlier [Windows 2.1.0 preview](https://github.com/fryfryfryfryfry/billy-monitor/releases/tag/v2.1.0-windows.1) or [RC 4 for Windows and Apple silicon](https://github.com/fryfryfryfryfry/billy-monitor/releases/tag/v2.0.0-rc.4). All are prereleases with no verified publisher.

| Platform | Build from the repository root | Requirements |
| --- | --- | --- |
| Windows | `.\build.ps1 -Test` | Windows x64, .NET Framework 4.8 and PowerShell |
| [macOS](macOS/README.md) | `bash macOS/build.sh --test` | Apple silicon, macOS 14 or later and the Apple development tools |

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/light.png">
  <img alt="Billy Monitor with separate CPU and GPU charts, memory, disk and network readings, and a sortable process table." src="docs/dark.png">
</picture>

*Windows dashboard with sample readings and synthetic process names. See the [light view](docs/light.png) or [dark view](docs/dark.png).*

## Get started on Windows

Use Windows x64 with .NET Framework 4.8. Save the portable executable to a folder you control and open `BillyMonitor.exe`. Run as a normal user. You can also build it from the source below. Reopen the same file to bring back a minimized window. The standalone Windows executable is unsigned. If Windows blocks the file, keep your protections on and inspect the source before deciding whether to build it yourself.

No account, network service, installer, scheduled task or additional monitoring driver is required. The app reads local counters. CPU temperature and some GPU details depend on software you already have. A missing value is shown as a dash.

## Move, snap or pin the window

* Drag the Windows title bar, the Billy logo or a blank part of the header. Double click the title bar to maximize or restore. Drag a border to resize.
* On Windows 11, hover over the maximize button or use `Win+Z` for [Snap layouts](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-snap-layout-menu) when enabled. Narrow windows show a compact view. Widen the window to see the full dashboard again.
* Select **Pin on top** or press `P`. The button reads **Pinned** while the window stays above ordinary windows. Repeat to unpin. The same command is in the `Alt+Space` menu. Pinning to the Windows taskbar is a separate command in the taskbar's context menu.
* Turn on **Remember position** to reopen Billy in the same place. If that display is still waking up, Billy opens on an available display and checks for the saved position for 90 seconds. It checks again when Windows reports a display change. Moving or resizing the window yourself takes priority.
* On the Mac, use the system title bar and window controls, then choose **Keep on top** in the toolbar or Monitor menu. See [Mac controls and measurements](macOS/README.md).

## Follow a process

Readings update at your selected interval. By default Billy sorts by usage every ten seconds so you can follow a row while its values change. Click **Sort every 10 s** to sort on every sample. Click the same control to switch back. If a process exits, another can take its place. A brief interruption leaves a gap in the system charts. The Earlier and Later controls skip missing samples.

## Catch a spike

1. Choose **Timeline** and **CPU peak**. Billy pauses at the highest CPU sample in the visible history.
2. Read the process name, its share of total CPU time and the timestamp. The GPU, memory, disk and network charts line up at the same moment.
3. Use the left and right arrow keys to check what happened before and after. Choose **Now** to resume. Coincidence alone cannot tell you what caused a slowdown.

Instead of waiting for a spike, click the CPU number or Memory panel to sort running processes. The Storage panel opens process I/O, which includes devices and files. The Network panel opens Timeline.

## Make it yours

Open the sliders in the top right or press `Ctrl+,`. Choose System, Light or Dark, an opening page, a refresh interval of 1, 2 or 5 seconds, a highlight level, temperature and network units, and whether the window remembers its position. You can disable GPU monitoring. Changing the sensor interval or GPU setting starts a new history.

| Key | Action |
| --- | --- |
| `1` through `4` | Overview, CPU cores, Processes, Timeline |
| `M` and `P` | Switch between full and compact windows, or keep the window on top |
| `Space` | Pause or resume readings |
| `H` | Cycle through 1, 5 and 15 minutes |
| `Ctrl+F` | Search by process name or ID when names are visible |
| `V` | Hide process names, IDs and network adapter labels before sharing your screen |
| `T` | Cycle through System, Light and Dark |
| `F1` and `F2` | Open shortcuts and license, or a selectable text snapshot |
| `Tab`, `Shift+Tab` and `Enter` | Move between controls and activate the selected control |
| `Esc` | Leave search, close a dialog or return to the overview |

Each curve passes through the measured points, rounds off at peaks and valleys and stops at missing readings. Smooth motion reveals the latest segment over one sampling interval. Changed digits fade into place over 380 milliseconds. Unchanged digits stay steady. Hover over a main chart or pause to inspect a reading. Choose Steps for immediate updates. Windows animation preferences also apply. Very large windows use stepped updates to limit drawing memory.

## Windows privacy and removal

History stays in memory. Billy saves display choices in `%LOCALAPPDATA%\Billy Monitor\preferences.ini`. Masking affects what you see. It does not prevent the local process reader from obtaining names. Hardware models and measurements remain visible. Close text snapshots before sharing.

Billy creates no startup entries and has no automatic updater. To open it at sign in, add a shortcut to the executable in your Windows Startup folder. To remove Billy, close it, delete any shortcut you added, delete the portable folder and delete the preferences file if you want to clear your choices.

## Build and test on Windows

Use Windows PowerShell or PowerShell 7 from a trusted checkout. The build uses the Windows .NET Framework compiler, generates the icon, and embeds the two paintings and license. It does not download packages.

```powershell
.\build.ps1 -Test
.\bin\BillyMonitor.exe
```

To try a build without touching your saved choices, set the `BILLY_MONITOR_HOME` environment variable to a folder on a local drive before starting it. Billy keeps `preferences.ini` there and treats that copy as a separate instance. An unusable value turns saving off for that run. It never falls back to your real file.

Run `.\benchmark.ps1` for a separate offscreen motion test. It prints JSON with timing percentiles and sample boundary checks. Read [how Windows measurements work](docs/measurements.md), [research and design decisions](docs/research.md), [security notes](SECURITY.md), [release checks](docs/release.md) and [how to contribute](CONTRIBUTING.md).

## License

[MIT](LICENSE). Use it, change it, sell it or share it. Keep the copyright and permission notice with copies or substantial portions. The license is available in the app under F1. The project includes original artwork made with generative tools and a programmatically drawn marble. No vendor driver, font or sensor utility is distributed.
