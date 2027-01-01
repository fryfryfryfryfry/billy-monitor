# Billy's Monitor for Apple silicon

Billy's Monitor uses a native SwiftUI window on Apple silicon Macs running macOS 14 or later. The app reads local counters as your current user. It has no account, upload service, helper daemon or automatic startup.

## Install a published disk image

Compare the SHA256 of the downloaded disk image with the published checksum. Open the image, drag **Billy's Monitor** into **Applications**, eject the image and open Billy's Monitor from Applications. To update, quit Billy's Monitor first. If a previous build used a different name, move that earlier app to the Trash after confirming the new app opens. Both use the same local preferences. To uninstall, quit the app and move it from Applications to the Trash. Preferences can remain on your Mac. Keep Gatekeeper enabled.

## Build locally

Use a trusted checkout with Swift 6.2 or later and a macOS 14 or newer SDK. From the repository root, run

```sh
bash macOS/build.sh --test
```

The script compiles in Swift 6 mode with warnings treated as errors. It builds its icon from the original Billy Pulse artwork, applies an ad hoc signature with Hardened Runtime and verifies the bundle. The last line gives the path to the app in a fresh folder under `bin`. Each build uses a separate folder so it cannot overwrite an open app. This candidate is version `2.2.0-macos.1`. The default build has no Developer ID signature or Apple notarization.

The test run checks the graph and its cursor, missing readings, CPU counters, network rates, process identity, sample selection, motion settings, crossfades, preferences and live sensors. A GPU utilization field or an active network link may be unavailable. To test movement, resizing and pinning in an invisible window, check all four pages and save offscreen previews with synthetic readings, run this in a macOS desktop session.

```sh
mkdir -p bin/previews
BILLY_SNAPSHOTS="$PWD/bin/previews" bash macOS/build.sh --test
```

## Use Billy's Monitor

Drag the window by the title bar. Use the standard macOS controls for closing, minimizing, zooming, resizing and full screen. The pin keeps the window above ordinary windows in the current Space. Unpin it to return to normal stacking.

| Shortcut | Action |
| --- | --- |
| Command 1 through 4 | Open Overview, CPU cores, Processes or Timeline |
| Page Up or Page Down | Scroll the current view by one page |
| Command Shift L | Pause or resume sampling |
| Command Option P | Pin or unpin |
| Command Option K | Pause at the visible CPU peak |
| Command Left or Right in Timeline | Inspect the previous or next sample |

The Controls menu and toolbar offer System, Light and Dark appearances, smooth motion and private display. The app follows Reduce Motion. In Processes, filter by name or PID and sort by CPU share or memory. Hide names and IDs before sharing your screen. Masking changes the view. It does not stop the local reader.

Choose **Help > Support Billy's Monitor…** to open [the support page](https://200iqworks.com/billy-monitor/#support) in your default browser. Support for 200 IQ, LLC is optional. Every feature works without a payment. The app handles no payments and adds no tracking or readings to the link.

Billy's Monitor remembers appearance, pinning, smooth motion, masking, sort order and the length of the history window in its own local preferences. Process names, process IDs, search text and readings stay in memory for this session. The app calculates elapsed time between samples from system uptime and uses disk capacity counters to show storage use. It sends no readings off your Mac.

## Read the numbers

The sampler runs once per second. An [AppKit display link](https://developer.apple.com/videos/play/wwdc2023/10054/) follows the screen containing the window and requests its maximum refresh rate. System load and power management can limit the actual cadence. Changed numbers and units crossfade over 380 milliseconds. The renderer blends the two formatted strings and keeps matching strokes steady. It creates no intermediate sensor values.

Charts use elapsed time. The moving endpoint follows the newest measured segment over the next second. Values and timestamps remain unchanged. A curved line passes through each sample, stays within its neighbors and breaks at missing values. Pause for the latest measured point. Resuming or a break longer than 2.5 seconds resets the rate baseline and leaves a gap. Clock reversal starts a new history.

* CPU is the busy share of Mach processor ticks. Process CPU is the fraction of total processor time across all cores. Apple Activity Monitor can show an individual process above 100% using a different scale. Billy's Monitor reads up to 8,192 accessible processes. It omits inaccessible processes and discards an overfull table.
* GPU uses the device utilization field if the system exposes it through the I/O Registry. Availability depends on hardware and the driver. A dash means there is no usable value.
* Memory estimates active use from internal pages less purgeable pages, plus wired and compressed pages. Resident memory can include pages shared by multiple processes.
* Storage shows used space on the startup Data volume. Shared APFS capacity and purgeable data can make Finder's numbers differ.
* Network totals 64 bit byte counters from active `en` interfaces. It excludes tunnels and loopback. A changed interface set or counter reset starts a new baseline. Rates use decimal Mbps. Storage and memory use binary GiB or MiB.
* Timeline keeps the busiest accessible process at each sample. A match in time alone does not establish why an event occurred.

## Verification before distribution

On an authorized release Mac, `bash macOS/build.sh --test --developer-id SHA1` accepts the 40 character fingerprint of a valid Developer ID Application identity in the local keychain. It enables Hardened Runtime, requests a secure timestamp from Apple and checks the signature. Missing identities stop the build. Use `bash macOS/package.sh "/path/to/Billy's Monitor.app" SHA1` to create and sign the disk image with the same identity. Neither script submits software to Apple. Before public distribution, follow [Apple's notarization process](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution), staple the ticket to the disk image and verify the exact delivered image and the app copied from it.

Check the signed app on supported Macs. Drag and resize across displays, test desktop tiling, minimize and restore, and compare the pin against another normal window. Check VoiceOver labels, keyboard navigation, color schemes, Increase Contrast and Reduce Motion. Compare live readings across sleep and wake, interface changes and missing GPU data. A successful local test does not establish Apple distribution approval.

The native behavior follows Apple's [macOS design guidance](https://developer.apple.com/design/human-interface-guidelines/designing-for-macos/), [window levels](https://developer.apple.com/documentation/appkit/nswindow/level-swift.struct), [animation schedule](https://developer.apple.com/documentation/swiftui/timelineview), [Reduce Motion preference](https://developer.apple.com/documentation/swiftui/environmentvalues/accessibilityreducemotion) and [privacy manifest reasons](https://developer.apple.com/documentation/bundleresources/app-privacy-configuration/nsprivacyaccessedapitypes/nsprivacyaccessedapitypereasons). The [MIT license](../LICENSE) is included in the bundle.
