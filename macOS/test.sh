#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../dist"
zip=WhalePet-macOS-v1.0.0-universal.zip
shasum -a 256 -c "$zip.sha256"
stage="$(mktemp -d "${TMPDIR:-/tmp}/WhaleCheck.XXXXXXXX")"
cleanup() {
  if [[ -d "$stage" && "$stage" == */WhaleCheck.???????? ]]; then rm -rf -- "$stage"; fi
}
trap cleanup EXIT
ditto -x -k "$zip" "$stage"
app="$stage/鲸鱼娘桌宠.app"
exe="$app/Contents/MacOS/WhalePet"
test -x "$exe"
codesign --verify --strict --deep --all-architectures "$app"
lipo -verify_arch x86_64 arm64 "$exe"
echo "Native architecture: $(uname -m)"
"$exe" --self-test
# Verify the actual entry point with no special flags on disposable CI machines.
if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
  "$exe" &
  pet_pid=$!
  sleep 5
  kill -0 "$pet_pid"
  kill -TERM "$pet_pid"
  wait "$pet_pid" || test "$?" = 143
  echo "PASS default startup"
fi
