# Prints the version's prefix for the commit checked out here: its date, with a day's later release's number after it, such as 2026.12.17 or 2026.12.17.1. It runs .github/version.sh, the script CI uses, so a build on this PC gets the version CI gives the same commit. tools/install-local.ps1 and tools/sandbox/run.ps1 pass it to dotnet publish as VersionPrefix.
#
# It runs in Git for Windows' bash, because the bash on the PATH may be another one, such as WSL's or devkitPro's.
$ErrorActionPreference = 'Stop'
$bash = Join-Path $env:ProgramFiles 'Git\bin\bash.exe'
if (-not (Test-Path $bash)) { throw "Git for Windows' bash isn't at $bash." }
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $said = & $bash -c 'set -euo pipefail; export DOTNET_NOLOGO=1; source .github/version.sh src/Issun/Issun.csproj; echo "$PREFIX"'
} finally {
    Pop-Location
}
if ($LASTEXITCODE) { throw "version.sh failed: $said" }
@($said)[-1].Trim()
