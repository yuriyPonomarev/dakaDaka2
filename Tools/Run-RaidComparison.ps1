[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d{8}-\d{6}-\d{3}$')][string]$BuildRun,
    [ValidateSet('ECS')][string]$First = 'ECS',
    [ValidateRange(1,6)][int]$Pairs = 1,
    [int]$Seed = 2043687868,
    [switch]$Video,
    [switch]$Look,
    [switch]$ArcherInput,
    [switch]$InventoryInput,
    [switch]$ImpactInput,
    [switch]$CryptStairs,
    [switch]$Effects,
    [switch]$Monsters,
    [ValidateSet('Archer','Mage','Widow','Axeman','Knight')][string]$MonsterRole,
    [switch]$DefaultEcs,
    [switch]$ReviewMirror,
    [switch]$TraceProcess,
    [switch]$TracePhases,
    [switch]$RoomCost,
    [switch]$ProfileSystems,
    [switch]$ThreadedGraphics,
    [switch]$GraphicsJobs,
    [switch]$PerformanceCores,
    [switch]$GamePriority,
    [switch]$NoCounters,
    [switch]$Soak,
    [switch]$Lifecycle,
    [switch]$ExtendedLifecycle,
    [switch]$TraceHeap,
    [switch]$TraceJobAlloc,
    [switch]$Descent,
    [ValidateRange(1,16)][int]$WorkerCount,
    [switch]$Single  # Compatibility with archived ECS-only commands.
)
$ErrorActionPreference = 'Stop'
if ($ImpactInput -and ($ArcherInput -or $InventoryInput -or $CryptStairs -or $Descent)) { throw "Run impact separately" }
if ($CryptStairs -and ($ArcherInput -or $InventoryInput)) { throw "Run crypt stairs separately" }
if ($ArcherInput -or $InventoryInput -or $CryptStairs -or $ImpactInput) {
    if ($Effects -or $Monsters -or $MonsterRole -or ($ArcherInput -and $InventoryInput)) { throw 'Input scenarios require separate graphics runs' }
    $Look = $true
}
$profileFile = if ($ArcherInput) { 'archer.json' } else { 'warrior.json' }
if ($Soak -and ($Video -or $Look -or $Effects -or $Monsters -or $MonsterRole)) { throw 'Soak requires timed play' }
if ($ExtendedLifecycle) { $Lifecycle = $true }
if ($TraceHeap -and !$Lifecycle) { throw 'Heap snapshots require -Lifecycle' }
if ($Descent -and ($Lifecycle -or $Soak -or $Look -or $Effects -or $Monsters -or $MonsterRole -or $TracePhases)) {
    throw 'Descent requires a separate run'
}
if ($Lifecycle -and ($Soak -or $Video -or $Look -or $Effects -or $Monsters -or $MonsterRole -or $TracePhases)) {
    throw 'Lifecycle cannot be combined with camera or timing modes'
}
if ($MonsterRole) { $Monsters = $true }
if ($Monsters -and ($Effects)) { throw 'Run the monster and effects samples separately' }
if ($Effects -or $Monsters) { $Look = $true }
if ($RoomCost -and ($Look -or $Soak -or $Lifecycle -or $Video -or $Descent -or $NoCounters)) {
    throw 'RoomCost requires the unmodified timed route and counters'
}
$root = git rev-parse --show-toplevel
if ($LASTEXITCODE -ne 0 -or $root -ne 'C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff' -or
    [IO.Path]::GetFullPath($root) -ne (Get-Location).ProviderPath) { throw 'Unexpected development root' }
