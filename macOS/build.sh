#!/bin/bash
# Default to an ad hoc signature. Distribution requires an explicit identity.
set -euo pipefail
cd "$(dirname "$0")"
if [[ "$(uname -m)" != arm64 ]]; then
    echo "Use a native Apple silicon shell on macOS." >&2
    exit 1
fi
tests=0
identity=''
while [[ $# -gt 0 ]]; do
    case "$1" in
        --test) tests=1 ;;
        --developer-id)
            if [[ ! "${2:-}" =~ ^[A-Fa-f0-9]{40}$ ]]; then
                echo 'Supply a Developer ID Application certificate fingerprint.' >&2
                exit 2
            fi
            identity=$(printf '%s' "$2" | tr '[:lower:]' '[:upper:]')
            if ! security find-identity -v -p codesigning | awk -v id="$identity" \
                '$2 == id && /"Developer ID Application:/ {found=1} END {exit !found}'; then
                echo 'Developer ID Application signing identity unavailable.' >&2
                exit 1
            fi
            shift ;;
        *) echo 'Usage: bash macOS/build.sh [--test] [--developer-id SHA1]' >&2; exit 2 ;;
    esac
    shift
done
mkdir -p ../bin
build="$(mktemp -d ../bin/BillyMac.XXXXXXXX)"
app="$build/Billy's Monitor.app"
contents="$app/Contents"
resources="$contents/Resources"
mkdir -p "$contents/MacOS" "$resources" "$build/Billy.iconset"
target=arm64-apple-macos14.0
xcrun clang -target "$target" -Wall -Wextra -Werror -O2 -c Sources/Readings.c -o "$build/Readings.o"
flags=(-target "$target" -swift-version 6 -warnings-as-errors -O -import-objc-header Sources/Readings.h)
xcrun swiftc "${flags[@]}" Sources/*.swift "$build/Readings.o" -o "$contents/MacOS/BillyMonitor"
cp Info.plist "$contents"
plutil -lint "$contents/Info.plist"
for field in CFBundleName CFBundleDisplayName; do
    [[ "$(plutil -extract "$field" raw "$contents/Info.plist")" == "Billy's Monitor" ]]
done
[[ "$(plutil -extract CFBundleIdentifier raw "$contents/Info.plist")" == com.200iqworks.billymonitor ]]
[[ "$(plutil -extract CFBundleExecutable raw "$contents/Info.plist")" == BillyMonitor ]]
cp Pulse192.png ../LICENSE PrivacyInfo.xcprivacy "$resources"
plutil -lint "$resources/PrivacyInfo.xcprivacy"
for side in 16 32 128 256 512; do
    for factor in 1 2; do
        suffix=""
        if [[ "$factor" = 2 ]]; then suffix="@2x"; fi
        size=$((side * factor))
        icon="$build/Billy.iconset/icon_${side}x${side}${suffix}.png"
        if [[ "$size" -le 32 || "$size" -eq 1024 ]]; then
            cp "Pulse$size.png" "$icon"
        else
            sips -z "$size" "$size" Pulse1024.png --out "$icon" >/dev/null
        fi
    done
done
iconutil -c icns "$build/Billy.iconset" -o "$resources/Billy.icns"
lipo "$contents/MacOS/BillyMonitor" -verify_arch arm64
if [[ "$tests" = 1 ]]; then
    xcrun swiftc "${flags[@]}" -D TEST Sources/*.swift Tests/*.swift "$build/Readings.o" -o "$build/MonitorTests"
    cp Pulse192.png "$build"
    "$build/MonitorTests"
fi
# A private staging directory may have set a restrictive umask.
find "$app" -type d -exec chmod 0755 {} +
find "$app" -type f -exec chmod 0644 {} +
chmod 0755 "$contents/MacOS/BillyMonitor"
if [[ -n "$identity" ]]; then
    codesign --sign "$identity" --options runtime --timestamp "$app"
    codesign --display --verbose=4 "$app" 2>&1 | grep '^Authority=Developer ID Application:'
    codesign --display --verbose=4 "$app" 2>&1 | grep '^Timestamp='
else
    codesign --sign - --options runtime --timestamp=none "$app"
fi
chmod 0755 "$contents/_CodeSignature"
chmod 0644 "$contents/_CodeSignature/CodeResources"
codesign --verify --strict --verbose=2 "$app"
printf 'Built %s\n' "$app"
