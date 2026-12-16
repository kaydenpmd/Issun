#!/bin/bash
# Runs a lab's UI tests in one appearance, dark or light, and copies what they saved into out/<mode>.
# Usage: run-mode.sh <mode> <project> <scheme> <container> [process]
# <container> is a part of the UI test runner's bundle ID, which names its sandbox folder. [process] is the app's process name, whose NSLog lines go to app-log.txt.
# From the design library's template macos-ui-test-lab. Every lab keeps this file as the template has it.
set -u
MODE="$1" PROJECT="$2" SCHEME="$3" CONTAINER="$4" PROCESS="${5:-}"
OUT="$PWD/out/$MODE"
mkdir -p "$OUT/tests"
if [ "$MODE" = dark ]; then V=true; else V=false; fi
osascript -e "tell application \"System Events\" to tell appearance preferences to set dark mode to $V" || echo "couldn't set dark mode to $V"
{ defaults read -g AppleInterfaceStyle 2>/dev/null || echo "Light (AppleInterfaceStyle isn't set)"; } | tee "$OUT/appearance.txt"

START=$(date -u '+%Y-%m-%d %H:%M:%S')
# Without -collect-test-diagnostics never, the system logs xcodebuild collects made a mode's result bundle 112 MB (run 49772134193).
TEST_RUNNER_LAB_MODE="$MODE" xcodebuild test-without-building \
  -project "$PROJECT" -scheme "$SCHEME" -destination "platform=macOS" \
  -derivedDataPath lab/dd -resultBundlePath "$OUT/tests.xcresult" -collect-test-diagnostics never \
  CODE_SIGN_IDENTITY="-" > "$OUT/xcodebuild-test.log" 2>&1 || echo "tests exited $?"
tail -25 "$OUT/xcodebuild-test.log"

for d in "$HOME"/Library/Containers/*"$CONTAINER"*/Data/tmp "${TMPDIR:-/tmp}"; do
  # Moved, not copied, so the next mode's events.txt holds only its own lines (run 49780658215).
  echo "moving this mode's files from $d"
  find "$d" -maxdepth 1 -type f \( -name "$MODE-*" -o -name 'events.txt' \) -exec mv {} "$OUT/tests/" \; 2>/dev/null || true
done
if [ -n "$PROCESS" ]; then
  log show --start "$START" --style compact --predicate "process == \"$PROCESS\"" > "$OUT/app-log.txt" 2>&1 || true
fi
ls "$OUT/tests"
echo "files: $(ls "$OUT/tests" | wc -l)"
du -sh "$OUT"
