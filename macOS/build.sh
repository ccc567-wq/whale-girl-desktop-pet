#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
[[ "$(uname -s)" = Darwin ]] || { echo "请在安装 Xcode 命令行工具的 Mac 上构建。" >&2; exit 1; }
work="$(mktemp -d "${TMPDIR:-/tmp}/WhalePet.XXXXXXXX")"
cleanup() {
  if [[ -d "$work" && "$work" == */WhalePet.???????? ]]; then rm -rf -- "$work"; fi
}
trap cleanup EXIT
app="$work/鲸鱼娘桌宠.app"
out="$app/Contents"
res="$out/Resources"
mkdir -p "$out/MacOS" "$res" "$work/WhalePet.iconset" dist
cp macOS/Info.plist "$out/"
plutil -lint "$out/Info.plist"
cp macOS/使用说明.txt assets/{speaker,wave,jump,poses,work,fish}.png "$res/"
for n in 16 32 128 256 512; do
  sips -z "$n" "$n" assets/icon.png --out "$work/WhalePet.iconset/icon_${n}x${n}.png" >/dev/null
  sips -z "$((n*2))" "$((n*2))" assets/icon.png --out "$work/WhalePet.iconset/icon_${n}x${n}@2x.png" >/dev/null
done
iconutil -c icns "$work/WhalePet.iconset" -o "$res/WhalePet.icns"
sdk="$(xcrun --sdk macosx --show-sdk-path)"
xcrun swiftc --version
for arch in arm64 x86_64; do
  xcrun --sdk macosx swiftc -swift-version 5 -parse-as-library -module-name WhalePet \
    -sdk "$sdk" -target "$arch-apple-macosx13.0" -O -whole-module-optimization \
    -file-prefix-map "$PWD=WhalePet" -debug-prefix-map "$PWD=WhalePet" \
    macOS/Sources/*.swift -o "$work/$arch" -lsqlite3
done
exe="$out/MacOS/WhalePet"
lipo -create "$work/arm64" "$work/x86_64" -output "$exe"
lipo -verify_arch arm64 x86_64 "$exe"
lipo -info "$exe"
codesign --force --sign - --timestamp=none "$app"
codesign --verify --deep --strict --all-architectures --verbose=2 "$app"
zip=WhalePet-macOS-v1.0.0-universal.zip
ditto -c -k --norsrc --noextattr --noacl --keepParent "$app" "$work/$zip"
cp "$work/$zip" "dist/$zip"
(cd dist; shasum -a 256 "$zip" > "$zip.sha256")
bash macOS/test.sh
