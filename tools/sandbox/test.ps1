# Runs INSIDE Windows Sandbox (Windows PowerShell 5.1, the signed-in user's
# session), started by run.ps1 through `wsb exec`. Tests what only a clean PC
# shows: the first run, the setup window, self-install, an update over a
# running copy, the tray icon, and uninstall. Drives the WinUI windows through UI Automation and
# Windows message boxes with keystrokes (their buttons don't show up in UI
# Automation from here). Writes report.txt, screenshots and copies of Issun's
# logs to C:\IssunOut, which run.ps1 maps to a folder on the host.
#
# Every check that can fail writes a line starting "FAIL"; run.ps1 counts them.
param([string]$Step = "all")
$ErrorActionPreference = "Continue"
$out = "C:\IssunOut"
New-Item -ItemType Directory -Force $out | Out-Null
$report = Join-Path $out "report.txt"
function Say($m) { $line = "{0:HH:mm:ss.fff} {1}" -f (Get-Date), $m; Add-Content -Path $report -Value $line -Encoding UTF8 }

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
# Real pixels throughout, as UI Automation and CopyFromScreen give them.
# Windows PowerShell isn't DPI aware, so on a sandbox at 150% the screen read
# 1440x900 while it was 2160x1350. The screen pictures were its top-left
# corner, and CheckFits failed windows that fit (run 20261217-033823). -4 is
# DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2.
Add-Type -Namespace IssunTest -Name Dpi -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value); [DllImport("user32.dll")] public static extern uint GetDpiForSystem();'
[IssunTest.Dpi]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null
$AE = [System.Windows.Automation.AutomationElement]
$Tree = [System.Windows.Automation.TreeScope]

function Shot($name, $el) {
    try {
        if ($el) { $r = $el.Current.BoundingRectangle; $x=[int]$r.X; $y=[int]$r.Y; $w=[int]$r.Width; $h=[int]$r.Height }
        else { $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $x=$b.X; $y=$b.Y; $w=$b.Width; $h=$b.Height }
        $bmp = New-Object System.Drawing.Bitmap $w, $h
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($x, $y, 0, 0, $bmp.Size)
        $bmp.Save((Join-Path $out "$($name).png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $g.Dispose(); $bmp.Dispose()
        Say "screenshot $($name).png (${w}x${h})"
    } catch { Say "screenshot $name failed: $($_.Exception.Message)" }
}

# Frames of an element as fast as the screen gives them, for an animation:
# held in memory with their times, saved afterwards as <name>-<ms>.png.
function Frames($name, $el, $ms, [scriptblock]$start) {
    # Not $w or $h: the script block runs in this scope and uses the test's $w, the window.
    $r = $el.Current.BoundingRectangle; $fx=[int]$r.X; $fy=[int]$r.Y; $fw=[int]$r.Width; $fh=[int]$r.Height
    $held = New-Object System.Collections.Generic.List[object]
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    & $start
    while ($clock.ElapsedMilliseconds -lt $ms) {
        $bmp = New-Object System.Drawing.Bitmap $fw, $fh
        $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($fx, $fy, 0, 0, $bmp.Size); $g.Dispose()
        $held.Add([pscustomobject]@{ At = $clock.ElapsedMilliseconds; Bitmap = $bmp })
    }
    foreach ($f in $held) { $f.Bitmap.Save((Join-Path $out ("{0}-{1:D4}.png" -f $name, $f.At)), [System.Drawing.Imaging.ImageFormat]::Png); $f.Bitmap.Dispose() }
    Say "frames $name ($($held.Count) in $ms ms, ${fw}x${fh})"
}

function FindWindow($title, $seconds) {
    $cond = New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $title)
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $w = $AE::RootElement.FindFirst($Tree::Children, $cond)
        if ($w) { return $w }
        Start-Sleep -Milliseconds 500
    }
    return $null
}

# A window must fit the work area: the main window once opened 820 tall in a
# 775 work area with its title bar off the top of the screen.
function CheckFits($el, $label) {
    $r = $el.Current.BoundingRectangle
    $a = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $msg = "$label window at $([int]$r.X),$([int]$r.Y) size $([int]$r.Width)x$([int]$r.Height) in work area $($a.Width)x$($a.Height)"
    if ($r.Y -lt $a.Y -or $r.X -lt $a.X -or $r.Bottom -gt $a.Bottom + 1 -or $r.Right -gt $a.Right + 1) { Say "FAIL $msg" } else { Say "ok $msg" }
}

function Dump($el, $label) {
    $all = $el.FindAll($Tree::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    Say "--- ${label}: visible elements"
    foreach ($e in $all) {
        $c = $e.Current
        if ($c.IsOffscreen) { continue }
        $type = $c.ControlType.ProgrammaticName -replace "ControlType\.", ""
        if ($type -in @("Text","Button","CheckBox","RadioButton","Edit","Hyperlink")) {
            $extra = ""
            if ($type -eq "CheckBox") { try { $extra = " [" + $e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState + "]" } catch {} }
            if ($type -eq "RadioButton") { try { if ($e.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected) { $extra = " [picked]" } } catch {} }
            if ($type -eq "Edit") { try { $extra = " = '" + $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value + "'" } catch {} }
            if (-not $c.IsEnabled) { $extra += " (disabled)" }
            Say ("  {0}: {1}{2}" -f $type, ($c.Name -replace "`r?`n", " / "), $extra)
        }
    }
}

function Click($el, $name) {
    $cond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $name)),
        (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
    $b = $el.FindFirst($Tree::Descendants, $cond)
    if (-not $b) { Say "FAIL no button '$name'"; return $false }
    if (-not $b.Current.IsEnabled) { Say "button '$name' is disabled"; return $false }
    $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Say "clicked '$name'"
    return $true
}

function ClickId($el, $id) {
    $b = $el.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)))
    if (-not $b) { Say "FAIL no element with id '$id'"; return $false }
    # WinUI reports what's scrolled out of view as off screen, so bring it in.
    if ($b.Current.IsOffscreen) {
        try { $b.GetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView(); Start-Sleep -Milliseconds 500 }
        catch { Say "couldn't scroll '$id' into view: $($_.Exception.Message)" }
    }
    if (-not $b.Current.IsEnabled -or $b.Current.IsOffscreen) { Say "FAIL '$id' isn't available"; return $false }
    $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Say "clicked '$id'"
    return $true
}

function ById($el, $id) { $el.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id))) }

