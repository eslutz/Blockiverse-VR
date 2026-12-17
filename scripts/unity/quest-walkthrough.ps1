# Run from the connected development PC. Cast only if the wearer has opted in.
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position=0)]
    [ValidateSet('Status','Start','Frame','Sync','Note','Arms','Stop')]
    [string] $Action,
    [switch] $Cast,
    [switch] $SideBySide,
    [ValidateLength(0, 500)]
    [string] $Note,
    [ValidateRange(0, 9999)]
    [int] $Number = 0
)

$ErrorActionPreference = 'Stop'
$review = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../TestResults/Unity/PairedWalk'))
$active = Join-Path $review 'active.json'
if (Test-Path -LiteralPath $active) {
    $current = Get-Content -LiteralPath $active -Raw | ConvertFrom-Json
    $SideBySide = $null -eq $current.SideBySide -or $current.SideBySide
}
$package = 'dev.ericslutz.blockiversevr'
if ($SideBySide) { $package += '.voicepilot' }
$label = if ($SideBySide) { 'Blockiverse Voice Pilot' } else { 'Blockiverse VR Alpha' }
$bookmarkPattern = '(?:^|\s)(' + [regex]::Escape($package) + '-\d{8}-\d{6}\.jpg)\s*$'
if ($Cast -and $Action -ne 'Start') { throw 'Use -Cast with Start only.' }
if ($Number -and $Action -ne 'Note') { throw 'Use -Number with Note only.' }
if ($Note -and $Action -notin 'Frame','Note') { throw 'Attach a note to Frame or Note.' }

function Invoke-QuestTool {
    param([string[]] $Arguments)
    $output = & hzdb @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Meta tool failed ($LASTEXITCODE). Check the wired Quest with hzdb device list." }
    return $output
}

function Test-PilotForeground {
    $front = Invoke-QuestTool @('--json','app','foreground') | ConvertFrom-Json
    return $front.package -ceq $package
}

function Assert-PilotForeground {
    if (!(Test-PilotForeground)) { throw "Open $label on the headset. No frame was saved." }
}

function Test-QuestCasting {
    $state = Invoke-QuestTool @('--json','casting','status') | ConvertFrom-Json
    return $state.running -eq $true
}

# Only the pilot's native screenshot names are eligible. Never copy the camera
# roll or another app's images. Snapshot the baseline before opening the mirror.
function Get-PilotBookmarks {
    $listing = Invoke-QuestTool @('files','ls','/sdcard/Oculus/Screenshots')
    foreach ($entry in $listing) {
        if ($entry -cmatch $bookmarkPattern) {
            $Matches[1]
        }
    }
}

function Add-WalkNote {
    param([string] $Text)
    $stamp = Get-Date -Format 'HH:mm:ss'
    Add-Content -LiteralPath (Join-Path $folder 'notes.txt') -Encoding UTF8 -Value "$stamp  $($Text -replace '[\r\n]+',' ')"
}

