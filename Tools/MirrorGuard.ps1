# Windows PowerShell 5.1. All batch scripts are called from the development checkout.
#
# Mirror pool (1 Dec 2026). The primary mirror ..\DakaDaka_ci always exists and is the only one for network gates,
# named gate sets and playable builds: the four firewall rules and the stable Builds/HarnessPlayers paths belong to it.
# Extra disposable mirrors are listed in Logs/local-testing/mirror-pool.json (machine-specific, not in Git; create them
# with Tools/New-TestMirror.ps1), each synchronized only from this checkout:
#   [ { "path": "D:\\DakaDaka_mirrors\\ci2", "purpose": "tests",  "ready": true },
#     { "path": "D:\\DakaDaka_mirrors\\review", "purpose": "review", "ready": true } ]
# "tests" mirrors take EditMode runs and explicit non-network gates; "review" mirrors take long visual reviews (Play
# recordings) so they never block test runs. "ready": false lets a mirror be named explicitly (-Mirror) for its first
# import, while automatic selection skips it.
function Assert-NoRunnerLink([string]$Path) {
    for ($dir = [IO.DirectoryInfo]::new($Path); $null -ne $dir; $dir = $dir.Parent) {
        $item = Get-Item -LiteralPath $dir.FullName -Force -ErrorAction SilentlyContinue
        # OneDrive placeholders may be reparse points without redirecting the path.
        if ($item.LinkType -in 'Junction', 'SymbolicLink') { throw "REFUSED: linked runner path $($dir.FullName)" }
    }
}

function Get-MirrorPoolConfig {
    return Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))) 'Logs\local-testing\mirror-pool.json'
}