# Real clicks, for what UI Automation can't press: the tray icon, and the
# toolkit's SettingsCard, whose automation peer offers the Invoke pattern but
# doesn't implement it (8.2.251219).
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Mouse {
    [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] public static extern void mouse_event(uint f, uint x, uint y, uint d, IntPtr e);
    public static void Right(int x, int y) { SetCursorPos(x, y); mouse_event(8, 0, 0, 0, IntPtr.Zero); mouse_event(16, 0, 0, 0, IntPtr.Zero); }
    public static void Left(int x, int y) { SetCursorPos(x, y); mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
}
"@
function MouseClick($el) {
    try { $el.GetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView(); Start-Sleep -Milliseconds 500 } catch {}
    $r = $el.Current.BoundingRectangle
    [Mouse]::Left([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
    Say "clicked '$($el.Current.Name)' with the mouse"
}

# Radio buttons, by their ids.
function Picked($el, $id) { $r = ById $el $id; return [bool]($r -and $r.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected) }
function Pick($el, $id) { (ById $el $id).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Say "picked $id" }

# The keyboard. The focus is what the window's own elements say, because
# AutomationElement.FocusedElement named another program while the window took
# the keys (run 20261223-031717).
function Press($keys) { [System.Windows.Forms.SendKeys]::SendWait($keys); Start-Sleep -Milliseconds 400 }
function Focused($el) {
    $f = @($el.FindAll($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::HasKeyboardFocusProperty, $true)))) | Select-Object -Last 1
    if ($f) { "$($f.Current.AutomationId) '$($f.Current.Name)'" } else { "nothing in the window" }
}

# A setup page's Yes and No by keyboard, after a click on the page's title to
# bring the window forward: Tab to the picked one, then the arrow keys between
# the two, which pick as they move.
function ArrowsPick($el, $title, $yes, $no) {
    Say "the radio buttons: $(Reads (ById $el $yes)); $(Reads (ById $el $no))"
    MouseClick ($el.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $title)))); Start-Sleep 1
    Say "focus starts on $(Focused $el)"
    foreach ($i in 1..8) { Press "{TAB}"; $f = Focused $el; Say "Tab: $f"; if ($f -like "$yes*") { break } }
    Expect "Tab reaches Yes" ((Focused $el) -like "$yes*")
    Press "{DOWN}"; Say "Down: $(Focused $el)"
    Expect "the Down arrow picks No" ((Picked $el $no) -and -not (Picked $el $yes))
    Press "{UP}"; Say "Up: $(Focused $el)"
    Expect "the Up arrow picks Yes" ((Picked $el $yes) -and -not (Picked $el $no))
}

# What a screen reader is given for an element: its name, its type, its place
# in its group, and the name of what it's in.
function Reads($el) {
    $c = $el.Current
    $ids = [System.Windows.Automation.AutomationElementIdentifiers]
    $in = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($el).Current
    "'$($c.Name)', $($c.LocalizedControlType), $($el.GetCurrentPropertyValue($ids::PositionInSetProperty)) of $($el.GetCurrentPropertyValue($ids::SizeOfSetProperty)), help '$($c.HelpText)', in '$($in.Name)' ($($in.LocalizedControlType))"
}

# The answer about the log, as settings.json has it: a number after a yes, empty
# after a no, and nothing until there is one. And the lines kept for the
# developer. Issun has that file open, so it's read as a program that shares it does.
$settings = "$env:APPDATA\Issun\settings.json"
$question = "Share diagnostic data"
function Answer { (Get-Content $settings -Raw | ConvertFrom-Json).shareLogAs }
function Kept { @(Get-ChildItem "$env:LOCALAPPDATA\Issun\shared.log*" -ErrorAction SilentlyContinue) }
function KeptText {
    -join (Kept | Sort-Object { $_.Name -notlike "*.sending" } | ForEach-Object {
        $s = [System.IO.File]::Open($_.FullName, "Open", "Read", "ReadWrite, Delete")
        try { (New-Object System.IO.StreamReader($s)).ReadToEnd() } finally { $s.Dispose() }
    })
}

function OnPage($el, $title) {
    $t = $el.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $title)))
    return [bool]($t -and -not $t.Current.IsOffscreen)
}

# A Windows message box: bring it forward by title and press a key (y, n, Enter).
# A Windows message box: click its button by sending it BM_CLICK, which needs
# no focus. Keystrokes did, and after the tray step's real mouse clicks
# Windows stopped letting this script bring the box forward: "y" went
# nowhere though AppActivate said yes (Nov 12, 2026).
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Box {
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, string t);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowExW(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32")] public static extern IntPtr SendMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    public static bool Click(string title, string button) {
        var box = FindWindowW("#32770", title); if (box == IntPtr.Zero) return false;
        var b = FindWindowExW(box, IntPtr.Zero, "Button", button); if (b == IntPtr.Zero) return false;
        SendMessageW(b, 0x00F5, IntPtr.Zero, IntPtr.Zero); return true;
    }
}
"@
function AnswerBox($title, $keys) {
    $button = switch ($keys) { "y" { "&Yes" } "n" { "&No" } default { "OK" } }
    if ([Box]::Click($title, $button)) { Say "answered '$title' with $button" } else { Say "FAIL no '$button' button in '$title'" }
}

function State($label) {
    Say "=== state: $label"
    $inst = Join-Path $env:LOCALAPPDATA "Programs\Issun"
    if (Test-Path $inst) { Get-ChildItem $inst | ForEach-Object { Say ("  install dir: {0} {1:N0} bytes {2:HH:mm:ss}" -f $_.Name, $_.Length, $_.LastWriteTime) } } else { Say "  install dir: absent" }
    $run = Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -ErrorAction SilentlyContinue
    Say ("  Run key Issun: " + $(if ($run.Issun) { $run.Issun } else { "absent" }))
    $un = Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Issun" -ErrorAction SilentlyContinue
    if ($un) { Say "  Apps entry: $($un.DisplayName) $($un.DisplayVersion), uninstall: $($un.UninstallString)" } else { Say "  Apps entry: absent" }
    $lnk = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Issun.lnk"
    if (Test-Path $lnk) { $s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk); Say "  Start menu: $($s.TargetPath) $($s.Arguments)" } else { Say "  Start menu: absent" }
    $procs = @(Get-Process Issun* -ErrorAction SilentlyContinue)
    if ($procs.Count) { $procs | ForEach-Object { Say "  process: $($_.Id) $($_.Path)" } } else { Say "  process: none" }
    foreach ($f in @("$env:APPDATA\Issun\settings.json", "$env:LOCALAPPDATA\Issun\window.json", "$env:LOCALAPPDATA\Issun\issun.log")) {
        Say ("  {0}: {1}" -f $f, $(if (Test-Path $f) { "present" } else { "absent" }))
    }
}

function Expect($what, $ok) { if ($ok) { Say "ok $what" } else { Say "FAIL $what" } }

# The heading level Narrator's heading keys go by, UI Automation's HeadingLevel.
# .NET gives it as a name, such as Level1, or as UI Automation's own number,
# 80051 for level 1 and 80052 for level 2.
function HeadingLevel($root, $name) {
    $el = $root.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $name)))
    if (-not $el) { return "no element named $name" }
    return "$($el.GetCurrentPropertyValue([System.Windows.Automation.AutomationElementIdentifiers]::HeadingLevelProperty))"
}

# Whether a piece of text can be selected: Single where it can, None where it can't.
function Selection($el) {
    if (-not $el) { return "missing" }
    try { return "$($el.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern).SupportedTextSelection)" }
    catch { return "no text pattern" }
}

function SaveLogs($tag) {
    $d = Join-Path $out "logs-$tag"; New-Item -ItemType Directory -Force $d | Out-Null
    Copy-Item "$env:LOCALAPPDATA\Issun\*.log" $d -ErrorAction SilentlyContinue
    Copy-Item "$env:LOCALAPPDATA\Issun\window.json" $d -ErrorAction SilentlyContinue
    # settings.json holds the key, so record only each field's length.
    $sj = "$env:APPDATA\Issun\settings.json"
    if (Test-Path $sj) {
        try { $o = Get-Content $sj -Raw | ConvertFrom-Json; $o.PSObject.Properties | ForEach-Object { Add-Content (Join-Path $d "settings-shape.txt") "$($_.Name): length $("$($_.Value)".Length)" } }
        catch { Add-Content (Join-Path $d "settings-shape.txt") "unreadable: $($_.Exception.Message)" }
    }
}

