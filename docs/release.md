# Release checks

Run these checks on the candidate you intend to distribute. Keep development builds, signing credentials, machine information and live screenshots private. Use synthetic readings for screenshots and examples.

## Windows

1. In a clean checkout, run `.\build.ps1 -Test` and `.\benchmark.ps1`. Check the failure list, sample boundaries, frame time distribution and long history. Timing depends on the computer and current workload.
2. Open the application as a normal user. Drag the system title bar and the app header, resize from each edge, maximize and restore. Try different display scales and unplug a secondary monitor. Verify that the window returns to a visible area.
3. Check [Snap layouts](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-snap-layout-menu) with the maximize button and `Win+Z` on a supported Windows 11 desktop. Test a narrow zone. Confirm that buttons remain reachable as the monitor changes layout.
4. Check the pin button, `P` and the window menu. Switch to another ordinary window. Confirm the monitor stays above it while pinned and returns to normal stacking when unpinned. Check the setting again after relaunch.
5. Test System, Light, Dark, high contrast, keyboard navigation and a screen reader. Inspect a peak, a flat period and missing data. Confirm pause and reduced motion stop the sweep. Check privacy mode and the text snapshot.
6. Start a program you do not need. Choose it in Processes and check Cancel, **Close window**, **End task** and **End process tree**. Confirm that System, `csrss` and Billy's Monitor itself are refused. Turn one of your startup programs off and on, and compare the state with Task Manager.
7. For public binaries, follow [Microsoft's signing guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options). Check the timestamp and publisher on the final executable.

## Apple silicon

1. Run `bash macOS/build.sh --test` on an Apple silicon Mac. Confirm the executable architecture, application bundle and local signature. Test the oldest supported system and a current system.
2. Check [native window behavior](https://developer.apple.com/design/human-interface-guidelines/windows), tiling, full screen, keyboard controls, pinning and multiple displays. Verify light and dark appearances, VoiceOver, increased contrast and Reduce Motion.
3. Check the live sensors against platform references. Test missing GPU data, sleep and wake, pause and resume, network changes, process changes and the timeline cursor.
4. For direct public distribution, [sign with Developer ID and notarize](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution). Validate the stapled ticket and check a clean download with Gatekeeper enabled.

## Final files

Build again from the source archive. Verify its file list and commit, retain the MIT license and compare the release notes with the tested features on each platform. Generate SHA256 checksums after signing and packaging. Download the staged files into a clean folder and verify them before making a release public. The test workflows do not publish or sign releases.
