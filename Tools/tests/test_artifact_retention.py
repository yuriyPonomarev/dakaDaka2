"""Run the real retention rules against disposable output trees, without starting Unity."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]


@unittest.skipUnless(os.name == "nt", "Windows PowerShell runner")
class RetentionTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()

    def file(self, name, data=b'1'):
        f = self.root / name
        f.parent.mkdir(parents=True, exist_ok=True)
        f.write_bytes(data)
        return f

    def clean(self, body, apply=True, mirror=False, ok=True):
        script = r"""
$ErrorActionPreference = 'Stop'
. ./Tools/ArtifactRetention.ps1
$project = $env:RETENTION_FIXTURE
$stats = @{count=0;failed=0;bytes=0L}
$now = [datetime]::UtcNow.AddDays(2)
$KeepPlayable = 1
$KeepProofs = 3
$KeepCache = 1
$StaleHours = 1
$Apply = $env:RETENTION_APPLY -eq 'yes'
$isMirror = $env:RETENTION_MIRROR -eq 'yes'
""" + body + "\nif ($stats.failed) {throw 'Failed deletions'}"
        result = subprocess.run(
            ["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "RemoteSigned",
             "-Command", script], cwd=ROOT, capture_output=True, timeout=40,
            env=dict(os.environ, RETENTION_FIXTURE=str(self.root),
                     RETENTION_APPLY='yes' if apply else 'no', RETENTION_MIRROR='yes' if mirror else 'no'))
        self.assertEqual(result.returncode == 0, ok, result.stdout + result.stderr)

    def test_recordings_and_run_rotation(self):
        clips = [self.file(f"Logs/acceptance/run-{i}/video.mp4") for i in range(6)]
        logs = [self.file(f"Logs/runs/20260101-00000{i}-001/unity.log") for i in range(8)]
        protected = [self.file(f"Logs/acceptance/run-0/{n}") for n in
                     ("work.blend", "unknown.asset", "work.patch", "Source/normal.png", "tool.py")]
        protected += [self.file(n) for n in ("Logs/review/pin/frame.jpg", "Logs/review/pin/child/KEEP.txt",
                      "Logs/runs/20260101-000000-001/run.json", "Logs/acceptance/ecs-01/step-01.sha256",
                      "Logs/local-testing/config.json", "Assets/movie.mp4", "Logs/review/pin/file.log")]
        cmd = r"""
Get-ChildItem -LiteralPath $project -Recurse -File | ForEach-Object {
    if ($_.DirectoryName -match '(\d)(-001)?$') {
        $_.LastWriteTimeUtc = [datetime]::UtcNow.AddMinutes(2 + [int]$Matches[1])
    }
}
Clear-ReportHistory
"""
        self.clean(cmd, apply=False)
        self.assertTrue(all(f.exists() for f in clips + logs))
        self.clean(cmd)
        self.assertEqual([f.exists() for f in clips], [False]*3 + [True]*3)
        self.assertEqual([f.exists() for f in logs], [False]*3 + [True]*5)
        self.assertTrue(all(f.exists() for f in protected))

    def test_grace_period_size_budget_and_boundary(self):
        files = [self.file(f"Logs/review/{i}/movie.mp4", b'1234') for i in range(4)]
        self.clean("$now = [datetime]::UtcNow; Clear-ReportHistory")
        self.assertTrue(all(f.exists() for f in files))
        self.clean(r"""
$groups = foreach ($d in (Get-OutputDirectories "$project\Logs\review")) { Get-ArtifactGroup $d 'review' }
Clear-ArtifactHistory $groups 3 6
""")
        self.assertEqual(sum(f.exists() for f in files), 1)
        self.clean(r"Test-ArtifactPath (Join-Path $project '..\other\Logs')", ok=False)

    def test_players_and_cache(self):
        players = []
        for i in range(5):
            p = f"Builds/ECS-Example-{i}"
            self.file(p + "/UnityPlayer.dll")
            players.append(self.file(p + "/EmberdelveNet.exe"))
        save = self.file("Builds/ECS-Example-0/ECS-TestProfile/save.json")
        keep = self.file("Builds/ECS-Example-1/KEEP")
        baseline = self.file("Builds/EcsBaseline/step-01/EmberdelveNet.exe")
        self.clean("Clear-PlayerHistory")
        self.assertTrue(save.exists() and keep.exists() and baseline.exists())
        self.assertEqual(sum(f.exists() for f in players), 4)
        shared = 'a' * 32
        payload = self.file(f"Builds/HarnessCache/{shared}/player.exe")
        orphan = self.file("Builds/HarnessCache/" + 'b'*32 + "/player.exe")
        for char in 'ac':
            self.file("Builds/HarnessCache/" + char*64 + ".json", ('{"payload":"'+shared+'"}').encode())
        self.clean("Clear-MirrorHistory", mirror=True)
        self.assertTrue(payload.exists())
        self.assertFalse(orphan.exists())

    def test_invalid_manifest_is_not_a_path(self):
        self.file("Builds/HarnessCache/" + 'c'*64 + ".json", b'{"payload":"../../Assets"}')
        source = self.file("Assets/file")
        orphan = self.file("Builds/HarnessCache/" + 'b'*32 + "/player.exe")
        self.clean("Clear-MirrorHistory", mirror=True, ok=False)
        self.assertTrue(source.exists() and orphan.exists())
