#!/bin/bash
# Builds a release package of Cuedeck for Apple Silicon Macs: Cuedeck.app, carrying the .NET runtime, MoltenVK (Vulkan
# on Metal) and libusb (for USB DMX), so nothing else needs installing, signed ad hoc, and zipped with the README, user
# guide, feature list and licence as artifacts/Cuedeck-<version>-macos-arm64.zip. The version is the project's
# <Version>, in Cuedeck/Cuedeck.csproj. As Cuepoint's tools/package-mac.sh, which this follows.
#
#     tools/package-mac.sh [--skip-tests]
#
# The tests run first, and nothing's packaged if any fail. To sign it with a certificate instead, name it in
# CUEDECK_SIGN_IDENTITY, as `security find-identity -p codesigning` lists it. Signed with the same certificate each
# time, macOS remembers what the app's been let into (the microphone, the local network) from one build to the next;
# signed ad hoc, each build is a new app to it and asks again.
#
#     CUEDECK_SIGN_IDENTITY="Cuedeck Developer" tools/package-mac.sh
#
# Run it on a Mac with the .NET 10 SDK, and MoltenVK, the Vulkan loader and libusb from Homebrew:
#
#     brew install molten-vk vulkan-loader libusb
#
# cue-framework must be checked out beside this repository. The GitHub workflow in .github/workflows/release-mac.yml
# runs it for each release.

set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
project="$root/Cuedeck/Cuedeck.csproj"
runtime=osx-arm64

version="$(dotnet msbuild "$project" -getProperty:Version | tr -d '[:space:]')"
[ -n "$version" ] || { echo "Couldn't read the version from $project" >&2; exit 1; }
name="Cuedeck-$version-macos-arm64"
artifacts="$root/artifacts"
folder="$artifacts/$name"
app="$folder/Cuedeck.app"
zip="$artifacts/$name.zip"

if [ "${1:-}" != "--skip-tests" ]; then
    dotnet test "$root/Cuedeck.Tests/Cuedeck.Tests.csproj" -c Release || { echo "The tests failed, so nothing was packaged" >&2; exit 1; }
fi

rm -rf "$folder" "$zip"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources/vulkan/icd.d" "$app/Contents/Frameworks"

# The app, self-contained, where a Mac app's executable goes. Its shaders and fixture library go with it.
dotnet publish "$project" -c Release -r "$runtime" -o "$app/Contents/MacOS" -p:DebugType=None
# Packages may bring their debug symbols along; nobody running the app needs them.
find "$app/Contents/MacOS" -name '*.pdb' -delete

# Vulkan: the loader, and MoltenVK as its driver, described by a file the loader is pointed at (see Program.cs). GLFW
# looks for the loader in Frameworks; .NET looks beside the executable, so it's linked there too.
vulkan_lib="$(brew --prefix vulkan-loader)/lib/libvulkan.1.dylib"
moltenvk_lib="$(brew --prefix molten-vk)/lib/libMoltenVK.dylib"
cp -L "$vulkan_lib" "$app/Contents/Frameworks/libvulkan.1.dylib"
cp -L "$moltenvk_lib" "$app/Contents/Frameworks/libMoltenVK.dylib"
ln -sf ../Frameworks/libvulkan.1.dylib "$app/Contents/MacOS/libvulkan.1.dylib"
cat > "$app/Contents/Resources/vulkan/icd.d/MoltenVK_icd.json" <<'JSON'
{
    "file_format_version": "1.0.0",
    "ICD": {
        "library_path": "../../../Frameworks/libMoltenVK.dylib",
        "api_version": "1.3.0",
        "is_portability_driver": true
    }
}
JSON

# libusb, for a uDMX and the FTDI interfaces FTDI's own D2XX library isn't installed for; Libusb.Load looks in
# Frameworks first.
cp -L "$(brew --prefix libusb)/lib/libusb-1.0.0.dylib" "$app/Contents/Frameworks/libusb-1.0.0.dylib"

cp "$root/Cuedeck/Assets/logo.icns" "$app/Contents/Resources/Cuedeck.icns"

copyright="$(dotnet msbuild "$project" -getProperty:Copyright)"
cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key>
    <string>Cuedeck</string>
    <key>CFBundleDisplayName</key>
    <string>Cuedeck</string>
    <key>CFBundleIdentifier</key>
    <string>com.konajugames.cuedeck</string>
    <key>CFBundleExecutable</key>
    <string>Cuedeck</string>
    <key>CFBundleIconFile</key>
    <string>Cuedeck</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>$version</string>
    <key>CFBundleVersion</key>
    <string>$version</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSApplicationCategoryType</key>
    <string>public.app-category.music</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSMicrophoneUsageDescription</key>
    <string>Cuedeck listens to the input you choose for Sound Reactive, so the lights follow the music.</string>
    <key>NSLocalNetworkUsageDescription</key>
    <string>Cuedeck sends DMX to your lights over the network (sACN and Art-Net), and follows VirtualDJ and Cuepoint over OS2L.</string>
    <key>NSBonjourServices</key>
    <array>
        <string>_os2l._tcp</string>
    </array>
    <key>NSHumanReadableCopyright</key>
    <string>$copyright</string>
</dict>
</plist>
PLIST

# Apple Silicon runs only signed code; ad hoc signing (no developer certificate) is enough to run it. macOS counts
# everything beside the executable as code, and .NET keeps all its files there (its .dll and .json files, the shaders
# and the fixture library), so each one is signed, and the libraries in Frameworks, then the app around them. The
# executable itself is left to the app's signing: signing it alone signs the whole app, before the rest are.
identity="${CUEDECK_SIGN_IDENTITY:--}"
find "$app/Contents/MacOS" "$app/Contents/Frameworks" -type f ! -path "$app/Contents/MacOS/Cuedeck" -print0 |
    xargs -0 codesign --force --sign "$identity" --timestamp=none
codesign --force --sign "$identity" --timestamp=none "$app"
codesign --verify --deep --strict "$app"

# The README shows the screenshot and links the user guide and feature list, which show the pictures in docs/img.
cp "$root/README.md" "$root/LICENSE" "$folder/"
mkdir -p "$folder/docs"
cp "$root/docs/screenshot.png" "$root/docs/USER_GUIDE.md" "$root/docs/FEATURES.md" "$folder/docs/"
cp -R "$root/docs/img" "$folder/docs/"
ditto -c -k --sequesterRsrc --keepParent "$folder" "$zip"
echo "Packaged $zip ($(du -h "$zip" | cut -f1))"
