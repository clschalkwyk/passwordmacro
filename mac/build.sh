#!/bin/sh
set -eu
cd "$(dirname "$0")"
bundle="bin/Password Macro.app"
mkdir -p "$bundle/Contents/MacOS"
swiftc -swift-version 5 -O PasswordMacro.swift -o "$bundle/Contents/MacOS/PasswordMacro"
cat > "$bundle/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>local.passwordmacro.mac</string>
<key>CFBundleExecutable</key><string>PasswordMacro</string>
<key>CFBundleName</key><string>Password Macro</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>LSUIElement</key><true/>
<key>NSLocalNetworkUsageDescription</key><string>Sync your encrypted passwords with your Windows PC.</string>
</dict></plist>
PLIST
codesign --force --sign - "$bundle"
open "$bundle"
