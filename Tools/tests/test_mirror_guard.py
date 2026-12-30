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
        # cmd.exe drops oversized PATH values inherited from some development shells.
        # Keep the actual Windows shell and Git discoverable inside this subprocess.
        paths = [str(Path(shutil.which(exe)).parent) for exe in ("powershell.exe", "git.exe", "cmd.exe")]
        result = subprocess.run(
            ["cmd.exe", "/d", "/c", "Tools\\net\\Build-NetPlayable.bat", str(ROOT / "Assets" / "invalid.exe")],
            cwd=ROOT, env=dict(os.environ, PATH=os.pathsep.join(paths)),
            capture_output=True, text=True, errors="replace", timeout=30)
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
        (runner / "MirrorGuard.ps1").write_text((ROOT / "Tools/MirrorGuard.ps1").read_text(encoding="utf-8") + """
function Resolve-TestMirror { return (Resolve-Path ../DakaDaka_ci).Path }
function Assert-NoRunnerLink { }
function Assert-MirrorIdle($target) {
    if ($target -ne (Resolve-Path ../DakaDaka_ci).Path) { throw 'Wrong mirror' }
}
function Enter-MirrorRun { }
function Exit-MirrorRun { }
function Get-PrimaryMirror { return (Resolve-Path ../DakaDaka_ci).Path }
function Get-MirrorPool { return @() }
function Resolve-PlayerBuildMirror { return Get-PrimaryMirror }
function Get-MirrorMutexName { return 'fixture' }
function Test-PoolableGateSet { return $false }
function Enter-FreeMirrorRun($purpose) {
    if ($purpose -ne 'primary') { throw 'Expected primary for unsynchronized builds or named sets' }
    return [pscustomobject]@{ Mirror = (Resolve-Path ../DakaDaka_ci).Path; Mutex = $null; MutexName = 'fixture' }
}
function Write-MirrorOwner { }
function Remove-MirrorOwner { }
function Resolve-VerificationOutput($target) { return $target }
""", encoding="utf-8")
        (source / "fixture.exe").touch()
        return source

    def test_shader_seed_adds_blobs_only_and_preserves_existing_entries(self):
        with tempfile.TemporaryDirectory() as tmp:
            src = self.fixture_runner_source(tmp, "Seed-BuildShaders.ps1")
            primary = Path(tmp) / "DakaDaka_ci"
            target = Path(tmp) / "worker"
            directory = "Library/ShaderCache/shader/Sample/ab"
            for project in primary, target:
                (project / directory).mkdir(parents=True)
                (project / "ProjectSettings").mkdir()
                (project / "ProjectSettings/ProjectVersion.txt").write_text("6000.2.5f1")
            (primary / directory / "new.bin").write_bytes(b"new")
            (primary / directory / "keep.bin").write_bytes(b"source")
            (primary / directory / "ignore.tmp").write_bytes(b"incomplete")
            (target / directory / "keep.bin").write_bytes(b"local")
            (target / directory / "extra.bin").write_bytes(b"extra")
            guard = src / "Tools/MirrorGuard.ps1"
            with guard.open("a", encoding="utf-8") as f:
                f.write("""
function Resolve-PlayerBuildMirror($path) { return (Resolve-Path $path).Path }
function Assert-MirrorIdle($path) { }
function Get-MirrorMutexName($path) { return $path }
""")
            self.shell(r"""
& ./Tools/Seed-BuildShaders.ps1 -Mirror ../worker -WaitSeconds 0
if ($LASTEXITCODE -ne 0) { throw 'Seed failed' }
""", cwd=src)
            files = {f.name: f.read_bytes() for f in (target / directory).iterdir()}
            self.assertEqual(files, {"keep.bin": b"local", "new.bin": b"new", "extra.bin": b"extra"})
            (target / "ProjectSettings/ProjectVersion.txt").write_text("other")
            self.shell(r"""
try { & ./Tools/Seed-BuildShaders.ps1 -Mirror ../worker -WaitSeconds 0; throw 'Wrong version accepted' }
catch { if ($_.Exception.Message -ne 'Unity project versions differ') { throw } }
""", cwd=src)

    def test_build_mirror_origin_and_network_restrictions(self):
        self.shell(r"""
function Resolve-TestMirror($path) { return $path }
function Get-PrimaryMirror { return 'primary' }
function Get-MirrorPool {
    @([pscustomobject]@{Path='cold'; Purpose='tests'; Ready=$false},
      [pscustomobject]@{Path='review'; Purpose='review'; Ready=$true},
      [pscustomobject]@{Path='worker'; Purpose='tests'; Ready=$true})
}
foreach ($good in 'primary','worker') {
    if ((Resolve-PlayerBuildMirror $good) -ne $good) { throw 'Valid build mirror refused' }
}
foreach ($bad in 'cold','review','unknown') {
    try { Resolve-PlayerBuildMirror $bad; throw 'Unsafe origin accepted' }
    catch { if ($_.Exception.Message -notlike 'REFUSED: builds require*') { throw } }
}
""")
        self.shell(r"""
try { & ./Tools/Run-All.ps1 -SkipGates -Build -Purpose review; throw 'Build allowed on review' }
catch { if ($_.Exception.Message -notlike 'REFUSED: the review mirror*') { throw } }
$extra = Get-MirrorPool | Where-Object { $_.Ready -and $_.Purpose -eq 'tests' } | Select-Object -First 1
if ($extra) {
    foreach ($argsForRun in @(@{Set='NetEcsRaid'},@{Set='fast'},@{Build=$true;SkipGates=$true;Release=$true;MeasureReleaseBuild=$true;NoBuildCache=$true})) {
        try { & ./Tools/Run-All.ps1 -Mirror $extra.Path @argsForRun -NoSync -UnityExe 'unused'; throw 'Invalid routing' }
        catch { if ($_.Exception.Message -notlike 'REFUSED: named gate sets*') { throw } }
    }
    try { & ./Tools/Run-All.ps1 -Build -SkipGates -PlayableOutput (Join-Path $extra.Path 'Builds/evil.exe') -NoSync -UnityExe 'unused'; throw 'Mirror output accepted' }
    catch { if ($_.Exception.Message -notlike 'REFUSED: choose a build output*') { throw } }
}
""")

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

    def test_running_compiler_shares_and_releases_mirror_cpu_limit(self):
        # A tiny hidden parent and child stand in for the editor and an already running Burst process.
        self.shell(r"""
. ./Tools/Play-Performance.ps1
$fast = Get-DakaPerformanceMask
if (!$fast) { return }
Add-Type -Path ./Tools/MirrorCpuBudget.cs
$script = @'
Start-Sleep -Milliseconds 400
$p = Start-Process powershell.exe -ArgumentList '-NoProfile -NonInteractive -Command "Start-Sleep -Seconds 4"' -WindowStyle Hidden -PassThru
Write-Output $p.Id
$p.WaitForExit()
'@
$arg = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
$path = [IO.Path]::GetTempFileName()
$editor = Start-Process powershell.exe -ArgumentList "-NoProfile -NonInteractive -EncodedCommand $arg" -RedirectStandardOutput $path -WindowStyle Hidden -PassThru
try {
    $full = $editor.ProcessorAffinity.ToInt64()
    $slow = $full -band (-bnot $fast)
    if (($fast -band $full) -ne $fast -or ([Convert]::ToString($slow,2) -replace '0','').Length -lt 4 -or
        ([Convert]::ToString($fast,2) -replace '0','').Length -lt 6) { return }
    $job = [Daka.MirrorCpuBudget]::new($editor,$fast)
    do {
        Start-Sleep -Milliseconds 50
        $id = Get-Content -LiteralPath $path -First 1
        if ($editor.HasExited) { throw 'Child process did not start' }
    } while (!$id)
    $child = Get-Process -Id $id
    foreach ($playing in $true, $true, $false) {
        $job.Update($playing)
        $want = if ($playing) { $slow } else { $full }
        foreach ($p in $editor, $child) {
            $p.Refresh()
            if ($p.ProcessorAffinity.ToInt64() -ne $want) { throw 'Wrong mirror affinity' }
        }
    }
} finally {
    if ($job) { $job.Dispose() }
    $editor.WaitForExit()
    $editor.Dispose()
    if ($child) { $child.Dispose() }
    Remove-Item -LiteralPath $path
}
""")

    def test_only_normal_priority_mirror_editors_yield(self):
        self.shell(r"""
function Start-Process($FilePath, $ArgumentList, [switch]$PassThru, $WindowStyle) {
    if ($WindowStyle -ne 'Hidden' -or !$PassThru -or $FilePath -ne 'fixture.exe' -or $ArgumentList -notcontains '-batchmode') {
        throw 'Unexpected editor launch'
    }
    return $owned
}
foreach ($priority in 'Normal', 'Idle', 'BelowNormal') {
    $owned = [pscustomobject]@{PriorityClass = [Diagnostics.ProcessPriorityClass]$priority}
    $editor = Start-MirrorEditor -UnityExe 'fixture.exe' -UnityArgs @('-batchmode', '-nographics')
    if (![object]::ReferenceEquals($editor, $owned)) { throw 'Lost ownership of process' }
    $expected = if ($priority -eq 'Normal') { 'BelowNormal' } else { $priority }
    if ($editor.PriorityClass.ToString() -ne $expected) { throw 'Unexpected mirror priority' }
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

    def test_editmode_batch_checks_each_filter_and_stops_only_on_compilation_errors(self):
        with tempfile.TemporaryDirectory() as temp:
            source = self.fixture_runner_source(temp, "Run-All.ps1", "Run-EmberdelveEditModeTests.ps1")
            self.shell(r"""
function Start-Process($FilePath, $ArgumentList, [switch]$PassThru, $WindowStyle) {
    $code = 0
    if ($ArgumentList -contains '-testResults') {
        $filter = $ArgumentList[[array]::IndexOf($ArgumentList, '-testFilter') + 1]
        if ($filter -cne 'Example.First;Example.Other.Case') { throw 'Incorrect filter' }
        $xml = $ArgumentList[[array]::IndexOf($ArgumentList, '-testResults') + 1].Trim('"')
        if ($mode -eq 'compile') {
            $log = $ArgumentList[[array]::IndexOf($ArgumentList, '-logFile') + 1].Trim('"')
            Set-Content -LiteralPath $log -Value 'Broken.cs(9,1): error CS0103: unknown name'
            $code = 1
        } else {
            $other = if ($mode -eq 'partial') { 'Example.Other.CaseExtra' } else { 'Example.Other.Case(1)' }
            $result = '<test-run total="2" failed="0" skipped="0" inconclusive="0" duration="0,75" result="Passed">' +
                      '<test-case fullname="Example.First.A"/><test-case fullname="' + $other + '"/></test-run>'
            Set-Content -LiteralPath $xml -Value $result
        }
    } elseif ($ArgumentList -contains '-emberOut' -and $mode -ne 'compile') {
        $out = $ArgumentList[[array]::IndexOf($ArgumentList, '-emberOut') + 1].Trim('"')
        if ($mode -eq 'gate-compile') {
            Set-Content -LiteralPath (Join-Path $out 'unity.log') -Value 'Broken.cs(9,1): error CS0103: unknown name'
            $code = 1
        } else {
            Set-Content -LiteralPath (Join-Path $out 'summary.json') -Value '{"passed":true}'
        }
    } else { throw 'Unexpected additional Unity launch' }
    $fake = [pscustomobject]@{ Handle=0; Id=42; ExitCode=$code }
    $fake | Add-Member ScriptMethod WaitForExit { return $true }
    $fake | Add-Member ScriptMethod Refresh { }
    return $fake
}
$common = @{Set='Example'; EditMode=$true; NoSync=$true; NoClean=$true; UnityExe=(Join-Path (Get-Location) 'fixture.exe')}
foreach ($invalid in @('A;;B','A;','A; B','A;-quit','A;B*')) {
    try { & ./Tools/Run-All.ps1 @common -EditModeFilter $invalid; throw 'Unsafe filter accepted' }
    catch [System.Management.Automation.ParameterBindingException] { }
}
foreach ($mode in @('both','partial','compile','gate-compile')) {
    & ./Tools/Run-All.ps1 @common -EditModeFilter 'Example.First;Example.Other.Case' -Build:($mode -like '*compile')
    if (($LASTEXITCODE -eq 0) -ne ($mode -eq 'both')) { throw 'Incorrect batch verdict' }
    $dir = Get-ChildItem Logs/runs -Directory | Sort-Object Name -Descending | Select-Object -First 1
    $run = Get-Content -LiteralPath (Join-Path $dir.FullName 'run.json') -Raw | ConvertFrom-Json
    if ($run.editmode.filter -ne 'Example.First;Example.Other.Case') { throw 'Lost filter' }
    if ($mode -eq 'compile') {
        if ($run.gates -or $run.build -or $run.passed) { throw 'Retried failed compilation' }
    } elseif (!$run.gates -or $run.editmode.nunitSeconds -ne 0.75 -or $null -eq $run.phaseSeconds.gates) {
        throw 'Missing timing or independent gate result'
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
# Synchronize with the competing runner instead of guessing its startup time.
$ready = [Threading.EventWaitHandle]::new($false, 'ManualReset', "$name-ready")
$finish = [Threading.EventWaitHandle]::new($false, 'ManualReset', "$name-finish")
$hold = @'
$ErrorActionPreference = 'Stop'
. ./Tools/MirrorGuard.ps1
$m = Enter-MirrorRun 'LOCK_NAME'
try {
    [void][Threading.EventWaitHandle]::OpenExisting('LOCK_NAME-ready').Set()
    if (![Threading.EventWaitHandle]::OpenExisting('LOCK_NAME-finish').WaitOne(12000)) { exit 1 }
    Start-Sleep -Milliseconds 200
} finally { Exit-MirrorRun $m }
'@
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($hold.Replace('LOCK_NAME',$name)))
$child = Start-Process powershell.exe -ArgumentList @('-NoProfile', '-NonInteractive', '-EncodedCommand', $encoded) -PassThru -WindowStyle Hidden
try {
    if (!$ready.WaitOne(10000)) { throw 'Mirror holder did not start' }
    $pick = Enter-FreeMirrorRun 'tests' 0 $pool
    try { if ($pick.Mirror -ne $pool[1].Path) { throw ('Expected the free second mirror, got ' + $pick.Mirror) } }
    finally { Exit-MirrorRun $pick.Mutex }
    [void]$finish.Set()
    $queued = Enter-MirrorRun $name 5
    Exit-MirrorRun $queued
} finally {
    [void]$finish.Set()
    $child.WaitForExit()
    $ready.Dispose()
    $finish.Dispose()
}
if ($child.ExitCode -ne 0) { throw 'Mirror holder failed' }
try { Enter-FreeMirrorRun 'review' 1 $pool | Out-Null; throw 'Review run took a tests mirror' }
catch { if ($_.Exception.Message -notlike 'REFUSED: no ready mirror*') { throw } }
""" % (a, b))

    def test_test_mirrors_preferred_and_primary_can_be_reserved(self):
        self.shell(r"""
$pool = @([pscustomobject]@{ Path = "C:\temp\$PID\primary"; Purpose = 'primary'; Ready = $true },
          [pscustomobject]@{ Path = "C:\temp\$PID\cold"; Purpose = 'tests'; Ready = $false },
          [pscustomobject]@{ Path = "C:\temp\$PID\review"; Purpose = 'review'; Ready = $true },
          [pscustomobject]@{ Path = "C:\temp\$PID\a"; Purpose = 'tests'; Ready = $true },
          [pscustomobject]@{ Path = "C:\temp\$PID\b"; Purpose = 'tests'; Ready = $true })
function Assert-MirrorIdle($path) {
    if ($path -in $busy) { throw 'Unity is running' }
}
function Assert-Pick($purpose, $index, [switch]$ForBuild) {
    $pick = Enter-FreeMirrorRun $purpose 0 $pool -ForBuild:$ForBuild
    try { if ($pick.Mirror -ne $pool[$index].Path) { throw "Wrong mirror for $purpose" } }
    finally { Exit-MirrorRun $pick.Mutex }
}
$busy = @()
Assert-Pick tests 3
Assert-Pick tests 4 -ForBuild
Assert-Pick primary 0
$busy = @($pool[4].Path)
Assert-Pick additional 3 -ForBuild
$busy = @($pool[3].Path)
Assert-Pick additional 4
$busy += $pool[4].Path
Assert-Pick tests 0
try { Enter-FreeMirrorRun tests 0 $pool -ForBuild; throw 'Build took reserved primary' }
catch { if ($_.Exception.Message -notlike 'REFUSED: no free mirror*') { throw } }
$single = Enter-FreeMirrorRun tests 0 @($pool[0],$pool[1],$pool[2]) -ForBuild
try { if ($single.Mirror -ne $pool[0].Path) { throw 'No fallback without ready workers' } }
finally { Exit-MirrorRun $single.Mutex }
try { Enter-FreeMirrorRun additional 0 $pool; throw 'Reserved primary used' }
catch { if ($_.Exception.Message -notlike 'REFUSED: no free mirror*') { throw } }
""")

    def test_final_player_lease_excludes_publishers_but_leaves_primary_free(self):
        self.shell(r"""
$primary = "Local\DakaDaka-Test-Primary-$PID"
$review = "Local\DakaDaka-Test-Review-$PID"
$player = "Local\DakaDaka-Test-Player-$PID"
function Get-FinalPlayerMutexName { return $player }
$pair = Enter-MirrorRun $review -WithFinalPlayer
try {
    $child = @'
$ErrorActionPreference = 'Stop'
. ./Tools/MirrorGuard.ps1
function Get-FinalPlayerMutexName { return 'PLAYER_LOCK' }
try { Enter-MirrorRun 'PRIMARY_LOCK' -WithFinalPlayer; exit 1 }
catch { if ($_.Exception.Message -notlike 'REFUSED: another runner*') { throw } }
try { Enter-MirrorRun 'REVIEW_LOCK'; exit 2 }
catch { if ($_.Exception.Message -notlike 'REFUSED: another runner*') { throw } }
$proof = Enter-MirrorRun 'PRIMARY_LOCK'
Exit-MirrorRun $proof
'@
    $child = $child.Replace('PLAYER_LOCK',$player).Replace('PRIMARY_LOCK',$primary).Replace('REVIEW_LOCK',$review)
    & powershell.exe -NoProfile -NonInteractive -Command $child
    if ($LASTEXITCODE -ne 0) { throw 'Player protection failed' }
} finally { Exit-MirrorRun $pair }
$baseline = Enter-MirrorRun $primary -WithFinalPlayer
Exit-MirrorRun $baseline
""")

    def test_network_and_named_sets_stay_on_the_primary(self):
        self.shell(r"""
foreach ($set in @('fast', 'net', 'all', 'combat', 'visual', 'ecs', 'NetEcsSlice', 'Hands,NetEcsFloor', '')) {
    if (Test-PoolableGateSet $set) { throw ('Set must stay on the primary: ' + $set) }
}
foreach ($set in @('Hands', 'Visual,Hands', 'Hands, RetroVisual')) {
    if (!(Test-PoolableGateSet $set)) { throw ('Plain gate list should be poolable: ' + $set) }
}
""")
