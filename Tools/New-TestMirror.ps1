# Windows PowerShell 5.1. Creates or refreshes an extra disposable test mirror for the runner pool.
# Usage, from the development checkout:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools/New-TestMirror.ps1 -Path D:\DakaDaka_mirrors\ci2 [-Purpose tests|review]
# Steps: register the mirror as not ready in Logs/local-testing/mirror-pool.json; seed its Library from the primary
# mirror while holding the primary's lock (a full import takes hours, a copy minutes); synchronize it from this
# checkout and run a short EditMode fixture through Run-All; mark it ready only when that fixture passes.
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [ValidateSet('tests', 'review')][string]$Purpose = 'tests',
    [ValidatePattern('^[A-Za-z_][A-Za-z0-9_.]*$')][string]$WarmupFilter = 'WorldLightInteractableTests',
    [ValidateRange(0, 86400)][int]$WaitSeconds = 3600,
    # Import from scratch instead of copying the primary's Library (when the primary stays busy): slower, independent.
    [switch]$NoSeed,
    [string]$UnityExe = 'C:\Program Files\Unity\Hub\Editor\6000.2.5f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'MirrorGuard.ps1')
. (Join-Path $PSScriptRoot 'VerificationAudio.ps1')
$null = Resolve-TestMirror (Get-PrimaryMirror)   # the source checkout and working directory rules
if (![IO.Path]::IsPathRooted($Path)) { throw 'REFUSED: give the new mirror as an absolute path' }
$target = [IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
$primary = Get-PrimaryMirror
if ($target -ieq $primary) { throw 'REFUSED: the primary mirror is not created with this script' }

function Save-Pool([object[]]$Entries) {
    $config = Get-MirrorPoolConfig
    New-Item -ItemType Directory -Path (Split-Path -Parent $config) -Force | Out-Null
    $json = ConvertTo-Json -InputObject @($Entries) -Depth 3
    [IO.File]::WriteAllText($config, $json, (New-Object System.Text.UTF8Encoding($false)))
    $null = Get-MirrorPool   # validates paths, purposes and overlaps; throws on a bad entry
}

function Get-PoolEntries {
    $config = Get-MirrorPoolConfig
    if (!(Test-Path -LiteralPath $config)) { return @() }
    $parsed = Get-Content -LiteralPath $config -Raw | ConvertFrom-Json
    return @($parsed)
}

# 1. register, not ready
$entries = @(Get-PoolEntries | Where-Object { [IO.Path]::GetFullPath([string]$_.path).TrimEnd('\', '/') -ine $target })
Save-Pool ($entries + [pscustomobject]@{ path = $target; purpose = $Purpose; ready = $false })
New-Item -ItemType Directory -Path $target -Force | Out-Null
Assert-NoRunnerLink $target
Write-Output ('REGISTERED ' + $target + ' (' + $Purpose + ', not ready)')

# 2a. or import from scratch under the new mirror's own lock: the same sync as Run-All, then one batch Unity import
#     without the EditMode runner's 15-minute limit
if ($NoSeed -and !(Test-Path -LiteralPath (Join-Path $target 'Library'))) {
    $main = (Get-Location).ProviderPath
    $ownLock = Get-MirrorMutexName $target
    $lease = Enter-MirrorRun $ownLock $WaitSeconds
    try {
        Assert-MirrorIdle $target
        Write-MirrorOwner $ownLock ('New-TestMirror first import of ' + $target)
        Write-Output ('SYNC ' + $main + ' -> ' + $target)
        & robocopy $main $target /MIR /XJ /XD Library Temp Logs Builds UserSettings obj .git .vs "$main\SourceArt\LocalOnly" "$main\Archive\LocalOnly" "$main\Tools\LocalOnly" "$main\Tools\External\LocalOnly" /XF *.csproj *.sln *.user *.suo /NFL /NDL /NJH /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw ('FAIL: robocopy sync exit ' + $LASTEXITCODE) }
        New-Item -ItemType Directory -Path (Join-Path $target 'Logs') -Force | Out-Null
        $importLog = Join-Path $target 'Logs\first-import.log'
        Write-Output ('IMPORT ' + $target + ' (log ' + $importLog + ')')
        $arguments = @('-batchmode', '-nographics', '-quit', '-projectPath', ('"' + $target + '"'), '-logFile', ('"' + $importLog + '"'))
        $arguments += @(Get-VerificationAudioArguments)
        $p = Start-Process -FilePath $UnityExe -ArgumentList $arguments -PassThru -WindowStyle Hidden
        $p.WaitForExit()
        Write-Output ('IMPORT exit ' + $p.ExitCode)
    } finally {
        Remove-MirrorOwner $ownLock
        Exit-MirrorRun $lease
    }
}

# 2b. seed the Library from the primary mirror under its lock
if (!(Test-Path -LiteralPath (Join-Path $target 'Library'))) {
    $primaryLock = Get-MirrorMutexName $primary
    $deadline = [DateTime]::UtcNow.AddSeconds($WaitSeconds)
    while ($true) {
        $lease = Enter-MirrorRun $primaryLock ([Math]::Max(0, [int]($deadline - [DateTime]::UtcNow).TotalSeconds))
        try { Assert-MirrorIdle $primary; break }
        catch {
            # an Editor (another session's review) has the primary open: let go of its lock and wait for it to close
            Exit-MirrorRun $lease
            if ([DateTime]::UtcNow -ge $deadline) { throw }
            Write-Host ('WAIT the primary mirror is open in Unity (' + $_.Exception.Message + '); retrying in 30 s')
            Start-Sleep -Seconds 30
        }
    }
    try {
        Write-MirrorOwner $primaryLock ('New-TestMirror copying Library to ' + $target)
        Write-Output ('COPY Library ' + $primary + ' -> ' + $target)
        & robocopy (Join-Path $primary 'Library') (Join-Path $target 'Library') /MIR /XJ /NFL /NDL /NJH /NP /R:1 /W:1 | Out-Null
        if ($LASTEXITCODE -ge 8) { throw ('FAIL: Library copy, robocopy exit ' + $LASTEXITCODE) }
    } finally {
        Remove-MirrorOwner $primaryLock
        Exit-MirrorRun $lease
    }
}

# 3. synchronize and warm up through the normal runner
$runner = Join-Path $PSScriptRoot 'Run-All.ps1'
$log = & $runner -Mirror $target -SkipGates -EditMode -EditModeFilter $WarmupFilter -MirrorWaitSeconds $WaitSeconds 2>&1 | ForEach-Object { "$_" }
$log | ForEach-Object { Write-Output ('  ' + $_) }
$tests = $log | Select-String -Pattern 'EditMode tests=(\d+) failed=(\d+)' | Select-Object -First 1
$passed = $tests -and [int]$tests.Matches[0].Groups[1].Value -gt 0 -and [int]$tests.Matches[0].Groups[2].Value -eq 0 -and ($log -match '^SYNC ')
if (!$passed) { Write-Output ('NOT READY ' + $target + ': the warm-up fixture did not pass; see the run above'); exit 1 }

# 4. ready
$entries = @(Get-PoolEntries | ForEach-Object {
    if ([IO.Path]::GetFullPath([string]$_.path).TrimEnd('\', '/') -ieq $target) { $_.ready = $true }
    $_
})
Save-Pool $entries
Write-Output ('READY ' + $target + ' (' + $Purpose + ')')
exit 0
