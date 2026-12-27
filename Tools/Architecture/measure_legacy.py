"""Step 1 network recording. Invoke via Tools/Run-EcsBaseline.ps1 under its mirror lock."""
import argparse
import csv
import json
import math
import os
from pathlib import Path
import random
import re
import select
import socket
import statistics
import subprocess
import threading
import time
from collections import Counter, deque

ROOT = Path(__file__).resolve().parents[2]
EXE = ROOT.parent / "DakaDaka_ci/Builds/HarnessPlayers/net-final/EmberdelveNet.exe"
LOCAL = "127.0.0.1"
CLIENTS = ("warrior", "archer")


def require(ok, message):
    if not ok:
        raise RuntimeError(message)


def distribution(values):
    samples = sorted(values)
    if not samples:
        return {"count": 0}
    return {"count": len(samples), "median": statistics.median(samples),
            "p95": samples[math.ceil(.95 * len(samples)) - 1],
            "p99": samples[math.ceil(.99 * len(samples)) - 1], "max": samples[-1]}


def endpoint():
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind((LOCAL, 0))
    return sock


class Links:
    """One local UDP endpoint per client. Measure payload on ingress before dropping packets."""
    def __init__(self, server_port, rtt_ms, loss_pct, seed):
        self.server = (LOCAL, server_port)
        self.delay = rtt_ms / 2000
        self.loss = loss_pct / 100
        self.rng = random.Random(seed)
        self.routes = {endpoint(): name for name in CLIENTS}
        self.ports = {name: s.getsockname()[1] for s, name in self.routes.items()}
        self.packets = []
        self.failure = None
        self.stop = threading.Event()
        self.thread = threading.Thread(target=self.pump, daemon=True)

    def __enter__(self):
        self.thread.start()
        return self

    def __exit__(self, *_):
        self.stop.set()
        self.thread.join()
        for sock in self.routes:
            sock.close()
        if self.failure:
            raise self.failure

    def pump(self):
        peers, queue = {}, deque()
        try:
            while not self.stop.is_set():
                now = time.perf_counter()
                while queue and queue[0][0] <= now:
                    _, sock, data, target, row = queue.popleft()
                    sock.sendto(data, target)
                    row[-1] = (time.perf_counter() - row[0]) * 1000
                timeout = max(0, min(.01, queue[0][0] - now)) if queue else .01
                for sock in select.select(list(self.routes), [], [], timeout)[0]:
                    try:
                        data, sender = sock.recvfrom(65535)
                    except ConnectionResetError:  # loopback notification after a peer exits
                        continue
                    received = time.perf_counter()
                    if sender == self.server:
                        if sock not in peers:
                            continue
                        target, direction = peers[sock], "down"
                    elif sender[0] == LOCAL and peers.setdefault(sock, sender) == sender:
                        target, direction = self.server, "up"
                    else:
                        continue
                    dropped = self.rng.random() < self.loss
                    row = [received, self.routes[sock], direction, len(data), int(dropped), None]
                    self.packets.append(row)
                    if not dropped:
                        queue.append((received + self.delay, sock, data, target, row))
        except Exception as error:
            self.failure = error


def traffic(packets, start, seconds):
    result = {}
    for name in CLIENTS:
        for direction in ("up", "down"):
            bins = [0] * seconds
            dwell, lost, count = [], 0, 0
            for t, who, side, size, drop, duration in packets:
                if who != name or direction != side or not start <= t < start + seconds:
                    continue
                bins[int(t - start)] += size
                count += 1
                lost += drop
                if duration is not None:
                    dwell.append(duration)
            require(count and len(dwell) + lost == count, f"Incomplete traffic {name}/{direction}")
            result[name + "_" + direction] = {
                "udp_Bps": statistics.mean(bins), "peak_udp_Bps": max(bins), "packets": count,
                "lost": lost, "added_one_way_ms": distribution(dwell)}
    return result


