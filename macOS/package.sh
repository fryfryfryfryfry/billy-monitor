#!/bin/bash
# Build a read-only, Developer ID signed drag-to-Applications disk image.
# This step is deliberately separate from submission to Apple's notary service.
set -euo pipefail
export PATH=/usr/bin:/bin:/usr/sbin:/sbin
umask 077
if [[ $# != 2 || ! "$2" =~ ^[0-9A-Fa-f]{40}$ ]]; then
    echo "Usage: bash macOS/package.sh \"/path/Billy's Monitor.app\" CERTIFICATE_SHA1" >&2
    exit 2
fi
app=$1
identity=$(echo "$2" | tr '[:lower:]' '[:upper:]')
[[ $(uname -m) == arm64 && -d "$app" && ! -L "$app" ]]
product="Billy's Monitor"
[[ $(basename "$app") == "$product.app" ]]
[[ $(plutil -extract CFBundleName raw "$app/Contents/Info.plist") == "$product" ]]
[[ $(plutil -extract CFBundleDisplayName raw "$app/Contents/Info.plist") == "$product" ]]
[[ $(plutil -extract CFBundleIdentifier raw "$app/Contents/Info.plist") == com.200iqworks.billymonitor ]]
[[ $(plutil -extract BillyRelease raw "$app/Contents/Info.plist") == 2.2.0-macos.1 ]]
[[ -z $(find "$app" -type l -print) ]]
codesign --verify --strict --deep --verbose=2 "$app"
details=$(codesign --display --verbose=4 "$app" 2>&1)
grep -q '^Authority=Developer ID Application:' <<<"$details"
grep -q '^Timestamp=' <<<"$details"
grep -q '(runtime)' <<<"$details"
mkdir -p bin
stage=$(mktemp -d "$PWD/bin/Package.XXXXXXXX")
image="$stage/BillyMonitor-2.2.0-macOS-arm64.dmg"
codesign --display --extract-certificates="$stage/appcert" "$app"
checkcert() {
    local sha
    sha=$(shasum -a 1 "$1" | awk '{print toupper($1)}')
    [[ "$sha" == "$identity" ]]
}
checkcert "${stage}/appcert0"
mkdir -m 755 "$stage/volume"
ditto --norsrc --noextattr "$app" "$stage/volume/$product.app"
(umask 022 && ln -s /Applications "$stage/volume/Applications")
codesign --verify --strict --deep "$stage/volume/$product.app"
if diskutil image create from --help 2>&1 | grep -q -- '--volumeName'; then
    diskutil image create from --format UDZO --volumeName "$product" "$stage/volume" "$image"
else
    hdiutil create -format UDZO -fs HFS+ -volname "$product" -srcfolder "$stage/volume" "$image"
fi
codesign --sign "$identity" --identifier com.200iqworks.billymonitor.dmg --timestamp "$image"
codesign --verify --strict --verbose=2 "$image"
codesign --display --extract-certificates="$stage/dmgcert" "$image"
checkcert "${stage}/dmgcert0"
codesign --display --verbose=4 "$image" 2>&1 | grep '^Timestamp='
shasum -a 256 "$image"
printf 'Preflight image only. Submit to Apple, staple and validate before distributing.\n'
