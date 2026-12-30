# Compare two offline Windows Release builds without changing either payload.
# Includes process startup. No graphics, network roles, raid or disk cache flush.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^\d{8}-\d{6}-\d{3}$')][string]$Before,
    [Parameter(Mandatory=$true)][ValidatePattern('^\d{8}-\d{6}-\d{3}$')][string]$After
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'MirrorGuard.ps1')
. (Join-Path $PSScriptRoot 'VerificationAudio.ps1')
$main = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
if ((Get-Location).Path -ne $main -or (git rev-parse --show-toplevel) -ne $main.Replace('\','/')) {
    throw 'Start in the development checkout'
}
if ($Before -eq $After) { throw 'Expected two different runs' }
$origins = @{}
foreach ($stamp in $Before, $After) {
    $record = Get-Content -Raw -LiteralPath "$main\Logs\runs\$stamp\run.json" | ConvertFrom-Json
    if (!$record.mirror) { throw 'Missing build mirror' }
    $origins[$stamp] = Resolve-PlayerBuildMirror $record.mirror
}
function Get-OfflineBuild([string]$stamp) {
    $mirror = $origins[$stamp]
    $record = Get-Content -Raw -LiteralPath "$main\Logs\runs\$stamp\run.json" | ConvertFrom-Json
    $relative = "Builds\Playable\$stamp"
    $source = Join-Path $main $relative
    $player = Join-Path $mirror $relative
    $exe = Join-Path $player 'EmberdelveNet.exe'
    if (!$record.passed -or !$record.release -or $record.stamp -ne $stamp -or
        $record.mirror -ne $mirror -or $record.build -ne "$source\EmberdelveNet.exe") {
        throw 'Expected a successful Windows Release from Run-All on its recorded build mirror'
    }
    foreach ($path in @($source,$player,$exe)) { Assert-NoRunnerLink $path }
    $bytes = 0L
    foreach ($item in (Get-ChildItem -LiteralPath $player -Recurse -Force)) {
        if ($item.LinkType -in 'Junction','SymbolicLink') { throw 'Linked payload refused' }
        if ($item.PSIsContainer) { continue }
        $file = $item.FullName.Substring($player.Length + 1)
        if ($file -match 'DoNotShip') { continue }
        $copy = Join-Path $source $file
        if ((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $item.FullName).Hash) {
            throw "Build mismatch: $file"
        }
        $bytes += $item.Length
    }
    return @{exe=$exe; bytes=$bytes; stamp=$stamp}
}
function Measure-Lobby([string]$label, [int]$iteration, $build) {
    $log = Join-Path $out "$label-$iteration.log"
    $params = '-batchmode -nographics ' + (Get-VerificationAudioArguments) + ' -logFile "' + $log + '"'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $child = Start-Process -FilePath $build.exe -ArgumentList $params -WorkingDirectory (Split-Path $build.exe) -PassThru -WindowStyle Hidden
    try {
        $ready = $false
        while (!$child.HasExited -and $clock.Elapsed.TotalSeconds -lt 90) {
            if (Test-Path -LiteralPath $log) {
                $stream = [IO.File]::Open($log,'Open','Read','ReadWrite')
                $reader = [IO.StreamReader]::new($stream)
                try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
                if ($text.Contains('[Emberdelve][Lobby] ready classes=')) {
                    $ready = $true
                    break
                }
            }
            Start-Sleep -Milliseconds 5
        }
        $clock.Stop()
        if (!$ready -or $text -match 'Exception:|Crash!!!') { throw "Lobby failed: $log" }
        [PSCustomObject]@{phase=$label; run=$build.stamp; iteration=$iteration; warmup=($iteration -eq 0);
            elapsedMs=[math]::Round($clock.Elapsed.TotalMilliseconds,2); bytes=$build.bytes}
    } finally {
        # The offline Release has no review bridge or quit-file listener. Only stop our probe.
        if (!$child.HasExited) { $child.Kill(); if (!$child.WaitForExit(15000)) { throw 'Probe still running' } }
        $child.Dispose()
    }
}
# Lock both recorded projects in the same order even if the caller swaps Before/After.
$leases = @{}
try {
    foreach ($project in ($origins.Values | Sort-Object -Unique)) {
        $name = Get-MirrorMutexName $project
        $leases[$name] = Enter-MirrorRun $name 1800
        Write-MirrorOwner $name 'Measure-EcsStartup'
        Assert-MirrorIdle $project
    }
    $out = Resolve-VerificationOutput ('Logs\acceptance\ecs-02\startup-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) $origins[$Before]
    New-Item -ItemType Directory -Path $out | Out-Null
    $builds = @{before=(Get-OfflineBuild $Before); after=(Get-OfflineBuild $After)}
    $rows = foreach ($iteration in 0..3) {
        $order = if ($iteration % 2) { 'after','before' } else { 'before','after' }
        foreach ($label in $order) { Measure-Lobby $label $iteration $builds[$label] }
    }
    $rows | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'startup.json') -Encoding utf8
    $rows | Format-Table
    Write-Output $out
} finally {
    foreach ($name in $leases.Keys) {
        Remove-MirrorOwner $name
        Exit-MirrorRun $leases[$name]
    }
}