# Build the review locally from marked frames only. Never pull content just
# to populate this page. Wearer notes are plain text, even if they contain HTML.
function Save-WalkIndex {
    $byFrame = @{}
    foreach ($line in Get-Content -LiteralPath (Join-Path $folder 'notes.txt') -Encoding UTF8) {
        if ($line -match '^(\d{2}:\d{2}:\d{2})  #(\d{4})  (.*)$') {
            $key = $Matches[2]
            $safe = [Net.WebUtility]::HtmlEncode($Matches[3])
            $byFrame[$key] += "<p><time>$($Matches[1])</time> $safe</p>"
        }
    }
    $cards = foreach ($file in (Get-ChildItem -LiteralPath $folder -File -Filter '*.jpg' | Sort-Object Name)) {
        $key = $file.BaseName
        if ($key -cnotmatch '^[0-9]{4}$') { continue }
        "<article id='frame-$key'><a href='$key.jpg'><h2>#$key</h2><img alt='Quest screenshot $key' src='$key.jpg' loading='lazy'></a>$($byFrame[$key])</article>"
    }
    $stamp = $session.Folder.Substring(0, 8)
    $html = @"
<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Blockiverse · Quest walkthrough $stamp</title>
<style>
*{box-sizing:border-box}body{background:#10242a;color:#fff6e2;font:17px/1.45 system-ui;margin:clamp(14px,3vw,50px)}
header,main{max-width:1480px;margin:auto}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(440px,100%),1fr));gap:20px}
h1{margin:0;font:600 clamp(28px,4vw,48px) Georgia}article{padding:16px;border-radius:16px;background:#18373d;min-width:0}
article:target,article:focus-within{outline:3px solid #eebd68}h2{margin:0 0 12px;font-size:23px}a{color:#ffd687;text-decoration:none}
time,header p{color:#abdad2}time{font:15px monospace;margin-right:.5em}img{width:100%;display:block;border-radius:6px}
article p{overflow-wrap:anywhere;margin:.7em 0 0}
</style>
<header><h1>Quest walkthrough</h1><p>$label · $stamp · Select a frame to see it at full size.</p></header>
<main>$($cards -join [Environment]::NewLine)</main></html>
"@
    Set-Content -LiteralPath (Join-Path $folder 'index.html') -Value $html -Encoding UTF8
}

if ($Action -eq 'Status') {
    [pscustomobject]@{
        PilotInFront = Test-PilotForeground
        Casting = Test-QuestCasting
        Session = Test-Path -LiteralPath $active
    }
    return
}
if ($Action -eq 'Start') {
    if (Test-Path -LiteralPath $active) { throw 'A walk is open. Stop it before starting another.' }
    Assert-PilotForeground
    if ($Cast -and (Test-QuestCasting)) { throw 'Another cast is running. Close that cast first or omit -Cast.' }
    $before = $null
    try {
        $before = @(Get-PilotBookmarks)
    } catch {
        Write-Warning 'The Quest screenshot folder is unavailable. Use Frame for live marks in this session.'
    }
    $name = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $folder = Join-Path $review $name
    $null = New-Item -Path $folder -ItemType Directory -Force
    $session = [pscustomobject]@{ Folder = $name; Cast = $Cast.IsPresent; SideBySide = $SideBySide.IsPresent }
    if ($null -ne $before) {
        $before | Set-Content -LiteralPath (Join-Path $folder 'seen.txt') -Encoding UTF8
        if (!$before.Count) { Set-Content -LiteralPath (Join-Path $folder 'seen.txt') -Value '' -Encoding UTF8 }
    }
    $session | ConvertTo-Json | Set-Content -LiteralPath $active -Encoding UTF8
    Add-WalkNote 'Walk started'
    if ($Cast) {
        Write-Output 'The PC mirror may include system menus. Stop before leaving the game.'
        try {
            Invoke-QuestTool @('casting','start')
        } catch {
            Write-Warning 'Casting did not confirm startup. Frame still works. Run Stop before leaving the game.'
        }
    }
    Write-Output "Walk folder $folder"
    return
}
if (!(Test-Path -LiteralPath $active)) { throw "Run Start in $label first." }
$session = Get-Content -LiteralPath $active -Raw | ConvertFrom-Json
if ($session.Folder -notmatch '^\d{8}-\d{6}-\d{3}$') { throw 'Invalid walk folder.' }
$folder = Join-Path $review $session.Folder
if ($Action -eq 'Stop') {
    if ($session.Cast -and (Test-QuestCasting)) { Invoke-QuestTool @('casting','stop') }
    Add-WalkNote 'Walk ended'
    Save-WalkIndex
    Move-Item -LiteralPath $active -Destination (Join-Path $folder 'session.json')
    Write-Output "Saved walk in $folder"
    return
}
if ($Action -eq 'Arms') {
    Assert-PilotForeground
    $lines = Invoke-QuestTool @('adb','logcat','--tag','Unity','--lines','600','--out-format','raw')
    $lines | Where-Object { $_ -match '^\[ArmCheck\] (left|right) joints=(True|False) bent=(True|False) assisted=(True|False)$' } |
        Select-Object -Last 4
    return
}
$frames = @(Get-ChildItem -LiteralPath $folder -Filter '*.jpg' -File | Where-Object { $_.Name -match '^\d{4}\.jpg$' } | Sort-Object Name)
$last = if ($frames.Count) { [int]$frames[-1].BaseName } else { 0 }
if ($Action -eq 'Sync') {
    $seenPath = Join-Path $folder 'seen.txt'
    if (!(Test-Path -LiteralPath $seenPath)) { throw 'No baseline for this walk. Use Frame instead.' }
    $seen = @(Get-Content -LiteralPath $seenPath)
    $entries = @(Get-PilotBookmarks | Where-Object { $_ -cnotin $seen } | Sort-Object -Unique)
    foreach ($entry in $entries) {
        if (++$last -gt 9999) { throw 'Start a new walk to add more frames.' }
        $to = Join-Path $folder ('{0:D4}.jpg' -f $last)
        $temp = Join-Path $folder ([Guid]::NewGuid().ToString('N') + '.jpg')
        try {
            $null = Invoke-QuestTool @('files','pull',"/sdcard/Oculus/Screenshots/$entry",$temp)
            $jpeg = [IO.File]::ReadAllBytes($temp)
            if ($jpeg.Length -lt 1024 -or $jpeg[0] -ne 255 -or $jpeg[1] -ne 216 -or
                $jpeg[-2] -ne 255 -or $jpeg[-1] -ne 217) {
                throw 'The Quest is still writing the screenshot. Try Sync again.'
            }
            Move-Item -LiteralPath $temp -Destination $to
        } finally {
            if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
        }
        Add-Content -LiteralPath $seenPath -Encoding UTF8 -Value $entry
        Add-WalkNote ('#{0:D4}  Quest bookmark {1}' -f $last,$entry.Substring($package.Length + 1,15))
        Write-Output $to
    }
    Save-WalkIndex
    if (!$entries.Count) { Write-Output 'No new pilot bookmarks.' }
    return
}
if ($Action -eq 'Frame') {
    Assert-PilotForeground
    if ($last -ge 9999) { throw 'Start a new session for more frames.' }
    $Number = $last + 1
    $dest = Join-Path $folder ('{0:D4}.jpg' -f $Number)
    $partial = Join-Path $folder (([Guid]::NewGuid().ToString('N')) + '.jpg')
    try {
        $null = Invoke-QuestTool @('capture','screenshot','--method','metacam','--width','1600','--height','1000','--output',$partial)
        Assert-PilotForeground
        if ((Get-Item -LiteralPath $partial).Length -lt 1024) { throw 'No usable image returned.' }
        Move-Item -LiteralPath $partial -Destination $dest
    } finally {
        if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial }
    }
    Write-Output $dest
} else {
    if (!$Number) { $Number = $last }
    if (!$Number -or !(Test-Path -LiteralPath (Join-Path $folder ('{0:D4}.jpg' -f $Number)))) { throw 'Pick an existing frame.' }
    if ([string]::IsNullOrWhiteSpace($Note)) { throw 'Supply -Note with the observed issue.' }
}
Add-WalkNote ('#{0:D4}  {1}' -f $Number,$Note)
Save-WalkIndex
