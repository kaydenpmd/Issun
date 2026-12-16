#!/bin/bash
# Runs the UI tests in one appearance (dark or light) and copies the pictures they saved into out/<mode>.
set -u
MODE="$1"
OUT="$PWD/out/$MODE"
mkdir -p "$OUT/tests"
if [ "$MODE" = dark ]; then V=true; else V=false; fi
osascript -e "tell application \"System Events\" to tell appearance preferences to set dark mode to $V" || echo "couldn't set dark mode to $V"
sleep 3
{ defaults read -g AppleInterfaceStyle 2>/dev/null || echo "Light (AppleInterfaceStyle isn't set)"; } | tee "$OUT/appearance.txt"

START=$(date -u '+%Y-%m-%d %H:%M:%S')
TEST_RUNNER_LAB_MODE="$MODE" xcodebuild test-without-building \
  -project lab/IssunMockup.xcodeproj -scheme Issun -destination "platform=macOS" \
  -derivedDataPath lab/dd -resultBundlePath "$OUT/tests.xcresult" CODE_SIGN_IDENTITY="-" \
  > "$OUT/xcodebuild-test.log" 2>&1 || echo "tests exited $?"
tail -25 "$OUT/xcodebuild-test.log"

for d in "$HOME"/Library/Containers/*issunmockup*/Data/tmp "${TMPDIR:-/tmp}"; do
  echo "copying this mode's files from $d"
  find "$d" -maxdepth 1 -type f \( -name "$MODE-*" -o -name 'events.txt' \) -exec cp {} "$OUT/tests/" \; 2>/dev/null || true
done
# What the app itself logged (its NSLog lines).
log show --start "$START" --style compact --predicate 'process == "Issun"' > "$OUT/app-log.txt" 2>&1 || true
ls "$OUT/tests"
echo "files: $(ls "$OUT/tests" | wc -l)"
du -sh "$OUT"
