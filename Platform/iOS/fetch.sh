#!/bin/bash
set -euo pipefail
RID="${1:?runtime identifier}" # ios-arm64, iossimulator-arm64 or osx-arm64 (also used by the macOS build)
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
CACHE="$ROOT/.firebase-ios"
case "$RID" in
  iossimulator-arm64) DEST="$CACHE/iphonesimulator" ;;
  osx-*) DEST="$CACHE/macos" ;;
  *) DEST="$CACHE/iphoneos" ;;
esac
if [ -d "$DEST/FirebaseCore.framework" ]; then
  exit 0
fi
mkdir -p "$CACHE"
ZIP="$CACHE/Firebase-12.12.0.zip"
if [ ! -f "$ZIP" ]; then
  curl -L --fail --retry 3 -o "$ZIP.partial" \
    "https://github.com/firebase/firebase-ios-sdk/releases/download/12.12.0/Firebase.zip"
  mv "$ZIP.partial" "$ZIP"
fi
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
unzip -q "$ZIP" -d "$STAGE"
rm -rf "$DEST"
mkdir -p "$DEST"
while IFS= read -r xcf; do
  slice=""
  case "$RID" in
    iossimulator-arm64)
      for candidate in ios-arm64-simulator ios-arm64_x86_64-simulator; do
        if [ -d "$xcf/$candidate" ]; then
          slice="$xcf/$candidate"
          break
        fi
      done
      ;;
    osx-*)
      # The Firebase zip ships universal macOS slices; products without one are skipped.
      for candidate in macos-arm64_x86_64 macos-arm64; do
        if [ -d "$xcf/$candidate" ]; then
          slice="$xcf/$candidate"
          break
        fi
      done
      ;;
    *)
      if [ -d "$xcf/ios-arm64" ]; then
        slice="$xcf/ios-arm64"
      fi
      ;;
  esac
  if [ -n "$slice" ]; then
    find "$slice" -maxdepth 3 -type d -name '*.framework' -exec cp -R {} "$DEST/" \;
  fi
done < <(find "$STAGE" -type d -name '*.xcframework')
test -d "$DEST/FirebaseCore.framework"
