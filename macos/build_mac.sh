#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
DIST_DIR="$ROOT_DIR/dist"
BUILD_DIR="$ROOT_DIR/build_mac_tmp"
APP_NAME="Adobe Speed Cleaner.app"
APP_BUNDLE="$BUILD_DIR/$APP_NAME"
DMG_STAGE="$BUILD_DIR/dmg_stage"
OUT_DMG="$DIST_DIR/AdobeSpeedCleaner_Mac.dmg"

rm -rf "$BUILD_DIR"
mkdir -p "$DIST_DIR" "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources" "$DMG_STAGE"

echo ">>> [1/5] Compiling Universal macOS Binary (Apple Silicon arm64 + Intel x86_64)..."
xcrun swiftc -O -parse-as-library \
  -target arm64-apple-macos12.0 \
  -lsqlite3 \
  "$SCRIPT_DIR/AdobeSpeedCleanerMac.swift" \
  -o "$BUILD_DIR/asc_arm64"

xcrun swiftc -O -parse-as-library \
  -target x86_64-apple-macos12.0 \
  -lsqlite3 \
  "$SCRIPT_DIR/AdobeSpeedCleanerMac.swift" \
  -o "$BUILD_DIR/asc_x86_64"

lipo -create -output "$APP_BUNDLE/Contents/MacOS/AdobeSpeedCleaner" \
  "$BUILD_DIR/asc_arm64" "$BUILD_DIR/asc_x86_64"
chmod +x "$APP_BUNDLE/Contents/MacOS/AdobeSpeedCleaner"

echo ">>> [2/5] Generating macOS AppIcon.icns & Info.plist..."
ICONSET="$BUILD_DIR/AppIcon.iconset"
mkdir -p "$ICONSET"
LOGO_SRC="$ROOT_DIR/docs/logo.png"
if [ -f "$LOGO_SRC" ]; then
  for sz in 16 32 128 256 512; do
    sips -z $sz $sz "$LOGO_SRC" --out "$ICONSET/icon_${sz}x${sz}.png" >/dev/null 2>&1 || true
    sz2=$((sz * 2))
    sips -z $sz2 $sz2 "$LOGO_SRC" --out "$ICONSET/icon_${sz}x${sz}@2x.png" >/dev/null 2>&1 || true
  done
  iconutil -c icns "$ICONSET" -o "$APP_BUNDLE/Contents/Resources/AppIcon.icns" || true
fi

cat > "$APP_BUNDLE/Contents/Info.plist" <<'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>vi</string>
  <key>CFBundleExecutable</key>
  <string>AdobeSpeedCleaner</string>
  <key>CFBundleIconFile</key>
  <string>AppIcon</string>
  <key>CFBundleIdentifier</key>
  <string>com.dipstudio.adobespeedcleaner</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>Adobe Speed Cleaner</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleShortVersionString</key>
  <string>2.9.0</string>
  <key>CFBundleVersion</key>
  <string>2.9.0</string>
  <key>LSMinimumSystemVersion</key>
  <string>12.0</string>
  <key>NSHighResolutionCapable</key>
  <true/>
</dict>
</plist>
EOF

echo ">>> [3/5] Ad-hoc signing .app bundle..."
codesign --force --deep --sign - "$APP_BUNDLE"

echo ">>> [4/5] Running automated self-tests on real macOS..."
"$APP_BUNDLE/Contents/MacOS/AdobeSpeedCleaner" --self-test

echo ">>> [5/5] Packaging AdobeSpeedCleaner_Mac.dmg with Applications shortcut & Gatekeeper helper..."
cp -R "$APP_BUNDLE" "$DMG_STAGE/"
ln -s /Applications "$DMG_STAGE/Applications"

cat > "$DMG_STAGE/Mo_Khoa_Lan_Dau_(Neu_Mac_Bao_Chan).command" <<'EOF'
#!/bin/bash
echo "=== Mo khoa Gatekeeper cho Adobe Speed Cleaner tren macOS ==="
xattr -cr "/Applications/Adobe Speed Cleaner.app" 2>/dev/null || true
DIR="$(cd "$(dirname "$0")" && pwd)"
xattr -cr "$DIR/Adobe Speed Cleaner.app" 2>/dev/null || true
echo "Da go co kiem duyet thanh cong! Dang mo Adobe Speed Cleaner..."
if [ -d "/Applications/Adobe Speed Cleaner.app" ]; then
  open "/Applications/Adobe Speed Cleaner.app"
elif [ -d "$DIR/Adobe Speed Cleaner.app" ]; then
  open "$DIR/Adobe Speed Cleaner.app"
fi
EOF
chmod +x "$DMG_STAGE/Mo_Khoa_Lan_Dau_(Neu_Mac_Bao_Chan).command"

rm -f "$OUT_DMG"
hdiutil create -volname "Adobe Speed Cleaner Pro" \
  -srcfolder "$DMG_STAGE" \
  -ov -format UDZO \
  "$OUT_DMG"

shasum -a 256 "$OUT_DMG"
rm -rf "$BUILD_DIR"
echo ">>> Built macOS Universal DMG successfully: $OUT_DMG"
