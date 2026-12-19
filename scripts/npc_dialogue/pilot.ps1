# Owner shortcut. No credentials or dialogue text on the command line.
[CmdletBinding()]
param(
    [ValidateSet('Status','Start','Run','Connect','Disconnect','Stop','Rehearse')]
    [string] $Action = 'Status',
    [ValidateSet('local_audio','local_voice','turn')]
    [string] $Mode = 'local_audio',
    [switch] $Install,
    [switch] $SideBySide,
    [ValidateSet('rehearsal','cast','spent','untrusted')]
    [string] $Case = 'rehearsal',
    [string] $Checkout = '.tmp\N'
)

$ErrorActionPreference = 'Stop'
$python = Join-Path $HOME '.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe'
if (-not (Test-Path -LiteralPath $python -PathType Leaf)) {
    $python = (Get-Command python.exe -CommandType Application -ErrorAction Stop).Source
}
if (-not $SideBySide -and $Action -in 'Connect','Disconnect') {
    throw 'The ordinary game is offline. Only -SideBySide supports private dialogue.'
}
if ($SideBySide -and $Action -notin 'Connect','Disconnect') {
    throw 'Use -SideBySide only for Connect and Disconnect.'
}
if ($Action -eq 'Rehearse') {
    if ($Install -or $PSBoundParameters.ContainsKey('Mode')) {
        throw 'A rehearsal runs without a provider or headset.'
    }
    $source = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
    $project = if ([IO.Path]::IsPathRooted($Checkout)) { $Checkout } else { Join-Path $source $Checkout }
    $project = (Resolve-Path -LiteralPath $project).Path
    $tag = 'Pilot' + $Case + (Get-Date -Format 'yyyyMMddHHmmssfff')
    $savedPath = $env:PATH
    $savedXr = $env:XR_RUNTIME_JSON
    $savedGraphics = $env:UNITY_PLAYMODE_NOGRAPHICS
    try {
        $env:PATH = (Split-Path -Parent $python) + ';' + $env:PATH
        if (-not $env:XR_RUNTIME_JSON) {
            $runtimes = @(Get-ChildItem -Path "$env:ProgramFiles\MetaXRSimulator\v*\meta_openxr_simulator.json" -File)
            if ($runtimes.Count -ne 1) { throw 'Set XR_RUNTIME_JSON to the Meta XR Simulator OpenXR runtime.' }
            $env:XR_RUNTIME_JSON = $runtimes[0].FullName
        }
        $env:UNITY_PLAYMODE_NOGRAPHICS = '0'
        unity pipeline editors
        if ($LASTEXITCODE) { throw 'Could not verify Unity editors.' }
        unity editors running
        if ($LASTEXITCODE) { throw 'Could not verify running editors.' }
        & $python -X utf8 -B (Join-Path $PSScriptRoot '..\unity\review\check_urp_resources.py') --source (Join-Path $project 'Assets\UniversalRenderPipelineGlobalSettings.asset')
        if ($LASTEXITCODE) { throw 'The rehearsal project needs a URP resource check.' }
        & $python -X utf8 -B (Join-Path $PSScriptRoot 'pilot_probe.py') --checkout $project --offline ($Case.ToLowerInvariant()) --stage-offline --tag $tag
        if ($LASTEXITCODE) { throw "Simulator rehearsal failed. Report identifier $tag" }
        Write-Output "Simulator rehearsal passed. Report identifier $tag"
    } finally {
        $env:PATH = $savedPath
        $env:XR_RUNTIME_JSON = $savedXr
        $env:UNITY_PLAYMODE_NOGRAPHICS = $savedGraphics
    }
    return
}

$arguments = @('-X', 'utf8', '-B', (Join-Path $PSScriptRoot 'pilot.py'), $Action.ToLowerInvariant(), '--mode', $Mode.ToLowerInvariant())
if ($Install) { $arguments += '--install' }
if ($SideBySide) { $arguments += '--side-by-side' }
& $python @arguments
if ($LASTEXITCODE -ne 0) { throw 'The private pilot command could not complete. See the message above.' }
