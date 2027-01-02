# Billy's Monitor

Billy's Monitor shows CPU, graphics, memory, storage, network traffic and running processes on your own computer. Select a CPU peak to find the busiest process at that moment. On Windows you can also end a task, change its priority and choose what opens at sign in. Your readings stay on the device.

## Get the app

[Download Billy's Monitor](https://200iqworks.com/billy-monitor/) or browse [all releases](https://github.com/fryfryfryfryfry/billy-monitor/releases). Earlier previews still show the original name. Check the platform, version and signing information before downloading. Keep SmartScreen and Gatekeeper enabled.

This branch contains the Windows 2.3.2 and Apple silicon 2.2.0 source candidates. The public installers have separate release records. Windows follows the active display while motion is enabled. The Mac app saves display choices and supports keyboard scrolling. Neither candidate requires a payment or an account.

## Support Billy's Monitor

[Leave a one time tip](https://200iqworks.com/billy-monitor/#support) to support development at 200 IQ, LLC. You choose the amount, starting at $1. The app stays free and a tip unlocks no extra features. Stripe shows PupErase, another 200 IQ product. This is a business tip, not a charitable donation.

In a direct build, use **Settings** or **F1** on Windows, or **Help** on Mac, then choose **Support Billy's Monitor**. Your browser opens the support page. The app sends no readings with the link. Earlier previews do not have this command.

## Build from source

| Platform | Build from the repository root | Requirements |
| --- | --- | --- |
| Windows | `.\build.ps1 -Test` | Windows x64, .NET Framework 4.8 and PowerShell |
| [macOS](macOS/README.md) | `bash macOS/build.sh --test` | Apple silicon, macOS 14 or later and the Apple development tools |

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/light.png">
  <img alt="Billy's Monitor with separate CPU and GPU charts, memory, disk and network readings, and a sortable process table." src="docs/dark.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/processes-light.png">
  <img alt="The process table with one chosen row. The bar below it names the program and offers More, Close window and End task." src="docs/processes-dark.png">
</picture>

*Windows 2.3.2 candidate with sample readings and synthetic process names. See the [light view](docs/light.png) or [dark view](docs/dark.png).*

## Get started on Windows

Use Windows x64 with .NET Framework 4.8. Save the portable executable to a folder you control and open `BillyMonitor.exe`. Run as a normal user. Windows asks for permission if a single task needs more. You can also build it from the source below. Reopen the same file to bring back a minimized window. The standalone Windows executable is unsigned. If Windows blocks the file, keep your protections on and inspect the source before deciding whether to build it yourself.

No account, network service, installer, scheduled task or additional monitoring driver is required. The app reads local counters. CPU temperature and some GPU details depend on software you already have. A missing value is shown as a dash.

## Move, snap or pin the window

* Drag the Windows title bar, the app icon or a blank part of the header. Double click the title bar to maximize or restore. Drag a border to resize.
* On Windows 11, hover over the maximize button or use `Win+Z` for [Snap layouts](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-snap-layout-menu) when enabled. Narrow windows show a compact view. Widen the window to see the full dashboard again.
* Select **Pin on top** or press `P`. The button reads **Pinned** while the window stays above ordinary windows. Repeat to unpin. The same command is in the `Alt+Space` menu. Pinning to the Windows taskbar is a separate command in the taskbar's context menu.
* Turn on **Remember position** to reopen the app in the same place. If that display is still waking up, the app opens on an available display and checks for the saved position for 90 seconds. It checks again when Windows reports a display change. Moving or resizing the window yourself takes priority.
* On the Mac, use the system title bar and window controls, then choose **Keep on top** in the toolbar or Controls menu. See [Mac controls and measurements](macOS/README.md).

## End a task

1. Open **Processes** and choose a row. The bar below the table shows what the program is and where it lives. Turn on **Apps** to see only programs with an open window.
2. Choose **Close window** to ask the app to close, the same as its own close button. It can still ask you to save.
3. Choose **End task** or press `Delete` to stop it at once. Billy's Monitor names the process and asks first, because anything not saved is lost.

Right click a row, or choose **More**, to end everything a process started, set its priority, open its folder, copy its details or run a new task. A program that has stopped answering Windows is marked **Not responding**.

Billy's Monitor checks the start time as well as the process ID, so it never ends a later process that was given the same number. **End process tree** reads the processes again when you press it. If another one starts while the question is open, it stays running and the app tells you. It leaves alone the processes Windows marks as critical, core ones such as `lsass` and `winlogon`, and those it cannot open, such as services that belong to Windows. If a process needs an administrator, Windows asks you and then uses its own `taskkill` tool. Billy's Monitor does not run as administrator to do this. The controls are off while names are masked.

## Choose what opens at sign in

**Startup** lists programs from your account's Run key and Startup folder, and from the ones shared by everyone on the PC. Turn your own on or off. This sets the same mark Task Manager uses and removes nothing. Shared entries show their state only. Store apps and scheduled tasks are not listed. **Windows startup settings** opens the page in Windows for the rest.

## Follow a process

Readings update at your selected interval. By default the app sorts by usage every ten seconds so you can follow a row while its values change. Click **Sort every 10 s** to sort on every sample. Click the same control to switch back. If a process exits, another can take its place. A brief interruption leaves a gap in the system charts. The Earlier and Later controls skip missing samples.

## Catch a spike

1. Choose **Timeline** and **CPU peak**. The app pauses at the highest CPU sample in the visible history.
2. Read the process name, its share of total CPU time and the timestamp. The GPU, memory, disk and network charts line up at the same moment.
3. Use the left and right arrow keys to check what happened before and after. Choose **Now** to resume. Coincidence alone cannot tell you what caused a slowdown.

Instead of waiting for a spike, click the CPU number or Memory panel to sort running processes. The Storage panel opens process I/O, which includes devices and files. The Network panel opens Timeline.

## Make it yours

Open the sliders in the top right or press `Ctrl+,`. Choose System, Light or Dark, an opening page, a refresh interval of 1, 2 or 5 seconds, a highlight level, temperature and network units, and whether the window remembers its position. You can disable GPU monitoring. Changing the sensor interval or GPU setting starts a new history.

| Key | Action |
| --- | --- |
| `1` through `5` | Overview, CPU cores, Processes, Timeline, Startup |
| `Up`, `Down` and `Delete` | Choose a process in Processes, then end it |
| `Shift+F10` | More actions for the chosen process |
| `M` and `P` | Switch between full and compact windows, or keep the window on top |
| `Space` | Pause or resume readings, or press the control that has focus |
| `H` | Cycle through 1, 5 and 15 minutes |
| `Ctrl+F` | Search by process name or ID when names are visible |
| `V` | Hide process names, IDs and network adapter labels before sharing your screen |
| `T` | Cycle through System, Light and Dark |
| `F1` and `F2` | Open shortcuts and license, or a selectable text snapshot |
| `Tab`, `Shift+Tab` and `Enter` | Move between controls and activate the selected control |
| `Esc` | Leave search, close a dialog or return to the overview |

Each curve passes through the measured points, rounds off at peaks and valleys and stops at missing readings. Smooth motion reveals the latest segment over one sampling interval. Changed digits fade into place over 380 milliseconds. Unchanged digits stay steady. Hover over a main chart or pause to inspect a reading. Choose Steps for immediate updates. Windows animation preferences also apply. Very large windows use stepped updates to limit drawing memory.

## Windows privacy and removal

History stays in memory. The app saves display choices in `%LOCALAPPDATA%\Billy Monitor\preferences.ini`. Masking affects what you see. It does not prevent the local process reader from obtaining names. Hardware models and measurements remain visible. Close text snapshots before sharing.

The app adds no startup entries of its own and has no automatic updater. To open it at sign in, add a shortcut to the executable in your Windows Startup folder. See the [Windows privacy notice](PRIVACY.md) for details.

* To uninstall an MSI installation, quit the app. In **Settings** open **Apps**, find **Billy's Monitor** and choose **Uninstall**. The 2.2.0 preview uses the previous name **Billy Monitor** in the Start menu and in Apps.
* To remove a portable copy, quit the app and delete its folder and any shortcuts you added. Delete the preferences file only if you want to clear your choices.

## Build and test on Windows

Use Windows PowerShell or PowerShell 7 from a trusted checkout. The build uses the Windows .NET Framework compiler, generates the icon, and embeds the two paintings and license. It does not download packages.

```powershell
.\build.ps1 -Test
.\bin\BillyMonitor.exe
```

To try a build without touching your saved choices, set the `BILLY_MONITOR_HOME` environment variable to a folder on a local drive before starting it. The app keeps `preferences.ini` there and treats that copy as a separate instance. An unusable value turns saving off for that run. It never falls back to your real file.

Run `.\benchmark.ps1` for a separate offscreen motion test. It prints JSON with timing percentiles and sample boundary checks. Read [how Windows measurements work](docs/measurements.md), [research and design decisions](docs/research.md), [security notes](SECURITY.md), [release checks](docs/release.md) and [how to contribute](CONTRIBUTING.md).

## License

[MIT](LICENSE). Use it, change it, sell it or share it. Keep the copyright and permission notice with copies or substantial portions. The license is available in the app under F1. The project includes original artwork made with generative tools and a programmatically drawn marble. No vendor driver, font or sensor utility is distributed.
