# Billy Monitor

A free Windows resource monitor from 200 IQ, LLC. Open one app to see CPU, graphics, memory, storage, network traffic and what is running. When a spike goes by, you can still find the process that was busiest at that moment.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/light.png">
  <img alt="Billy Monitor with CPU and GPU charts beside a moonlit willow, memory, disk and network readings, and a sortable process table." src="docs/dark.png">
</picture>

*Example readings with synthetic process names. See the [light view](docs/light.png) or [dark view](docs/dark.png).*

## Get started

Use Windows x64 with .NET Framework 4.8. Extract the portable package to a folder you control and open `BillyMonitor.exe`. Run as a normal user. You can also build it from the source below. This release candidate is unsigned. If Windows blocks the file, keep your protections on and inspect the source before deciding whether to build it yourself.

No account, network service, installer, scheduled task or additional monitoring driver is required. The app reads local counters. CPU temperature and some GPU details depend on software you already have. A missing value is shown as a dash.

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

Smooth motion reveals the latest measured line segment over one sampling interval. The large numbers update as soon as the sample arrives. Hover or pause for exact readings. Settings offers stepped motion. Windows animation preferences also apply. Very large windows use stepped updates to limit drawing memory.

## Privacy and removal

History stays in memory. Billy saves display choices in `%LOCALAPPDATA%\Billy Monitor\preferences.ini`. Masking affects what you see. It does not prevent the local process reader from obtaining names. Hardware models and measurements remain visible. Close text snapshots before sharing.

To remove Billy, close it, delete the portable folder, and delete the preferences file if you want to clear your choices. There is no automatic startup or updater.

## Build and test

Use Windows PowerShell or PowerShell 7 from a trusted checkout. The build uses the Windows .NET Framework compiler, generates the icon, and embeds the two paintings and license. It does not download packages.

```powershell
.\build.ps1 -Test
.\bin\BillyMonitor.exe
```

Run `.\benchmark.ps1` for a separate offscreen motion test. It prints JSON with timing percentiles and sample boundary checks. Read [how the measurements work](docs/measurements.md), [research and design decisions](docs/research.md), [security notes](SECURITY.md) and [how to contribute](CONTRIBUTING.md).

## License

[MIT](LICENSE). Use it, change it, sell it or share it. Keep the copyright and permission notice with copies or substantial portions. The license is available in the app under F1. The project includes original artwork made with generative tools and a programmatically drawn marble. No vendor driver, font or sensor utility is distributed.
