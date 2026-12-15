# Windows PowerShell 5.1. Removes old verification artifacts by the retention rules in AGENTS.md "Verification artifacts"
# (owner decision, 15 Dec 2026: 0.13 GB were left free on C: under 172.6 GB of old player builds; ~440 GB of builds,
# recordings and logs had piled up). Dry run by default: lists what would go and its size. -Apply deletes.
#
#   -Main            the development checkout: Logs/runs older than -RunLogDays lose their *.log files; frame images
#                    (numbered sequences, see Test-Frame) older than -FrameDays go from Logs/acceptance and Logs/review;
#                    Builds/Playable keeps the newest -KeepPlayable builds.
#   -Mirror <path>   a test mirror (the primary DakaDaka_ci or one from Logs/local-testing/mirror-pool.json): files in its
#                    Logs older than -MirrorLogDays; Builds/HarnessPlayers keeps each profile and its newest previous payload;
#                    Builds/HarnessCache keeps the -KeepCache most recently used entries; Builds/Playable keeps -KeepPlayable;
#                    every Builds/<gate>/<stamp> proof folder keeps its newest -KeepProofs.
#   -Daily           skip a part already cleaned today (stamp files in Logs/local-testing/clean-artifacts).
#
# Never removed: a folder holding a file named KEEP (or KEEP.*) and everything under it; a file a document names by its
# path (Docs, Tasks, AGENTS.md, README.md); on a mirror also the results, not the numbered frames or project copies, of a
# Logs/acceptance or Logs/review run folder a document names (Test-DocNamed); Logs/local-testing and Logs/v2_assets;
# anything behind a junction or link (a folder that holds one is skipped whole). Run it for a mirror only while holding
# that mirror (Run-All does).
param(
    [switch]$Apply,
    [switch]$Main,
    [string]$Mirror,
    [switch]$Daily,
    [int]$RunLogDays = 14,
    [int]$FrameDays = 7,
    [int]$MirrorLogDays = 7,
    [int]$KeepCache = 10,
    [int]$KeepPlayable = 3,
    [int]$KeepProofs = 10,
    [int]$StaleHours = 24
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\')
$now = Get-Date
$script:freed = 0L; $script:count = 0; $script:failed = 0
$imageTypes = @('.png', '.jpg', '.jpeg', '.bmp', '.tga', '.exr')

function Format-GB([long]$Bytes) { return ('{0:N2} GB' -f ($Bytes / 1GB)) }

# When an item arrived: the later of its creation and its last write. A file unpacked or copied with its times keeps an old
# write time (a two-day-old folder of unpacked packages on ci2 read as weeks old).
function Get-Arrived([IO.FileSystemInfo]$Item) { if ($Item.CreationTime -gt $Item.LastWriteTime) { return $Item.CreationTime } return $Item.LastWriteTime }

function Test-Link([IO.FileSystemInfo]$Item) { return ($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 }

# Every file under a folder (no link followed); $null when the folder holds a link, so it is never deleted whole.
function Get-TreeFiles([string]$Dir) {
    $files = New-Object System.Collections.Generic.List[IO.FileInfo]
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push($Dir)
    while ($stack.Count -gt 0) {
        $d = New-Object IO.DirectoryInfo $stack.Pop()
        foreach ($e in $d.EnumerateFileSystemInfos()) {
            if (Test-Link $e) { return $null }
            if ($e -is [IO.DirectoryInfo]) { $stack.Push($e.FullName) } else { $files.Add($e) }
        }
    }
    return , $files
}

function Test-Kept([string]$Dir, [string]$Top) {
    for ($d = New-Object IO.DirectoryInfo $Dir; $null -ne $d -and $d.FullName.Length -ge $Top.Length; $d = $d.Parent) {
        if (@(Get-ChildItem -LiteralPath $d.FullName -File -Filter 'KEEP*' -ErrorAction SilentlyContinue |
              Where-Object { $_.BaseName -eq 'KEEP' }).Count -gt 0) { return $true }
    }
    return $false
}

function Remove-Dir([string]$Dir, [string]$Why) {
    $files = Get-TreeFiles $Dir
    if ($null -eq $files) { Write-Output ('SKIP (holds a link) ' + $Dir); return }
    $bytes = 0L; foreach ($f in $files) { $bytes += $f.Length }
    Write-Output ('{0} {1,10}  {2}  ({3})' -f $(if ($Apply) { 'DEL' } else { 'would' }), (Format-GB $bytes), $Dir, $Why)
    if ($Apply) {
        try { [IO.Directory]::Delete($Dir, $true) }
        catch { $script:failed++; Write-Output ('  FAILED: ' + $_.Exception.Message); return }
    }
    $script:freed += $bytes; $script:count++
}

function Remove-Files($Files, [string]$Why, [string]$Where) {
    $bytes = 0L; $n = 0
    foreach ($f in $Files) {
        if ($Apply) { try { $f.Delete() } catch { $script:failed++; continue } }
        $bytes += $f.Length; $n++
    }
    if ($n -gt 0) { Write-Output ('{0} {1,10}  {2} files in {3}  ({4})' -f $(if ($Apply) { 'DEL' } else { 'would' }), (Format-GB $bytes), $n, $Where, $Why) }
    $script:freed += $bytes; $script:count += $n
}

function Remove-EmptyDirs([string]$Dir) {
    if (!$Apply -or !(Test-Path -LiteralPath $Dir)) { return }
    $dirs = New-Object System.Collections.Generic.List[IO.DirectoryInfo]
    $stack = New-Object System.Collections.Generic.Stack[IO.DirectoryInfo]
    $stack.Push((New-Object IO.DirectoryInfo $Dir))
    while ($stack.Count -gt 0) {
        foreach ($d in $stack.Pop().EnumerateDirectories()) { if (!(Test-Link $d)) { $dirs.Add($d); $stack.Push($d) } }
    }
    foreach ($d in ($dirs | Sort-Object { $_.FullName.Length } -Descending)) {
        try { if (!$d.EnumerateFileSystemInfos().GetEnumerator().MoveNext()) { $d.Delete() } } catch { }
    }
}

# The entries of one folder (links left out), or $null when the folder holds a KEEP file.
function Get-Entries([string]$Dir) {
    $entries = New-Object System.Collections.Generic.List[IO.FileSystemInfo]
    foreach ($e in (New-Object IO.DirectoryInfo $Dir).EnumerateFileSystemInfos()) {
        if (Test-Link $e) { continue }
        if ($e -is [IO.FileInfo] -and [IO.Path]::GetFileNameWithoutExtension($e.Name) -eq 'KEEP') { return $null }
        $entries.Add($e)
    }
    return , $entries
}

function Get-DocFiles {
    $docs = @()
    # Filter by extension here: -Include with -LiteralPath lets binaries through (387 MB of zip, mp4 and png in Docs).
    foreach ($p in 'Docs', 'Tasks') { if (Test-Path -LiteralPath (Join-Path $root $p)) { $docs += @(Get-ChildItem -LiteralPath (Join-Path $root $p) -Recurse -File | Where-Object { $_.Extension -in '.md', '.txt', '.json', '.tsv' }) } }
    foreach ($p in 'AGENTS.md', 'README.md') { if (Test-Path -LiteralPath (Join-Path $root $p)) { $docs += Get-Item -LiteralPath (Join-Path $root $p) } }
    return , $docs
}

# Files that documents name by their path: kept even when they look like frames.
function Get-NamedFiles {
    $named = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($doc in (Get-DocFiles)) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($doc.FullName), '(?<![A-Za-z0-9_])Logs[/\\][^\s\)\]"''`<>|*?,;]+')) {
            try { [void]$named.Add([IO.Path]::GetFullPath((Join-Path $root ($m.Value -replace '/', '\'))).TrimEnd('\')) } catch { }
        }
    }
    return , $named
}

# What documents name on a mirror. Documents write mirror paths in many forms (D:/DakaDaka_mirrors/review/Logs/acceptance/x,
# DakaDaka_ci/Logs/x, or a run name after "names below are under review/Logs/acceptance"), so this collects every path-like
# token: Tails holds each token and each of its tails after a '/', Names each single name of ten or more characters.
# 15 Dec 2026: the first mirror cleaning deleted seven folders and files that documents still cited.
function Get-DocNames {
    $tails = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $names = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($doc in (Get-DocFiles)) {
        $text = [IO.File]::ReadAllText($doc.FullName).Replace('\', '/')
        foreach ($m in [regex]::Matches($text, '[A-Za-z0-9_.-]*/[A-Za-z0-9_./-]+|[A-Za-z0-9_-]*\d[A-Za-z0-9_.-]{8,}')) {
            $segs = New-Object System.Collections.Generic.List[string]
            foreach ($s in $m.Value.Split('/')) { $s = $s.TrimEnd('.'); if ($s) { $segs.Add($s) } }
            for ($i = 0; $i -lt $segs.Count; $i++) {
                [void]$tails.Add([string]::Join('/', $segs.GetRange($i, $segs.Count - $i)))
                if ($segs[$i].Length -ge 10) { [void]$names.Add($segs[$i]) }
            }
        }
    }
    return @{ Tails = $tails; Names = $names }
}

# A mirror log file a document names: by its path below Logs or below Logs/<area>; or by its run folder
# Logs/acceptance/<name> or Logs/review/<name>, whose results then stay while its numbered frames and project copies go.
$projectDirs = @('Assets', 'Library', 'Packages', 'ProjectSettings', 'UserSettings', 'upm_cache_root')
function Test-DocNamed([IO.FileInfo]$File, [string]$Logs, $Doc) {
    $segs = $File.FullName.Substring($Logs.Length).TrimStart('\').Split('\')
    if ($Doc.Tails.Contains($segs -join '/')) { return $true }
    if ($segs.Count -gt 1 -and $Doc.Tails.Contains($segs[1..($segs.Count - 1)] -join '/')) { return $true }
    if ($segs.Count -lt 3 -or $segs[0] -notin 'acceptance', 'review' -or $segs[1].Length -lt 10 -or !$Doc.Names.Contains($segs[1])) { return $false }
    if ($segs.Count -gt 3) { foreach ($s in $segs[2..($segs.Count - 2)]) { if ($projectDirs -contains $s) { return $false } } }
    if ($imageTypes -contains $File.Extension.ToLowerInvariant() -and $File.BaseName -match '\d{3,}$') { return $false }
    return $true
}

# A frame: an image whose name ends in three or more digits, in a folder that holds ten or more such images.
function Get-Frames([string]$Top, [int]$Days, $Named) {
    $cut = $now.AddDays(-$Days)
    $frames = New-Object System.Collections.Generic.List[IO.FileInfo]
    $stack = New-Object System.Collections.Generic.Stack[string]
    if (!(Test-Path -LiteralPath $Top)) { return , $frames }
    if (Test-Kept $Top $Top) { return , $frames }
    $stack.Push($Top)
    while ($stack.Count -gt 0) {
        $entries = Get-Entries $stack.Pop()
        if ($null -eq $entries) { continue }
        $seq = New-Object System.Collections.Generic.List[IO.FileInfo]
        foreach ($e in $entries) {
            if ($e -is [IO.DirectoryInfo]) { $stack.Push($e.FullName); continue }
            if ($imageTypes -contains $e.Extension.ToLowerInvariant() -and $e.BaseName -match '\d{3,}$') { $seq.Add($e) }
        }
        if ($seq.Count -lt 10) { continue }
        foreach ($f in $seq) { if ((Get-Arrived $f) -lt $cut -and !$Named.Contains($f.FullName)) { $frames.Add($f) } }
    }
    return , $frames
}

function Test-DoneToday([string]$Name) {
    if (!$Daily) { return $false }
    $file = Join-Path $root ('Logs\local-testing\clean-artifacts\' + ($Name -replace '[^A-Za-z0-9_-]', '_') + '.stamp')
    if ((Test-Path -LiteralPath $file) -and (Get-Content -LiteralPath $file -Raw).Trim() -eq $now.ToString('yyyy-MM-dd')) { return $true }
    if ($Apply) {
        New-Item -ItemType Directory -Path (Split-Path -Parent $file) -Force | Out-Null
        [IO.File]::WriteAllText($file, $now.ToString('yyyy-MM-dd'))
    }
    return $false
}

function Clear-Playable([string]$Project) {
    $dir = Join-Path $Project 'Builds\Playable'
    if (!(Test-Path -LiteralPath $dir)) { return }
    $old = @(Get-ChildItem -LiteralPath $dir -Directory | Where-Object { !(Test-Link $_) } | Sort-Object Name -Descending | Select-Object -Skip $KeepPlayable)
    foreach ($d in $old) { if (!(Test-Kept $d.FullName $dir)) { Remove-Dir $d.FullName ('playable build beyond the newest ' + $KeepPlayable) } }
}

function Clear-MainCheckout {
    # Runners on two mirrors may both start the day's cleaning of the checkout: one does it.
    $mutex = [Threading.Mutex]::new($false, 'Local\DakaDaka-Clean-Main')
    $held = $false
    try { $held = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $held = $true }
    if (!$held) { $mutex.Dispose(); Write-Output 'CLEAN main: another cleaner is running'; return }
    try { Clear-MainCheckoutHeld } finally { $mutex.ReleaseMutex(); $mutex.Dispose() }
}

function Clear-MainCheckoutHeld {
    if (Test-DoneToday 'main') { Write-Output 'CLEAN main: already done today'; return }
    $named = Get-NamedFiles
    $runs = Join-Path $root 'Logs\runs'
    if (Test-Path -LiteralPath $runs) {
        $cut = $now.AddDays(-$RunLogDays)
        foreach ($run in @(Get-ChildItem -LiteralPath $runs -Directory | Where-Object { (Get-Arrived $_) -lt $cut -and !(Test-Link $_) })) {
            if (Test-Kept $run.FullName $runs) { continue }
            $files = Get-TreeFiles $run.FullName
            if ($null -eq $files) { continue }
            Remove-Files @($files | Where-Object { $_.Extension -ieq '.log' }) ('run older than ' + $RunLogDays + ' days: logs only, results stay') $run.FullName
        }
    }
    foreach ($p in 'Logs\acceptance', 'Logs\review') {
        $top = Join-Path $root $p
        $frames = Get-Frames $top $FrameDays $named
        foreach ($g in ($frames | Group-Object { $_.DirectoryName })) {
            Remove-Files $g.Group ('frames older than ' + $FrameDays + ' days') $g.Name
        }
        Remove-EmptyDirs $top
    }
    Clear-Playable $root
}

function Clear-MirrorBuilds([string]$Path) {
    $builds = Join-Path $Path 'Builds'
    if (!(Test-Path -LiteralPath $builds)) { return }
    $players = Join-Path $builds 'HarnessPlayers'
    if (Test-Path -LiteralPath $players) {
        $all = @(Get-ChildItem -LiteralPath $players -Directory | Where-Object { !(Test-Link $_) })
        foreach ($profile in @($all | Where-Object { $_.Name -notmatch '\.(old|next)-[0-9a-f]{32}$' })) {
            $previous = @($all | Where-Object { $_.Name -like ($profile.Name + '.old-*') } | Sort-Object LastWriteTime -Descending)
            foreach ($d in ($previous | Select-Object -Skip 1)) { Remove-Dir $d.FullName 'player payload older than the previous one' }
        }
        foreach ($d in @($all | Where-Object { $_.Name -match '\.next-[0-9a-f]{32}$' -and (Get-Arrived $_) -lt $now.AddHours(-$StaleHours) })) {
            Remove-Dir $d.FullName 'unfinished player payload'
        }
    }
    $cache = Join-Path $builds 'HarnessCache'
    if (Test-Path -LiteralPath $cache) {
        # The build cache touches an entry's manifest on every hit (EmberdelvePlayerBuildCache), so its time is its last use.
        $records = @(Get-ChildItem -LiteralPath $cache -File -Filter *.json | Where-Object { $_.BaseName -match '^[0-9a-f]{64}$' } | Sort-Object LastWriteTime -Descending)
        $kept = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        foreach ($r in ($records | Select-Object -First $KeepCache)) {
            try { [void]$kept.Add((Get-Content -LiteralPath $r.FullName -Raw | ConvertFrom-Json).payload) } catch { }
        }
        foreach ($r in ($records | Select-Object -Skip $KeepCache)) {
            $payload = $null
            try { $payload = (Get-Content -LiteralPath $r.FullName -Raw | ConvertFrom-Json).payload } catch { }
            if ($payload -and $kept.Contains($payload)) { continue }
            Write-Output ('{0} {1,10}  {2}  (cache entry beyond the {3} most recently used)' -f $(if ($Apply) { 'DEL' } else { 'would' }), (Format-GB $r.Length), $r.FullName, $KeepCache)
            if ($Apply) { try { $r.Delete() } catch { $script:failed++; continue } }
            $script:count++
            if ($payload -match '^[0-9a-f]{32}$' -and (Test-Path -LiteralPath (Join-Path $cache $payload))) { Remove-Dir (Join-Path $cache $payload) 'its payload' }
        }
        # Payloads no manifest names: builds that failed or changed their own inputs (NOT_STORED).
        $named = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        foreach ($r in @(Get-ChildItem -LiteralPath $cache -File -Filter *.json)) {
            try { [void]$named.Add((Get-Content -LiteralPath $r.FullName -Raw | ConvertFrom-Json).payload) } catch { }
        }
        foreach ($d in @(Get-ChildItem -LiteralPath $cache -Directory | Where-Object { $_.Name -match '^[0-9a-f]{32}$' -and !$named.Contains($_.Name) -and (Get-Arrived $_) -lt $now.AddHours(-$StaleHours) })) {
            Remove-Dir $d.FullName 'payload no cache entry names'
        }
        Remove-Files @(Get-ChildItem -LiteralPath $cache -File -Filter *.tmp | Where-Object { (Get-Arrived $_) -lt $now.AddHours(-$StaleHours) }) 'unfinished cache manifest' $cache
    }
    Clear-Playable $Path
    foreach ($gate in @(Get-ChildItem -LiteralPath $builds -Directory | Where-Object { $_.Name -notin 'HarnessPlayers', 'HarnessCache', 'Playable' -and !(Test-Link $_) })) {
        $proofs = @(Get-ChildItem -LiteralPath $gate.FullName -Directory | Where-Object { $_.Name -match '^\d{8}-\d{6}' -and !(Test-Link $_) } | Sort-Object Name -Descending)
        foreach ($d in ($proofs | Select-Object -Skip $KeepProofs)) {
            if (!(Test-Kept $d.FullName $builds)) { Remove-Dir $d.FullName ('gate proof folder beyond the newest ' + $KeepProofs) }
        }
    }
}

function Clear-MirrorLogs([string]$Path) {
    $logs = Join-Path $Path 'Logs'
    if (!(Test-Path -LiteralPath $logs)) { return }
    $cut = $now.AddDays(-$MirrorLogDays)
    $doc = Get-DocNames
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push($logs)
    $old = New-Object System.Collections.Generic.List[IO.FileInfo]
    $keptN = 0; $keptB = 0L
    while ($stack.Count -gt 0) {
        $dir = $stack.Pop()
        $entries = Get-Entries $dir
        if ($null -eq $entries) { continue }
        foreach ($e in $entries) {
            if ($e -is [IO.DirectoryInfo]) {
                if ($dir -eq $logs -and $e.Name -in 'local-testing', 'v2_assets') { continue }
                $stack.Push($e.FullName)
            } elseif ((Get-Arrived $e) -lt $cut) {
                if (Test-DocNamed $e $logs $doc) { $keptN++; $keptB += $e.Length } else { $old.Add($e) }
            }
        }
    }
    if ($keptN) { Write-Output ('kept {0,10}  {1} old files in {2} that documents name' -f (Format-GB $keptB), $keptN, $logs) }
    foreach ($g in ($old | Group-Object { $p = $_.DirectoryName.Substring($logs.Length).TrimStart('\').Split('\'); ($p | Select-Object -First 3) -join '\' })) {
        Remove-Files $g.Group ('mirror log older than ' + $MirrorLogDays + ' days') (Join-Path $logs $g.Name)
    }
    Remove-EmptyDirs $logs
}

if (!$Main -and !$Mirror) { throw 'Give -Main, -Mirror <path> or both.' }
Write-Output ('CLEAN ' + $(if ($Apply) { 'apply' } else { 'dry run' }))
if ($Main) { Clear-MainCheckout }
if ($Mirror) {
    $m = [IO.Path]::GetFullPath($Mirror).TrimEnd('\')
    if ($m -ieq $root) { throw 'REFUSED: -Mirror is the development checkout; use -Main' }
    if (!(Test-Path -LiteralPath (Join-Path $m 'Assets')) -or !(Test-Path -LiteralPath (Join-Path $m 'ProjectSettings'))) { throw 'REFUSED: not a Unity mirror: ' + $m }
    if (Test-DoneToday $m) { Write-Output ('CLEAN ' + $m + ': already done today') }
    else { Clear-MirrorBuilds $m; Clear-MirrorLogs $m }
}
Write-Output ('CLEAN {0} {1} in {2} items{3}' -f $(if ($Apply) { 'freed' } else { 'would free' }), (Format-GB $script:freed), $script:count, $(if ($script:failed) { ', ' + $script:failed + ' failed' } else { '' }))
