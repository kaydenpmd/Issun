# Works out a CI build's identity. It's sourced, so the step that runs it has DATE, VERSION and SHA, which it also writes to $GITHUB_OUTPUT.
#
# Usage: source .github/version.sh PROJECT
#
# Since Dec 17, 2026, the version is the date of the commit being built, in its committer's time zone, with the dev label Directory.Build.props sets, such as 2026.12.17-dev. MSBuild is given the date and asked for PROJECT's whole version, so the label is read from where the build reads it. There's no build number, as the owner asked, and the short SHA tells two builds of one day apart.
#
# Nuzzle's .github/version.sh, for its Windows app, is the same script. A fix to one goes to both.

DATE=$(git log -1 --format=%cd --date=format:%Y.%m.%d HEAD)
VERSION=$(dotnet msbuild "$1" -getProperty:Version -p:VersionPrefix="$DATE")
# dotnet on Windows ends the line with CRLF, and the CR would end up in the file name.
VERSION=${VERSION//$'\r'/}
if ! [[ "$VERSION" =~ ^[0-9]{4}\.[0-9]{2}\.[0-9]{2}(-[0-9A-Za-z.]+)?$ ]]; then
  echo "::error::Could not work out the version from the commit's date (got '${VERSION}')."
  exit 1
fi
SHA=$(git rev-parse --short HEAD)
{
  echo "date=${DATE}"
  echo "version=${VERSION}"
  echo "sha=${SHA}"
} >> "$GITHUB_OUTPUT"
