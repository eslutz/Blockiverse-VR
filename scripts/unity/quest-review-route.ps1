# Start one synthetic measurement on the unattended, development-signed review app.
# Never stop a process, uninstall a package, collect screenshots or read another app.
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position=0)]
    [ValidateSet('Start','Read')]
    [string] $Action,
    [string] $AdbPath,
    # With -AdbPath, the serial of the one headset to use.
    [string] $Serial,
    [ValidateSet('review','comparison')]
    [string] $App = 'review',
    [switch] $ProfileStages,
    # Fixed views with one part of the picture removed at a time. See scripts/diagnostics/README.md.
    [switch] $Probe,
    # Night, weather, turning, digging, water and an open panel instead of the standard legs.
    [switch] $Scenarios,
    [switch] $ShadowComparison,
    [switch] $Integrated,
    [switch] $Workloads,
    [switch] $TraceGraphics,
    [ValidateSet('dry-walk','dry-sprint')] [string] $Pace,
    # Another world. The standard route is only comparable on 6401.
    [int] $Seed = 6401,
    # From how many chunks away two blocks are drawn as one. 0 keeps the game's own distance.
    [ValidateRange(0,1000)]
    [int] $CoarseChunks = 0,
    # Do not let the headset lower the resolution by itself.
    [switch] $FixedResolution,
    # Only the approved, time-limited desk run managed by quest-measure.sh.
    [switch] $PresenceOverridden
)

$ErrorActionPreference = 'Stop'
if ($Workloads -and ($Pace -or $Probe -or $Scenarios -or $ShadowComparison -or $Integrated -or $ProfileStages -or $TraceGraphics)) {
    throw 'Use Workloads only as a separate diagnostic.'
}
if ($TraceGraphics -and !($Scenarios -or $Integrated)) { throw 'Graphics tracing requires scenarios or integrated.' }
if ($PresenceOverridden -and (!$AdbPath -or !$Serial)) { throw 'Desk runs require an explicit USB device.' }
$presence = if ($PresenceOverridden) { 'overridden' } else { 'sensor' }
if ($AdbPath -and !$Serial) { throw 'Select the USB device with -Serial.' }
$package = if ($App -eq 'comparison') { 'dev.ericslutz.blockiversevr.comparison' } else { 'dev.ericslutz.blockiversevr.review' }
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../TestResults/Unity/ReviewRoute'))
if ($App -eq 'comparison') { $root = Join-Path $root 'Comparison' }
$active = Join-Path $root 'active.txt'
$target = @('-s', $Serial)
if ($Serial -and -not $AdbPath) { throw 'A serial needs -AdbPath.' }
if ($AdbPath) {
    $tool = Get-Item -LiteralPath $AdbPath -ErrorAction Stop
    if ($tool.PSIsContainer -or $tool.Name -ine 'adb.exe') { throw 'Choose the installed adb.exe binary.' }
    $AdbPath = $tool.FullName
    $devices = & $AdbPath @target devices -l
    $attached = @($devices | Where-Object { $_ -match '\S' -and $_ -notmatch '^List of devices attached' })
    if ($LASTEXITCODE -ne 0 -or $attached.Count -ne 1 -or $attached[0] -notmatch '^\S+\s+device(\s|$)' -or
        ($Serial -and ($attached[0] -split '\s+')[0] -cne $Serial)) {
        throw 'Exactly one authorized USB device is required.'
    }
    $usb = & $AdbPath @target get-state
    if ($LASTEXITCODE -ne 0 -or $usb -cne 'device') { throw 'The selected target is not available over USB.' }
}

function Invoke-ReviewShell {
    param([string[]] $Arguments)
    $result = if ($AdbPath) { & $AdbPath @target shell @Arguments } else { & hzdb shell @Arguments }
    if ($LASTEXITCODE -ne 0) { throw "Review device command failed ($LASTEXITCODE)." }
    ($result | Out-String).Trim()
}

