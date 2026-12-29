"""Exercise the Windows runner entry points with inert process fixtures."""
from pathlib import Path
import json
import os
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


@unittest.skipUnless(os.name == "nt", "Windows Unity runners")
class MirrorGuardTests(unittest.TestCase):
    def shell(self, body, cwd=ROOT):
        script = "$ErrorActionPreference='Stop'\n. ./Tools/MirrorGuard.ps1\n" + body + "\nexit 0"
        result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive",
                                 "-ExecutionPolicy", "Bypass", "-Command", script],
                                cwd=cwd, capture_output=True, text=True, errors="replace", timeout=30)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_entrypoints_refuse_wrong_project_before_output(self):
        self.shell(r"""
$entries = @(
    { & ./Tools/Run-All.ps1 -Mirror . },
    { & ./Tools/Run-EmberdelveGates.ps1 -ProjectPath ../DakaDaka -Methods Example },
    { & ./Tools/Run-EmberdelveEditModeTests.ps1 -ProjectPath ../DakaDaka_ci/nested },
    { & ./Tools/Run-GatesAfterEditorExit.ps1 -ProjectPath . -EditorPid $PID -Methods Example -OutputDirectory 'unused' }
)
foreach ($entry in $entries) {
    try { & $entry; throw 'Unexpected acceptance' }
    catch { if ($_.Exception.Message -notlike 'REFUSED: expected test mirror*') { throw } }
}
$mirror = Resolve-TestMirror '../DakaDaka_ci'
$null = Resolve-VerificationOutput 'Logs/test' $mirror
try { Resolve-VerificationOutput '../DakaDaka/Logs/test' $mirror; throw 'Unexpected evidence path' }
catch { if ($_.Exception.Message -notlike 'REFUSED: verification evidence*') { throw } }
""")

    def test_build_shortcut_refuses_output_in_project_sources(self):
        result = subprocess.run(
            ["cmd.exe", "/d", "/c", "Tools\\net\\Build-NetPlayable.bat", str(ROOT / "Assets" / "invalid.exe")],
            cwd=ROOT, capture_output=True, text=True, errors="replace", timeout=30)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("REFUSED: choose a build output", result.stdout + result.stderr)

    def fixture_runner_source(self, temp, *scripts):
        base = Path(temp)
        source = base / "source"
        mirror = base / "DakaDaka_ci"
        runner = source / "Tools"
        runner.mkdir(parents=True)
        (mirror / "Assets").mkdir(parents=True)
        for script in ("VerificationAudio.ps1", *scripts):
            shutil.copy2(ROOT / "Tools" / script, runner)
        # Replace only the host boundary in this standalone fixture. All paths are temporary.
        (runner / "MirrorGuard.ps1").write_text("""
function Resolve-TestMirror { return (Resolve-Path ../DakaDaka_ci).Path }
function Assert-NoRunnerLink { }
function Assert-MirrorIdle($target) {
    if ($target -ne (Resolve-Path ../DakaDaka_ci).Path) { throw 'Wrong mirror' }
}
function Enter-MirrorRun { }
function Exit-MirrorRun { }
function Get-PrimaryMirror { return (Resolve-Path ../DakaDaka_ci).Path }
function Get-MirrorMutexName { return 'fixture' }
function Test-PoolableGateSet { return $false }
function Enter-FreeMirrorRun($purpose) {
    if ($purpose -ne 'primary') { throw 'Builds must take the primary mirror' }
    return [pscustomobject]@{ Mirror = (Resolve-Path ../DakaDaka_ci).Path; Mutex = $null; MutexName = 'fixture' }
}
function Write-MirrorOwner { }
function Remove-MirrorOwner { }
function Resolve-VerificationOutput($target) { return $target }
""")
        (source / "fixture.exe").touch()
        return source

    def test_release_requires_a_build(self):
        self.shell("""
try { & ./Tools/Run-All.ps1 -Release; throw 'Unexpected acceptance' }
catch { if ($_.Exception.Message -ne '-Release requires -Build') { throw } }
""")

    def test_release_timing_rejects_cached_or_development_builds(self):
        self.shell("""
foreach ($flags in @(@{Release=$true}, @{NoBuildCache=$true})) {
    try { & ./Tools/Run-All.ps1 -Build -MeasureReleaseBuild @flags; throw 'Unexpected acceptance' }
    catch { if ($_.Exception.Message -ne '-MeasureReleaseBuild requires -Build -Release -NoBuildCache') { throw } }
}
""")

    def test_playable_copyback_uses_mirror_and_preserves_custom_name(self):
        # Exercise the real Windows copy-back branch without building the game or reserving the live mirror.
        with tempfile.TemporaryDirectory() as temp:
            source = self.fixture_runner_source(temp, "Run-All.ps1")
            self.shell(r"""
function Start-Process($FilePath, $ArgumentList, [switch]$PassThru, $WindowStyle) {
    if ($FilePath -ne (Join-Path (Get-Location) 'fixture.exe')) { throw 'Unexpected executable' }
    if ($ArgumentList -notcontains '-disableaudio' -or $ArgumentList -contains '-ember-proof-enable-audio') { throw 'Build did not remain silent' }
    $project = $ArgumentList[[array]::IndexOf($ArgumentList, '-projectPath') + 1].Trim('"')
    if ($project -ne (Resolve-Path ../DakaDaka_ci).Path) { throw 'Unexpected editor target' }
    if (($ArgumentList -contains '--ember-build-release') -ne $releaseExpected) { throw 'Wrong build profile' }
    if (($ArgumentList -contains '--ember-measure-release-build') -ne $timingExpected) { throw 'Wrong timing option' }
    $output = $ArgumentList[[array]::IndexOf($ArgumentList, '--ember-build-output') + 1].Trim('"')
    $expected = Join-Path $project 'Builds/Playable'
    if (!$output.StartsWith($expected + [IO.Path]::DirectorySeparatorChar)) { throw 'Unexpected build destination' }
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $output) -Force
    Set-Content -LiteralPath $output -Value 'test player'
    Set-Content -LiteralPath (Join-Path (Split-Path -Parent $output) 'UnityPlayer.dll') -Value 'test companion'
    $fake = [pscustomobject]@{Handle=0; ExitCode=0}
    $fake | Add-Member ScriptMethod WaitForExit { return $true }
    $fake | Add-Member ScriptMethod Refresh { }
    return $fake
}
foreach ($profile in @('development', 'release', 'timing')) {
    $releaseExpected = $profile -ne 'development'
    $timingExpected = $profile -eq 'timing'
    $dest = Join-Path (Get-Location) 'Builds/Custom Folder/Named Player.exe'
    & ./Tools/Run-All.ps1 -NoSync -SkipGates -Build -Release:$releaseExpected -NoBuildCache:$timingExpected -MeasureReleaseBuild:$timingExpected -EnableAudio -UnityExe (Join-Path (Get-Location) 'fixture.exe') -PlayableOutput $dest
    if ($LASTEXITCODE -ne 0) { throw 'Build runner failed' }
}
""", cwd=source)
            self.assertEqual((source / "Builds/Custom Folder/Named Player.exe").read_text().strip(), "test player")
            self.assertTrue((source / "Builds/Custom Folder/UnityPlayer.dll").is_file())

    def test_audio_policy_reaches_batch_editmode_gate_and_wrapper_launches(self):
        with tempfile.TemporaryDirectory() as temp:
            source = self.fixture_runner_source(temp, "Run-All.ps1", "Run-EmberdelveGates.ps1",
                                                "Run-EmberdelveEditModeTests.ps1", "Run-GatesAfterEditorExit.ps1")
            self.shell(r"""
function Start-Process($FilePath, $ArgumentList, [switch]$PassThru, $WindowStyle) {
    if ($FilePath -ne $fixtureExe -or $WindowStyle -ne 'Hidden') { throw 'Unexpected executable or visibility' }
    if ($ArgumentList -notcontains '-batchmode' -or $ArgumentList -notcontains '-nographics') { throw 'Missing ordinary batch options' }
    $silent = $ArgumentList -contains '-disableaudio'
    $enabled = $ArgumentList -contains '-ember-proof-enable-audio'
    if ($silent -eq $fixtureAudioExpected -or $enabled -ne $fixtureAudioExpected) { throw 'Wrong audio policy' }
    if ($ArgumentList -contains '-testResults') {
        $xml = $ArgumentList[[array]::IndexOf($ArgumentList, '-testResults') + 1].Trim('"')
        Set-Content -LiteralPath $xml -Value '<test-run total="1" failed="0" skipped="0" inconclusive="0" result="Passed" />'
    } elseif ($ArgumentList -contains '-emberOut') {
        $out = $ArgumentList[[array]::IndexOf($ArgumentList, '-emberOut') + 1].Trim('"')
        Set-Content -LiteralPath (Join-Path $out 'summary.json') -Value '{"passed":true}'
    } else {
        $log = $ArgumentList[[array]::IndexOf($ArgumentList, '-logFile') + 1].Trim('"')
        Set-Content -LiteralPath $log -Value '[Fixture] PASS checks=1 failures=0'
    }
    $fake = [pscustomobject]@{ Handle=0; Id=42; ExitCode=0 }
    $fake | Add-Member ScriptMethod WaitForExit { return $true }
    $fake | Add-Member ScriptMethod Refresh { }
    return $fake
}
$fixtureExe = Join-Path (Get-Location) 'fixture.exe'
$mirror = Resolve-TestMirror '../DakaDaka_ci'
foreach ($fixtureAudioExpected in @($false, $true)) {
    $audio = @{}
    if ($fixtureAudioExpected) { $audio.EnableAudio = $true }
    & ./Tools/Run-All.ps1 -Set Example -EditMode -NoSync -Mirror $mirror -UnityExe $fixtureExe @audio
    if ($LASTEXITCODE -ne 0) { throw 'Run-All audio fixture failed' }
    $out = Join-Path (Get-Location) "Logs/wrapper-$fixtureAudioExpected"
    & ./Tools/Run-GatesAfterEditorExit.ps1 -EditorPid 2147483647 -ProjectPath $mirror -Methods Example -EditModeFilter Fake -UnityExe $fixtureExe -OutputDirectory $out @audio
    if ($LASTEXITCODE -ne 0) { throw 'Gate wrapper audio fixture failed' }
    foreach ($child in @('editmode', 'gates')) {
        $summary = Get-Content -LiteralPath (Join-Path $out "$child/summary.json") -Raw | ConvertFrom-Json
        if ($summary.enableAudio -ne $fixtureAudioExpected) { throw 'Wrong recorded audio policy' }
    }
}
""", cwd=source)

    def test_live_editor_and_lock_are_independent(self):
        self.shell(r"""
$mirror = Resolve-TestMirror '../DakaDaka_ci'
function Test-Path { return $simulateLock }
function Get-CimInstance { return [pscustomobject]@{ProcessId=42;CommandLine=$commandLine} }
$simulateLock = $false
$commandLine = 'Unity.exe -projectPath "' + (Get-Location).ProviderPath + '"'
Assert-MirrorIdle $mirror
$commandLine = 'Unity.exe -projectPath "' + $mirror + '"'
try { Assert-MirrorIdle $mirror; throw 'Live mirror accepted' }
catch { if ($_.Exception.Message -notlike 'REFUSED: Unity process 42*') { throw } }
$commandLine = 'Unity.exe -projectPath "' + (Get-Location).ProviderPath + '"'
$simulateLock = $true
function Test-UnityLockHeld { return $true }
try { Assert-MirrorIdle $mirror; throw 'Locked mirror accepted' }
catch { if ($_.Exception.Message -notlike 'REFUSED: the mirror has a Unity lock*') { throw } }
""")

    def test_held_lock_refuses_and_stale_lock_is_removed(self):
        with tempfile.TemporaryDirectory() as temp:
            mirror = Path(temp) / "ci_lock"
            (mirror / "Temp").mkdir(parents=True)
            lock = mirror / "Temp" / "UnityLockfile"
            lock.write_text("")
            self.shell(r"""
$mirror = '%s'
$lock = Join-Path $mirror 'Temp\UnityLockfile'
$held = [IO.File]::Open($lock, 'Open', 'ReadWrite', 'None')
try {
    try { Assert-MirrorIdle $mirror; throw 'Held lock accepted' }
    catch { if ($_.Exception.Message -notlike 'REFUSED: the mirror has a Unity lock. Leave*') { throw } }
    if (!(Test-Path -LiteralPath $lock)) { throw 'Held lock was removed' }
} finally { $held.Close() }
Assert-MirrorIdle $mirror
if (Test-Path -LiteralPath $lock) { throw 'Stale lock was kept' }
Assert-MirrorIdle $mirror
""" % mirror)

    def test_wrapper_refuses_main_pid_and_preserves_lock_on_timeout(self):
        self.shell(r"""
$mirror = Resolve-TestMirror '../DakaDaka_ci'
function Get-Process {
    $fake = [pscustomobject]@{HasExited=$false}
    $fake | Add-Member ScriptMethod WaitForExit { param($time) return $false }
    return $fake
}
function Get-CimInstance { return [pscustomobject]@{CommandLine=('Unity.exe -projectPath "' + $editorPath + '"')} }
function Remove-Item { throw 'Attempted to remove a lock' }
function New-Item { throw 'Wrote output before refusal' }
foreach ($editorPath in @((Get-Location).ProviderPath, $mirror)) {
    $reason = if ($editorPath -eq $mirror) { 'REFUSED: mirror Editor*still running*' } else { 'REFUSED: PID*' }
    try {
        & ./Tools/Run-GatesAfterEditorExit.ps1 -EditorPid 42 -ProjectPath $mirror -Methods Example -OutputDirectory Logs/test
        throw 'Unexpected launch'
    } catch { if ($_.Exception.Message -notlike $reason) { throw } }
}
""")

    def test_competing_run_and_recursive_acquisition(self):
        self.shell(r"""
# Use an isolated name for this test so a genuine verification run can continue.
$name = "Local\DakaDaka-Test-$PID"
$first = Enter-MirrorRun $name
try {
    $inner = Enter-MirrorRun $name
    Exit-MirrorRun $inner
    $child = ". ./Tools/MirrorGuard.ps1; try { Enter-MirrorRun '$name'; exit 1 } catch { if (" + '$_.Exception.Message' + " -like 'REFUSED: another runner*') { exit 0 }; exit 2 }"
    & powershell.exe -NoProfile -NonInteractive -Command $child
    if ($LASTEXITCODE -ne 0) { throw 'Second process did not refuse the busy mirror' }
} finally { Exit-MirrorRun $first }
$again = Enter-MirrorRun $name
Exit-MirrorRun $again
""")

    def test_pool_config_lists_mirrors_and_refuses_overlaps(self):
        with tempfile.TemporaryDirectory() as temp:
            config = Path(temp) / "pool.json"
            good = Path(temp) / "ci2"
            config.write_text(json.dumps([{"path": str(good), "purpose": "tests"},
                                          {"path": str(Path(temp) / "review"), "purpose": "review", "ready": False}]))
            self.shell(r"""
$pool = Get-MirrorPool '%s'
if ($pool.Count -ne 3) { throw 'Expected primary plus two mirrors' }
if ($pool[0].Purpose -ne 'primary' -or $pool[0].Path -ne (Get-PrimaryMirror)) { throw 'Primary must come first' }
if ($pool[1].Purpose -ne 'tests' -or !$pool[1].Ready) { throw 'Tests mirror not read' }
if ($pool[2].Purpose -ne 'review' -or $pool[2].Ready) { throw 'Review mirror not read as not ready' }
if ((Get-MirrorMutexName $pool[0].Path) -ne 'Local\DakaDaka-CI-Runner') { throw 'Primary keeps the old lock name' }
if ((Get-MirrorMutexName $pool[1].Path) -eq (Get-MirrorMutexName $pool[2].Path)) { throw 'Mirrors share a lock' }
""" % config)
            inside = ROOT / "Library" / "MirrorInside"
            config.write_text(json.dumps([{"path": str(inside)}]))
            self.shell(r"""
try { Get-MirrorPool '%s' | Out-Null; throw 'Mirror inside the source accepted' }
catch { if ($_.Exception.Message -notlike 'REFUSED:*overlaps*') { throw } }
""" % config)

    def test_free_mirror_selection_skips_a_busy_mirror_and_queues(self):
        with tempfile.TemporaryDirectory() as temp:
            a, b = Path(temp) / "ci_a", Path(temp) / "ci_b"
            a.mkdir(); b.mkdir()
            self.shell(r"""
$pool = @([pscustomobject]@{ Path = '%s'; Purpose = 'tests'; Ready = $true },
          [pscustomobject]@{ Path = '%s'; Purpose = 'tests'; Ready = $true })
$name = Get-MirrorMutexName $pool[0].Path
# another process holds the first mirror for a few seconds
$hold = ". ./Tools/MirrorGuard.ps1; `$m = Enter-MirrorRun '" + $name + "'; Start-Sleep -Seconds 6; Exit-MirrorRun `$m"
$child = Start-Process powershell.exe -ArgumentList @('-NoProfile', '-NonInteractive', '-Command', $hold) -PassThru -WindowStyle Hidden
Start-Sleep -Seconds 2
$pick = Enter-FreeMirrorRun 'tests' 5 $pool
try { if ($pick.Mirror -ne $pool[1].Path) { throw ('Expected the free second mirror, got ' + $pick.Mirror) } }
finally { Exit-MirrorRun $pick.Mutex }
# queueing: the first mirror's lock is taken once the holder finishes, instead of an immediate refusal
$queued = Enter-MirrorRun $name 30
Exit-MirrorRun $queued
$child.WaitForExit()
try { Enter-FreeMirrorRun 'review' 1 $pool | Out-Null; throw 'Review run took a tests mirror' }
catch { if ($_.Exception.Message -notlike 'REFUSED: no ready mirror*') { throw } }
""" % (a, b))

    def test_network_and_named_sets_stay_on_the_primary(self):
        self.shell(r"""
foreach ($set in @('fast', 'net', 'all', 'combat', 'visual', 'NetEcsSlice', 'Hands,NetEcsFloor', '')) {
    if (Test-PoolableGateSet $set) { throw ('Set must stay on the primary: ' + $set) }
}
foreach ($set in @('Hands', 'Visual,Hands', 'Hands, RetroVisual')) {
    if (!(Test-PoolableGateSet $set)) { throw ('Plain gate list should be poolable: ' + $set) }
}
""")
