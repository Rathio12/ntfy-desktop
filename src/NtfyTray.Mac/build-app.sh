#!/bin/sh
# Builds ntfy-desktop.app. Run on a Mac with the .NET 10 SDK: ./build-app.sh [osx-arm64|osx-x64]
set -eu
cd "$(dirname "$0")"
rid="${1:-osx-$(uname -m | sed 's/x86_64/x64/')}"
app="../../dist-mac/ntfy-desktop.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS"
version="${APP_VERSION:-1.0.0}"
dotnet publish . -p:Version="$version" -c Release -r "$rid" --self-contained -p:DebugType=none -o "$app/Contents/MacOS"
cp Info.plist "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $version" "$app/Contents/Info.plist"

# The app icon, from ntfy's logo.
icons="$(mktemp -d)/ntfy.iconset"
mkdir -p "$icons" "$app/Contents/Resources"
for size in 16 32 128 256; do
  sips -z $size $size ../../assets/ntfy-512.png --out "$icons/icon_${size}x${size}.png" >/dev/null
  sips -z $((size * 2)) $((size * 2)) ../../assets/ntfy-512.png --out "$icons/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$icons" -o "$app/Contents/Resources/ntfy.icns"
chmod +x "$app/Contents/MacOS/ntfy-desktop"
# A local ad-hoc signature; Apple Silicon refuses to run unsigned code.
codesign --force --deep --sign - "$app"
echo "Built $app. Move it to /Applications, then open it."
