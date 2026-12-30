# Replay the archived pre-rename Windows Release, under the same mirror lease as Run-All.
[CmdletBinding()]
param(
    [ValidateRange(1,12)][int]$Rounds = 2,
    [switch]$PilotOnly,
    [switch]$MovementOnly,
    [ValidateRange(0,86400)][int]$MirrorWaitSeconds = 1800
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'MirrorGuard.ps1')
$main = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
if ((Get-Location).Path -ne $main -or (git rev-parse --show-toplevel) -ne $main.Replace('\','/')) {
    throw 'Start in the development checkout'
}
$mirror = Resolve-TestMirror (Get-PrimaryMirror)
$archive = Join-Path $main 'Builds\EcsBaseline\step-01'
$manifest = Join-Path $main 'Logs\acceptance\ecs-01\step-01.sha256'
$players = Join-Path $mirror 'Builds\HarnessPlayers'
$stable = Join-Path $players 'net-final'
foreach ($path in @($archive,$manifest,$stable)) { Assert-NoRunnerLink $path }
if ((Get-FileHash -LiteralPath $manifest).Hash -ne '61B033A4C22E178397726FF75594B7A2835B9CDFA0C04247FA4E8956E7A05193') {
    throw 'Unexpected inventory for ecs/legacy-instrumented-20261227'
}
$inventory = @{}
foreach ($line in (Get-Content -LiteralPath $manifest -Encoding utf8)) {
    if ($line -notmatch '^([a-f0-9]{64})  (.+)$') { throw 'Malformed inventory' }
    $inventory.Add($Matches[2],$Matches[1])
}
function Test-ReleaseInventory([string]$Directory) {
    if (!(Test-Path -LiteralPath $Directory -PathType Container)) { return $false }
    $count = 0
    foreach ($item in (Get-ChildItem -LiteralPath $Directory -Force -Recurse)) {
        if ($item.LinkType -in 'Junction','SymbolicLink') { throw 'Linked payload refused' }
        if ($item.PSIsContainer) { continue }
        $relative = $item.FullName.Substring($Directory.Length + 1).Replace('\','/')
        if (!$inventory.ContainsKey($relative) -or (Get-FileHash -LiteralPath $item.FullName).Hash -ne $inventory[$relative]) {
            return $false
        }
        $count++
    }
    return $count -eq $inventory.Count
}
function Assert-ReleaseStopped {
    foreach ($p in (Get-Process -Name EmberdelveNet -ErrorAction SilentlyContinue)) {
        if (!$p.Path -or $p.Path -eq (Join-Path $stable 'EmberdelveNet.exe')) { throw 'Player still active' }
    }
}
function Publish-VerifiedRelease {
    Assert-ReleaseStopped
    if (Test-ReleaseInventory $stable) { return }
    if (!(Test-ReleaseInventory $archive)) { throw 'Archive is incomplete or changed' }
    # Keep the previous payload intact, just like EmberdelvePlayerBuildCache.
    $id = [Guid]::NewGuid().ToString('N')
    $next = Join-Path $players ('net-final.next-' + $id)
    $prior = Join-Path $players ('net-final.old-' + $id)
    foreach ($target in @($stable,$next,$prior)) {
        Assert-NoRunnerLink $target
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($target)) -ne $players) { throw 'Wrong player root' }
    }
    if ((Test-Path -LiteralPath $next) -or (Test-Path -LiteralPath $prior)) { throw 'Player path collision' }
    Copy-Item -LiteralPath $archive -Destination $next -Recurse -Force
    if (!(Test-ReleaseInventory $next)) { throw 'Release copy failed verification' }
    Assert-ReleaseStopped
    $existing = Test-Path -LiteralPath $stable
    if ($existing) { Rename-Item -LiteralPath $stable -NewName ([IO.Path]::GetFileName($prior)) }
    try { Rename-Item -LiteralPath $next -NewName 'net-final' }
    catch {
        if ($existing -and !(Test-Path -LiteralPath $stable)) { Rename-Item -LiteralPath $prior -NewName 'net-final' }
        throw
    }
    if (!(Test-ReleaseInventory $stable)) { throw 'Release changed during publish' }
}
$leaseName = Get-MirrorMutexName $mirror
$lease = Enter-MirrorRun $leaseName $MirrorWaitSeconds -WithFinalPlayer
try {
    Write-MirrorOwner $leaseName 'Run-EcsBaseline'
    Write-MirrorOwner (Get-FinalPlayerMutexName) 'Run-EcsBaseline'
    Assert-MirrorIdle $mirror
    $state = Join-Path $main 'Logs\local-testing\status.json'
    if ((Test-Path -LiteralPath $state) -and (Get-Content -Raw -LiteralPath $state | ConvertFrom-Json).state -eq 'running') {
        throw 'Another tester is running'
    }
    Publish-VerifiedRelease
    $out = Resolve-VerificationOutput ('Logs\acceptance\ecs-01\release-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) $mirror
    New-Item -ItemType Directory -Path $out | Out-Null
    Write-Output "Evidence: $out"
    $machine = [ordered]@{
        os = (Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version)
        cpu = (Get-CimInstance Win32_Processor).Name
        memoryBytes = (Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory
        gpu = (Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion)
        power = (powercfg /GETACTIVESCHEME)
        revision = (git rev-parse 'ecs/legacy-instrumented-20261227^{commit}')
        manifest = (Get-FileHash -LiteralPath $manifest).Hash
        unity = '6000.2.5f1'
        backend = 'Mono Windows x64 Release'
    }
    $machine | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'machine.json') -Encoding utf8
    $options = @('--rounds', $Rounds)
    if ($PilotOnly) { $options += '--pilot-only' }
    if ($MovementOnly) { $options += '--movement-only' }
    & python -B -u (Join-Path $PSScriptRoot 'Architecture\measure_legacy.py') $out @options
    if ($LASTEXITCODE -ne 0) { throw 'Release measurements incomplete. See the run folder.' }
} finally {
    Remove-MirrorOwner (Get-FinalPlayerMutexName)
    Remove-MirrorOwner $leaseName
    Exit-MirrorRun $lease
}
