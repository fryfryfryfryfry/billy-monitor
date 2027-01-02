# Security and privacy

Use this app in a normal desktop session. It asks for the caller's existing privileges. Do not run it with administrator rights. It never asks for them for itself. Use a local directory you control. Verify downloads against a digest from a trusted channel. A checksum beside a file can help spot corruption but does not authenticate a publisher.

## Mac data

The [Mac implementation](macOS/README.md) uses local system statistics and process data. Its development build uses an ad hoc signature. It has no Developer ID signature or Apple notarization. Keep Gatekeeper enabled. Use a trusted source checkout to build locally.

## What the Windows executable reads

* Windows counters, physical interface totals, time, memory, CPU identification and process snapshots. These include executable names, process IDs, creation times, CPU time, working sets, I/O counts, thread counts and handle counts. The process reader does not request command lines or inspect process memory. It notes which processes have a visible window and whether that window is responding.
* For a process you choose, its file path, and the product and company names stored in that file.
* On the Startup page, the Run keys and Startup folders for your account and for everyone on the PC. Only the program is shown. Its arguments are left out because they can hold private details.
* An optional local NVIDIA interface and compatible HWiNFO registry output. Local drivers and user controlled registry data can be wrong. The app is a display tool. Never use it as a safety interlock.
* The Windows color and motion preferences, screen working areas and the app's saved preferences.

There is no telemetry, HTTP listener, remote dashboard, remote code loader, automatic update or driver installation in the app. Native imports are restricted to System32. This does not protect against a compromised operating system, driver, framework or writable application directory.

## What the Windows app can change

Nothing changes unless you ask for it in the window. No command line, file or saved setting can trigger these actions. Like any Windows app, its buttons can be pressed by other programs and accessibility tools running under your account.

* **End task and End process tree** stop processes at once. The app first opens a handle to the exact process, compares its start time with the row you chose and keeps that handle until the work is done, so a reused process ID cannot be hit. It refuses processes Windows marks as critical, the System process, itself, and `csrss`, `lsass`, `services`, `smss`, `wininit` and `winlogon` in the Windows system folder, even if you started the app as an administrator. A dialog names what will end, and Cancel is the default.
* **Administrator approval** is used only when Windows denies ending a process the app has already identified. Windows shows its own prompt and runs `taskkill.exe` from System32 with the exact process IDs. Billy's Monitor itself stays at your normal rights.
* **Priority** offers High to Low. Realtime is left out because it can freeze a PC.
* **Startup switches** write the on or off mark under your account's `StartupApproved` key. Entries are never added or deleted. Shared entries cannot be changed here.
* **Run new task** opens what you type with your own rights, or asks Windows for administrator approval if you tick the box.

Those programs already have the same power over your processes. These controls add no new privilege.

## What persists on Windows

Windows keeps the startup switches you change. Otherwise only display preferences, including optional window geometry, go to `%LOCALAPPDATA%\Billy Monitor\preferences.ini`. If you set the `BILLY_MONITOR_HOME` environment variable to a folder on a local drive, they go to `preferences.ini` in that folder instead. An unusable value turns saving off for that run. The parser accepts a bounded set of settings, rejects oversized input, and ignores arbitrary paths. The app replaces existing settings through a temporary file in the same directory. Storage failures leave session choices usable. A saved choice to show names can make them visible on a future launch. Confirm privacy mode before sharing.

The app does not save a sensor history. Local administrators, other programs with sufficient access, screenshots, crash dumps and the Windows paging file can still expose information. The F2 snapshot stays open until dismissed. A manual copy to the clipboard leaves the app's control.

## Report a problem

Use GitHub's private vulnerability reporting feature if it is available for the repository. Otherwise, open an issue asking for a private contact and leave out the exploit, personal information and system details. Avoid posting process lists, dumps, usernames, network identifiers or private screenshots. Give the version, affected feature and a minimal synthetic reproduction privately.

## Optional support

The support command opens a fixed HTTPS address in the default browser. Only the website offers a link to Stripe. Payment data does not enter the app. Do not send diagnostics or screenshots as part of a payment.
