# Tests a release-numbered Issun on a clean Windows in Windows Sandbox, away
# from the live receiver: first run, setup window, self-install, update over a
# running copy, uninstall. Run from PowerShell on the host (not Claude Code's
# sandboxed Bash):
#
#   pwsh tools/sandbox/run.ps1                 # build, test, close the sandbox
#   pwsh tools/sandbox/run.ps1 -Keep           # leave the sandbox open after
#   pwsh tools/sandbox/run.ps1 -Steps first    # only some of: first, log, again, tray, update, uninstall
#   pwsh tools/sandbox/run.ps1 -Steps shots    # pictures of every screen, with the demo's songs
#   pwsh tools/sandbox/run.ps1 -Steps listing -Screen 1440x900
#   pwsh tools/sandbox/run.ps1 -Steps text     # the main window and setup's last page at bigger text
#                                              # the listing's pictures: the demo's windows on a 16:10 desktop
#
# Needs Windows Sandbox (Windows 11 Pro; the optional feature
# Containers-DisposableClientVM) and its `wsb` command. A build here names its
# commit, so it installs itself like a release does,
# which is why it must never be opened on this PC outside the sandbox. It
# would replace the installed Issun. The sandbox has its own network, so
# Issun there can't touch port 8787 or Discord here.
#
# Results go to %LOCALAPPDATA%\IssunSandbox\<time>\out: report.txt (every line
# that failed starts with FAIL), screenshots, and Issun's own logs.
param(
    [string[]]$Steps = @("first", "log", "again", "tray", "update", "uninstall"),
    [switch]$Keep,
    [switch]$NoBuild,
    # A song list for the demo in place of the one tools\demo_songs.py
    # fetches: a folder with songs.json and covers\, as DemoSongs reads one.
    [string]$Songs,
    # The sandbox's screen size, such as 1440x900. The sandbox draws its screen
    # in its window on this PC, so the window is sized to give that much inside.
    # The size is in view pixels, because the sandbox takes this PC's scale:
    # at 150% the screen is 2160x1350 and so are the pictures.
    [string]$Screen
)
$ErrorActionPreference = "Stop"
# pwsh -File passes "-Steps first,update" as one string.
$Steps = @($Steps | ForEach-Object { $_ -split "," } | Where-Object { $_ })
$repo = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$work = Join-Path $env:LOCALAPPDATA ("IssunSandbox\" + (Get-Date -Format "yyyyMMdd-HHmmss"))
$in = Join-Path $work "in"; $out = Join-Path $work "out"; $pub = Join-Path $env:LOCALAPPDATA "IssunSandbox\publish"
New-Item -ItemType Directory -Force $in, $out | Out-Null
function Note($m) { Write-Host ("{0:HH:mm:ss} {1}" -f (Get-Date), $m) }

if (-not (Get-Command wsb -ErrorAction SilentlyContinue)) { throw "Windows Sandbox's wsb command isn't here. Turn on the optional feature Containers-DisposableClientVM (dism /online /enable-feature /featurename:Containers-DisposableClientVM /all) and restart." }
$running = (wsb list) | Where-Object { $_ -match '^[0-9a-f-]{36}$' }
if ($running) { throw "A sandbox is already running ($running). Close it first: Windows Sandbox runs one at a time." }

$sha = (git -C $repo rev-parse --short HEAD).Trim()
$dirty = if (git -C $repo status --porcelain) { "-dirty" } else { "" }
if (-not $NoBuild) {
    $prefix = & (Join-Path $repo "tools\version-prefix.ps1")
    Note "publishing $prefix ($sha$dirty)"
    $said = dotnet publish (Join-Path $repo "src\Issun\Issun.csproj") -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:VersionPrefix=$prefix -p:IssunCommit="$sha$dirty" -o $pub
    if ($LASTEXITCODE) { $said | Where-Object { $_ -match "error" } | ForEach-Object { Write-Host $_ }; throw "dotnet publish failed" }
    $said | Select-Object -Last 1
}
Copy-Item (Join-Path $pub "Issun.exe") (Join-Path $in "Issun-test-$sha$dirty.exe")
Copy-Item (Join-Path $PSScriptRoot "test.ps1") $in
# The steps that start the demo get its songs' covers, fetched from Apple's
# catalog, unless -Songs names another list.
if ($Songs) {
    if (-not (Test-Path (Join-Path $Songs "songs.json"))) { throw "no songs.json in $Songs" }
    Copy-Item $Songs (Join-Path $in "songs") -Recurse
    Note "demo songs from $Songs"
} elseif ($Steps | Where-Object { $_ -in "shots", "text", "listing" }) {
    Note (python -I (Join-Path $repo "tools\demo_songs.py") (Join-Path $in "songs") | Select-Object -Last 1)
}

$wsb = Join-Path $work "issun-test.wsb"
@"
<Configuration>
  <MappedFolders>
    <MappedFolder><HostFolder>$in</HostFolder><SandboxFolder>C:\IssunIn</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
    <MappedFolder><HostFolder>$out</HostFolder><SandboxFolder>C:\IssunOut</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
  </MappedFolders>
</Configuration>
"@ | Set-Content $wsb -Encoding UTF8
Note "starting Windows Sandbox ($work)"
Start-Process $wsb

# The first start of a new Sandbox version downloads updates for a minute or
# two; wait until a command runs in the signed-in session.
$id = $null; $deadline = (Get-Date).AddMinutes(10)
while ((Get-Date) -lt $deadline) {
    Start-Sleep 5
    $id = (wsb list) | Where-Object { $_ -match '^[0-9a-f-]{36}$' } | Select-Object -First 1
    if (-not $id) { continue }
    wsb exec --id $id -r ExistingLogin -c "cmd /c echo ready> C:\IssunOut\ready.txt" 2>$null | Out-Null
    if (Test-Path (Join-Path $out "ready.txt")) { break }
}
if (-not (Test-Path (Join-Path $out "ready.txt"))) { throw "the sandbox didn't become ready within 10 minutes" }
Note "sandbox ready ($id)"
if ($Screen) {
    $want = $Screen -split "x" | ForEach-Object { [int]$_ }
    Add-Type -Namespace IssunSandbox -Name Win -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
[DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
public struct RECT { public int Left, Top, Right, Bottom; }
'@
    $window = Get-Process | Where-Object { $_.MainWindowHandle -ne 0 -and $_.MainWindowTitle -match "Sandbox" } | Select-Object -First 1
    if ($window) {
        # The sandbox's toolbar takes part of the window's inside (33 px on Dec
        # 16, 2026), so the window grows by what the sandbox's screen lacks.
        $extraW = 0; $extraH = 0
        foreach ($try in 1..3) {
            $outer = New-Object IssunSandbox.Win+RECT; $inner = New-Object IssunSandbox.Win+RECT
            [IssunSandbox.Win]::GetWindowRect($window.MainWindowHandle, [ref]$outer) | Out-Null
            [IssunSandbox.Win]::GetClientRect($window.MainWindowHandle, [ref]$inner) | Out-Null
            $edgeW = ($outer.Right - $outer.Left) - $inner.Right; $edgeH = ($outer.Bottom - $outer.Top) - $inner.Bottom
            # 0x0014 is SWP_NOZORDER | SWP_NOACTIVATE.
            [IssunSandbox.Win]::SetWindowPos($window.MainWindowHandle, [IntPtr]::Zero, 0, 0, $want[0] + $extraW + $edgeW, $want[1] + $extraH + $edgeH, 0x0014) | Out-Null
            Start-Sleep 5
            $sizeFile = Join-Path $out "screen.txt"
            Remove-Item $sizeFile -ErrorAction SilentlyContinue
            # This probe stays DPI unaware on purpose, so it reads the screen in
            # view pixels, the unit $Screen is given in. test.ps1 is DPI aware
            # and works in the screen's real pixels.
            wsb exec --id $id -r ExistingLogin -c "cmd /c powershell.exe -NoProfile -Command `"Add-Type -AssemblyName System.Windows.Forms; `$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; `$b.Width.ToString() + 'x' + `$b.Height | Out-File C:\IssunOut\screen.txt -Encoding ascii`"" | Out-Null
            $got = (Get-Content $sizeFile -ErrorAction SilentlyContinue | Select-Object -First 1)
            Note "try ${try}: the sandbox's screen is $got for $Screen"
            if (-not $got -or $got.Trim() -eq $Screen) { break }
            $have = $got.Trim() -split "x" | ForEach-Object { [int]$_ }
            $extraW += $want[0] - $have[0]; $extraH += $want[1] - $have[1]
        }
    } else { Note "no sandbox window found, so the screen keeps its size" }
}
wsb exec --id $id -r ExistingLogin -c "cmd /c copy C:\IssunIn\Issun-*.exe %USERPROFILE%\Downloads\" | Out-Null

foreach ($s in $Steps) {
    Note "step: $s"
    wsb exec --id $id -r ExistingLogin -c "cmd /c powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\IssunIn\test.ps1 -Step $s > C:\IssunOut\ps-$s.txt 2>&1" | Out-Null
    $err = Get-Content (Join-Path $out "ps-$s.txt") -ErrorAction SilentlyContinue
    if ($err) { Write-Host "  PowerShell said:"; $err | ForEach-Object { Write-Host "  $_" } }
}

$report = Join-Path $out "report.txt"
$fails = @(Select-String -Path $report -Pattern " FAIL " -SimpleMatch -ErrorAction SilentlyContinue)
Get-Content $report | Where-Object { $_ -match " (ok|FAIL) " }
Note ("{0} failed; full report: {1}" -f $fails.Count, $report)
if (-not $Keep) { wsb stop --id $id | Out-Null; Note "sandbox closed" }
