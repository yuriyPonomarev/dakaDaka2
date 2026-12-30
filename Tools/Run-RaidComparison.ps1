[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d{8}-\d{6}-\d{3}$')][string]$BuildRun,
    [ValidateSet('ECS')][string]$First = 'ECS',
    [ValidateRange(1,6)][int]$Pairs = 1,
    [int]$Seed = 2043687868,
    [switch]$Video,
    [switch]$Smooth,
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
    [ValidateRange(0,86400)][int]$MirrorWaitSeconds = 1800,
    [switch]$TraceProcess,
    [switch]$MeasureServer,
    [switch]$ProcessPair,
    [switch]$WindowAudio,
    [switch]$TracePhases,
    [switch]$RoomCost,
    [switch]$ProfileSystems,
    [switch]$ThreadedGraphics,
    [switch]$GraphicsJobs,
    [switch]$PerformanceCores,
    [switch]$GamePriority,
    [switch]$DefaultScheduling,
    [switch]$NoCounters,
    [switch]$Soak,
    [switch]$Lifecycle,
    [switch]$ExtendedLifecycle,
    [ValidateRange(1,120)][int]$LifecycleVisits,
    [switch]$TraceHeap,
    [switch]$TraceJobAlloc,
    [switch]$Descent,
    [ValidateRange(1,16)][int]$WorkerCount,
    [switch]$Single  # Compatibility with archived ECS-only commands.
)
$ErrorActionPreference = 'Stop'
if ($ProcessPair -and ($PSBoundParameters.Keys | Where-Object { $_ -notin 'ProcessPair','BuildRun','ReviewMirror','MirrorWaitSeconds' })) {
    throw 'ProcessPair is an isolated server/client measurement. Use only BuildRun and optional mirror parameters.'
}
if ($ImpactInput -and ($ArcherInput -or $InventoryInput -or $CryptStairs -or $Descent)) { throw "Run impact separately" }
if ($CryptStairs -and ($ArcherInput -or $InventoryInput)) { throw "Run crypt stairs separately" }
if ($ArcherInput -or $InventoryInput -or $CryptStairs -or $ImpactInput) {
    if ($Effects -or $Monsters -or $MonsterRole -or ($ArcherInput -and $InventoryInput)) { throw 'Input scenarios require separate graphics runs' }
    $Look = $true
}
$profileFile = if ($ArcherInput) { 'archer.json' } else { 'warrior.json' }
if ($Smooth -and (!$Video -or !($Look -or $Effects -or $Monsters -or $MonsterRole -or $Descent) -or $ArcherInput -or $InventoryInput -or $ImpactInput -or $CryptStairs)) {
    throw 'Smooth 60 fps video needs -Video with -Look, -Effects, -Monsters or -Descent. Its frame timings are capped and must not be used as measurements'
}
if ($Soak -and ($Video -or $Look -or $Effects -or $Monsters -or $MonsterRole)) { throw 'Soak requires timed play' }
if ($LifecycleVisits -and $ExtendedLifecycle) { throw 'Choose one lifecycle length' }
if ($ExtendedLifecycle -or $LifecycleVisits) { $Lifecycle = $true }
$visits = if ($LifecycleVisits) { $LifecycleVisits } elseif ($ExtendedLifecycle) { 30 } else { 10 }
if ($TraceHeap -and !$Lifecycle) { throw 'Heap snapshots require -Lifecycle' }
if ($MeasureServer -and ($Lifecycle -or $Descent -or $Look -or $Video)) { throw 'Server timings require the normal raid route' }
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
# Development Players listen for a Unity profiler even in an offline -batchmode raid.
# Only launch them from the existing primary net-final path, under its own lease.
function Assert-RaidPlayerRules([string]$Path) {
    $policy = New-Object -ComObject HNetCfg.FwPolicy2
    foreach ($protocol in @('TCP','UDP')) {
        $rule = $policy.Rules.Item("DakaDaka-Harness-net-final-$protocol")
        $number = if ($protocol -eq 'TCP') { 6 } else { 17 }
        if (!$rule.Enabled -or $rule.ApplicationName -ine $Path -or $rule.Direction -ne 1 -or
            $rule.Action -ne 1 -or $rule.Protocol -ne $number -or $rule.Profiles -ne [int]::MaxValue -or
            $rule.RemoteAddresses -notin @('127.0.0.1','127.0.0.1/32','127.0.0.1/255.255.255.255')) {
            throw "Expected an enabled localhost-only $protocol rule for net-final"
        }
    }
}

