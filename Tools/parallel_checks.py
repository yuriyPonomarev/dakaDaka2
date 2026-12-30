"""Independent Run-All jobs. The existing PowerShell runner owns locks and mirror validation."""
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
from pathlib import Path
import re
import subprocess


def ready_tests(root):
    path = root / "Logs/local-testing/mirror-pool.json"
    if not path.is_file():
        return []
    entries = json.loads(path.read_text(encoding="utf-8-sig"))
    if isinstance(entries, dict):
        entries = [entries]
    return [entry["path"] for entry in entries
            if entry.get("ready", True) and entry.get("purpose", "tests") == "tests"]


def partition(plan, primary, extras, sets):
    """Keep Playable and Net* on primary. Do not start a new Editor per gate."""
    if not plan["editMode"] and not plan["gates"] and not plan.get("playerBuild"):
        return []
    pool = [primary] + list(extras[:2])
    if len({str(p).casefold() for p in pool}) != len(pool):
        raise ValueError("Duplicate mirror in test pool")
    jobs = [dict(mirror=str(path), gates=[], editMode=False, editModeFilter=None, playerBuild=False)
            for path in pool]
    jobs[0]["playerBuild"] = plan.get("playerBuild", False)
    named = set(sets)  # 'visual' is a named set, 'Visual' is one local gate.
    local = []
    for gate in plan["gates"]:
        if gate.casefold().startswith("net") or gate in named:
            jobs[0]["gates"].append(gate)
        else:
            local.append(gate)
    # Reserve primary for network/build work. Prefer additional mirrors for ordinary checks.
    available = jobs[1:] or jobs
    if plan["editMode"]:
        edit = available[0]
        edit.update(editMode=True, editModeFilter=plan.get("editModeFilter") or "Emberdelve")
        if len(available) > 1:
            available = available[1:]
        elif extras and not jobs[0]["gates"] and not jobs[0]["playerBuild"]:
            available = jobs[:1]
    # Preserve the selected order inside each batch. Tiny lists share one startup.
    if len(available) == 2 and len(local) >= 8:
        mid = (len(local) + 1) // 2
        available[0]["gates"].extend(local[:mid])
        available[1]["gates"].extend(local[mid:])
    else:
        available[0]["gates"].extend(local)
    return [j for j in jobs if j["editMode"] or j["gates"] or j["playerBuild"]]


def execute(root, plan, evidence, no_cache, command):
    folder = evidence.with_suffix("")
    folder.mkdir()
    jobs = plan["parallelJobs"]
    print("Parallel run logs:", folder, flush=True)

    def launch(index, job):
        name = folder / str(index)
        selection = name.with_suffix(".json")
        payload = {**plan, **job, "parentPlan": str(evidence)}
        payload.pop("parallelJobs")
        selection.write_text(json.dumps(payload, indent=2), encoding="utf-8")
        args = command(payload, selection, no_cache) + ["-Mirror", job["mirror"]]
        args[1:1] = ["-NonInteractive", "-WindowStyle", "Hidden"]
        log = name.with_suffix(".log")
        with log.open("wb") as stream:
            result = subprocess.run(args, cwd=root, stdout=stream, stderr=subprocess.STDOUT,
                                    creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        stamps = re.findall(rb"(?m)^Evidence: .*?(\d{8}-\d{6}-\d{3})\s*$", log.read_bytes())
        stamp = stamps[-1].decode() if stamps else None
        record = root / "Logs/runs" / stamp / "run.json" if stamp else None
        success = False
        if result.returncode == 0 and record and record.is_file():
            run = json.loads(record.read_text(encoding="utf-8-sig"))
            success = (run["passed"] and run["stamp"] == stamp and
                       Path(run["selectionPlan"]).resolve() == selection.resolve() and
                       Path(run["mirror"]).resolve() == Path(job["mirror"]).resolve())
        return dict(mirror=job["mirror"], passed=success, stamp=stamp, exitCode=result.returncode, log=str(log))

    results = [None] * len(jobs)
    with ThreadPoolExecutor(max_workers=len(jobs)) as workers:
        pending = {workers.submit(launch, i, job): i for i, job in enumerate(jobs)}
        for task in as_completed(pending):
            i = pending[task]
            try:
                status = task.result()
            except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
                status = dict(mirror=jobs[i]["mirror"], passed=False, error=str(error))
            results[i] = status
            print("PASS" if status["passed"] else "FAIL", status, flush=True)
    passed = all(row["passed"] for row in results)
    (folder / "summary.json").write_text(json.dumps(dict(passed=passed, jobs=results), indent=2), encoding="utf-8")
    if passed and plan.get("playerChecks"):
        print("Player measurements are still pending:", " / ".join(plan["playerChecks"]))
    return 0 if passed else 1
