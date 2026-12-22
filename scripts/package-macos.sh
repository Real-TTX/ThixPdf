#!/bin/sh
# Packs a published macOS build of ThixPdf into ThixPdf.app, a zip (the update of installed versions) and a disk image (the first
# installation: drag the app into "Programme").
#
#   scripts/package-macos.sh <publish folder> <rid: osx-arm64|osx-x64> <version> <build number> <output folder>
#   e.g. scripts/package-macos.sh publish/osx-arm64 osx-arm64 nightly-12-20261126 12 artifacts
#
# Runs on macOS (iconutil, codesign, ditto, hdiutil). Bundle id info.schmoldt.thixpdf, Major/Minor from Directory.Build.props, the
# icons from branding/png (tools/render-icons.js). PDF is declared as a document type with the rank "Alternate": ThixPdf appears under
# "Öffnen mit" and becomes the default only when the user chose it (install options, SETUP-08: "ThixPdf --configure --file-types=.pdf",
# Launch Services). CFBundleGetInfoString is "ThixPdf <full version>" – MatLauncher reads the installed version from it. Without an
# Apple Developer ID the app is signed ad hoc (needed on Apple Silicon); Gatekeeper then asks once (right click > Öffnen).
set -eu

publish="$1"
rid="$2"
version="$3"
build="$4"
out="$5"

name="ThixPdf"
id="thixpdf"
root="$(cd "$(dirname "$0")/.." && pwd)"
arch="${rid#osx-}"
major=$(sed -n 's:.*<ThixPdfMajor>\(.*\)</ThixPdfMajor>.*:\1:p' "$root/Directory.Build.props")
minor=$(sed -n 's:.*<ThixPdfMinor>\(.*\)</ThixPdfMinor>.*:\1:p' "$root/Directory.Build.props")
if [ -z "$major" ] || [ -z "$minor" ]; then
  echo "Directory.Build.props has no ThixPdfMajor / ThixPdfMinor" >&2
  exit 1
fi

work="$(mktemp -d)"
app="$work/${name}.app"

mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$out"
cp -R "$publish/." "$app/Contents/MacOS/"
chmod +x "$app/Contents/MacOS/${name}"

# The app icon and the document icon from the rendered branding (the macOS variants keep Apple's margin around the tile).
make_icns() {
  prefix="$1"
  target="$2"
  iconset="$work/$(basename "$target" .icns).iconset"
  mkdir -p "$iconset"
  for size in 16 32 128 256 512; do
    cp "$root/branding/png/${prefix}-${size}.png" "$iconset/icon_${size}x${size}.png"
    double=$((size * 2))
    cp "$root/branding/png/${prefix}-${double}.png" "$iconset/icon_${size}x${size}@2x.png"
  done
  iconutil -c icns "$iconset" -o "$target"
}
make_icns "${id}-mac" "$app/Contents/Resources/${name}.icns"
make_icns "${id}-document-mac" "$app/Contents/Resources/${name}Document.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleIdentifier</key>
  <string>info.schmoldt.${id}</string>
  <key>CFBundleName</key>
  <string>${name}</string>
  <key>CFBundleDisplayName</key>
  <string>${name}</string>
  <key>CFBundleExecutable</key>
  <string>${name}</string>
  <key>CFBundleIconFile</key>
  <string>${name}</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleShortVersionString</key>
  <string>${major}.${minor}.${build}</string>
  <key>CFBundleVersion</key>
  <string>${build}</string>
  <key>CFBundleGetInfoString</key>
  <string>${name} ${version}</string>
  <key>NSHumanReadableCopyright</key>
  <string>© Matthias Schmoldt</string>
  <key>LSMinimumSystemVersion</key>
  <string>13.0</string>
  <key>LSApplicationCategoryType</key>
  <string>public.app-category.productivity</string>
  <key>NSHighResolutionCapable</key>
  <true/>
  <key>CFBundleDevelopmentRegion</key>
  <string>de</string>
  <key>CFBundleDocumentTypes</key>
  <array>
    <dict>
      <key>CFBundleTypeName</key>
      <string>PDF-Dokument</string>
      <key>CFBundleTypeExtensions</key>
      <array><string>pdf</string></array>
      <key>LSItemContentTypes</key>
      <array><string>com.adobe.pdf</string></array>
      <key>CFBundleTypeMIMETypes</key>
      <array><string>application/pdf</string></array>
      <key>CFBundleTypeIconFile</key>
      <string>${name}Document</string>
      <key>CFBundleTypeRole</key>
      <string>Editor</string>
      <key>LSHandlerRank</key>
      <string>Alternate</string>
    </dict>
  </array>
</dict>
</plist>
PLIST
plutil -lint "$app/Contents/Info.plist"

# A UUID of its own, before signing: with the one of every .NET program macOS takes the app for another one and never asks for "Lokales Netzwerk" (Apple TN3179).
perl "$root/scripts/macho-uuid.pl" "$app/Contents/MacOS/${name}" "info.schmoldt.${id}/$rid"

# Ad-hoc signature: Apple Silicon runs only signed code. A Developer ID signature + notarization can replace it later.
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"

# Update package (MacAppBundle unpacks it with ditto) and disk image for the first installation.
ditto -c -k --keepParent "$app" "$out/${name}-macOS-${arch}.zip"

dmg_root="$work/dmg"
mkdir -p "$dmg_root"
cp -R "$app" "$dmg_root/"
ln -s /Applications "$dmg_root/Programme"
hdiutil create -volname "${name}" -srcfolder "$dmg_root" -ov -format UDZO "$out/${name}-macOS-${arch}.dmg" >/dev/null

rm -rf "$work"
ls -l "$out"