def launch(folder, name, port, args):
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = subprocess.SW_HIDE
    role = "server" if name == "server" else "client"
    flags = ["-batchmode", "-nographics", "-disableaudio", "-logFile", str(folder / (name + ".log")),
             "-ember-net", role, "-ember-port", str(port), "-ember-net-autoquit", "330",
             "-ember-net-quit-file", str(folder / (name + ".quit")),
             "--ember-profile-dir", str(folder / (name + "-profile"))]
    env = dict(os.environ, EMBER_ECS_TRACE_DIR=str(folder / name), EMBER_RAID_AI="on")
    return subprocess.Popen([str(EXE), *flags, *args], cwd=EXE.parent, env=env, startupinfo=startup,
                            creationflags=subprocess.CREATE_NO_WINDOW)


def log(folder, name):
    file = folder / (name + ".log")
    return file.read_text(encoding="utf-8", errors="replace") if file.exists() else ""


def run_players(folder, port, links, pilot, movement_only):
    players = {}

    def wait_for(name, text, timeout=90):
        deadline = time.monotonic() + timeout
        while text not in log(folder, name):
            require(not links.failure, str(links.failure))
            for role, player in players.items():
                require(player.poll() is None, f"{role} exited early ({player.returncode})")
            require(time.monotonic() < deadline, f"Timeout in {name} waiting for {text}")
            time.sleep(.15)

    def finish(names):
        for name in names:
            (folder / (name + ".quit")).touch()
        for name in names:
            player = players[name]
            try:
                player.wait(30)
            except subprocess.TimeoutExpired:
                player.kill()
                player.wait(10)

    try:
        mode = (["-ember-net-max-players", "2", "-ember-net-no-enemies"] if movement_only
                else ["-ember-royale-mode", "duo"])
        players["server"] = launch(folder, "server", port, ["-ember-listen", "loopback", *mode])
        wait_for("server", "[server] ready scene=")
        marker = folder / "start"
        for name, yaw in zip(CLIENTS, (0, 180)):
            cycle = f"walk-square:1@{yaw},jump:1.9"
            script = ",".join([cycle] * (1 if pilot else 18))
            players[name] = launch(folder, name, links.ports[name], [
                "-ember-address", LOCAL, "-ember-slot", "ecs-" + name, "-ember-class", name,
                "-ember-net-connect-timeout", "60", "-ember-net-script-start-file", str(marker),
                "-ember-net-script", script])
        wait_for("server", "players=2 senders=2 registry=2" if movement_only else "Royale floor 1 started population=16")
        for name in CLIENTS:
            wait_for(name, "[client] prediction started")
            wait_for(name, "views=2 owned=1" if movement_only else "views=16 owned=1")
        marker.touch()
        origin = time.perf_counter()
        epoch = time.time()
        for name in CLIENTS:
            wait_for(name, "script chain done steps=", 180)
        duration = time.perf_counter() - origin
        require(duration >= (7 if pilot else 130), "Movement script stopped early")
    finally:
        try:
            finish([name for name in CLIENTS if name in players])
        finally:
            if "server" in players:
                finish(["server"])
    require(all(p.returncode == 0 for p in players.values()), f"Unclean exits {[(k,p.returncode) for k,p in players.items()]}")
    return origin, epoch, duration


def rows(folder, name):
    with (folder / (name + ".csv")).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def trace_window(folder, role, start, duration):
    trace, = (folder / role).glob("*")
    session, = rows(trace, "session")
    require(session["development"] == session["truncated"] == "False", "Not an intact Release trace")
    require(session["protocol"] == "57" and session["tick_hz"] == "30", "Unexpected legacy protocol")
    # Unity creates this directory immediately before starting its Stopwatch.
    # This is approximate across processes, not a way to time input latency.
    stamp = trace.stat()
    offset = start - getattr(stamp, "st_birthtime", stamp.st_ctime)
    require(offset >= 0 and offset + duration <= float(session["duration_s"]), f"Short {role} trace")
    return trace, offset


def movement_stats(player, steps, hits, offset, duration):
    points = [(float(r["x"]), float(r["z"])) for r in steps]
    travel = sum(math.dist(a, b) for a, b in zip(points, points[1:]))
    deaths = [float(r["seconds"]) - offset for r in hits if r["target"] == player and r["killed"] == "True"]
    death = min(deaths, default=None)
    return {"samples": len(steps),
            "nonzero_input": sum(float(r["move_x"]) != 0 or float(r["move_y"]) != 0 for r in steps),
            "travel_m": travel, "death_relative_s": death,
            "moving_and_alive": travel > 0 and (death is None or death >= duration)}