function Assert-RaidPlayerIdle([string]$Path) {
    foreach ($p in (Get-Process -Name EmberdelveNet -ErrorAction SilentlyContinue)) {
        if (!$p.Path -or $p.Path -ieq $Path) { throw 'Refusing to replace an active test Player' }
    }
}

function Get-RaidPlayerFiles([string]$Source, [switch]$PackagedOnly) {
    $files = @{}
    foreach ($item in (Get-ChildItem -LiteralPath $Source -Force -Recurse)) {
        if ($item.LinkType -in 'Junction','SymbolicLink') { throw 'Linked player content refused' }
        if ($item.PSIsContainer) { continue }
        $relative = $item.FullName.Substring($Source.Length + 1)
        if ($PackagedOnly -and $relative -notmatch '^(EmberdelveNet\.exe|UnityCrashHandler64\.exe|UnityPlayer\.dll|DirectML(\.Debug)?\.dll|WinPixEventRuntime\.dll|(?:D3D12|MonoBleedingEdge|EmberdelveNet_Data)\\.+)$') { continue }
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            $inputFile = [IO.File]::OpenRead($item.FullName)
            try { $files[$relative] = [Convert]::ToBase64String($sha.ComputeHash($inputFile)) }
            finally { $inputFile.Dispose() }
        } finally { $sha.Dispose() }
    }
    return $files
}

function Test-RaidPlayerCopy([string]$Path, $Expected) {
    if (!(Test-Path -LiteralPath $Path -PathType Container)) { return $false }
    $actual = Get-RaidPlayerFiles $Path
    if ($actual.Count -ne $Expected.Count) { return $false }
    foreach ($file in $Expected.Keys) {
        if ($actual[$file] -cne $Expected[$file]) { return $false }
    }
    return $true
}

function Publish-RaidPlayer([string]$Source) {
    $players = Join-Path (Get-PrimaryMirror) 'Builds\HarnessPlayers'
    $stable = Join-Path $players 'net-final'
    $path = Join-Path $stable 'EmberdelveNet.exe'
    Assert-NoRunnerLink $path
    try { Assert-RaidPlayerRules $path }
    catch { throw "Player not started. Cannot verify local net-final rules. $($_.Exception.Message)" }
    Assert-RaidPlayerIdle $path
    $files = Get-RaidPlayerFiles $Source -PackagedOnly
    foreach ($required in 'EmberdelveNet.exe','UnityPlayer.dll','EmberdelveNet_Data\boot.config') {
        if (!$files.ContainsKey($required)) { throw "Missing $required in recorded build" }
    }
    if (Test-RaidPlayerCopy $stable $files) { return $path }

    # Never overlay a different build or remove an old payload. The harness rotates .old-*.
    $id = [Guid]::NewGuid().ToString('N')
    $next = Join-Path $players "net-final.next-$id"
    $old = Join-Path $players "net-final.old-$id"
    New-Item -ItemType Directory -Path $next -ErrorAction Stop | Out-Null
    foreach ($file in $files.Keys) {
        $to = Join-Path $next $file
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to)) | Out-Null
        [IO.File]::Copy((Join-Path $Source $file), $to)
    }
    if (!(Test-RaidPlayerCopy $next $files)) { throw 'Test Player copy differs from recorded build' }
    Assert-RaidPlayerIdle $path
    $existing = Test-Path -LiteralPath $stable
    if ($existing) { [IO.Directory]::Move($stable, $old) }
    try { [IO.Directory]::Move($next, $stable) }
    catch {
        if ($existing) { [IO.Directory]::Move($old, $stable) }
        throw
    }
    return $path
}

