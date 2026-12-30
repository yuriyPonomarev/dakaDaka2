# Windows PowerShell 5.1. Called from Clean-Artifacts.ps1 while holding the relevant mutex.
# Inspect both the path and its contents. A KEEP anywhere inside a unit protects the entire unit.
function Test-ArtifactLink($Item) {
    return (($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)
}

function Test-ProtectedFolder([IO.DirectoryInfo]$Dir) {
    if (Test-ArtifactLink $Dir) { return $true }
    foreach ($f in $Dir.EnumerateFiles('KEEP*')) {
        if ($f.Name -match '^KEEP($|\.)') { return $true }
    }
    return $false
}

function Test-ArtifactPath([string]$Path) {
    $abs = [IO.Path]::GetFullPath($Path)
    if (!$abs.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Outside project: $abs" }
    $rel = $abs.Substring($project.Length + 1)
    if ($rel -notmatch '^(Logs|Builds)(\\|$)') { throw "Not an output: $abs" }
    $d = [IO.DirectoryInfo]::new($abs)
    while ($d -and $d.FullName.Length -ge $project.Length) {
        if (!$d.Exists -or (Test-ProtectedFolder $d)) { return $false }
        $d = $d.Parent
    }
    return $true
}

function Get-OutputDirectories([string]$Path) {
    if (Test-ArtifactPath $Path) {
        foreach ($d in [IO.DirectoryInfo]::new($Path).EnumerateDirectories()) {
            if (!(Test-ProtectedFolder $d)) { $d }
        }
    }
}

# Report folders sometimes contain source files, art, downloaded tools or patches.
# Only remove known output formats. Keep the small run.json and summaries used by replay tools.
function Get-ArtifactGroup([IO.DirectoryInfo]$Dir, [string]$Kind) {
    $files = [Collections.Generic.List[IO.FileInfo]]::new()
    $stack = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $stack.Push($Dir)
    $latest = [datetime]::MinValue
    $size = 0L
    while ($stack.Count) {
        $current = $stack.Pop()
        foreach ($entry in $current.EnumerateFileSystemInfos()) {
            if ((Test-ArtifactLink $entry) -or $entry.Name -match '^(\.git|KEEP($|\..*))$') { return }
            if ($entry -is [IO.DirectoryInfo]) {
                if ($Kind -eq 'player' -and $entry.Name -match 'profile|^saves?$|^userdata$') { return }
                if ($Kind -ne 'build' -and $Kind -ne 'player' -and
                    $entry.Name -match '^(Assets|SourceArt|Packages|Textures?|Source|Input|Originals?|Downloads?|Tools|References?|local-testing|v2_assets)$') { continue }
                $stack.Push($entry)
                continue
            }
            if ($Kind -eq 'review') {
                if ($entry.Extension -notmatch '^\.(mp4|mov|avi|mkv|webm|gif|mjpg|mjpeg|png|jpe?g|bmp|tga|exr|bgra|log|snap|csv|tsv|xml|npz)$' -and
                    $entry.Name -notmatch '^(Wall|Flat|Stairs)\.bin$' -and
                    $entry.Name -notmatch '^raid-[a-z0-9-]+-\d{8}-\d{6}-[ab]\.wav$') { continue }
                if ($entry.BaseName -notmatch '[-_]vs[-_]' -and
                    $entry.BaseName -match '(^|[-_. ])(texture|albedo|diffuse|basecolor|normalmap|metallic|roughness|concept|source|input|reference|original)([-_. ]|$)') { continue }
            } elseif ($Kind -eq 'run') {
                if ($entry.Extension -notmatch '^\.(log|xml|csv|tsv|snap|dmp|trace|png|jpe?g|mp4|mjpg)$') { continue }
            } elseif ($entry.Extension -match '^\.(sav|save|blend|fbx|unity|unitypackage|cs|patch|diff)$') { return }
            if ($entry.LastWriteTimeUtc -gt $latest) { $latest = $entry.LastWriteTimeUtc }
            if ($entry.CreationTimeUtc -gt $latest) { $latest = $entry.CreationTimeUtc }
            $size += $entry.Length
            $files.Add($entry)
        }
    }
    if ($files.Count) {
        [pscustomobject]@{Dir=$Dir; Files=$files; Latest=$latest; Bytes=$size; Kind=$Kind}
    }
}

function Remove-ArtifactGroup($Group) {
    $dir = $Group.Dir.FullName
    if (!(Test-ArtifactPath $dir)) { return }
    $relative = $dir.Substring($project.Length + 1)
    $whole = $Group.Kind -in 'player','build'
    if ($whole -and $relative -notmatch '^Builds\\[^\\]+(\\[^\\]+)?$') { throw "Unexpected build directory: $dir" }
    if (!$whole -and $relative -notmatch '^Logs\\(runs|review|acceptance)\\[^\\]+$') { throw "Unexpected logs directory: $dir" }
    if (!$Apply) {
        Write-Output ("would remove {0:N1} MiB in {1}" -f ($Group.Bytes / 1MB),$relative)
        $stats.bytes += $Group.Bytes
        $stats.count += $Group.Files.Count
        return
    }
    # Recheck before deletion. Delete only inventoried files, never a new sibling or a new subtree.
    if ($whole) {
        foreach ($file in $Group.Files) {
            if ($file.Extension -ne '.exe') { continue }
            try { $handle = [IO.File]::Open($file.FullName, 'Open','ReadWrite','None'); $handle.Dispose() }
            catch { Write-Output "SKIP active player $relative"; return }
        }
    }
    $parents = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $n = 0
    foreach ($file in $Group.Files) {
        $parent = $file.DirectoryName
        if (!$parents.Contains($parent)) {
            if (!(Test-ArtifactPath $parent)) { continue }
            [void]$parents.Add($parent)
        }
        try {
            $length = $file.Length
            $stamp = $file.LastWriteTimeUtc
            $file.Refresh()
            if (!$file.Exists -or (Test-ArtifactLink $file) -or $file.Length -ne $length -or $file.LastWriteTimeUtc -ne $stamp) { continue }
            $file.Delete()
            $stats.bytes += $length
            $stats.count++
            $n++
        } catch { $stats.failed++; Write-Output "FAILED $($file.FullName) $($_.Exception.Message)" }
    }
    # Directory.Delete(false) fails safely on new files, profiles, remaining scripts or saved results.
    foreach ($parent in ($parents | Sort-Object Length -Descending)) {
        $d = [IO.DirectoryInfo]::new($parent)
        while ($d -and $d.FullName.Length -ge $dir.Length -and $d.Exists) {
            try {
                if ((Test-ArtifactLink $d) -or $d.EnumerateFileSystemInfos().GetEnumerator().MoveNext()) { break }
                $d.Delete($false)
                $d = $d.Parent
            } catch { break }
        }
    }
    Write-Output "Removed $n files in $relative"
}

function Clear-ArtifactHistory($Groups, [int]$Keep, [long]$Budget) {
    $rank = 0
    $used = 0L
    foreach ($g in ($Groups | Sort-Object Latest -Descending)) {
        if (!$g) { continue }
        $rank++
        $used += $g.Bytes
        # Always keep the latest complete set. Never split a recording or delete an active writer.
        if ($rank -eq 1 -or $g.Latest -gt $now.AddHours(-1)) { continue }
        if ($rank -gt $Keep -or $used -gt $Budget) { Remove-ArtifactGroup $g }
    }
}

function Clear-ReportHistory {
    $recordings = foreach ($area in 'acceptance','review') {
        foreach ($dir in (Get-OutputDirectories (Join-Path $project "Logs\$area"))) {
            Get-ArtifactGroup $dir 'review'
        }
    }
    Clear-ArtifactHistory $recordings 3 2GB
    $runs = foreach ($dir in (Get-OutputDirectories (Join-Path $project 'Logs\runs'))) {
        if ($dir.Name -match '^\d{8}-\d{6}(-\d{3})?$') { Get-ArtifactGroup $dir 'run' }
    }
    Clear-ArtifactHistory $runs 5 512MB
}

function Get-PlayerGroup([IO.DirectoryInfo]$Dir) {
    if (!(Test-Path -LiteralPath (Join-Path $Dir.FullName 'UnityPlayer.dll') -PathType Leaf)) { return }
    $exe = $false
    foreach ($e in $Dir.EnumerateFileSystemInfos()) {
        if ($e -is [IO.DirectoryInfo]) {
            if ($e.Name -notmatch '^(D3D12|MonoBleedingEdge|.+_Data|.+_BurstDebugInformation_DoNotShip)$') { return }
        } elseif ($e.Extension -notin '.exe','.dll','.pdb','.cmd','.ps1') { return }
        elseif ($e.Extension -in '.cmd','.ps1' -and $e.Name -notmatch '^(Play|Compare)-[a-z0-9_-]+\.(cmd|ps1)$') { return }
        elseif ($e.Extension -eq '.exe' -and $e.Name -notlike 'UnityCrashHandler*') { $exe = $true }
    }
    if ($exe) { Get-ArtifactGroup $Dir 'player' }
}

function Clear-PlayerHistory {
    $builds = Join-Path $project 'Builds'
    $playable = foreach ($d in (Get-OutputDirectories (Join-Path $builds 'Playable'))) {
        if ($d.Name -match '^\d{8}-\d{6}(-\d{3})?$') { Get-PlayerGroup $d }
    }
    Clear-ArtifactHistory $playable $KeepPlayable ([long]::MaxValue)
    if (!$isMirror) {
        $custom = foreach ($d in (Get-OutputDirectories $builds)) {
            if ($d.Name -match '^ECS-[a-zA-Z0-9._-]+$|^Crypt-\d{8}-Performance$') { Get-PlayerGroup $d }
        }
        Clear-ArtifactHistory $custom 2 ([long]::MaxValue)
    }
}

function Clear-MirrorHistory {
    $builds = Join-Path $project 'Builds'
    $players = @(Get-OutputDirectories (Join-Path $builds 'HarnessPlayers'))
    foreach ($profile in $players) {
        if ($profile.Name -match '\.(old|next)-[a-f0-9]{32}$') { continue }
        $old = @($players | Where-Object { $_.Name -match ('^' + [regex]::Escape($profile.Name) + '\.old-[a-f0-9]{32}$') } |
                 Sort-Object LastWriteTimeUtc -Descending)
        foreach ($d in ($old | Select-Object -Skip 1)) {
            $g = Get-ArtifactGroup $d 'build'
            if ($g) { Remove-ArtifactGroup $g }
        }
    }
    foreach ($d in $players) {
        if ($d.Name -match '\.next-[a-f0-9]{32}$' -and $d.LastWriteTimeUtc -lt $now.AddHours(-$StaleHours)) {
            $g = Get-ArtifactGroup $d 'build'
            if ($g -and $g.Latest -lt $now.AddHours(-$StaleHours)) { Remove-ArtifactGroup $g }
        }
    }
    foreach ($gate in (Get-OutputDirectories $builds)) {
        if ($gate.Name -notmatch '^net-[a-z0-9-]+$|^utp-probe$') { continue }
        $proofs = Get-OutputDirectories $gate.FullName | Where-Object { $_.Name -match '^\d{8}-\d{6}(-\d{3})?$' } |
                  Sort-Object Name -Descending | Select-Object -Skip $KeepProofs
        foreach ($d in $proofs) {
            $g = Get-ArtifactGroup $d 'build'
            if ($g) { Remove-ArtifactGroup $g }
        }
    }
    $cache = Join-Path $builds 'HarnessCache'
    if (!(Test-ArtifactPath $cache)) { return }
    # Never infer an orphan if a manifest is invalid. Several keys can share one payload.
    $entries = @([IO.DirectoryInfo]::new($cache).EnumerateFiles('*.json') | Sort-Object LastWriteTimeUtc -Descending)
    $keep = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $drop = @{}
    $rank = 0
    foreach ($entry in $entries) {
        if ((Test-ArtifactLink $entry) -or $entry.BaseName -notmatch '^[a-f0-9]{64}$') { throw 'Unexpected cache entry' }
        $id = ([IO.File]::ReadAllText($entry.FullName) | ConvertFrom-Json).payload
        if ($id -isnot [string] -or $id -notmatch '^[a-f0-9]{32}$') { throw 'Unexpected cache payload' }
        $rank++
        if ($rank -le $KeepCache) { [void]$keep.Add($id) }
        else { $drop[$id] = @($drop[$id]) + $entry }
    }
    foreach ($d in (Get-OutputDirectories $cache)) {
        if ($d.Name -notmatch '^[0-9a-f]{32}$' -or $keep.Contains($d.Name)) { continue }
        $g = Get-ArtifactGroup $d 'build'
        if (!$g -or (!$drop.ContainsKey($d.Name) -and $g.Latest -gt $now.AddHours(-$StaleHours))) { continue }
        Remove-ArtifactGroup $g
        if ($Apply -and !(Test-Path -LiteralPath $d.FullName)) {
            foreach ($m in $drop[$d.Name]) { if ($m) { $m.Delete() } }
        }
    }
    foreach ($f in [IO.DirectoryInfo]::new($cache).EnumerateFiles('*.tmp')) {
        if (!(Test-ArtifactLink $f) -and $f.LastWriteTimeUtc -lt $now.AddHours(-$StaleHours) -and $Apply) { $f.Delete() }
    }
}
