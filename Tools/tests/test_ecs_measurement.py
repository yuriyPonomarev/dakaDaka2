from pathlib import Path
import sys
import time
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Architecture"))
try:
    import measure_legacy as measure
finally:
    sys.path.pop(0)


class NetworkMeasurementTests(unittest.TestCase):
    def test_windows_drop_warmup_and_exclude_end_and_include_lost_bytes(self):
        rows = []
        for name in measure.CLIENTS:
            for direction in ("up", "down"):
                rows.extend([[t, name, direction, size, lost, dwell]
                             for t, size, lost, dwell in [(0, 900, 0, 1), (1, 25, 0, 25), (1.1, 5, 1, None),
                                                          (2, 10, 0, 26), (3, 800, 0, 30)]])
        result = measure.traffic(rows, 1, 2)
        self.assertEqual(len(result), 4)
        for link in result.values():
            self.assertEqual((20, 30, 1), (link["udp_Bps"], link["peak_udp_Bps"], link["lost"]))
            self.assertEqual(25.5, link["added_one_way_ms"]["median"])

    def test_delivery_matches_payload_and_preserves_duplicate_counts(self):
        hit = dict(event_id="5", source="0", zone="1", amount="20", blocked="False",
                   parried="False", guard_broken="False", killed="True")
        server = measure.comparable_hits([hit, dict(hit, event_id="0")])
        client = measure.comparable_hits([hit, hit, dict(hit, zone="2")])
        self.assertEqual(1, sum((server & client).values()))
        self.assertEqual(2, sum((client - server).values()))

    def test_dead_owners_keep_sending_commands_but_cannot_validate_motion(self):
        steps = [{"x": str(x), "z": "0", "move_x": "1", "move_y": "0"} for x in (0, 1, 2)]
        death = [{"target": "20", "killed": "True", "seconds": "35"}]
        for start in (10, 65):
            self.assertFalse(measure.movement_stats("20", steps, death, start, 60)["moving_and_alive"])
        self.assertTrue(measure.movement_stats("21", steps, death, 10, 60)["moving_and_alive"])
        self.assertFalse(measure.movement_stats("21", steps[:1] * 3, [], 10, 60)["moving_and_alive"])

    def test_nearest_rank_for_tail_latency(self):
        stats = measure.distribution(range(100, 0, -1))
        self.assertEqual((50.5, 95, 99), (stats["median"], stats["p95"], stats["p99"]))

    def test_both_loopback_routes_apply_delay_and_return_to_correct_client(self):
        with measure.endpoint() as server, measure.endpoint() as one, measure.endpoint() as two:
            for sock in (server, one, two):
                sock.settimeout(3)
            with measure.Links(server.getsockname()[1], 50, 0, 3) as links:
                start = time.perf_counter()
                for name, sock in zip(measure.CLIENTS, (one, two)):
                    sock.sendto(name.encode(), (measure.LOCAL, links.ports[name]))
                for _ in range(2):
                    data, peer = server.recvfrom(100)
                    server.sendto(data, peer)
                for name, sock in zip(measure.CLIENTS, (one, two)):
                    self.assertEqual(name.encode(), sock.recv(100))
                    self.assertGreaterEqual(time.perf_counter() - start, .049)
            self.assertEqual(4, len(links.packets))
            self.assertTrue(all(r[-1] >= 24.9 for r in links.packets))
