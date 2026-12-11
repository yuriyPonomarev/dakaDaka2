[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Mirror,
    [Parameter(Mandatory)][ValidatePattern('^\d{8}-\d{6}-\d{3}$')][string]$SyncedRun,
    [UInt64]$Seed,
    [ValidateSet('warrior','archer')][string]$Class = 'warrior',
    [ValidateRange(60,900)][int]$TimeoutSeconds = 300,
    [string]$UnityExe = 'C:\Program Files\Unity\Hub\Editor\6000.2.5f1\Editor\Unity.exe'
)

$ErrorActionPreference = 'Stop'

function Get-CameraReviewSha256([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try {
        $sha256 = [Security.Cryptography.SHA256]::Create()
        try { return [BitConverter]::ToString($sha256.ComputeHash($stream)).Replace('-', '') }
        finally { $sha256.Dispose() }
    } finally { $stream.Dispose() }
}

$main = (Get-Location).ProviderPath
$fixedSeed = $PSBoundParameters.ContainsKey('Seed')
if (!$fixedSeed -and $env:EMBERDELVE_RAID_SEED) { throw 'Clear EMBERDELVE_RAID_SEED for an entropy-seeded review.' }
. (Join-Path $PSScriptRoot '../MirrorGuard.ps1')
. (Join-Path $PSScriptRoot '../VerificationAudio.ps1')
$mirror = Resolve-TestMirror $Mirror
$configuredReview = Get-MirrorPool | Where-Object { $_.Path -ieq $mirror -and $_.Purpose -eq 'review' -and $_.Ready }
if (!$configuredReview) { throw 'Select an explicitly configured, ready review mirror.' }
if (!(Test-Path -LiteralPath $UnityExe -PathType Leaf)) { throw "Unity executable not found at $UnityExe" }

$mutexName = Get-MirrorMutexName $mirror
$lease = Enter-MirrorRun $mutexName
$editor = $null
$scriptCopied = $false
try {
    Write-MirrorOwner $mutexName 'RunBatchRaidCameraReview'
    Assert-MirrorIdle $mirror

    $prior = Join-Path $main ('Logs/runs/' + $SyncedRun)
    if (!(Test-Path -LiteralPath (Join-Path $prior 'sync.log') -PathType Leaf)) {
        throw 'SyncedRun must name a completed Run-All that synchronized this review mirror.'
    }
    $run = Get-Content -LiteralPath (Join-Path $prior 'run.json') -Raw | ConvertFrom-Json
    if (!$run.passed -or $run.stamp -ne $SyncedRun -or $run.mirror -ine $mirror) {
        throw 'SyncedRun must name a passing Run-All for the selected review mirror.'
    }
    $sourceHashes = [ordered]@{}
    foreach ($path in @(
        'ProjectSettings/ProjectVersion.txt',
        'Packages/packages-lock.json',
        'Assets/Emberdelve/Scenes/Lobby.unity',
        'Assets/Emberdelve/Scenes/Emberdelve_ModularCrypts.unity',
        'Assets/Emberdelve/Runtime/UI/LobbyController.cs',
        'Assets/Emberdelve/Runtime/Flow/RunDirector.cs',
        'Assets/Emberdelve/Runtime/Level/DungeonModuleSceneAssembler.cs',
        'Assets/Emberdelve/Runtime/Player/BodyFirstPersonView.cs'
    )) {
        $source = Get-CameraReviewSha256 (Join-Path $main $path)
        $copied = Get-CameraReviewSha256 (Join-Path $mirror $path)
        if ($source -ne $copied) { throw "Review mirror has a stale copy of $path. Synchronize it through Run-All." }
        $sourceHashes[$path] = $source
    }

    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $output = Resolve-VerificationOutput (Join-Path $mirror ('Logs/acceptance/batch-raid-camera/' + $stamp)) $mirror
    $profile = Join-Path $output 'profile'
    if (Test-Path -LiteralPath $output) { throw "Evidence directory already exists at $output" }
    New-Item -ItemType Directory -Path $profile -Force | Out-Null

    $sourceScript = Join-Path $PSScriptRoot 'BatchRaidCameraReview.cs'
    $mirrorScript = Join-Path $mirror 'Assets/Editor/BatchRaidCameraReview.cs'
    $mirrorMeta = $mirrorScript + '.meta'
    Assert-NoRunnerLink (Split-Path -Parent $mirrorScript)
    if ((Test-Path -LiteralPath $mirrorScript) -or (Test-Path -LiteralPath $mirrorMeta)) {
        throw "The mirror already contains $mirrorScript or its metadata."
    }
    New-Item -ItemType Directory -Path (Split-Path -Parent $mirrorScript) -Force | Out-Null
    Copy-Item -LiteralPath $sourceScript -Destination $mirrorScript
    $scriptCopied = $true

    $unityArgs = @('-batchmode', '-projectPath', ('"' + $mirror + '"'), '-executeMethod', 'BatchRaidCameraReview.Run',
        '-emberBatchRaidReviewMirror', ('"' + $mirror + '"'), '-emberBatchRaidReviewClass', $Class,
        '-emberBatchRaidReviewOutput', ('"' + $output + '"'), '--ember-profile-dir', ('"' + $profile + '"'),
        '-logFile', ('"' + (Join-Path $output 'editor.log') + '"'))
    $audioArgs = @(Get-VerificationAudioArguments)
    $unityArgs += $audioArgs
    $requestedSeed = 'entropy'
    if ($fixedSeed) {
        $requestedSeed = $Seed.ToString([Globalization.CultureInfo]::InvariantCulture)
        $unityArgs += @('-emberdelveRaidSeed', $requestedSeed)
    }
    $launch = [ordered]@{
        mirror = $mirror; syncedRun = $SyncedRun; unityExecutable = $UnityExe; batchMode = $true
        windowStyle = 'Hidden'; graphics = $true; profile = $profile; requestedSeed = $requestedSeed
        audioArguments = $audioArgs; unityArguments = $unityArgs; playerClass = $Class; sourceHashes = $sourceHashes
        cameraScriptSha256 = Get-CameraReviewSha256 $sourceScript
    }
    $launch | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'launch.json') -Encoding UTF8
    Write-Output "Background camera evidence at $output"

    $editor = Start-Process -FilePath $UnityExe -ArgumentList $unityArgs -PassThru -WindowStyle Hidden
    $null = $editor.Handle
    $elapsed = [Diagnostics.Stopwatch]::StartNew()
    while (!$editor.WaitForExit(500)) {
        $editor.Refresh()
        if (!$editor.HasExited -and $editor.MainWindowHandle -ne [IntPtr]::Zero) {
            throw 'The batch Editor exposed a visible main window. The owned process will stop.'
        }
        if ($elapsed.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
            throw "Background camera capture timed out. Evidence retained at $output"
        }
    }
    $editor.Refresh()
    $resultPath = Join-Path $output 'result.txt'
    if ($editor.ExitCode -ne 0 -or !(Test-Path -LiteralPath $resultPath -PathType Leaf)) {
        throw "Background camera capture failed (Unity exit $($editor.ExitCode)). Evidence retained at $output"
    }
    $result = Get-Content -LiteralPath $resultPath -Raw
    $framesPath = Join-Path $output 'frames.json'
    if (!$result.StartsWith('PASS ') -or !(Test-Path -LiteralPath $framesPath -PathType Leaf)) {
        throw "Background camera evidence was incomplete at $output"
    }
    $frames = (Get-Content -LiteralPath $framesPath -Raw | ConvertFrom-Json).frames
    if ($frames.Count -ne 3) { throw "Expected three live camera frames at $output" }
    for ($i = 0; $i -lt $frames.Count; $i++) {
        $name = 'player-camera-{0:00}.png' -f ($i + 1)
        $pngPath = Join-Path $output $name
        if ($frames[$i].file -ne $name -or (Get-CameraReviewSha256 $pngPath) -ine $frames[$i].pngSha256) {
            throw "Camera frame failed evidence verification at $pngPath"
        }
    }
    Write-Output $result.Trim()
}
finally {
    try {
        if ($editor -and !$editor.HasExited) { $editor.Kill(); $editor.WaitForExit() }
        if ($editor) { $editor.Dispose() }
        if ($scriptCopied) {
            foreach ($path in @($mirrorScript, $mirrorMeta)) {
                if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
            }
        }
    } finally {
        Remove-MirrorOwner $mutexName
        Exit-MirrorRun $lease
    }
}
