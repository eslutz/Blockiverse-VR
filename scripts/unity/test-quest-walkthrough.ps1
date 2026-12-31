# Run in a new PowerShell process. All tool calls are local fixtures.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$scratch = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../TestResults/Unity'))
$fixture = Join-Path $scratch ('WalkTest-' + [Guid]::NewGuid().ToString('N'))
$scripts = Join-Path $fixture 'scripts/unity'
$walk = Join-Path $scripts 'quest-walkthrough.ps1'
$route = Join-Path $scripts 'quest-review-route.ps1'
$fixturePackage = 'dev.ericslutz.blockiversevr.review'
$processId = '6423'
$sample = '[Blockiverse][Performance] Performance sample fpsAvg=72.0 fpsMin=69.0 frameMs=13.89 chunks=151 triangles=999 queuedRebuilds=0'

function hzdb {
    $global:LASTEXITCODE = 0
    if (($args -join ' ') -cmatch '^shell am start -W -n dev\.ericslutz\.blockiversevr\.review/com\.unity3d\.player\.UnityPlayerActivity --es blockiverse_review_route 6401 --es blockiverse_review_run ([a-f0-9]{32}) --es blockiverse_review_profile (timing|stages|scenarios|workloads) --es blockiverse_review_presence (sensor|overridden)(?: --es blockiverse_review_seed (\d+))?$') {
        $receipt.run = $Matches[1]
        $receipt.profileStages = $Matches[2] -cin 'stages','workloads'
        $receipt.presenceOverridden = $Matches[3] -ceq 'overridden'
        $receipt.profile = $Matches[2]
        $receipt.seed = if ($Matches[4]) { [int]$Matches[4] } else { 6401 }
        return 'Status: ok'
    }
    switch -Exact ($args -join ' ') {
        "shell pidof $fixturePackage || echo cold" { return $routeProcess }
        "shell cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -p $fixturePackage" {
            return "$fixturePackage/$routeActivity"
        }
        "shell run-as $fixturePackage mkdir -p files" { return }
        "shell run-as $fixturePackage touch files/review-6401.once" { return }
        "shell run-as $fixturePackage cat files/review-6401.json" { return ($receipt | ConvertTo-Json -Compress -Depth 6) }
        '--json app foreground' { return (@{package=$fixturePackage} | ConvertTo-Json -Compress) }
        "shell pidof $fixturePackage" { return $processId }
        '--json casting status' { return '{"running":false}' }
        'files ls /sdcard/Oculus/Screenshots' { return }
        'adb logcat --pid 6423 --tag Unity --lines 600 --out-format raw' {
            return @('Other application data', $sample, '[ArmCheck] left joints=True bent=True detached=False')
        }
        default { throw "Unexpected command: $args" }
    }
}

function Assert-WalkRejected([scriptblock]$Call, [string]$Reason) {
    try { & $Call } catch {
        if ($_.Exception.Message -notlike $Reason) { throw }
        return
    }
    throw "Expected rejection matching $Reason"
}

