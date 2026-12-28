[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d{8}-\d{6}-\d{3}$')][string]$BuildRun,
    [ValidateSet('Classic','ECS')][string]$First = 'Classic',
    [ValidateRange(1,6)][int]$Pairs = 1,
    [int]$Seed = 2043687868,
    [switch]$Video,
    [switch]$Look,
    [switch]$Effects,
    [switch]$Monsters,
    [ValidateSet('Archer','Mage','Widow','Axeman','Knight')][string]$MonsterRole,
    [switch]$Single
)
$ErrorActionPreference = 'Stop'
if ($MonsterRole) { $Monsters = $true }
if ($Monsters -and (!$Single -or $First -ne 'ECS' -or $Effects)) { throw 'Use -Monsters with -First ECS -Single' }
if ($Effects -or $Monsters) { $Look = $true }
$root = git rev-parse --show-toplevel
if ($LASTEXITCODE -ne 0 -or $root -ne 'C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff' -or
    [IO.Path]::GetFullPath($root) -ne (Get-Location).ProviderPath) { throw 'Unexpected development root' }
. "$PSScriptRoot/MirrorGuard.ps1"
. "$PSScriptRoot/VerificationAudio.ps1"
$run = Get-Content -Raw -LiteralPath "$root/Logs/runs/$BuildRun/run.json" | ConvertFrom-Json
$mirror = Resolve-TestMirror (Join-Path $root '../DakaDaka_ci')
if (!$run.passed -or $run.stamp -ne $BuildRun -or $run.mirror -ine $mirror -or ($run.release -and !$run.raidSample) -or !$run.build) { throw 'Expected a successful Development or instrumented Release build on the CI mirror' }
$exe = [IO.Path]::GetFullPath($run.build)
if (!$exe.StartsWith([IO.Path]::GetFullPath("$root/Builds/"),[StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetFileName($exe) -ne 'EmberdelveNet.exe') { throw 'Expected a local playable build' }
Assert-NoRunnerLink $exe
if ($run.release -and !(Test-Path -LiteralPath (Join-Path (Split-Path -Parent $exe) 'EmberdelveNet_Data/Managed/Emberdelve.Review.dll'))) {
    throw 'Missing instrumentation in the release build'
}
$mutex = Get-MirrorMutexName $mirror
$lease = Enter-MirrorRun $mutex
try {
    Write-MirrorOwner $mutex 'Standalone graphics comparison'
    Assert-MirrorIdle $mirror
    $dir = Resolve-VerificationOutput (Join-Path $mirror ('Logs/acceptance/comparison-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))) $mirror
    New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
    Write-Output $dir
    $order = @($First)
    if (!$Single) { if ($First -eq 'Classic') { $order += 'ECS' } else { $order += 'Classic' } }
    for ($i=1; $i -le $Pairs; $i++) {
        foreach ($mode in $order) {
            $name = "$mode-$i"
            $profile = Join-Path $dir $name
            $log = Join-Path $dir "$name.log"
            New-Item -ItemType Directory -Path $profile -ErrorAction Stop | Out-Null
            $options = @('-batchmode','-force-d3d11','-screen-fullscreen','0','-screen-width','1920','-screen-height','1080',
                '-ember-sample-raid','--ember-profile-dir',('"'+$profile+'"'),'-emberdelveRaidSeed',([string]([int64]$Seed -band 4294967295L)),'-logFile',('"'+$log+'"'))
            $options += @(Get-VerificationAudioArguments)
            if ($mode -eq 'ECS') { $options += '-ember-ecs-raid' }
            if ($Look) { $options += '-ember-sample-look' }
            if ($Effects) { $options += '-ember-sample-effects' }
            if ($Monsters) { $options += '-ember-sample-monsters' }
            if ($MonsterRole) { $options += @('-ember-sample-role',$MonsterRole) }
            if ($Video -and $i -eq 1) { $options += '-ember-sample-video' }
            $player = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $options -WindowStyle Hidden -PassThru
            try {
                if (!$player.WaitForExit(185000)) { throw "$name timeout" }
                $player.Refresh()
                $evidence = if ($Look) { "shots.csv" } else { "frames.csv" }
                if ($player.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$profile/$evidence") -or
                    !(Test-Path -LiteralPath "$profile/warrior.json") -or
                    !(Select-String -Quiet -LiteralPath $log -SimpleMatch '[RaidSample] done=0')) { throw "$name failed, see $log" }
                Write-Output "$name OK"
            } finally {
                if (!$player.HasExited) { $player.Kill(); $player.WaitForExit() }
                $player.Dispose()
            }
        }
    }
} finally { Remove-MirrorOwner $mutex; Exit-MirrorRun $lease }