# Screenshots shown to the owner are in dark mode (their rule, Nov 12, 2026), and
# Issun follows Windows' setting.
$personalize = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"
if ((Get-ItemProperty $personalize -ErrorAction SilentlyContinue).AppsUseLightTheme -ne 0) {
    # Created only when it's missing, because New-Item -Force on the key deletes its
    # other values, EnableTransparency among them, and every window then drops
    # Mica. Every sandbox picture from Nov 13 to 27, 2026, had a solid page for
    # that reason (the look audit of Nov 27, 2026, in the design library's
    # audits/issun-2026-11-27).
    if (-not (Test-Path $personalize)) { New-Item $personalize | Out-Null }
    Set-ItemProperty $personalize AppsUseLightTheme 0 -Type DWord
    Set-ItemProperty $personalize SystemUsesLightTheme 0 -Type DWord
    Say "switched Windows to dark mode, EnableTransparency=$((Get-ItemProperty $personalize).EnableTransparency)"
}

# Windows Sandbox is a remote session, and Windows turns animation effects off
# there (Settings > Accessibility > Visual effects); WinUI then skips its
# animations, and so does Issun. On, so the QR code's blur animation runs.
Add-Type -Namespace IssunTest -Name Spi -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, ref bool c, uint d); [DllImport("user32.dll", EntryPoint="SystemParametersInfo")] public static extern bool Set(uint a, uint b, System.IntPtr c, uint d);'
$anim = $false; [IssunTest.Spi]::SystemParametersInfo(0x1042, 0, [ref]$anim, 0) | Out-Null
if (-not $anim) { [IssunTest.Spi]::Set(0x1043, 0, [System.IntPtr]1, 3) | Out-Null; Say "turned Windows' animation effects on (were off)" }

# No step may send a log. "first" answers yes on setup's last page, and a yes
# sends at once, so the receiver's name leads back to this sandbox, where nothing
# answers, before any step starts Issun.
$hosts = "$env:windir\System32\drivers\etc\hosts"
if (-not (Select-String -Path $hosts -SimpleMatch "logs.kaydenpmd.net" -Quiet)) {
    Add-Content $hosts "`r`n127.0.0.1 logs.kaydenpmd.net"
    ipconfig /flushdns | Out-Null
}
$to = try { [System.Net.Dns]::GetHostAddresses("logs.kaydenpmd.net") -join " " } catch { "nowhere" }
if ($to -ne "127.0.0.1") { Say "FAIL logs.kaydenpmd.net leads to $to and not back here, so no step runs"; exit 1 }

$installDir = Join-Path $env:LOCALAPPDATA "Programs\Issun"
$installed = Join-Path $installDir "Issun.exe"
$download = Get-ChildItem "$env:USERPROFILE\Downloads\Issun-*.exe" | Select-Object -First 1

