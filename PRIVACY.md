# Billy's Monitor privacy notice for Windows

Updated January 2, 2027

200 IQ, LLC makes Billy's Monitor. The Windows app shows you what is using your PC’s resources. **The app processes readings on your PC. It does not send them to 200 IQ or anyone else.** You can use it offline without an account. The app has no ads or usage tracking.

## What the app reads

When you open the app, it starts sampling automatically. It uses your existing Windows permissions. On a shared PC, Windows may report activity from other users’ sessions. Process names and network labels can reveal sensitive information.

* **System activity.** The app reads the time, uptime, hardware names, CPU and memory use, drive space and disk activity. It uses available local graphics drivers, Windows counters and compatible HWiNFO sensor data to show GPU activity and temperatures.
* **Running programs.** The app reads process names, IDs, start times, CPU time, memory use, bytes read and written, and thread and handle counts. It compares samples to show changes. It checks which programs have an open window and whether they are responding. When you choose a process, the app reads its file location and the product and company names in that file. It does not inspect other programs’ command lines, memory contents or documents.
* **Network activity.** Windows supplies adapter names, identifiers, hardware addresses, link status and byte totals. The app uses adapter labels, connection identifiers and counters to calculate and display transfer rates. It does not display hardware addresses or inspect the contents of network traffic.
* **Startup programs.** When you open the Startup page, the app reads the names and locations of programs Windows opens at sign in. It leaves out their command line options.
* **Display choices.** The app reads Windows appearance, motion and display settings to adapt the window. It uses your process search text to filter the list.

## What stays on your PC

The app keeps recent readings and search text in memory for the session. It does not save a monitoring history to disk. It saves preferences such as theme, refresh interval, masking and optional window position in a plain text file under your Windows profile. The portable version uses `%LOCALAPPDATA%\Billy Monitor\preferences.ini`. If the `BILLY_MONITOR_HOME` environment variable names a folder on a local drive, the file is kept there instead. Windows may redirect this file for a packaged installation. Both versions can use an existing file, which may remain after uninstall.

Windows account and file permissions help protect local settings. People with access to your account or screen, administrators and software with sufficient permissions may see information. Windows can also include information from memory in paging files or crash reports.

## What the app changes when you ask

You can end a process, close its window, change its priority, turn your own startup programs on or off, and open a program or folder. Each happens only when you choose it. The app keeps no record of these actions. Windows stores the startup setting and may keep its own logs. **Copy details** puts the chosen process's name, ID, readings and file location on your clipboard.

## Your controls

* Review readings in **Processes** and **Timeline**. Choose **Pause** to stop sampling. Minimizing the window keeps sampling active. Close the app to end the session.
* Before sharing your screen, close any **F2** snapshot. In **Settings**, choose **Mask names** to hide process names, process IDs, startup programs and network labels. **V** toggles masking outside search. Masking changes what you see while sampling continues. Check the screen before sharing. A snapshot you copy can remain in your clipboard history or in another app.
* Use **Settings** to review your choices or turn GPU monitoring off. **Reset settings** restores defaults, resumes sampling and makes names visible again. The app can save the defaults when you close it.

## Optional support

Choosing **Support Billy's Monitor** opens [the product page](https://200iqworks.com/billy-monitor/#support) in your default browser. The link includes no device details, readings, process list or account identifier. The website receives a normal browser request. If you choose to tip 200 IQ, LLC, Stripe handles checkout and provides transaction details to the business. The app never takes card information or checks payment status. Tips do not change app features.

## Downloads, updates and public posts

If you use Microsoft Store, Microsoft processes information about downloads, updates and reviews. Microsoft also handles Windows diagnostics under the [Microsoft Privacy Statement](https://www.microsoft.com/en-us/privacy/privacystatement). If you visit the [Billy's Monitor project](https://github.com/fryfryfryfryfry/billy-monitor), the [GitHub Privacy Statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement) applies to GitHub’s service. Public issues and reviews can be read by others.

## Private questions and requests

Email [support@200iqworks.com](mailto:support@200iqworks.com) for help or to request access, correction or deletion of information you sent us. Mention Billy's Monitor for Windows. Leave out sensitive details, process lists, screenshots and crash files.

We receive your sender details, message and any attachments through the email providers involved. We use these to respond and handle your request. We do not promise automatic deletion of ordinary correspondence. Provider practices and recordkeeping obligations can affect removal. See the [200 IQ Works privacy notice](https://200iqworks.com/privacy) for more about email inquiries and privacy requests.
