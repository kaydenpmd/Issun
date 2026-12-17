#!/bin/bash
# Selects the runner's newest Xcode release of one major version, such as 27, and prints the folder it chose and that Xcode's version. A release's folder name is its number alone, such as Xcode_27.2.app, so a beta or a release candidate is never chosen. A name can be a link to another folder. On Dec 17, 2026, the xcode-27 runner's Xcode_27.3.app led to Xcode_27.3_Release_Candidate.app, so each candidate is judged by the name of the folder it leads to.
#
# Usage: select-xcode.sh MAJOR
#
# Ammy, Albums, Issun and Nuzzle each have a copy, for their workflows. A fix to one goes to all four.
set -euo pipefail
X=$(for A in /Applications/Xcode_"$1"*.app; do [ -d "$A" ] && (cd "$A" && pwd -P); done | grep -E "/Xcode_$1(\.[0-9]+)*\.app\$" | sort -uV | tail -1 || true)
if [ -z "$X" ]; then
  echo "::error::This runner has no Xcode $1 release."
  ls -ld /Applications/Xcode*.app
  exit 1
fi
echo "Xcode folder: $X"
sudo xcode-select -s "$X"
xcodebuild -version