try {
    $null = New-Item -ItemType Directory -Path $scripts -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'quest-walkthrough.ps1') -Destination $walk
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'quest-review-route.ps1') -Destination $route
    if ((Get-Command hzdb).CommandType -ne 'Function') { throw 'Missing test double.' }
    $routeProcess = '6423'
    Assert-WalkRejected { & $route Start } 'Review requires a cold start*'
    $routeProcess = 'cold'
    $routeActivity = 'UnexpectedActivity'
    Assert-WalkRejected { & $route Start } 'The review launcher*'
    $routeActivity = 'com.unity3d.player.UnityPlayerActivity'
    $receipt = @{ package=$fixturePackage; seed=6401; status='initializing'; legs=@() }
    $null = & $route Start -ProfileStages
    if (!$receipt.profileStages) { throw 'Profiler mode not set.' }
    if ($receipt.presenceOverridden) { throw 'Sensor override was declared without the switch.' }
    $priorRun = $receipt.run
    Assert-WalkRejected { & $route Start -PresenceOverridden } 'Desk runs require an explicit USB device*'
    Assert-WalkRejected { & $route Start -PresenceOverridden -AdbPath 'adb.exe' } 'Desk runs require an explicit USB device*'
    Assert-WalkRejected { & $route Start -PresenceOverridden -Serial 'fixture' } 'Desk runs require an explicit USB device*'
    Assert-WalkRejected { & $route Start -AdbPath 'adb.exe' } 'Select the USB device*'
    if ($receipt.run -cne $priorRun) { throw 'Unsafe invocation launched a route.' }
    $null = & $route Start -Scenarios -Seed 2718
    if ($receipt.profile -cne 'scenarios' -or $receipt.seed -ne 2718) { throw 'Scenarios or the other world not asked for.' }
    Assert-WalkRejected { & $route Read } 'The receipt is stale*'
    if ((& $route Read -Seed 2718).Status -cne 'initializing') { throw 'The other world was not read.' }
    $launch = & $route Start
    if ($receipt.seed -ne 6401 -or $receipt.profile -cne 'timing') { throw 'Scenarios leaked into the next run.' }
    if ($receipt.presenceOverridden) { throw 'Sensor override leaked into the next run.' }
    if ($receipt.profileStages) { throw 'Profiler mode leaked into timing run.' }
    if ((& $route Read).Status -cne 'initializing') { throw 'Missing route startup.' }
    $receipt.run = 'wrong'
    Assert-WalkRejected { & $route Read } 'The receipt is stale*'
    $receipt.run = $launch.Run
    $receipt.status = 'suspended during startup'
    Assert-WalkRejected { & $route Read } 'Capture interrupted*'
    $receipt.status = 'complete'
    $receipt.startupPauses = 1
    Assert-WalkRejected { & $route Read } 'Capture interrupted*'
    $receipt.startupPauses = 0
    $receipt.presenceOverridden = $true
    Assert-WalkRejected { & $route Read } 'Capture interrupted*'
    $receipt.presenceOverridden = 'false'
    Assert-WalkRejected { & $route Read } 'Capture interrupted*'
    $receipt.Remove('presenceOverridden')
    Assert-WalkRejected { & $route Read } 'Capture interrupted*'
    $receipt.presenceOverridden = $false
    Assert-WalkRejected { & $route Read } 'Missing or reordered*'
    $receipt.legs = @('spawn','camp','uphill','recovery','return','frontier-arrival','cold','cold-return','repeat','repeat-return','settle' |
        ForEach-Object { @{ name=$_; seconds=60; frames=4320; intervalMs=@{ samples=4320 } } })
    $receipt.legs[0].seconds = 3
    Assert-WalkRejected { & $route Read } 'Incomplete segment*'
    $receipt.legs[0].seconds = 60
    $receipt.legs[1].seconds = 59
    Assert-WalkRejected { & $route Read } 'Incomplete segment*'
    $receipt.legs[1].seconds = 60
    if ((& $route Read).Segments -ne 11) { throw 'Route collection failed.' }
    Assert-WalkRejected { & $route Start -Integrated -Workloads } 'Use Workloads only*'
    $null = & $route Start -Workloads
    if ($receipt.profile -cne 'workloads') { throw 'No workload profile.' }
    Assert-WalkRejected { & $route Read -Workloads } 'Missing or reordered workload*'
    $receipt.legs = @('dense-vegetation','active-drops','npc-navigation' |
        ForEach-Object { @{ name=$_; seconds=20; frames=1440; intervalMs=@{ samples=1440 }; emptyColumnFrames=0 } })
    Assert-WalkRejected { & $route Read -Workloads } 'Missing workload activity*'
    $receipt.vegetationCells = 64
    $receipt.peakAwakeDrops = 12
    $receipt.dropWaves = 23
    $receipt.awakeDropFrames = 883
    $receipt.navigationSamples = 100
    $receipt.decisions = 60
    $receipt.searches = 6
    $receipt.nodes = 26
    if ((& $route Read -Workloads).Segments -ne 3) { throw 'No workload diagnostics.' }
    $receipt.searches = 0
    Assert-WalkRejected { & $route Read -Workloads } 'Missing workload activity*'
    Assert-WalkRejected { & $walk Start } 'Open Blockiverse VR Alpha*'
    Assert-WalkRejected { & $walk Start -Review -SideBySide } 'Select only one*'
    Assert-WalkRejected { & $walk Start -Review -Cast } 'Use game-only*'
    $null = & $walk Start -Review
    $state = & $walk Status
    if (!$state.InFront -or $state.Package -cne $fixturePackage -or $state.ProcessId -ne 6423) {
        throw 'Wrong game selected.'
    }
    $timing = @(& $walk Timing)
    if ($timing.Count -ne 1 -or $timing[0] -cne $sample) { throw 'Unexpected telemetry.' }
    if ((& $walk Arms) -notmatch '^\[ArmCheck\] left ') { throw 'Missing arm diagnostics.' }
    Assert-WalkRejected { & $walk Timing -SideBySide } 'A different application*'
    $processId = '8120'
    Assert-WalkRejected { & $walk Timing } 'The application changed*'
    $fixturePackage = 'dev.ericslutz.blockiversevr.voicepilot'
    Assert-WalkRejected { & $walk Timing } 'Open Blockiverse Review*'
    $null = & $walk Stop
    $null = & $walk Start -SideBySide
    $null = & $walk Stop
    $fixturePackage = 'dev.ericslutz.blockiversevr'
    $null = & $walk Start
    $null = & $walk Stop
    Write-Output 'Walkthrough target, process and telemetry tests passed.'
} finally {
    $created = Get-Item -LiteralPath $fixture -ErrorAction SilentlyContinue
    if ($created -and $created.Parent.FullName -eq $scratch -and $created.Name -match '^WalkTest-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $created.FullName -Recurse -Force
    }
}