$run = Get-Content -Raw -LiteralPath "$root/Logs/runs/$BuildRun/run.json" | ConvertFrom-Json
$mirror = Resolve-TestMirror (Join-Path $root '../DakaDaka_ci')
if (!$run.passed -or $run.stamp -ne $BuildRun -or !$run.mirror -or ($run.release -and !$run.raidSample) -or !$run.build) { throw 'Expected a successful Development or instrumented Release build' }
# Validate the producer independently of the project used for evidence and the fixed firewall path.
$null = Resolve-PlayerBuildMirror $run.mirror
if ($WindowAudio) {
    if ((!$run.release -and !$TraceJobAlloc) -or $Look -or $Descent -or $Lifecycle -or $Video -or $RoomCost -or $ProfileSystems -or $Effects -or $Monsters -or $MonsterRole) {
        throw 'Isolated window requires an instrumented timed Release or a Development allocation trace'
    }
    . "$PSScriptRoot/ReviewWindow.ps1"
}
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
$source = Split-Path -Parent $exe
$boot = Join-Path $source 'EmberdelveNet_Data/boot.config'
Assert-NoRunnerLink $boot
$needsStablePlayer = $ProcessPair -or !$run.release -or (Select-String -LiteralPath $boot -Pattern '^\s*player-connection-mode\s*=' -Quiet)
if ($run.release -or $WindowAudio -or $ProcessPair) {
    $hooks = Join-Path (Split-Path -Parent $exe) 'EmberdelveNet_Data/RuntimeInitializeOnLoads.json'
    $entries = (Get-Content -Raw -LiteralPath $hooks | ConvertFrom-Json).root
    $entry = $entries | Where-Object {
        $_.assemblyName -in @('Emberdelve.App', 'Emberdelve.Review') -and
        $_.nameSpace -eq 'Emberdelve.Review' -and $_.className -eq 'RaidPlayerSample' -and $_.methodName -eq 'StartReview'
    }
    if ($ProcessPair -and !($entries | Where-Object {
        $_.nameSpace -eq 'Emberdelve.Review' -and $_.className -eq 'RaidProcessSample' -and $_.methodName -eq 'Arm'
    })) { throw 'Missing paired process measurement in this Player' }
    if (!$entry) { throw 'Missing raid instrumentation in the player build' }
    if ($WindowAudio -and !($entries | Where-Object {
        $_.assemblyName -eq $entry.assemblyName -and $_.nameSpace -eq $entry.nameSpace -and
        $_.className -eq $entry.className -and $_.methodName -eq 'MuteReviewLobby'
    })) { throw 'This Player lacks the isolated audio monitor' }
}
if ($ReviewMirror) {
    $review = Get-MirrorPool | Where-Object { $_.Ready -and $_.Purpose -eq 'review' } | Select-Object -First 1
    if (!$review) { throw 'No registered review mirror available' }
    $mirror = Resolve-TestMirror $review.Path
}
# -ReviewMirror uses the review project and the standalone payload only. The
# primary Editor can sync and run net-proof without touching either resource.
$mutex = Get-MirrorMutexName $mirror
$lease = Enter-MirrorRun $mutex $MirrorWaitSeconds -WithFinalPlayer:$needsStablePlayer
try {
    if ($needsStablePlayer) { Write-MirrorOwner (Get-FinalPlayerMutexName) 'Standalone test Player' }
    Write-MirrorOwner $mutex 'Standalone graphics comparison'
    Assert-MirrorIdle $mirror
    $dir = Resolve-VerificationOutput (Join-Path $mirror ('Logs/acceptance/comparison-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))) $mirror
    New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
    Write-Output $dir
    if ($needsStablePlayer) {
        $exe = Publish-RaidPlayer $source
        [IO.File]::WriteAllLines((Join-Path $dir 'player.txt'), @($BuildRun, $source, $exe))
    } elseif ($ReviewMirror) {
        # Execute the identical packaged payload outside the development sync folder.
        # Copy no user saves, launchers or debug reports.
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
    if ($ProcessPair) {
        . "$PSScriptRoot/RaidProcessPair.ps1"
        Invoke-RaidProcessPair -PlayerPath $exe -OutputPath $dir
        return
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
            if ($WindowAudio) {
                $options = @($options | Where-Object { $_ -ne '-batchmode' })
                $options += @('-ember-window-audio', (Get-VerificationAudioArguments -EnableAudio))
            } else { $options += @(Get-VerificationAudioArguments) }
            if (!$DefaultEcs) { $options += '-ember-ecs-raid' }
            if ($ThreadedGraphics) { $options += '-force-gfx-mt' }
            if ($GraphicsJobs) { $options += @('-force-gfx-jobs','legacy') }
            if ($MeasureServer) { $options += '-ember-sample-server' }
            if ($Soak) { $options += '-ember-sample-soak' }
            if ($Descent) { $options += '-ember-sample-descent' }
            if ($Lifecycle) { $options += '-ember-sample-lifecycle' }
            if ($ExtendedLifecycle) { $options += '-ember-sample-extended' }
            if ($LifecycleVisits) { $options += @('-ember-sample-visits',"$visits") }
            if ($TraceHeap) { $options += '-ember-sample-heap' }
            if ($TraceJobAlloc) { $options += '-diag-job-temp-memory-leak-validation' }
            if ($NoCounters) { $options += '-ember-sample-no-counters' }
            if ($TracePhases) { $options += '-ember-sample-phases' }
            if ($RoomCost) { $options += '-ember-sample-room-cost' }
            if ($ProfileSystems) { $options += '-ember-sample-systems' }
            if ($DefaultScheduling) { $options += '-ember-default-scheduling' }
            if ($WorkerCount) { $options += @('-job-worker-count',"$WorkerCount") }
            if ($Look) { $options += '-ember-sample-look' }
            if ($ArcherInput) { $options += '-ember-sample-archer-input' }
            if ($ImpactInput) { $options += '-ember-sample-impact-input' }
            if ($InventoryInput) { $options += '-ember-sample-inventory-input' }
            if ($CryptStairs) { $options += '-ember-sample-crypt-stairs' }
            if ($Effects) { $options += '-ember-sample-effects' }
            if ($Monsters) { $options += '-ember-sample-monsters' }
            if ($MonsterRole) { $options += @('-ember-sample-role',$MonsterRole) }
            if ($Video -and $i -eq 1) {
                $options += '-ember-sample-video'
                if ($Smooth) { $options += '-ember-sample-smooth' }
            }
            $player = if ($WindowAudio) {
                Start-RaidWindow -Path $exe -Options $options
            } else {
                Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $options -WindowStyle Hidden -PassThru
            }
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
                    # Startup workers can disappear between enumeration and StartTime.
                    # Read each time once. Sorting live ProcessThread properties can kill a valid run.
                    $mainThread = $null
                    $earliest = [DateTime]::MaxValue
                    foreach ($thread in $player.Threads) {
                        try { $started = $thread.StartTime }
                        catch {
                            $cause = $_.Exception.GetBaseException()
                            if ($cause -is [InvalidOperationException] -or $cause -is [ComponentModel.Win32Exception]) { continue }
                            throw
                        }
                        if ($started -and $started -lt $earliest) {
                            $mainThread = $thread
                            $earliest = $started
                        }
                    }
                    if (!$mainThread) { throw "No live main thread for $name" }
                    $main = $mainThread.Id
                    [IO.File]::WriteAllText("$dir/$name.pid","$($player.Id) $main")
                }
                $timeout = if ($Lifecycle) { 40000 + 45000 * $visits } elseif ($Soak) { 285000 } else { 185000 }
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
                    !(Select-String -Quiet -LiteralPath $log -SimpleMatch '[RaidSample] done=0')) { throw "$name failed (exit $($player.ExitCode)), see $log" }
                # Unity writes allocator diagnostics even after done=0, during process exit.
                if ($TraceJobAlloc -or $Soak -or $Lifecycle) {
                    $leak = Select-String -LiteralPath $log -Pattern 'Internal: .*JobTempAlloc|Internal: deleting an allocation that is older than its permitted lifetime' | Select-Object -First 1
                    if ($leak) { throw "$name temporary allocation at $log line $($leak.LineNumber): $($leak.Line)" }
                }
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
                if ($WindowAudio -and !(Select-String -Quiet -LiteralPath $log -Pattern 'audioBlocks=[1-9]\d* signalBlocks=[1-9]\d* backbuffer=True automatic=True')) {
                    throw 'Missing frame or mixer evidence for the isolated window'
                }
                if ($MeasureServer -and !(Test-Path -LiteralPath "$profile/server.csv")) { throw 'Missing server tick data' }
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
} finally {
    if ($needsStablePlayer) { Remove-MirrorOwner (Get-FinalPlayerMutexName) }
    Remove-MirrorOwner $mutex
    Exit-MirrorRun $lease
}
