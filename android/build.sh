#!/bin/sh
# Run with JDK 17+, Android SDK platform 35, and your own signing keystore.
set -eu
cd "$(dirname "$0")"
: "${ANDROID_HOME:?Set ANDROID_HOME to the Android SDK}"
: "${KEYSTORE:?Set KEYSTORE to your signing keystore path}"
tools="$ANDROID_HOME/build-tools/35.0.0"
platform="$ANDROID_HOME/platforms/android-35/android.jar"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/classes" bin
javac --release 11 -cp "$platform" -d "$work/classes" ./*.java
"$tools/d8" --min-api 30 --lib "$platform" --output "$work" "$work"/classes/local/passwordmacro/*.class
"$tools/aapt" package -f -M AndroidManifest.xml -I "$platform" -F "$work/app.apk"
(cd "$work" && zip -q app.apk classes.dex)
"$tools/zipalign" -f 4 "$work/app.apk" "$work/aligned.apk"
"$tools/apksigner" sign --ks "$KEYSTORE" --out bin/PasswordMacro.apk "$work/aligned.apk"
"$tools/apksigner" verify --verbose bin/PasswordMacro.apk