if ($Step -in @("all","first")) {
    Say "##### first run: $($download.FullName)"
    State "before"
    Start-Process $download.FullName
    $w = FindWindow "Set up Issun" 90
    if (-not $w) { Say "FAIL setup window didn't open within 90 s"; Shot "no-setup" $null; State "no setup window"; SaveLogs "first"; exit 1 }
    Say "ok setup window open"
    Start-Sleep 3
    State "setup window open"
    Expect "installed copy in place" (Test-Path $installed)
    Expect "Apps entry written" (Test-Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Issun")
    Expect "Start menu entry written" (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Issun.lnk")
    CheckFits $w "setup"
    Start-Sleep 2
    Dump $w "page 0"; Shot "setup-page-0" $w
    function SkipShown { $r = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, "Skip"))); return [bool]($r -and $r.Current.Name -eq "Skip" -and -not $r.Current.IsOffscreen) }
    # Setup opens on Tailscale, because the Discord page that came first was removed
    # on Nov 16, 2026.
    Expect "setup opens on the Tailscale page" (OnPage $w "Make this PC reachable with a Tailscale Funnel")
    Expect "Skip on the Tailscale page" (SkipShown)
    $back = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Back")),
        (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))))
    Expect "Back is greyed out on the first page" ($back -and -not $back.Current.IsEnabled)
    Click $w "Next" | Out-Null; Start-Sleep 4
    Expect "Next stays on the Tailscale page without Tailscale" (OnPage $w "Make this PC reachable with a Tailscale Funnel")
    Expect "Next says what Tailscale still needs" (OnPage $w "This PC doesn't have a Tailscale address. Finish setting up Tailscale, and then select Next.")
    Dump $w "page 0 after Next"; Shot "setup-page-0-refused" $w
    ClickId $w "Skip" | Out-Null; Start-Sleep 3
    Expect "Skip leads to Connect your relay" (OnPage $w "Connect your relay")
    $level = HeadingLevel $w "Connect your relay"; Say "the page title's heading level: $level"
    Expect "the page title is a heading at level 1" ($level -in @("Level1", "80051"))
    Dump $w "page 1"; Shot "setup-page-1" $w
    # The window is sized to show this page whole, unless the work area is
    # too short for it (CheckFits above gives both sizes).
    Say "Waiting... on screen before any scrolling: $(OnPage $w 'Waiting...')"
    $show = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Show QR code")),
        (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))))
    Expect "a QR code with only the key can be shown" ($show -and $show.Current.IsEnabled)
    # The QR code's blur (MetaMask's: 8 hidden, 4 at 30% while out of date),
    # animated on Show and Hide: frames for the host to measure.
    $qrImage = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, "QrImage")))
    if ($qrImage) {
        Say "QR image: name='$($qrImage.Current.Name)' offscreen=$($qrImage.Current.IsOffscreen) rect=$($qrImage.Current.BoundingRectangle)"
        Expect "the QR code has a name for screen readers" ([bool]$qrImage.Current.Name)
        Expect "the QR code is on screen to UI Automation" (-not $qrImage.Current.IsOffscreen)
        if ($qrImage.Current.IsOffscreen) { $qrImage = $w }
        Shot "qr-hidden" $qrImage
        Frames "qr-show" $qrImage 700 { ClickId $w "ToggleQr" | Out-Null }
        Shot "qr-shown" $qrImage
        $endpointBox = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Endpoint")))
        $endpointEdit = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)),
            (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Endpoint")))))
        if ($endpointEdit) {
            $was = $endpointEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
            Frames "qr-stale" $qrImage 700 { $endpointEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue("https://example.test/now-playing") }
            Shot "qr-stale" $qrImage
            $endpointEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($was); Start-Sleep 1
        } else { Say "no Endpoint field found for the out-of-date frames" }
        Frames "qr-hide" $qrImage 700 { ClickId $w "ToggleQr" | Out-Null }
        Shot "qr-hidden-again" $qrImage
    } else { Say "FAIL no QR code image for the blur frames" }
    # Copy puts the key on the clipboard, out of clipboard history and the
    # cloud clipboard. Windows marks text kept out of each with a format
    # holding a DWORD of 0. Only whether the key matches goes in the report,
    # never the key.
    if (Click $w "Copy key") {
        Start-Sleep 1
        $key = (Get-Content "$env:APPDATA\Issun\settings.json" -Raw | ConvertFrom-Json).key
        Expect "Copy puts the key on the clipboard" ($key -and [System.Windows.Forms.Clipboard]::GetText() -ceq $key)
        function ClipboardDword($format) {
            $data = [System.Windows.Forms.Clipboard]::GetData($format)
            if ($data -is [System.IO.MemoryStream]) { return [BitConverter]::ToInt32($data.ToArray(), 0) }
            return $null
        }
        Expect "the copied key stays out of clipboard history" ((ClipboardDword "CanIncludeInClipboardHistory") -eq 0)
        Expect "the copied key stays off the cloud clipboard" ((ClipboardDword "CanUploadToCloudClipboard") -eq 0)
    }
    $next = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Next")),
        (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))))
    Expect "Next is greyed out while no source is connected" ($next -and -not $next.Current.IsEnabled)
    # The page fits the window at its full 880 inside, but scrolls where the
    # work area is too short for that, and WinUI (unlike WPF) reports what's
    # scrolled out of view as off screen, so scroll to the status card. Where the
    # page fits, SetScrollPercent throws (seen on Nov 28, 2026, in a sandbox at
    # 150% whose work area held the whole window), so only a page that scrolls
    # is scrolled.
    $scroller = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::IsScrollPatternAvailableProperty, $true)))
    if ($scroller) {
        $scroll = $scroller.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
        if ($scroll.Current.VerticallyScrollable) { $scroll.SetScrollPercent(-1, 100); Start-Sleep 1; Say "scrolled to the foot of the page" }
        else { Say "the page fits the window, so no scrolling" }
    }
    $waiting = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Waiting...")))
    Expect "the status says Waiting..." ($waiting -and -not $waiting.Current.IsOffscreen)
    Start-Sleep -Milliseconds 700; Shot "source-waiting-a" $w
    Start-Sleep -Milliseconds 600; Shot "source-waiting-b" $w
    ClickId $w "Skip" | Out-Null; Start-Sleep 2
    Expect "Skip leads to Start with Windows" (OnPage $w "Launch Issun on startup?")
    Click $w "Back" | Out-Null; Start-Sleep 1
    Expect "Back returns to Connect your relay" (OnPage $w "Connect your relay")
    ClickId $w "Skip" | Out-Null; Start-Sleep 2
    Dump $w "page 2"; Shot "setup-page-2" $w
    Expect "Skip on the startup page" (SkipShown)
    Expect "Yes is picked on a first run" (Picked $w "LaunchYes")
    Expect "a first run's Yes isn't written before Finish or Skip" (-not (Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -ErrorAction SilentlyContinue).Issun)
    Pick $w "LaunchNo"; Start-Sleep 2
    Expect "No removes Issun from startup" (-not (Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -ErrorAction SilentlyContinue).Issun)
    Pick $w "LaunchYes"; Start-Sleep 2
    ArrowsPick $w "Launch Issun on startup?" "LaunchYes" "LaunchNo"
    Click $w "Next" | Out-Null; Start-Sleep 2
    Expect "Next leads to the question about the log" (OnPage $w $question)
    Dump $w "page 3"; Shot "setup-page-3" $w
    Expect "Skip on the last page" (SkipShown)
    # Neither answer is picked, and nothing but a pick is one: Finish is grayed
    # out, and Enter, which is Finish, does nothing.
    function FinishWaits { $f = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Finish"))); return [bool]($f -and -not $f.Current.IsEnabled) }
    Expect "neither answer is picked" (-not (Picked $w "ShareYes") -and -not (Picked $w "ShareNo"))
    Expect "Finish waits for an answer" (FinishWaits)
    Press "{ENTER}"; Start-Sleep 1
    Expect "Enter isn't an answer" ((FindWindow "Set up Issun" 1) -and -not (Picked $w "ShareYes") -and (FinishWaits))
    Pick $w "ShareYes"; Start-Sleep 1
    Expect "Finish is ready once an answer is picked" (-not (FinishWaits))
    ArrowsPick $w $question "ShareYes" "ShareNo"
    Expect "nothing is kept for the developer before Finish" ($null -eq (Answer) -and (Kept).Count -eq 0)
    # Enter is Finish.
    Press "{ENTER}"
    Start-Sleep 3
    Expect "Enter finishes setup" (-not (FindWindow "Set up Issun" 1))
    Expect "Finish saved the yes, with a number for this copy" ((Answer) -match '^[0-9a-f]{16}$')
    Expect "Start with Windows registered (ticked by default)" ((Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -ErrorAction SilentlyContinue).Issun)
    $main = FindWindow "Issun" 10
    if ($main) {
        CheckFits $main "main"; Shot "main" $main
        $level = HeadingLevel $main "Now playing"; Say "Now playing's heading level: $level"
        Expect "Now playing is a heading at level 2" ($level -in @("Level2", "80052"))
        # The sandbox has no Discord and no Tailscale. Discord's InfoBar shows,
        # and its message can be selected (Views/ProblemInfoBar.cs). The Now
        # playing header is text that can't, to show the check tells them
        # apart. Tailscale shows in setup alone.
        $messages = @($main.FindAll($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, "Message"))))
        foreach ($m in $messages) { Say "InfoBar: '$($m.Current.Name)', selection $(Selection $m)" }
        Say "Now playing's selection: $(Selection ($main.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Now playing")))))"
        Expect "one InfoBar shows, Discord's, and its message can be selected" ($messages.Count -eq 1 -and $messages[0].Current.Name -like "*Discord*" -and (Selection $messages[0]) -eq "Single")
        $names = @($main.FindAll($Tree::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name })
        Expect "the main window says nothing about Tailscale" ($names -contains "Now playing" -and -not ($names -match "Tailscale|Funnel"))
    }
    State "after setup closed"
    SaveLogs "first"
}

