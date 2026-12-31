# Billy Monitor for Apple silicon

Billy Monitor uses a native SwiftUI window on Apple silicon Macs running macOS 14 or later. The app reads local counters as your current user. It has no account, upload service, helper daemon, installer or automatic startup.

## Build locally

Use a trusted checkout with Apple's Command Line Tools and a macOS 14 or newer SDK. From the repository root, run

```sh
bash macOS/build.sh --test
```

The script compiles the app, builds its icon from the original Billy marble, applies an ad hoc signature with Hardened Runtime and verifies the bundle. The last line gives the path to the app in a fresh folder under `bin`. Open that copy in Finder. Each build uses a separate folder so it cannot overwrite an open app. This candidate is version `2.0.0-rc.4`. The default build has no Developer ID signature or Apple notarization. Leave Gatekeeper enabled.

The test run checks the graph and its cursor, missing readings, CPU counters, network rates, process identity, sample selection, motion settings, crossfades and live sensors. A GPU utilization field or an active network link may be unavailable. To test movement, resizing and pinning in an invisible window, check all four pages, and save two offscreen panel previews using synthetic readings, run this in a macOS desktop session.

```sh
mkdir -p bin/previews
BILLY_SNAPSHOTS="$PWD/bin/previews" bash macOS/build.sh --test
```

## Use Billy

Drag the window by the title bar. Use the standard macOS controls for closing, minimizing, zooming, resizing and full screen. The pin keeps the window above ordinary windows in the current Space. Unpin it to return to normal stacking.

| Shortcut | Action |
| --- | --- |
| Command 1 through 4 | Open Overview, CPU cores, Processes or Timeline |
| Command Shift L | Pause or resume sampling |
| Command Option P | Pin or unpin |
| Command Option K | Pause at the visible CPU peak |
| Command Left or Right in Timeline | Inspect the previous or next sample |

The Monitor menu and toolbar offer System, Light and Dark appearances, smooth motion and private display. The app follows Reduce Motion. In Processes, filter by name or PID and sort by CPU share or memory. Hide names and IDs before sharing your screen. Masking changes the view. It does not stop the local reader. Choices and sample history last for the current session.

## Read the numbers

The sampler runs once per second. An [AppKit display link](https://developer.apple.com/videos/play/wwdc2023/10054/) follows the screen containing the window and requests its maximum refresh rate. System load and power management can limit the actual cadence. Changed numbers and units crossfade over 380 milliseconds. The renderer blends the two formatted strings and keeps matching strokes steady. It creates no intermediate sensor values.

Charts use elapsed time. The moving endpoint follows the newest measured segment over the next second. Values and timestamps remain unchanged. A curved line passes through each sample, stays within its neighbors and breaks at missing values. Pause for the latest measured point. Resuming, a clock reversal or a break longer than 2.5 seconds starts a new history and rate baseline.

* CPU is the busy share of Mach processor ticks. Process CPU is the fraction of total processor time across all cores. Apple Activity Monitor can show an individual process above 100% using a different scale. Billy reads up to 8,192 accessible processes. It omits inaccessible processes and discards an overfull table.
* GPU uses the device utilization field if the system exposes it through the I/O Registry. Availability depends on hardware and the driver. A dash means there is no usable value.
* Memory estimates active use from internal pages less purgeable pages, plus wired and compressed pages. Resident memory can include pages shared by multiple processes.
* Storage shows used space on the startup Data volume. Shared APFS capacity and purgeable data can make Finder's numbers differ.
* Network totals 64 bit byte counters from active `en` interfaces. It excludes tunnels and loopback. A changed interface set or counter reset starts a new baseline. Rates use decimal Mbps. Storage and memory use binary GiB or MiB.
* Timeline keeps the busiest accessible process at each sample. A match in time alone does not establish why an event occurred.

## Verification before distribution

On an authorized release Mac, `bash macOS/build.sh --test --developer-id SHA1` accepts the 40 character fingerprint of a valid Developer ID Application identity in the local keychain. It enables Hardened Runtime, requests a secure timestamp from Apple and checks the signature. Missing identities stop the build. The script makes no notarization submission. Before public distribution, follow [Apple's notarization process](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution), staple the ticket and verify the exact delivered archive.

Check the signed app on supported Macs. Drag and resize across displays, test desktop tiling, minimize and restore, and compare the pin against another normal window. Check VoiceOver labels, keyboard navigation, color schemes, Increase Contrast and Reduce Motion. Compare live readings across sleep and wake, interface changes and missing GPU data. A successful local test does not establish Apple distribution approval.

The native behavior follows Apple's [macOS design guidance](https://developer.apple.com/design/human-interface-guidelines/designing-for-macos/), [window levels](https://developer.apple.com/documentation/appkit/nswindow/level-swift.struct), [animation schedule](https://developer.apple.com/documentation/swiftui/timelineview), [Reduce Motion preference](https://developer.apple.com/documentation/swiftui/environmentvalues/accessibilityreducemotion) and [privacy manifest reasons](https://developer.apple.com/documentation/bundleresources/app-privacy-configuration/nsprivacyaccessedapitypes/nsprivacyaccessedapitypereasons). The [MIT license](../LICENSE) is included in the bundle.
