#!/usr/bin/env bash
# Prints the number this commit's release has among its day's releases: 0 for
# the day's first, 1 for its second, 2 for its third. From the second on, the
# version has it after the date and before the label, such as 2026.12.17.1-dev,
# since Dec 17, 2026, when the owner asked for a number when "multiple builds
# are released in a day" and then said "i want 2026.12.17.1-dev" (the global
# CLAUDE.md, "Versions are dates").
#
# Usage: day-number.sh PREFIX DATE LABEL COMMIT, such as
# day-number.sh v 2026.12.17 -dev a1b2c3d. It reads the release tags from
# origin, each PREFIX, DATE, an optional .N, LABEL, a hyphen and a commit, such
# as v2026.12.17.1-dev-a1b2c3d, so a shallow checkout is enough. A tag for this
# commit keeps its number, so a release made again from the same commit
# doesn't take the next one.
#
# Ammy, Albums, Issun and Nuzzle have copies of this file. A fix to one goes to
# all of them.
set -euo pipefail
prefix=$1 date=$2 label=$3 commit=$4
tags=$(git ls-remote --tags --refs origin | sed 's|.*refs/tags/||')
highest=-1
mine=
while read -r tag; do
  # The quoted parts match as they are written.
  [[ $tag =~ ^"$prefix$date"(\.([0-9]+))?"$label"-([0-9a-f]+)$ ]] || continue
  number=$((10#${BASH_REMATCH[2]:-0}))
  sha=${BASH_REMATCH[3]}
  if [[ $sha == "$commit"* || $commit == "$sha"* ]]; then mine=$number; fi
  if (( number > highest )); then highest=$number; fi
done <<< "$tags"
echo "${mine:-$((highest + 1))}"