# The copy of the log for the developer (src/Issun.Core/LogOutbox.cs): a file
# after the yes that "first" gave in setup, no file after a no, the switch in
# About, and setup opened again. Runs after "first" and leaves nothing shared.
if ($Step -in @("all","log")) {
    Say "##### sharing the log"
    $main = FindWindow "Issun" 10
    function SwitchState { "$((ById $main 'ShareLog').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" }
    function FlipSwitch {
        $s = ById $main "ShareLog"
        try { $s.GetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView(); Start-Sleep -Milliseconds 500 } catch {}
        $s.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep 2
    }
    # Set up again, then Skip to the last page.
    function LogPage {
        MouseClick ($main.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Set up again"))))
        $w = FindWindow "Set up Issun" 10
        if (-not $w) { Say "FAIL Set up again didn't open setup"; return $null }
        Start-Sleep 2
        foreach ($i in 1..3) { ClickId $w "Skip" | Out-Null; Start-Sleep 1 }
        Expect "Set up again leads to the question about the log" (OnPage $w $question)
        return $w
    }
    function Finish($w) { Click $w "Finish" | Out-Null; Start-Sleep 2; Expect "Finish closes setup" (-not (FindWindow "Set up Issun" 1)) }
    $run = '^==== Issun \S+, copy ([0-9a-f]{16}), Windows \d+\.\d+\.\d+, UTC[+-]\d\d:\d\d\r?\n'
    $failed = "couldn't share the log, trying again in an hour"

    $first = Answer
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline -and (KeptText) -notlike "*$failed*") { Start-Sleep 1 }
    $text = KeptText
    $text | Set-Content (Join-Path $out "shared-after-yes.txt") -Encoding UTF8
    Expect "Issun tries at once and keeps what it couldn't send" ($text -like "*$failed*")
    Expect "the file starts with the run and this copy's number" ($text -match $run -and $Matches[1] -eq $first)
    Expect "it has the run from its start, setup included" ($text -match '\[init\] issun ' -and $text -match '\[setup\] opened on the Tailscale page')
    $named = @($env:USERNAME, $env:COMPUTERNAME, "C:\", "example.test") | Where-Object { $text -like "*$_*" }
    Expect "it names no person, computer, folder or address ($named)" (-not $named)

    Say "the switch: $(Reads (ById $main 'ShareLog')), $(SwitchState)"
    Expect "the switch is on after a yes in setup" ((SwitchState) -eq "On")
    FlipSwitch
    Expect "the switch turns it off and deletes the file" ((SwitchState) -eq "Off" -and (Answer) -eq "" -and (Kept).Count -eq 0)
    Shot "log-switch-off" $main
    FlipSwitch
    $second = Answer
    Expect "and on again, with a new number" ((SwitchState) -eq "On" -and $second -match '^[0-9a-f]{16}$' -and $second -ne $first)
    Expect "from here on, without the lines from while it was off" ((KeptText) -match $run -and (KeptText) -notmatch '\[init\] issun ')

    $w = LogPage
    if ($w) {
        Expect "setup opened again shows the yes" (Picked $w "ShareYes")
        Finish $w
        Expect "and the same answer keeps its number" ((Answer) -eq $second)
    }
    $w = LogPage
    if ($w) {
        Pick $w "ShareNo"; Start-Sleep 1
        Expect "a no waits for Finish" ((Answer) -eq $second -and (SwitchState) -eq "On")
        Finish $w
        Expect "then it deletes the file and turns the switch off" ((Answer) -eq "" -and (Kept).Count -eq 0 -and (SwitchState) -eq "Off")
        Expect "the log says so" (Select-String -Path "$env:LOCALAPPDATA\Issun\issun.log" -SimpleMatch "[log] sharing the log with the developer is off" -Quiet)
    }
    $w = LogPage
    if ($w) {
        Expect "setup opened again shows the no" ((Picked $w "ShareNo") -and -not (Picked $w "ShareYes"))
        ClickId $w "Skip" | Out-Null; Start-Sleep 2
    }

    Say "Issun starts again with no answer in its settings, as after an update from a version that didn't ask"
    Get-Process Issun* -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2
    $o = Get-Content $settings -Raw | ConvertFrom-Json; $o.PSObject.Properties.Remove("shareLogAs")
    [System.IO.File]::WriteAllText($settings, ($o | ConvertTo-Json))
    Start-Process $installed; Start-Sleep 6
    $main = FindWindow "Issun" 20
    Expect "the switch is off and nothing is kept without an answer" ((SwitchState) -eq "Off" -and $null -eq (Answer) -and (Kept).Count -eq 0)
    $w = LogPage
    if ($w) {
        Expect "setup has nothing picked without an answer" (-not (Picked $w "ShareYes") -and -not (Picked $w "ShareNo"))
        ClickId $w "Skip" | Out-Null; Start-Sleep 2
        Expect "Skip ends setup and answers nothing" (-not (FindWindow "Set up Issun" 1) -and $null -eq (Answer) -and (Kept).Count -eq 0 -and (SwitchState) -eq "Off")
    }
    SaveLogs "log"
}

if ($Step -in @("all","again")) {
    Say "##### opening the installed copy again: the running one should show its window, and setup shouldn't open"
    $before = @(Get-Process Issun* -ErrorAction SilentlyContinue).Count
    Start-Process $installed
    Start-Sleep 6
    Expect "setup didn't open a second time" (-not (FindWindow "Set up Issun" 1))
    Expect "still one Issun running" (@(Get-Process Issun* -ErrorAction SilentlyContinue).Count -eq $before)
    $main = FindWindow "Issun" 5
    if ($main) { CheckFits $main "main" } else { Say "FAIL main window didn't show" }
    Shot "second-open" $null
    # Start with Windows applies as it changes. A ToggleSwitch is a button to
    # UI Automation, and the card's header has its name too, so the pattern
    # tells the switch from the header.
    if ($main) {
        $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
        function RunEntry { [bool](Get-ItemProperty $runKey -ErrorAction SilentlyContinue).Issun }
        $switch = $main.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Start with Windows")),
            (New-Object System.Windows.Automation.PropertyCondition($AE::IsTogglePatternAvailableProperty, $true)))))
        if (-not $switch) { Say "FAIL no Start with Windows switch" } else {
            try { $switch.GetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView(); Start-Sleep -Milliseconds 500 } catch {}
            $toggle = $switch.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
            $before = RunEntry
            Expect "Start with Windows shows what Windows has" (($toggle.Current.ToggleState -eq "On") -eq $before)
            $toggle.Toggle(); Start-Sleep 2
            Expect "turning it the other way changes Windows' list" ((RunEntry) -ne $before)
            $toggle.Toggle(); Start-Sleep 2
            Expect "and turning it back puts it back" ((RunEntry) -eq $before)
        }
    }
}

# The notification-area icon, rewritten by hand for WinUI 3 (Nov 12, 2026):
# it's there with the tooltip, a left click opens the window, a right click
# opens the menu, closing the window leaves Issun running, and the menu's
# Quit ends it. Starts the installed copy again afterwards, for the steps that
# follow.
if ($Step -in @("all","tray")) {
    Say "##### the tray icon"
    if (-not (Get-Process Issun* -ErrorAction SilentlyContinue)) { Start-Process $installed -ArgumentList "--background"; Start-Sleep 6 }
    # Windows 11 puts a new icon in the overflow; promote Issun's to the taskbar.
    Get-ChildItem "HKCU:\Control Panel\NotifyIconSettings" -ErrorAction SilentlyContinue | ForEach-Object {
        $k = Get-ItemProperty $_.PSPath
        if ($k.ExecutablePath -like "*Issun*") { Set-ItemProperty $_.PSPath IsPromoted 1 -Type DWord; Say "promoted the icon ($($k.ExecutablePath))" }
    }
    Start-Sleep 3
    function FindTray {
        $cond = New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
        $taskbar = $AE::RootElement.FindFirst($Tree::Children, (New-Object System.Windows.Automation.PropertyCondition($AE::ClassNameProperty, "Shell_TrayWnd")))
        if (-not $taskbar) { return $null }
        # The icon's name is its tooltip, "Issun" and a line break before the
        # state. The taskbar's button for the window, "Issun - 1 running window",
        # has a hyphen after the space, which keeps it out.
        $tip = '^Issun\s(?!-)'
        foreach ($b in $taskbar.FindAll($Tree::Descendants, $cond)) { if ($b.Current.Name -match $tip) { return $b } }
        return $null
    }
    $icon = $null; $deadline = (Get-Date).AddSeconds(20)
    while (-not $icon -and (Get-Date) -lt $deadline) { $icon = FindTray; if (-not $icon) { Start-Sleep 1 } }
    if (-not $icon) { Say "FAIL no Issun icon in the notification area"; Shot "tray-missing" $null }
    else {
        Say "ok tray icon: $($icon.Current.Name)"
        $r = $icon.Current.BoundingRectangle; $cx = [int]($r.X + $r.Width / 2); $cy = [int]($r.Y + $r.Height / 2)
        $main = FindWindow "Issun" 1
        if ($main) { $main.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 2 }
        [Mouse]::Left($cx, $cy); Start-Sleep 3
        $main = FindWindow "Issun" 5
        Expect "a click on the icon opens the window" $main
        if ($main) {
            $main.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 2
            Expect "closing the window leaves Issun running" (Get-Process Issun* -ErrorAction SilentlyContinue)
            Expect "and hides the window" (-not (FindWindow "Issun" 1))
            Shot "tray-after-close" $null
        }
        [Mouse]::Right($cx, $cy); Start-Sleep 2
        $menu = $AE::RootElement.FindFirst($Tree::Children, (New-Object System.Windows.Automation.PropertyCondition($AE::ClassNameProperty, "#32768")))
        if (-not $menu) { $menu = $AE::RootElement.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Menu))) }
        if (-not $menu) { Say "FAIL no menu on a right click"; Shot "tray-no-menu" $null; (New-Object -ComObject WScript.Shell).SendKeys("{ESC}") }
        else {
            Shot "tray-menu" $menu
            $all = @($menu.FindAll($Tree::Descendants, [System.Windows.Automation.Condition]::TrueCondition))
            Say ("menu elements: " + (($all | ForEach-Object { ($_.Current.ControlType.ProgrammaticName -replace "ControlType\.", "") + " '" + $_.Current.Name + "'" }) -join ", "))
            $items = @($all | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::MenuItem })
            $names = @($items | ForEach-Object { $_.Current.Name })
            if ($names.Count) {
                Expect "the menu has Open Issun, Start with Windows and Quit Issun" (($names -contains "Open Issun") -and ($names -contains "Start with Windows") -and ($names -contains "Quit Issun"))
            } else {
                Say "the menu's items aren't in UI Automation from here; its words are in tray-menu.png"
            }
            $quit = $items | Where-Object { $_.Current.Name -eq "Quit Issun" } | Select-Object -First 1
            if ($quit) { $quit.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Say "clicked Quit Issun" }
            else {
                # Up from nothing chosen picks the last item, Quit Issun; Enter takes it.
                $h = [IntPtr]$menu.Current.NativeWindowHandle
                [Box]::PostMessageW($h, 0x100, [IntPtr]0x26, [IntPtr]0) | Out-Null; Start-Sleep -Milliseconds 300
                [Box]::PostMessageW($h, 0x100, [IntPtr]0x0D, [IntPtr]0) | Out-Null
                Say "chose Quit Issun with Up and Enter"
            }
            Start-Sleep 6
            Expect "Quit Issun ends it" (-not (Get-Process Issun* -ErrorAction SilentlyContinue))
            Expect "and takes the icon away" (-not (FindTray))
        }
    }
    SaveLogs "tray"
    Start-Process $installed -ArgumentList "--background"; Start-Sleep 6
}

