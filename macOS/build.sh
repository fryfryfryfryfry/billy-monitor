#!/bin/bash
# Build for this Mac only. The temporary signature is for local development.
set -euo pipefail
cd "$(dirname "$0")"
if [[ "$(uname -m)" != arm64 ]]; then
    echo "Use a native Apple silicon shell on macOS." >&2
    exit 1
fi
if [[ $# -gt 1 || ( $# -eq 1 && "$1" != --test ) ]]; then
    echo 'Usage: bash macOS/build.sh [--test]' >&2
    exit 2
fi
mkdir -p ../bin
build="$(mktemp -d ../bin/BillyMac.XXXXXXXX)"
app="$build/Billy Monitor.app"
contents="$app/Contents"
resources="$contents/Resources"
mkdir -p "$contents/MacOS" "$resources" "$build/Billy.iconset"
target=arm64-apple-macos14.0
xcrun clang -target "$target" -Wall -Wextra -Werror -O2 -c Sources/Readings.c -o "$build/Readings.o"
flags=(-target "$target" -swift-version 5 -O -import-objc-header Sources/Readings.h)
xcrun swiftc "${flags[@]}" Sources/*.swift "$build/Readings.o" -o "$contents/MacOS/BillyMonitor"
cp Info.plist "$contents"
plutil -lint "$contents/Info.plist"
cp Marble.png ../LICENSE PrivacyInfo.xcprivacy "$resources"
plutil -lint "$resources/PrivacyInfo.xcprivacy"
for side in 16 32 128 256 512; do
    for factor in 1 2; do
        suffix=""
        if [[ "$factor" = 2 ]]; then suffix="@2x"; fi
        size=$((side * factor))
        sips -z "$size" "$size" Marble.png --out "$build/Billy.iconset/icon_${side}x${side}${suffix}.png" >/dev/null
    done
done
iconutil -c icns "$build/Billy.iconset" -o "$resources/Billy.icns"
codesign --sign - --timestamp=none "$app"
codesign --verify --strict --verbose=2 "$app"
lipo -verify_arch arm64 "$contents/MacOS/BillyMonitor"
if [[ "${1:-}" = --test ]]; then
    xcrun swiftc "${flags[@]}" -D TEST Sources/*.swift Tests/*.swift "$build/Readings.o" -o "$build/MonitorTests"
    "$build/MonitorTests"
fi
printf 'Built %s\n' "$app"
