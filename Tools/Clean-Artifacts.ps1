# Windows PowerShell 5.1. Dry run by default. See AGENTS.md, Verification artifacts.
# Run-All can already own the mirror mutex. Enter-MirrorRun is recursive on that thread.
[CmdletBinding()]
param(
    [switch]$Apply,
    [switch]$Main,
    [string]$Mirror,
    [switch]$PrimaryIfIdle,
    [switch]$Daily,
    [ValidateRange(1,1000)][int]$KeepCache = 3,
    [ValidateRange(1,1000)][int]$KeepPlayable = 1,
    [ValidateRange(1,1000)][int]$KeepProofs = 3,
    [ValidateRange(1,720)][int]$StaleHours = 1
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$top = git rev-parse --show-toplevel
if ($LASTEXITCODE -ne 0 -or $top -ne $root.Replace('\','/') -or (Get-Location).ProviderPath -ne $root) {
    throw 'Start in the development checkout'
}
. (Join-Path $PSScriptRoot 'MirrorGuard.ps1')
. (Join-Path $PSScriptRoot 'ArtifactRetention.ps1')
if (!$Main -and !$Mirror -and !$PrimaryIfIdle) { throw 'Choose -Main, -Mirror <path> or -PrimaryIfIdle.' }
if ($PrimaryIfIdle -and $Mirror) { throw 'Specify only one mirror option.' }
# Also enforces the machine-specific checkout and rejects a redirected project.
$primary = Resolve-TestMirror (Get-PrimaryMirror)
if ($Mirror) { $Mirror = Resolve-TestMirror $Mirror }
if ($PrimaryIfIdle) { $Mirror = $primary }
$tracked = git --no-optional-locks ls-files -- Logs Builds
if ($LASTEXITCODE -ne 0 -or $tracked) { throw 'Refusing to clean tracked outputs' }
$now = [datetime]::UtcNow
$stats = @{bytes=0L;count=0;failed=0}

function Invoke-ProjectRetention([string]$project, [bool]$isMirror) {
    $mutexName = if ($isMirror) { Get-MirrorMutexName $project } else { 'Local\DakaDaka-Clean-Main' }
    # The review project can own net-final independently of the primary Editor.
    try { $mutex = Enter-MirrorRun $mutexName -WithFinalPlayer:($isMirror -and $project -eq $primary) }
    catch {
        if ($_.Exception.Message -like 'REFUSED: another runner*') { Write-Output "SKIP busy $project"; return }
        throw
    }
    try {
        $stampDir = Join-Path $root 'Logs\local-testing\clean-artifacts'
        $name = if ($isMirror) { $project -replace '[^A-Za-z0-9_-]', '_' } else { 'main' }
        $stamp = Join-Path $stampDir ($name + '.stamp')
        Assert-NoRunnerLink $stamp
        if ($Daily -and (Test-Path -LiteralPath $stamp) -and
            (Get-Content -LiteralPath $stamp -Raw).Trim() -eq (Get-Date -Format 'yyyy-MM-dd')) { return }
        if ($isMirror) {
            if (!(Test-Path -LiteralPath (Join-Path $project 'Assets')) -or
                !(Test-Path -LiteralPath (Join-Path $project 'ProjectSettings')) -or
                (Test-Path -LiteralPath (Join-Path $project '.git'))) { throw 'Expected a disposable Unity mirror' }
            $lock = Join-Path $project 'Temp\UnityLockfile'
            if ((Test-Path -LiteralPath $lock) -and (Test-UnityLockHeld $lock)) { Write-Output "SKIP open $project"; return }
            if ($Apply) {
                foreach ($proc in (Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction Stop)) {
                    if ((Get-RunnerUnityProject $proc) -eq $project) { Write-Output "SKIP open $project"; return }
                }
                $status = Join-Path $root 'Logs\local-testing\status.json'
                if ((Test-Path -LiteralPath $status) -and (Get-Content -LiteralPath $status -Raw | ConvertFrom-Json).state -eq 'running') {
                    Write-Output "SKIP tester $project"; return
                }
            }
        }
        $before = $stats.failed
        Write-Output "Checking $project"
        Clear-PlayerHistory
        if ($isMirror) { Clear-MirrorHistory }
        Clear-ReportHistory
        if ($Daily -and $Apply -and $stats.failed -eq $before) {
            [void][IO.Directory]::CreateDirectory($stampDir)
            [IO.File]::WriteAllText($stamp,(Get-Date -Format 'yyyy-MM-dd'))
        }
    } finally { Exit-MirrorRun $mutex }
}

if ($Main) { Invoke-ProjectRetention $root $false }
if ($Mirror) { Invoke-ProjectRetention $Mirror $true }
$label = if ($Apply) { 'freed' } else { 'would free' }
Write-Output ('CLEAN {0} {1:N2} GB in {2} items' -f $label,($stats.bytes / 1GB),$stats.count)
if ($stats.failed) { throw "Could not delete $($stats.failed) files. Check the cleanup output." }