if ($Step -in @("all","update")) {
    Say "##### update over the running copy: opening the download again"
    $old = @(Get-Process Issun* -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    Start-Process $download.FullName
    Start-Sleep 15
    $now = @(Get-Process Issun* -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    Expect "old process quit" (-not ($now | Where-Object { $old -contains $_ }))
    Expect "a new process runs from the install folder" ($now.Count -eq 1)
    Expect "previous build kept beside it" (Test-Path (Join-Path $installDir "Issun.exe.previous"))
    State "after update"
    SaveLogs "update"
}

if ($Step -in @("all","uninstall")) {
    Say "##### uninstall, as Settings > Apps runs it"
    $un = Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Issun" -ErrorAction SilentlyContinue
    if (-not $un) { Say "FAIL no Apps entry to uninstall from" } else {
        Start-Process cmd.exe -ArgumentList "/c", "`"$($un.UninstallString)`"" -WindowStyle Hidden
        # No question of Issun's own since Nov 12, 2026 (Settings asks first,
        # in its own flyout); any box here is the "still running" one.
        Start-Sleep 15
        $box = FindWindow "Uninstall Issun" 1
        Expect "no box of Issun's own" (-not $box)
        if ($box) { Shot "uninstall-box" $null }
    }
    State "after uninstall"
    Expect "install folder removed" (-not (Test-Path $installDir))
    Expect "Run entry removed" (-not (Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -ErrorAction SilentlyContinue).Issun)
    Expect "Apps entry removed" (-not (Test-Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Issun"))
    Expect "Start menu entry removed" (-not (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Issun.lnk"))
    Expect "Issun quit" (-not (Get-Process Issun* -ErrorAction SilentlyContinue))
    Expect "settings kept" (Test-Path "$env:APPDATA\Issun\settings.json")
    SaveLogs "uninstall"
}
# Not in "all": the port (the owner, Dec 16, 2026: "automatically and
# invisibly choose a free one at setup or something, and make it editable in
# the settings file only"). New settings skip a taken 8787, and a port taken
# later is the receiver's InfoBar, which closes once the port is free again.
# Runs after "first", which leaves Issun installed. The sandbox has its own
# network, so its 8787 isn't this PC's.
if ($Step -eq "port") {
    Say "##### the port"
    $sjPath = "$env:APPDATA\Issun\settings.json"
    $log = "$env:LOCALAPPDATA\Issun\issun.log"
    function StopIssun { Get-Process Issun* -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2 }
    function PortMessage($w) {
        @($w.FindAll($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, "Message")))) |
            Where-Object { $_.Current.Name -like "*port 8787*" } | Select-Object -First 1
    }
    StopIssun
    $taker = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 8787)
    $taker.Start()
    Say "another program now has port 8787"
    Move-Item $sjPath "$sjPath.first" -Force
    Start-Process $installed -ArgumentList "--background"
    Start-Sleep 6
    $port = (Get-Content $sjPath -Raw | ConvertFrom-Json).port
    Say "the new settings have port $port"
    Expect "new settings skip a taken 8787" ($port -eq 8788)
    Expect "the log says why" (Select-String -Path $log -SimpleMatch "[config] port 8787 is in use, so the new settings use port 8788" -Quiet)
    StopIssun
    # The settings file is the one place to change the port, so the test changes it there.
    $text = (Get-Content $sjPath -Raw) -replace '"port":\s*\d+', '"port": 8787'
    [System.IO.File]::WriteAllText($sjPath, $text)
    Start-Process $installed
    $main = FindWindow "Issun" 20
    if (-not $main) { Say "FAIL main window didn't show" } else {
        Start-Sleep 2
        $m = PortMessage $main
        if ($m) { Say "InfoBar: '$($m.Current.Name)', selection $(Selection $m)" }
        Expect "a taken port is an InfoBar that says how to change it" ($m -and $m.Current.Name -like "Another program is using port 8787. To use another port, quit Issun, change ""port"" in *\Issun\settings.json, and open Issun again.")
        Expect "and its message can be selected" ($m -and (Selection $m) -eq "Single")
        Shot "port-taken" $main
        $taker.Stop()
        Say "port 8787 is free again"
        $gone = $false
        foreach ($i in 1..25) { Start-Sleep 1; if (-not (PortMessage $main)) { $gone = $true; Say "the InfoBar went after $i s"; break } }
        Expect "the InfoBar goes once the port is free" $gone
        $health = try { (Invoke-WebRequest "http://127.0.0.1:8787/health" -UseBasicParsing -TimeoutSec 5).Content } catch { $_.Exception.Message }
        Expect "the receiver answers on 8787 after its retry" ($health -eq "ok")
        Shot "port-free" $main
    }
    $taker.Stop()
    SaveLogs "port"
}
# Not in "all": Windows Sandbox has no winget, so this installs it from
# Microsoft's own PowerShell module (PSGallery's Microsoft.WinGet.Client) first.
if ($Step -eq "winget") {
    Say "##### installing winget in the sandbox"
    try {
        Install-PackageProvider -Name NuGet -Force -Scope CurrentUser | Out-Null
        Install-Module Microsoft.WinGet.Client -Force -Scope CurrentUser -Repository PSGallery
        Repair-WinGetPackageManager -Latest -Force -ErrorAction Stop | Out-Null
    } catch { Say "FAIL couldn't install winget: $($_.Exception.Message)" }
    $w = Join-Path $env:LOCALAPPDATA "Microsoft\WindowsApps\winget.exe"
    Expect "winget present" (Test-Path $w)
    if (Test-Path $w) { Say ("winget " + (& $w --version)) }
}

# A first run that stops on the Tailscale page and presses its install button.
if ($Step -eq "tailscale") {
    Say "##### first run, then the Tailscale page's install button"
    Start-Process $download.FullName
    $w = FindWindow "Set up Issun" 90
    if (-not $w) { Say "FAIL setup window didn't open"; exit 1 }
    Start-Sleep 6  # setup opens on the Tailscale page, which asks Tailscale as it opens
    Dump $w "Tailscale page before"
    Shot "tailscale-before" $w
    $ts = Get-ChildItem "$env:LOCALAPPDATA\Issun" -ErrorAction SilentlyContinue | Out-Null
    $get = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, "InstallTailscale")))
    if (-not $get) { Say "FAIL no install button"; exit 1 }
    Say "pressing '$($get.Current.Name)'"
    $get.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $bar = New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ProgressBar)
    Start-Sleep 2
    $p = $w.FindFirst($Tree::Descendants, $bar)
    Expect "progress shown while installing" ($p -and -not $p.Current.IsOffscreen)
    Shot "tailscale-installing" $w
    $deadline = (Get-Date).AddMinutes(14); $shotUac = $false
    while ((Get-Date) -lt $deadline) {
        Start-Sleep 5
        $p = $w.FindFirst($Tree::Descendants, $bar)
        if (-not $p -or $p.Current.IsOffscreen) { break }
        if (-not $shotUac -and (Get-Process consent -ErrorAction SilentlyContinue)) { Say "a UAC prompt is up"; Shot "tailscale-uac" $null; $shotUac = $true }
    }
    Say "install finished or gave up"
    Start-Sleep 8
    Dump $w "Tailscale page after"
    Shot "tailscale-after" $w
    Shot "tailscale-after-desktop" $null
    Expect "Tailscale installed" (Test-Path "$env:ProgramFiles\Tailscale\tailscale.exe")
    Get-Process tailscale* -ErrorAction SilentlyContinue | ForEach-Object { Say "  process: $($_.Name) $($_.Path)" }
    Get-Service Tailscale -ErrorAction SilentlyContinue | ForEach-Object { Say "  service: $($_.Name) $($_.Status) $($_.StartType)" }
    SaveLogs "tailscale"
}
# A first run that skips Tailscale, types an endpoint of its own on Connect your
# relay, reloads the QR code, and makes a new key.
if ($Step -eq "address") {
    Say "##### first run with an endpoint of its own"
    Start-Process $download.FullName
    $w = FindWindow "Set up Issun" 90
    if (-not $w) { Say "FAIL setup window didn't open"; exit 1 }
    Start-Sleep 3
    ClickId $w "Skip" | Out-Null; Start-Sleep 3  # past the Tailscale page: no Tailscale here, so Next stays
    $box = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Endpoint")),
        (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))))
    if (-not $box) { Say "FAIL no endpoint field"; exit 1 }
    $value = $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $reload = New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, "ReloadQr")
    $r = $w.FindFirst($Tree::Descendants, $reload)
    Expect "no reload button before an edit" (-not $r -or $r.Current.IsOffscreen)
    $value.SetValue("http://not-https.example.com")
    Start-Sleep 1
    $r = $w.FindFirst($Tree::Descendants, $reload)
    Expect "an edit shows the reload button" ($r -and -not $r.Current.IsOffscreen)
    ClickId $w "ReloadQr" | Out-Null; Start-Sleep 2
    Dump $w "after an http endpoint"; Shot "endpoint-rejected" $w
    Expect "an http endpoint says what to enter" (OnPage $w "Enter a valid endpoint, like https://example.com/now-playing.")
    Expect "an http endpoint isn't saved" (-not ((Get-Content "$env:APPDATA\Issun\settings.json" -Raw | ConvertFrom-Json).publicBase))
    $value.SetValue("issun-test.example.com")
    ClickId $w "ReloadQr" | Out-Null; Start-Sleep 2
    Expect "the field shows the full endpoint" ($value.Current.Value -eq "https://issun-test.example.com/now-playing")
    $r = $w.FindFirst($Tree::Descendants, $reload)
    Expect "the reload button goes once applied" (-not $r -or $r.Current.IsOffscreen)
    $sj = Get-Content "$env:APPDATA\Issun\settings.json" -Raw | ConvertFrom-Json
    # Since Nov 13, 2026, a typed endpoint goes into the QR code only, because the
    # Public address override it used to be saved as is gone.
    Expect "not saved to settings" (-not $sj.publicBase)
    Expect "the field keeps it" ($value.Current.Value -eq "https://issun-test.example.com/now-playing")
    $oldKey = $sj.key
    ClickId $w "NewKey" | Out-Null; Start-Sleep 2
    $sj = Get-Content "$env:APPDATA\Issun\settings.json" -Raw | ConvertFrom-Json
    Expect "the new-key button makes a new key" ($sj.key -and $sj.key -ne $oldKey)
    Click $w "Show QR code" | Out-Null; Start-Sleep 1
    Dump $w "endpoint applied"; Shot "endpoint-applied" $w
    SaveLogs "address"
}
# The QR code's regenerate rules (the owner, Nov 12, 2026): an edit shows the
# button and undoing it hides it; a new key mid-edit waits for the button and
# keeps it up even after the edit is undone; a new key with no edit redraws at once.
if ($Step -eq "qrrules") {
    Say "##### the QR code's regenerate rules"
    Start-Process $download.FullName
    $w = FindWindow "Set up Issun" 90
    if (-not $w) { Say "FAIL setup window didn't open"; exit 1 }
    Start-Sleep 3
    ClickId $w "Skip" | Out-Null; Start-Sleep 3  # past the Tailscale page: no Tailscale here, so Next stays
    $box = $w.FindFirst($Tree::Descendants, (New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Endpoint")),
        (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))))
    $value = $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $reloadCond = New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, "ReloadQr")
    function ReloadShown { $r = $w.FindFirst($Tree::Descendants, $reloadCond); return [bool]($r -and -not $r.Current.IsOffscreen) }
    $log = "$env:LOCALAPPDATA\Issun\issun.log"
    # Only lines written since the last Mark count.
    $script:from = 0
    function Mark { $script:from = @(Get-Content $log).Count }
    function LogHas($text) { return [bool](@(Get-Content $log) | Select-Object -Skip $script:from | Where-Object { $_.Contains($text) }) }
    $original = $value.Current.Value
    Expect "starts with no reload button" (-not (ReloadShown))

    $value.SetValue("one.example.com"); Start-Sleep 1
    Expect "an edit shows it" (ReloadShown)
    $value.SetValue($original); Start-Sleep 1
    Expect "undoing the edit hides it" (-not (ReloadShown))

    $value.SetValue("two.example.com"); Start-Sleep 1
    Mark; ClickId $w "NewKey" | Out-Null; Start-Sleep 2
    Expect "a new key mid-edit waits for the button" (LogHas "[setup] new key during an endpoint edit")
    Expect "and doesn't redraw the code" (-not (LogHas "[setup] QR code redrawn with the new key"))
    $value.SetValue($original); Start-Sleep 3
    Expect "undoing the edit leaves the button up" (ReloadShown)
    Expect "and still doesn't redraw the code" (-not (LogHas "[setup] QR code redrawn"))
    Shot "qrrules-stuck" $w
    Mark; ClickId $w "ReloadQr" | Out-Null; Start-Sleep 2
    Expect "pressing it hides it" (-not (ReloadShown))
    Expect "and redraws the code" (LogHas "[setup] QR code redrawn without an endpoint")

    Mark; ClickId $w "NewKey" | Out-Null; Start-Sleep 2
    Expect "a new key with no edit redraws at once" (LogHas "[setup] QR code redrawn with the new key")
    Expect "with no button" (-not (ReloadShown))
    SaveLogs "qrrules"
}
# Not in "all": --screenshot of every screen, dark, from the download, which
# renders and exits without installing. For when this PC's own session can't
# render: a disconnected session draws wrongly, and Issun refuses then.
if ($Step -eq "shots") {
    Say "##### --screenshot of every screen"
    $dir = Join-Path $out "shots"; New-Item -ItemType Directory -Force $dir | Out-Null
    # run.ps1 puts the demo's song list here, and every render below inherits it.
    if (Test-Path "C:\IssunIn\songs\songs.json") {
        $env:ISSUN_DEMO_SONGS = "C:\IssunIn\songs"
        Say "demo songs from C:\IssunIn\songs"
    }
    $runs = [ordered]@{
        "1-main" = @(); "1b-main-tailscale-not-installed" = @("--demo-tailscale", "0");
        "1c-main-tailscale-not-signed-in" = @("--demo-tailscale", "1"); "1d-main-all-on" = @("--demo-tailscale", "3");
        "2-main-expanded" = @("--expanded");
        "3-setup-tailscale" = @("--setup-page", "0");
        "3b-setup-tailscale-not-installed" = @("--setup-page", "0", "--demo-tailscale", "0");
        "3c-setup-tailscale-all-on" = @("--setup-page", "0", "--demo-tailscale", "3");
        "4-setup-connect-hidden" = @("--setup-page", "1");
        "5-setup-connect-shown" = @("--setup-page", "1", "--expanded");
        "6-setup-startup" = @("--setup-page", "2"); "7-setup-log" = @("--setup-page", "3")
    }
    foreach ($name in $runs.Keys) {
        $a = @("--screenshot", (Join-Path $dir "$name.png"), "--theme", "dark") + $runs[$name]
        $err = Join-Path $dir "$name.err.txt"
        $p = Start-Process $download.FullName -ArgumentList $a -PassThru -Wait -RedirectStandardError $err
        $ok = $p.ExitCode -eq 0 -and (Test-Path (Join-Path $dir "$name.png"))
        Expect "$name rendered" $ok
        if (-not $ok) { Get-Content $err -ErrorAction SilentlyContinue | Select-Object -First 1 | ForEach-Object { Say "  $_" } }
        if ($name -match "-main") {
            # The picture's words, whatever state Tailscale is in.
            $words = Get-Content (Join-Path $dir "$name.text.json") -Raw -ErrorAction SilentlyContinue
            Expect "$name says nothing about Tailscale" ($words -and $words -notmatch "Tailscale|Funnel")
        }
    }
}
if ($Step -eq "text") {
    Say "##### --screenshot at three of Windows' text sizes"
    $dir = Join-Path $out "text"; New-Item -ItemType Directory -Force $dir | Out-Null
    if (Test-Path "C:\IssunIn\songs\songs.json") { $env:ISSUN_DEMO_SONGS = "C:\IssunIn\songs" }
    # Settings, Accessibility, Text size writes this value, and an app reads it when it starts.
    $key = "HKCU:\SOFTWARE\Microsoft\Accessibility"
    if (-not (Test-Path $key)) { New-Item $key | Out-Null }
    foreach ($size in 100, 150, 225) {
        Set-ItemProperty $key TextScaleFactor $size -Type DWord
        foreach ($shot in @("main", @()), @("setup-log", @("--setup-page", "3"))) {
            $png = Join-Path $dir "$($shot[0])-$size.png"
            $p = Start-Process $download.FullName -ArgumentList (@("--screenshot", $png, "--theme", "dark") + $shot[1]) -PassThru -Wait
            Expect "$($shot[0]) rendered at text size $size" ($p.ExitCode -eq 0 -and (Test-Path $png))
        }
    }
}

if ($Step -eq "listing") {
    Say "##### pictures for the listing: the demo's windows on the desktop, in Windows' own dark theme"
    $dir = Join-Path $out "listing"; New-Item -ItemType Directory -Force $dir | Out-Null
    # The Windows (dark) theme as Settings applies it, its wallpaper included.
    $theme = "C:\Windows\Resources\Themes\dark.theme"
    if (Test-Path $theme) {
        Start-Process $theme
        Start-Sleep 8
        Get-Process SystemSettings -ErrorAction SilentlyContinue | Stop-Process -Force
        Start-Sleep 2
        Say "applied $theme"
    } else { Say "no $theme, so the desktop keeps its theme" }
    # The taskbar takes SystemUsesLightTheme only when Explorer restarts (run
    # 20261216-183017 had a light taskbar under a dark app), and the desktop's
    # icons go, so the pictures show Issun on the wallpaper.
    Set-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" HideIcons 1 -Type DWord
    Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
    Start-Sleep 6
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer; Start-Sleep 6 }
    Say "restarted Explorer with the desktop's icons hidden"
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen
    Say "screen $($screen.Bounds.Width)x$($screen.Bounds.Height), work area $($screen.WorkingArea.Width)x$($screen.WorkingArea.Height), at $([IssunTest.Dpi]::GetDpiForSystem() * 100 / 96)%"
    # run.ps1 puts the demo's song list here, with the songs' covers.
    if (Test-Path "C:\IssunIn\songs\songs.json") { $env:ISSUN_DEMO_SONGS = "C:\IssunIn\songs"; Say "demo songs from C:\IssunIn\songs" }
    $p = Start-Process $download.FullName -ArgumentList @("--demo", "--demo-tailscale", "3") -PassThru
    # The demo starts as a first run does, with setup, and the main window
    # opens when setup closes (run 20261216-182704 waited for the main window).
    $s = FindWindow "Set up Issun" 30
    Expect "the demo's setup opened" ($null -ne $s)
    if ($s) {
        Start-Sleep 3
        ClickId $s "Skip" | Out-Null; Start-Sleep 3
        Expect "Skip leads to Connect your relay" (OnPage $s "Connect your relay")
        Click $s "Show QR code" | Out-Null; Start-Sleep 2
        CheckFits $s "demo setup"
        Dump $s "demo setup"
        Shot "listing\setup-window" $s
        Shot "listing\setup-screen" $null
        $s.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
        Start-Sleep 2
    }
    $w = FindWindow "Issun" 20
    Expect "the demo's main window opened" ($null -ne $w)
    if ($w) {
        Start-Sleep 5
        CheckFits $w "demo main"
        Dump $w "demo main"
        # Setup was pressed without a mouse, so the first control, Status, had the keyboard's focus
        # box in the picture of Jan 1, 2027. Two real clicks close and open its list and leave no box.
        $status = $w.FindAll("Descendants", [System.Windows.Automation.Condition]::TrueCondition) |
            Where-Object { $_.Current.Name -like "Status*" -and $_.Current.BoundingRectangle.Height -gt 40 } | Select-Object -First 1
        Expect "Status is there to click" ($null -ne $status)
        if ($status) {
            $r = $status.Current.BoundingRectangle
            1..2 | ForEach-Object { [Mouse]::Left([int]($r.Left + $r.Width / 2), [int]($r.Top + $r.Height / 2)); Start-Sleep 2 }
            [Mouse]::SetCursorPos(60, 200) | Out-Null; Start-Sleep 1
            Expect "Status is open" (OnPage $w "Ammy on iPhone")
        }
        Shot "listing\main-window" $w
        Shot "listing\main-screen" $null
    }
    Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
}
Say "##### done ($Step)"