def analyze(folder, start, duration, movement_only=False):
    server_log = log(folder, "server")
    seed, layout = re.search(r"modular plan seed=(-?\d+) hash=([0-9A-F]+)", server_log).groups()
    bots = re.findall(r"bot admitted id=(\d+) party=\d+ floor=1", server_log)
    humans = dict(re.findall(r"admitted client=\d+ id=(\d+) party=\d+ slot=ecs-(\w+)", server_log))
    require(len(set(bots)) == (0 if movement_only else 14) and len(humans) == 2
            and set(humans.values()) == set(CLIENTS), "Wrong roster")
    result = {"map_seed": int(seed), "layout_hash": layout, "bots": len(bots)}
    server, offset = trace_window(folder, "server", start, duration)
    timings = [r for r in rows(server, "timings") if offset <= float(r["seconds"]) < offset + duration]
    for phase in ("movement", "server_update"):
        group = [r for r in timings if r["phase"] == phase]
        require(group, f"No samples for {phase}")
        result[phase + "_ms"] = distribution([float(r["ms"]) for r in group])
        result[phase + "_hz"] = len(group) / duration
    ticks = {r["movement_tick"] for r in timings if r["phase"] == "movement"}
    movements = rows(server, "movement")
    hits = rows(server, "hits")
    result["steps"] = {}
    result["fallback_steps"] = 0
    for player, name in humans.items():
        steps = [r for r in movements if r["player"] == player and r["tick"] in ticks]
        result["steps"][name] = movement_stats(player, steps, hits, offset, duration)
        result["fallback_steps"] += sum(r["source"] != "Queued" for r in steps)
    result["movement_window_valid"] = all(s["moving_and_alive"] for s in result["steps"].values())
    authority = comparable_hits(hits)
    result["hits"] = {"all": len(hits), "with_id": sum(authority.values()),
                      "blocked": sum(r["blocked"] == "True" for r in hits),
                      "parried": sum(r["parried"] == "True" for r in hits)}
    for name in CLIENTS:
        client, offset = trace_window(folder, name, start, duration)
        corrections = [r for r in rows(client, "corrections") if offset <= float(r["seconds"]) < offset + duration]
        feedback = comparable_hits(rows(client, "hits"))
        result[name] = {"correction_cm": distribution([float(r["error_cm"]) for r in corrections]),
                        "blends": sum(r["verdict"] == "Blend" for r in corrections),
                        "snaps": sum(r["verdict"] == "Snap" for r in corrections),
                        "matched": sum((feedback & authority).values()),
                        "missing": sum((authority - feedback).values()),
                        "unexpected": sum((feedback - authority).values())}
    return result


def comparable_hits(events):
    # The server records combat IDs and clients record wire IDs. Only the event ID is shared.
    return Counter((r["event_id"], r["source"], r["zone"], float(r["amount"]), r["blocked"],
                    r["parried"], r["guard_broken"], r["killed"]) for r in events if r["event_id"] != "0")


def summary_row(folder):
    run = json.loads((folder / "metrics.json").read_text())
    data = analyze(folder, run["origin_utc"] + run["warmup_s"], run["window_s"], run.get("movement_only", False))
    item = {key: run[key] for key in ("round", "rtt_ms", "loss_pct")}
    item.update(seed=data["map_seed"], layout=data["layout_hash"], bots=data["bots"],
                valid_motion=data["movement_window_valid"], tick_hz=round(data["movement_hz"], 3),
                update_hz=round(data["server_update_hz"], 3), movement_p95_ms=data["movement_ms"]["p95"],
                update_p95_ms=data["server_update_ms"]["p95"], fallback_steps=data["fallback_steps"],
                sender_events=data["hits"]["with_id"], blocked=data["hits"]["blocked"], parried=data["hits"]["parried"])
    for name in CLIENTS:
        info = data[name]
        steps = data["steps"][name]
        death = steps["death_relative_s"]
        fields = dict(matched=info["matched"], missing=info["missing"], unexpected=info["unexpected"],
                      blends=info["blends"], snaps=info["snaps"], max_cm=round(info["correction_cm"].get("max", 0), 2),
                      steps=steps["samples"], nonzero=steps["nonzero_input"], travel_m=round(steps["travel_m"], 1),
                      death_vs_window_start_s=round(death, 2) if death is not None else "")
        item.update({name + "_" + key: value for key, value in fields.items()})
    for side in ("up", "down"):
        links = [run["traffic"][name + "_" + side] for name in CLIENTS]
        fields = dict(mean_Bps=round(statistics.mean(v["udp_Bps"] for v in links)),
                      peak_Bps=max(v["peak_udp_Bps"] for v in links),
                      median_hold_ms=round(statistics.mean(v["added_one_way_ms"]["median"] for v in links), 3),
                      observed_loss_pct=round(100 * sum(v["lost"] for v in links) / sum(v["packets"] for v in links), 3))
        item.update({side + "_" + key: value for key, value in fields.items()})
    return item