function Invoke-Launch {
    # A headset can accept a launch and never answer. Stop waiting on the PC side after 45 seconds.
    param([string[]] $Arguments)
    if (-not $AdbPath) { return Invoke-ReviewShell $Arguments }
    $info = [Diagnostics.ProcessStartInfo]::new($AdbPath)
    $info.RedirectStandardOutput = $true
    $info.UseShellExecute = $false
    foreach ($argument in $target + 'shell' + $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($info)
    $read = $process.StandardOutput.ReadToEndAsync()
    if (-not $process.WaitForExit(45000)) { $process.Kill(); throw 'Launch timed out.' }
    if ($process.ExitCode -ne 0) { throw "Review device command failed ($($process.ExitCode))." }
    $read.Result.Trim()
}

if ($Action -eq 'Start') {
    if ($PresenceOverridden -and ((Invoke-ReviewShell @('dumpsys','vrpowermanager')) -notmatch 'Virtual proximity state: CLOSE')) {
        throw 'Desk presence is inactive.'
    }
    $state = Invoke-ReviewShell @("pidof $package || echo cold")
    if ($state -cne 'cold') { throw 'Review requires a cold start. The current session has been left alone.' }
    $resolved = Invoke-ReviewShell @('cmd','package','resolve-activity','--brief','-a','android.intent.action.MAIN',
        '-c','android.intent.category.LAUNCHER','-p',$package)
    $activity = ($resolved -split '\r?\n')[-1].Trim()
    if ($activity -cnotin "$package/com.unity3d.player.UnityPlayerActivity","$package/com.unity3d.player.UnityPlayerGameActivity") {
        throw 'The review launcher activity was not resolved.'
    }
    $run = [guid]::NewGuid().ToString('N')
    $null = New-Item -ItemType Directory -Force -Path $root
    $null = Invoke-ReviewShell @('run-as',$package,'mkdir','-p','files')
    $null = Invoke-ReviewShell @('run-as',$package,'touch','files/review-6401.once')
    $profile = if ($Pace) { $Pace } elseif ($Probe) { 'probe' } elseif ($Scenarios) { 'scenarios' } elseif ($ShadowComparison) { 'comparison' } elseif ($Integrated) { 'integrated' } elseif ($Workloads) { 'workloads' } elseif ($ProfileStages) { 'stages' } else { 'timing' }
    $extra = if ($Seed -ne 6401) { @('--es','blockiverse_review_seed',"$Seed") } else { @() }
    if ($CoarseChunks) { $extra += @('--es','blockiverse_review_coarse',"$CoarseChunks") }
    if ($FixedResolution) { $extra += @('--es','blockiverse_review_resolution','fixed') }
    if ($TraceGraphics) { $extra += @('--es','blockiverse_review_graphics','trace') }
    $response = Invoke-Launch (@('am','start','-W','-n',$activity,
        '--es','blockiverse_review_route','6401','--es','blockiverse_review_run',$run,'--es','blockiverse_review_profile',$profile,
        '--es','blockiverse_review_presence',$presence) + $extra)
    if ($response -notmatch '(?m)^Status:\s+ok\s*$' -or $response -match 'Error:|Warning: Activity not started') {
        throw 'Review startup was not confirmed.'
    }
    Set-Content -LiteralPath $active -Value $run -Encoding ASCII
    return [pscustomobject]@{ Package=$package; Run=$run; Status='launched' }
}

$run = (Get-Content -Raw -LiteralPath $active).Trim()
if ($run -cnotmatch '^[a-f0-9]{32}$') { throw 'Invalid local run identifier.' }
$json = Invoke-ReviewShell @('run-as',$package,'cat','files/review-6401.json')
$receipt = $json | ConvertFrom-Json
if ([bool]$receipt.traceGraphics -ne $TraceGraphics.IsPresent) { throw 'Unexpected graphics trace mode.' }
if ($receipt.run -cne $run -or $receipt.package -cne $package -or $receipt.seed -ne $Seed) {
    throw 'The receipt is stale or belongs to another target.'
}
if ($receipt.startupPauses -gt 0 -or $receipt.status -ceq 'suspended during startup' -or
    $receipt.presenceOverridden -isnot [bool] -or $receipt.presenceOverridden -ne $PresenceOverridden.IsPresent) {
    throw 'Capture interrupted or unexpected presence mode. Do not resume or reuse the result.'
}
if ($receipt.status -ceq 'complete' -and ($Scenarios -or $Integrated)) {
    $expected = 'day-camp','night-camp','night-walk','rain-camp','storm-new-terrain','blizzard-camp','turn-heavy-view','digging','underwater','pack-open' |
        Where-Object { $_ -cne $receipt.skipped }
    if ($Integrated) {
        if ($receipt.skipped) { throw "Skipped scenario $($receipt.skipped)." }
        $expected = $expected[0..8] + @('lodge','shoreline','pack-open')
        foreach ($leg in $receipt.legs) {
            $length = if ($leg.name -in 'lodge','shoreline') { 30 } else { 45 }
            if ($leg.seconds -lt $length -or $leg.frames -lt 1 -or $leg.intervalMs.samples -ne $leg.frames) {
                throw "Incomplete scenario $($leg.name)."
            }
        }
    }
    if (($receipt.legs.name -join ',') -cne ($expected -join ',')) { throw 'Missing or reordered scenarios.' }
}
if ($receipt.status -ceq 'complete' -and $Pace) {
    if (($receipt.legs.name -join ',') -cne "cold-$Pace,return-$Pace,repeat-$Pace") { throw 'Missing pace segment.' }
    foreach ($leg in $receipt.legs) {
        if ($leg.seconds -lt 30 -or $leg.frames -lt 1 -or $leg.intervalMs.samples -ne $leg.frames) {
            throw "Incomplete pace segment $($leg.name)."
        }
    }
}
if ($receipt.status -ceq 'complete' -and $ShadowComparison) {
    if (($receipt.legs.name -join ',') -cne 'camp-hard,camp-soft,shore-soft,shore-hard' -or $receipt.automaticResolution) {
        throw 'Shadow comparison requires two ordered pairs with fixed resolution.'
    }
    foreach ($leg in $receipt.legs) {
        if ($leg.seconds -lt 12 -or $leg.frames -lt 1 -or $leg.intervalMs.samples -ne $leg.frames) {
            throw "Incomplete shadow segment $($leg.name)."
        }
    }
}
if ($receipt.status -ceq 'complete' -and $Workloads) {
    if (($receipt.legs.name -join ',') -cne 'dense-vegetation,active-drops,npc-navigation' -or !$receipt.profileStages) {
        throw 'Missing or reordered workload diagnostics.'
    }
    foreach ($leg in $receipt.legs) {
        if ($leg.seconds -lt 20 -or $leg.frames -lt 1 -or $leg.intervalMs.samples -ne $leg.frames -or $leg.emptyColumnFrames -ne 0) {
            throw "Incomplete workload $($leg.name)."
        }
    }
    if ($receipt.vegetationCells -lt 24 -or $receipt.peakAwakeDrops -lt 6 -or $receipt.dropWaves -lt 2 -or
        $receipt.awakeDropFrames -lt 1 -or $receipt.navigationSamples -lt 1 -or $receipt.decisions -lt 1 -or
        $receipt.searches -lt 1 -or $receipt.nodes -lt 1) {
        throw 'Missing workload activity evidence.'
    }
}
if ($receipt.status -ceq 'complete' -and -not $Workloads -and -not $Probe -and -not $Scenarios -and -not $Pace -and -not $ShadowComparison -and -not $Integrated) {
    $expected = 'spawn','camp','uphill','recovery','return','frontier-arrival','cold','cold-return','repeat','repeat-return','settle'
    if (($receipt.legs.name -join ',') -cne ($expected -join ',')) { throw 'Missing or reordered route segments.' }
    foreach ($leg in $receipt.legs) {
        $length = if ($leg.name -in 'recovery','frontier-arrival','settle') { 15 } else { 60 }
        if ($leg.seconds -lt $length -or $leg.frames -lt 1 -or $leg.intervalMs.samples -ne $leg.frames) {
            throw "Incomplete segment $($leg.name)."
        }
    }
}
$file = Join-Path $root "$run.json"
Set-Content -LiteralPath $file -Value $json -Encoding UTF8
if ($receipt.status -like 'failed:*') { throw "$($receipt.status) Evidence in $file." }
[pscustomobject]@{ Package=$package; Run=$run; Status=$receipt.status; Segments=$receipt.legs.Count; File=$file }
