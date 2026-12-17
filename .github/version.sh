# Works out a build's identity. It's sourced, so the shell that runs it has PREFIX, VERSION, SHA and TAG, which it also writes to $GITHUB_OUTPUT in CI.
#
# Usage: source .github/version.sh PROJECT
#
# Since Dec 17, 2026, the version is the date of the commit being built, in its committer's time zone, with the dev label Directory.Build.props sets, such as 2026.12.17-dev. There's no build number, as the owner asked. A day's later releases add their number after the date, such as 2026.12.17.1-dev, as the owner asked the same day: "i want 2026.12.17.1-dev". .github/day-number.sh finds the number from the release tags. PREFIX is the date and that number, such as 2026.12.17 or 2026.12.17.1, which MSBuild takes as VersionPrefix. MSBuild is given the prefix and asked for PROJECT's whole version, so the label is read from where the build reads it. The short SHA ties a build to its commit, and TAG is the release's tag, such as v2026.12.17.1-dev-a1b2c3d.
#
# Nuzzle's .github/version.sh, for its Windows app, is the same script. A fix to one goes to both.

DATE=$(git log -1 --format=%cd --date=format:%Y.%m.%d HEAD)
SHA=$(git rev-parse --short HEAD)
VERSION=$(dotnet msbuild "$1" -getProperty:Version -p:VersionPrefix="$DATE")
# dotnet on Windows ends the line with CRLF, and the CR would end up in the file name.
VERSION=${VERSION//$'\r'/}
if ! [[ "$VERSION" =~ ^[0-9]{4}\.[0-9]{2}\.[0-9]{2}(-[0-9A-Za-z.]+)?$ ]]; then
  echo "::error::Could not work out the version from the commit's date (got '${VERSION}')."
  exit 1
fi
# Beside this script, because a step may run it from another folder.
NUMBER=$(bash "$(dirname "${BASH_SOURCE[0]}")/day-number.sh" v "$DATE" "${VERSION#"$DATE"}" "$SHA")
PREFIX=$DATE
if [ "$NUMBER" -gt 0 ]; then
  PREFIX="${DATE}.${NUMBER}"
  VERSION=$(dotnet msbuild "$1" -getProperty:Version -p:VersionPrefix="$PREFIX")
  VERSION=${VERSION//$'\r'/}
fi
TAG="v${VERSION}-${SHA}"
if [ -n "${GITHUB_OUTPUT:-}" ]; then
  {
    echo "prefix=${PREFIX}"
    echo "version=${VERSION}"
    echo "sha=${SHA}"
    echo "tag=${TAG}"
  } >> "$GITHUB_OUTPUT"
fi