def summarize(root):
    # Only complete sessions. A failed trial must remain visible alongside the results.
    trials = sorted(root.glob("round-*"))
    require(trials and not (root / "failures.json").exists(), "Missing or failed sessions")
    result = [summary_row(folder) for folder in trials]
    expected = {(r, t, p) for r in range(1, max(row["round"] for row in result) + 1)
                for t in (0, 50, 150) for p in (0, 1)}
    require({(row["round"], row["rtt_ms"], row["loss_pct"]) for row in result} == expected
            and len(result) == len(expected), "Incomplete network matrix")
    with (root / "rollup.tsv").open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=result[0].keys(), delimiter="\t")
        writer.writeheader()
        writer.writerows(result)
    print("Network sessions", len(result), "live movement windows", sum(r["valid_motion"] for r in result))


def record(root, index, rtt, loss, movement_only):
    pilot = index == 0
    folder = root / ("pilot" if pilot else f"round-{index:02}-rtt-{rtt}-loss-{loss}")
    folder.mkdir()
    print("Recording", folder.name)
    with endpoint() as reserved:
        port = reserved.getsockname()[1]
        links = Links(port, rtt, loss, 2700 + index)
    with links:
        origin, epoch, elapsed = run_players(folder, port, links, pilot, movement_only)
    with (folder / "packets.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["since_start_s", "client", "direction", "udp_bytes", "dropped", "hold_ms"])
        writer.writerows((row[0] - origin, *row[1:]) for row in links.packets)
    warmup, duration = (1, 5) if pilot else (65, 60)
    data = {"pilot": pilot, "round": index, "rtt_ms": rtt, "loss_pct": loss,
            "origin_utc": epoch, "script_s": elapsed, "warmup_s": warmup, "window_s": duration,
            "traffic": traffic(links.packets, origin + warmup, duration)}
    data["movement_only"] = movement_only
    data.update(analyze(folder, epoch + warmup, duration, movement_only))
    (folder / "metrics.json").write_text(json.dumps(data, indent=2) + "\n")
    if movement_only:
        require(data["movement_window_valid"], "Movement-only session did not keep both players moving and alive")
    print("Completed", folder.name, "movement Hz", round(data["movement_hz"], 2), "live window", data["movement_window_valid"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out", type=Path)
    parser.add_argument("--rounds", type=int, choices=range(1, 13), default=2)
    parser.add_argument("--pilot-only", action="store_true")
    parser.add_argument("--movement-only", action="store_true")
    parser.add_argument("--summarize", action="store_true")
    args = parser.parse_args()
    args.out = args.out.resolve()
    require(os.name == "nt" and args.out.parent == ROOT / "Logs/acceptance/ecs-01"
            and (args.out / "machine.json").exists(), "Start with Tools/Run-EcsBaseline.ps1")
    if args.summarize:
        summarize(args.out)
        return
    record(args.out, 0, 0, 0, args.movement_only)
    if args.pilot_only:
        return
    cases = [(rtt, loss) for loss in (0, 1) for rtt in (0, 50, 150)]
    failures = []
    for index in range(1, args.rounds + 1):
        for rtt, loss in cases if index % 2 else reversed(cases):
            try:
                record(args.out, index, rtt, loss, args.movement_only)
            except Exception as error:
                failures.append([index, rtt, loss, str(error)])
                print("Incomplete", failures[-1])
                (args.out / "failures.json").write_text(json.dumps(failures, indent=2))
                if len(failures) >= 3:
                    raise
    require(not failures, f"{len(failures)} incomplete cases")
    summarize(args.out)


if __name__ == "__main__":
    main()
