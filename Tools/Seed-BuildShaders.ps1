# Windows PowerShell 5.1. One-off preparation for existing tests mirrors which
# predate standalone builds. New-TestMirror already seeds the entire Library.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Mirror,
    [ValidateRange(0,86400)][int]$WaitSeconds=1800
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'MirrorGuard.ps1')
$primary = Resolve-TestMirror (Get-PrimaryMirror)
$target = Resolve-PlayerBuildMirror $Mirror
if ($target -ieq $primary) { throw 'REFUSED: choose a separate ready tests mirror' }

# Never occupy one project while waiting for the other. In particular do not
# hold the primary Editor up behind a long test job.
$deadline = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
$leases = @{}
$clock = [Diagnostics.Stopwatch]::StartNew()
try {
    while ($true) {
        try {
            foreach ($project in $target,$primary) {
                $name = Get-MirrorMutexName $project
                $leases[$name] = Enter-MirrorRun $name
                Assert-MirrorIdle $project
            }
            break
        } catch {
            foreach ($lease in $leases.Values) { Exit-MirrorRun $lease }
            $leases.Clear()
            if ($_.Exception.Message -notmatch '^REFUSED: (another runner|Unity process|the mirror has a Unity lock)' -or
                [DateTime]::UtcNow -ge $deadline) { throw }
            Start-Sleep -Seconds 2
        }
    }
    foreach ($name in $leases.Keys) { Write-MirrorOwner $name "Seed-BuildShaders $target" }
    $wait = $clock.Elapsed.TotalSeconds
    foreach ($project in $primary,$target) {
        if (!(Test-Path -LiteralPath (Join-Path $project 'Library') -PathType Container) -or
            (Test-Path -LiteralPath (Join-Path $project '.git'))) { throw 'Expected an imported disposable mirror' }
    }
    $version = 'ProjectSettings\ProjectVersion.txt'
    if ([IO.File]::ReadAllText((Join-Path $primary $version)) -cne
        [IO.File]::ReadAllText((Join-Path $target $version))) { throw 'Unity project versions differ' }
    foreach ($kind in 'shader','compute','builtin','urtshader') {
        $relative = "Library\ShaderCache\$kind"
        $from = Join-Path $primary $relative
        $to = Join-Path $target $relative
        Assert-NoRunnerLink $from
        Assert-NoRunnerLink $to
        if (!(Test-Path -LiteralPath $from -PathType Container)) { continue }
        # The engine keys these blobs by content. Never copy temp files, replace
        # a target entry, remove extra entries or sync project files from here.
        & robocopy $from $to '*.bin' /S /XC /XN /XO /XJ /MT:8 /R:1 /W:1 /NFL /NDL /NJH /NP
        if ($LASTEXITCODE -ge 8) { throw "Shader cache copy failed for $kind ($LASTEXITCODE)" }
    }
    Write-Output ('SEEDED {0} wait={1:N1}s copy={2:N1}s' -f $target,$wait,($clock.Elapsed.TotalSeconds-$wait))
} finally {
    foreach ($name in $leases.Keys) { Remove-MirrorOwner $name; Exit-MirrorRun $leases[$name] }
}
exit 0