function Get-PrimaryMirror {
    return [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\DakaDaka_ci')).TrimEnd('\','/')
}

function Test-PathInside([string]$Child, [string]$Parent) {
    $c = $Child.TrimEnd('\','/') + '\'
    $p = $Parent.TrimEnd('\','/') + '\'
    return $c.StartsWith($p, [StringComparison]::OrdinalIgnoreCase)
}

function Get-MirrorPool([string]$ConfigPath = (Get-MirrorPoolConfig)) {
    $source = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\','/')
    $legacy = [IO.Path]::GetFullPath((Join-Path $source '..\DakaDaka')).TrimEnd('\','/')
    $pool = New-Object System.Collections.Generic.List[object]
    $pool.Add([pscustomobject]@{ Path = (Get-PrimaryMirror); Purpose = 'primary'; Ready = $true })
    if (!(Test-Path -LiteralPath $ConfigPath)) { return $pool }
    # PowerShell 5.1 passes a JSON array down the pipeline as one object: hold it in a variable so foreach enumerates it.
    $entries = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
    foreach ($entry in $entries) {
        $raw = [string]$entry.path
        if (!$raw -or ![IO.Path]::IsPathRooted($raw)) { throw "REFUSED: mirror paths in $ConfigPath must be absolute" }
        $path = [IO.Path]::GetFullPath($raw).TrimEnd('\','/')
        $purpose = if ($entry.purpose) { [string]$entry.purpose } else { 'tests' }
        if ($purpose -notin 'tests', 'review') { throw "REFUSED: unknown mirror purpose '$purpose' in $ConfigPath" }
        foreach ($forbidden in @($source, $legacy)) {
            if ((Test-PathInside $path $forbidden) -or (Test-PathInside $forbidden $path)) {
                throw "REFUSED: $path overlaps $forbidden and cannot be a test mirror"
            }
        }
        if ($pool | Where-Object { $_.Path -ieq $path }) { throw "REFUSED: mirror $path is listed twice" }
        $ready = if ($null -eq $entry.ready) { $true } else { [bool]$entry.ready }
        $pool.Add([pscustomobject]@{ Path = $path; Purpose = $purpose; Ready = $ready })
    }
    return $pool
}

function Resolve-TestMirror([string]$ProjectPath) {
    $source = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
    $workspace = 'C:\Users\yrapa\OneDrive\Desktop\Unity_DakaDaka'
    if ((Test-Path -LiteralPath $workspace) -and $source -ne (Join-Path $workspace 'DakaDaka_clean_handoff')) {
        throw 'REFUSED: run the scripts from DakaDaka_clean_handoff'
    }
    if ((Get-Location).ProviderPath -ne $source) { throw 'REFUSED: use the development checkout as working directory' }
    $top = git -C $source rev-parse --show-toplevel
    if ($LASTEXITCODE -ne 0 -or !$top -or [IO.Path]::GetFullPath($top) -ne $source) {
        throw 'REFUSED: runner source must be the development Git root'
    }
    $expected = Get-PrimaryMirror
    if (![IO.Path]::IsPathRooted($ProjectPath)) { $ProjectPath = Join-Path $source $ProjectPath }
    $target = [IO.Path]::GetFullPath($ProjectPath).TrimEnd('\','/')
    $match = Get-MirrorPool | Where-Object { $_.Path -ieq $target } | Select-Object -First 1
    if (!$match -or $target -eq $source) { throw "REFUSED: expected test mirror $expected or a mirror listed in Logs/local-testing/mirror-pool.json" }
    Assert-NoRunnerLink $source
    Assert-NoRunnerLink $match.Path
    return $match.Path
}

function Get-RunnerUnityProject($Process) {
    if (!$Process.CommandLine) { throw "REFUSED: unreadable command line for PID $($Process.ProcessId)" }
    if ($Process.CommandLine -match '(?i)(?:^|\s)-projectPath\s+(?:"([^"]+)"|(\S+))') {
        $project = if ($Matches[1]) { $Matches[1] } else { $Matches[2] }
        if (![IO.Path]::IsPathRooted($project)) {
            throw "REFUSED: cannot identify the project of Unity process $($Process.ProcessId)"
        }
        return [IO.Path]::GetFullPath($project).TrimEnd('\','/')
    }
}

# Unity keeps Temp\UnityLockfile open while it has the project and deletes it only on a clean exit (code 0). An
# exception in -executeMethod (exit 1), a crash or a stopped run leaves the file behind with nobody holding it.
function Test-UnityLockHeld([string]$Lock) {
    try { $stream = [IO.File]::Open($Lock, 'Open', 'ReadWrite', 'None'); $stream.Close(); return $false }
    catch [IO.FileNotFoundException] { return $false }
    catch { return $true }
}

# Owner decision, 6 Dec 2026: the runner removes a lock that no process holds, when no Unity has the mirror open.
# A held lock still refuses and is left intact.
function Assert-MirrorIdle([string]$Mirror) {
    # Covers an Editor starting up before Unity creates the lock.
    foreach ($process in (Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction Stop)) {
        if ((Get-RunnerUnityProject $process) -eq $Mirror) {
            throw "REFUSED: Unity process $($process.ProcessId) has the mirror open"
        }
    }
    $lock = Join-Path $Mirror 'Temp\UnityLockfile'
    if (Test-Path -LiteralPath $lock) {
        if (Test-UnityLockHeld $lock) { throw 'REFUSED: the mirror has a Unity lock. Leave the lock intact.' }
        try { Remove-Item -LiteralPath $lock -Force -ErrorAction Stop }
        catch { throw "REFUSED: the mirror has a Unity lock that could not be removed: $($_.Exception.Message)" }
        Write-Host ('Removed a stale Unity lock that no process held: ' + $lock)
    }
}

function Resolve-VerificationOutput([string]$Path, [string]$Mirror) {
    if (![IO.Path]::IsPathRooted($Path)) { $Path = Join-Path (Get-Location).ProviderPath $Path }
    $target = [IO.Path]::GetFullPath($Path).TrimEnd('\','/')
    foreach ($root in @((Get-Location).ProviderPath, $Mirror)) {
        $logs = Join-Path $root 'Logs'
        if ($target.StartsWith($logs + '\', [StringComparison]::OrdinalIgnoreCase)) {
            Assert-NoRunnerLink $target
            return $target
        }
    }
    throw 'REFUSED: verification evidence must be in a run folder under primary or mirror Logs'
}

# One named mutex per mirror spans its sync and the gaps between Unity processes. The primary keeps the original name,
# so older review scripts that call Enter-MirrorRun without a name still exclude everyone else from it.
function Get-MirrorMutexName([string]$Mirror) {
    if ($Mirror.TrimEnd('\','/') -ieq (Get-PrimaryMirror)) { return 'Local\DakaDaka-CI-Runner' }
    return 'Local\DakaDaka-CI-Runner-' + (($Mirror.TrimEnd('\','/')) -replace '[^A-Za-z0-9]', '_')
}

function Get-MirrorOwnerFile([string]$Mutex) {
    $dir = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))) 'Logs\local-testing\mirror-owners'
    return Join-Path $dir (($Mutex -replace '[^A-Za-z0-9_-]', '_') + '.json')
}

# Who holds a mirror, as its runner recorded it (pid, start, command); empty when unknown.
function Get-MirrorOwnerText([string]$Mutex) {
    $file = Get-MirrorOwnerFile $Mutex
    if (!(Test-Path -LiteralPath $file)) { return '' }
    try {
        $o = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        if (!(Get-Process -Id ([int]$o.pid) -ErrorAction SilentlyContinue)) { return '' }
        return "PID $($o.pid) since $($o.started): $($o.command)"
    } catch { return '' }
}

function Write-MirrorOwner([string]$Mutex, [string]$Command) {
    try {
        $file = Get-MirrorOwnerFile $Mutex
        New-Item -ItemType Directory -Path (Split-Path -Parent $file) -Force | Out-Null
        $o = [pscustomobject]@{ pid = $PID; started = (Get-Date -Format 'HH:mm:ss'); command = $Command }
        [IO.File]::WriteAllText($file, ($o | ConvertTo-Json -Compress), (New-Object System.Text.UTF8Encoding($false)))
    } catch { }
}

function Remove-MirrorOwner([string]$Mutex) {
    try {
        $file = Get-MirrorOwnerFile $Mutex
        if (Test-Path -LiteralPath $file) {
            $o = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
            if ([int]$o.pid -eq $PID) { Remove-Item -LiteralPath $file -Force }
        }
    } catch { }
}

# Nested scripts run on the same PowerShell thread and acquire their mirror's mutex recursively. With $WaitSeconds the
# caller queues for the lock instead of being refused at once, and is told every minute who holds it.
function Enter-MirrorRun([string]$Name = 'Local\DakaDaka-CI-Runner', [int]$WaitSeconds = 0) {
    $mutex = [Threading.Mutex]::new($false, $Name)
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
        $told = [DateTime]::MinValue
        while (!$mutex.WaitOne(0)) {
            if ([DateTime]::UtcNow -ge $deadline) { throw 'REFUSED: another runner owns the mirror' }
            if (([DateTime]::UtcNow - $told).TotalSeconds -ge 60) {
                $owner = Get-MirrorOwnerText $Name
                Write-Host ('WAIT mirror lock ' + $Name + ' is held' + $(if ($owner) { ' by ' + $owner } else { '' }) + '; queueing up to ' + [int]($WaitSeconds / 60) + ' min')
                $told = [DateTime]::UtcNow
            }
            Start-Sleep -Seconds 5
        }
    } catch [Threading.AbandonedMutexException] {
        # WaitOne acquired the abandoned mutex. The caller still checks Unity.
    } catch {
        $mutex.Dispose()
        throw
    }
    return $mutex
}

function Exit-MirrorRun([Threading.Mutex]$Mutex) {
    $Mutex.ReleaseMutex()
    $Mutex.Dispose()
}

# Takes the first free mirror for a purpose: 'primary' (network gates, named sets, builds), 'tests' (the primary and
# every ready tests mirror) or 'review' (ready review mirrors). A mirror is free when its mutex can be taken and no
# Unity has it open. Waits up to $WaitSeconds, then refuses. Returns { Mirror, Mutex, MutexName }.
function Enter-FreeMirrorRun([string]$Purpose = 'tests', [int]$WaitSeconds = 1800, $Pool = $null) {
    if ($null -eq $Pool) { $Pool = Get-MirrorPool }
    $candidates = @(switch ($Purpose) {
        'primary' { $Pool | Where-Object { $_.Purpose -eq 'primary' } }
        'review' { $Pool | Where-Object { $_.Purpose -eq 'review' -and $_.Ready } }
        'tests' { $Pool | Where-Object { $_.Purpose -eq 'primary' }; $Pool | Where-Object { $_.Purpose -eq 'tests' -and $_.Ready } }
        default { throw "REFUSED: unknown mirror purpose '$Purpose'" }
    })
    if ($candidates.Count -eq 0) { throw "REFUSED: no ready mirror is configured for $Purpose runs (Logs/local-testing/mirror-pool.json)" }
    $deadline = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
    $told = [DateTime]::MinValue
    while ($true) {
        foreach ($c in $candidates) {
            $name = Get-MirrorMutexName $c.Path
            $mutex = [Threading.Mutex]::new($false, $name)
            $owned = $false
            try { $owned = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $owned = $true }
            if (!$owned) { $mutex.Dispose(); continue }
            try { Assert-MirrorIdle $c.Path }
            catch { $mutex.ReleaseMutex(); $mutex.Dispose(); continue }
            return [pscustomobject]@{ Mirror = $c.Path; Mutex = $mutex; MutexName = $name }
        }
        if ([DateTime]::UtcNow -ge $deadline) {
            throw "REFUSED: no free mirror for $Purpose runs after $([int]($WaitSeconds / 60)) min"
        }
        if (([DateTime]::UtcNow - $told).TotalSeconds -ge 60) {
            $busy = @(foreach ($c in $candidates) {
                $owner = Get-MirrorOwnerText (Get-MirrorMutexName $c.Path)
                $c.Path + $(if ($owner) { ' (' + $owner + ')' } else { ' (Unity open or lock held)' })
            })
            Write-Host ('WAIT all ' + $candidates.Count + ' mirror(s) for ' + $Purpose + ' runs are busy: ' + ($busy -join '; '))
            $told = [DateTime]::UtcNow
        }
        Start-Sleep -Seconds 5
    }
}

# Named sets (fast, combat, net, visual, all) and any Net* gate need the primary mirror: network players, firewall
# rules and the cached HarnessPlayers builds live there. A plain list of other gate names can run on any tests mirror.
function Test-PoolableGateSet([string]$Set) {
    $names = @($Set -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if ($names.Count -eq 0) { return $false }
    foreach ($n in $names) {
        if ($n -cin 'fast', 'combat', 'net', 'visual', 'all' -or $n -match '^(?i)net') { return $false }
    }
    return $true
}
