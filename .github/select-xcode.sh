#!/bin/bash
# Selects the runner's newest Xcode release of one major version, such as 27, and prints its version. A release's folder name is its number alone, such as Xcode_27.3.app, so a beta or a release candidate is never chosen. On Dec 17, 2026, the xcode-27 runner's newest folder was a release candidate, which the earlier filter, grep -vi beta, let through.
#
# Usage: select-xcode.sh MAJOR
#
# Ammy, Albums, Issun and Nuzzle each have a copy, for their workflows. A fix to one goes to all four.
set -euo pipefail
X=$(ls -d /Applications/Xcode_"$1"*.app 2>/dev/null | grep -E "/Xcode_$1(\.[0-9]+)*\.app\$" | sort -V | tail -1 || true)
if [ -z "$X" ]; then
  echo "::error::This runner has no Xcode $1 release."
  ls -d /Applications/Xcode*.app
  exit 1
fi
sudo xcode-select -s "$X"
xcodebuild -version