. "$PSScriptRoot/MirrorGuard.ps1"
. "$PSScriptRoot/VerificationAudio.ps1"
if ($GraphicsJobs -and $ThreadedGraphics) { throw 'Choose only one graphics threading mode' }
$performanceMask = 0L
if ($PerformanceCores) {
    . "$PSScriptRoot/Play-Performance.ps1"
    $performanceMask = Get-DakaPerformanceMask
    if (!$performanceMask) { throw 'No separate performance cores available for this comparison' }
}
$run = Get-Content -Raw -LiteralPath "$root/Logs/runs/$BuildRun/run.json" | ConvertFrom-Json
$mirror = Resolve-TestMirror (Join-Path $root '../DakaDaka_ci')
if (!$run.passed -or $run.stamp -ne $BuildRun -or $run.mirror -ine $mirror -or ($run.release -and !$run.raidSample) -or !$run.build) { throw 'Expected a successful Development or instrumented Release build on the CI mirror' }
if ($ProfileSystems) {
    if ($run.release -or $Look -or $Descent -or $Lifecycle -or $Soak -or $Video -or $RoomCost) {
        throw 'System markers require a timed Development sample'
    }
    $TracePhases = $true
}
if ($TraceHeap -and $run.release) { throw 'Heap snapshots require a Development Player' }
$exe = [IO.Path]::GetFullPath($run.build)
if (!$exe.StartsWith([IO.Path]::GetFullPath("$root/Builds/"),[StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetFileName($exe) -ne 'EmberdelveNet.exe') { throw 'Expected a local playable build' }
Assert-NoRunnerLink $exe
if ($run.release) {
    $hooks = Join-Path (Split-Path -Parent $exe) 'EmberdelveNet_Data/RuntimeInitializeOnLoads.json'
    $entry = (Get-Content -Raw -LiteralPath $hooks | ConvertFrom-Json).root | Where-Object {
        $_.assemblyName -in @('Emberdelve.App', 'Emberdelve.Review') -and
        $_.nameSpace -eq 'Emberdelve.Review' -and $_.className -eq 'RaidPlayerSample' -and $_.methodName -eq 'StartReview'
    }
    if (!$entry) { throw 'Missing instrumentation in the release build' }
}
if ($ReviewMirror) {
    $review = Get-MirrorPool | Where-Object { $_.Ready -and $_.Purpose -eq 'review' } | Select-Object -First 1
    if (!$review) { throw 'No registered review mirror available' }
    $mirror = Resolve-TestMirror $review.Path
}
$mutex = Get-MirrorMutexName $mirror
$lease = Enter-MirrorRun $mutex
try {
    Write-MirrorOwner $mutex 'Standalone graphics comparison'
    Assert-MirrorIdle $mirror
    $dir = Resolve-VerificationOutput (Join-Path $mirror ('Logs/acceptance/comparison-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))) $mirror
    New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
    Write-Output $dir
    if ($ReviewMirror) {
        # Execute the identical packaged payload outside the development sync folder.
        # Only the CI mirror builds players. Copy no user saves, launchers or debug reports.
        $source = Split-Path -Parent $exe
        $target = Join-Path $mirror ('Builds/Playable/'+(Split-Path -Leaf $dir))
        Assert-NoRunnerLink $target
        New-Item -ItemType Directory -Path $target -ErrorAction Stop | Out-Null
        foreach ($part in @('EmberdelveNet.exe','UnityCrashHandler64.exe','UnityPlayer.dll','DirectML.dll','D3D12','MonoBleedingEdge','EmberdelveNet_Data')) {
            $inputPath = Join-Path $source $part
            if (!(Test-Path -LiteralPath $inputPath)) { continue }
            Assert-NoRunnerLink $inputPath
            if (Test-Path -LiteralPath $inputPath -PathType Container) {
                if (Get-ChildItem -LiteralPath $inputPath -Recurse -Force | Where-Object { $_.LinkType -in 'Junction','SymbolicLink' } | Select-Object -First 1) {
                    throw "Linked player content in $part"
                }
            }
            Copy-Item -LiteralPath $inputPath -Destination $target -Recurse -ErrorAction Stop
        }
        $exe = Join-Path $target 'EmberdelveNet.exe'
    }
    # One isolated ECS profile per iteration. Earlier A/B captures live with the baseline build.
    $order = @($First)
    for ($i=1; $i -le $Pairs; $i++) {
        foreach ($mode in $order) {
            $name = "$mode-$i"
            $profile = Join-Path $dir $name
            $log = Join-Path $dir "$name.log"
            New-Item -ItemType Directory -Path $profile -ErrorAction Stop | Out-Null
            $options = @('-batchmode','-force-d3d11','-screen-fullscreen','0','-screen-width','1920','-screen-height','1080',
                '-ember-sample-raid','--ember-profile-dir',('"'+$profile+'"'),'-emberdelveRaidSeed',([string]([int64]$Seed -band 4294967295L)),'-logFile',('"'+$log+'"'))
            $options += @(Get-VerificationAudioArguments)
            if (!$DefaultEcs) { $options += '-ember-ecs-raid' }
            if ($ThreadedGraphics) { $options += '-force-gfx-mt' }
            if ($GraphicsJobs) { $options += @('-force-gfx-jobs','legacy') }
            if ($Soak) { $options += '-ember-sample-soak' }
            if ($Descent) { $options += '-ember-sample-descent' }
            if ($Lifecycle) { $options += '-ember-sample-lifecycle' }
            if ($ExtendedLifecycle) { $options += '-ember-sample-extended' }
            if ($TraceHeap) { $options += '-ember-sample-heap' }
            if ($TraceJobAlloc) { $options += '-diag-job-temp-memory-leak-validation' }
            if ($NoCounters) { $options += '-ember-sample-no-counters' }
            if ($TracePhases) { $options += '-ember-sample-phases' }
            if ($RoomCost) { $options += '-ember-sample-room-cost' }
            if ($ProfileSystems) { $options += '-ember-sample-systems' }
            if ($WorkerCount) { $options += @('-job-worker-count',"$WorkerCount") }
            if ($Look) { $options += '-ember-sample-look' }
            if ($ArcherInput) { $options += '-ember-sample-archer-input' }
            if ($ImpactInput) { $options += '-ember-sample-impact-input' }
            if ($InventoryInput) { $options += '-ember-sample-inventory-input' }
            if ($CryptStairs) { $options += '-ember-sample-crypt-stairs' }
            if ($Effects) { $options += '-ember-sample-effects' }
            if ($Monsters) { $options += '-ember-sample-monsters' }
            if ($MonsterRole) { $options += @('-ember-sample-role',$MonsterRole) }
            if ($Video -and $i -eq 1) { $options += '-ember-sample-video' }
            $player = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $options -WindowStyle Hidden -PassThru
            try {
                # Match the optional interactive launcher on this child only.
                if ($GamePriority) {
                    $player.PriorityClass = [Diagnostics.ProcessPriorityClass]::AboveNormal
                    $player.Refresh()
                    if ($player.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::AboveNormal) {
                        throw 'Player scheduling change did not take effect'
                    }
                    Write-Output "$name priority $($player.PriorityClass)"
                }
                if ($performanceMask) {
                    Set-DakaPerformanceMask $player $performanceMask
                    if ($player.ProcessorAffinity.ToInt64() -ne $performanceMask) { throw 'Player CPU mask was not applied' }
                    Write-Output "$name CPU mask $performanceMask"
                }
                if ($TraceProcess) {
                    $mainThread = $player.Threads | Sort-Object StartTime | Select-Object -First 1
                    $main = $mainThread.Id
                    [IO.File]::WriteAllText("$dir/$name.pid","$($player.Id) $main")
                }
                $timeout = if ($ExtendedLifecycle) { 1390000 } elseif ($Lifecycle) { 490000 } elseif ($Soak) { 285000 } else { 185000 }
                if ($TraceProcess) {
                    # Sample only this child. A committed page and a live Unity object
                    # are different things, especially across a scene transition.
                    $clock = [Diagnostics.Stopwatch]::StartNew()
                    $samples = [Collections.Generic.List[string]]::new()
                    $samples.Add('utcTicks,elapsedMs,cpuMs,privateBytes,workingSet,handles,mainCpuMs')
                    try {
                        while (!$player.WaitForExit(500)) {
                            if ($clock.ElapsedMilliseconds -gt $timeout) { throw "$name timeout" }
                            try {
                                $player.Refresh()
                                $samples.Add((@([DateTime]::UtcNow.Ticks,$clock.ElapsedMilliseconds,
                                    [long]$player.TotalProcessorTime.TotalMilliseconds,$player.PrivateMemorySize64,
                                    $player.WorkingSet64,$player.HandleCount,[long]$mainThread.TotalProcessorTime.TotalMilliseconds) -join ','))
                            } catch {
                                if (!$player.HasExited) { throw }
                            }
                        }
                    } finally {
                        [IO.File]::WriteAllLines("$profile/process.csv",$samples)
                        $mainThread.Dispose()
                    }
                } elseif (!$player.WaitForExit($timeout)) { throw "$name timeout" }
                $player.Refresh()
                # Unity can log an exception on every frame and still return exit code zero.
                $fault = Select-String -LiteralPath $log -Pattern '^[\w.]+Exception:|Cannot find TypeIndex|Error when processing.*AsyncLoadSceneJob' | Select-Object -First 1
                if ($fault) { throw "$name Player error at $log line $($fault.LineNumber): $($fault.Line)" }
                $evidence = if ($Descent) { "floors.csv" } elseif ($Lifecycle) { "lifecycle.csv" } elseif ($Look) { "shots.csv" } else { "frames.csv" }
                if ($player.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$profile/$evidence") -or
                    !(Test-Path -LiteralPath "$profile/$profileFile") -or
                    !(Select-String -Quiet -LiteralPath $log -SimpleMatch '[RaidSample] done=0')) { throw "$name failed, see $log" }
                $visits = if ($ExtendedLifecycle) { 30 } else { 10 }
                if ($Lifecycle -and @(Import-Csv -LiteralPath "$profile/$evidence").Count -ne $visits) { throw 'Incomplete lifecycle series' }
                if ($Descent) {
                    if ($Video -and !(Test-Path -LiteralPath "$profile/shots.csv")) { throw 'Missing floor capture' }
                    $transitions = Import-Csv -LiteralPath "$profile/$evidence"
                    foreach ($from in 1,2) {
                        $times = @($transitions | Where-Object { [int]$_.from -eq $from })
                        if ($times.Count -lt 2 -or [int]$times[0].clientFloor -ne $from -or
                            [int]$times[-1].clientFloor -ne ($from+1) -or $times[-1].serverMap -ne $times[-1].clientMap -or
                            $times[0].clientMap -eq $times[-1].clientMap) { throw "Incomplete descent from $from" }
                    }
                }
                if ($RoomCost -and !(Test-Path -LiteralPath "$profile/room-cost.csv")) {
                    throw 'Room-cost diagnostic missing from this Player'
                }
                if ($ProfileSystems -and !(Import-Csv -LiteralPath "$profile/systems.csv" | Select-Object -First 1)) {
                    throw 'No ECS markers recorded. Check the Development build and profiler configuration.'
                }
                Write-Output "$name OK"
            } finally {
                if (!$player.HasExited) { $player.Kill(); $player.WaitForExit() }
                $player.Dispose()
            }
        }
    }
} finally { Remove-MirrorOwner $mutex; Exit-MirrorRun $lease }
