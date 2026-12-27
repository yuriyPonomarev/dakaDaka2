using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Emberdelve.Combat;
using Emberdelve.Net.Rules;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Emberdelve.NetInventory.Tests.EditMode")]

namespace Emberdelve.Net
{
    // Opt-in baseline capture. Main thread only. No formatting, file writes or callbacks
    // during simulation. Keep the two server clocks separate and record the actual input
    // consumed, including fallback frames, not just what the owner tried to send.
    internal sealed class LegacyRaidTrace
    {
        internal static LegacyRaidTrace Current { get; private set; }
        private const int Limit = 262144;
        private readonly string _path;
        private readonly long _origin = Stopwatch.GetTimestamp();
        private readonly List<(double time, int frame, long tick, string phase, double ms)> _timings = new();
        private readonly List<(long tick, int player, uint generation, MoveFrameSource source, MoveInputFrame input, Vector3 pos)> _steps = new();
        private readonly List<(double time, int frame, uint generation, uint seq, ReconcileVerdict verdict, float cm)> _acks = new();
        private readonly List<(double time, int frame, long tick, ulong id, int attacker, int target, byte source, byte zone,
            float amount, bool blocked, bool parried, bool broken, bool killed)> _hits = new();
        private bool _truncated;

        private LegacyRaidTrace(string path) { _path = path; }
        private double Seconds => (Stopwatch.GetTimestamp() - _origin) / (double)Stopwatch.Frequency;

        internal static void Begin(string role, int port)
        {
            Begin(role, port, Environment.GetEnvironmentVariable("EMBER_ECS_TRACE_DIR"));
        }

        internal static void Begin(string role, int port, string root)
        {
            if (Current != null || string.IsNullOrWhiteSpace(root)) return;
            try
            {
                if (!Path.IsPathFullyQualified(root)) throw new ArgumentException("Expected an absolute trace directory.");
                string folder = Path.Combine(root, $"{port}-{role}-{Guid.NewGuid():N}");
                Directory.CreateDirectory(folder);
                Current = new LegacyRaidTrace(folder);
                Debug.Log("[EcsTrace] " + folder);
            }
            catch (Exception e) { Debug.LogWarning("[EcsTrace] disabled: " + e.Message); }
        }

        private bool Full(int count)
        {
            if (count < Limit) return false;
            _truncated = true;
            return true;
        }

        internal void Timing(string phase, long tick, long start)
        {
            double elapsed = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            if (!Full(_timings.Count)) _timings.Add((Seconds, Time.frameCount, tick, phase, elapsed));
        }

        internal void Step(long tick, int player, uint generation, MoveFrameSource source, in MoveInputFrame input, Vector3 pos)
        {
            if (!Full(_steps.Count)) _steps.Add((tick, player, generation, source, input, pos));
        }

        internal void Ack(uint generation, uint seq, in ReconcileOutcome outcome)
        {
            if (outcome.Verdict != ReconcileVerdict.Blend && outcome.Verdict != ReconcileVerdict.Snap) return;
            if (!Full(_acks.Count)) _acks.Add((Seconds, Time.frameCount, generation, seq, outcome.Verdict, outcome.Error * 100f));
        }

        // Server rows use combat entity IDs. A zero event ID means no spawned RPC carrier.
        internal void Resolved(CombatHitReport hit, ulong id)
        {
            if (!Full(_hits.Count))
                _hits.Add((Seconds, Time.frameCount, NetMovementServer.Current?.TickCount ?? -1, id,
                    hit.AttackerId, hit.TargetId, (byte)hit.Source, (byte)hit.Location, hit.Amount,
                    hit.Blocked, hit.Parried, hit.GuardBroken, hit.Killed));
        }

        // Client rows are received feedback (wire IDs), never predicted contacts.
        internal void Received(in CombatHitWire hit)
        {
            if (!Full(_hits.Count))
                _hits.Add((Seconds, Time.frameCount, -1, hit.EventId, hit.Attacker, hit.Target, hit.Source,
                    hit.Location, hit.Amount, hit.Blocked, hit.Parried, hit.GuardBroken, hit.Killed));
        }

        internal static void End()
        {
            var trace = Current;
            Current = null;
            if (trace == null) return;
            try { trace.Save(); }
            catch (Exception e) { Debug.LogWarning("[EcsTrace] incomplete: " + e.Message); }
        }

        private void Save()
        {
            double duration = Seconds;
            using (var file = Open("timings", "seconds,frame,movement_tick,phase,ms"))
                foreach (var t in _timings)
                    file.WriteLine(FormattableString.Invariant($"{t.time:R},{t.frame},{t.tick},{t.phase},{t.ms:R}"));
            using (var file = Open("movement", "tick,player,generation,source,seq,move_x,move_y,yaw,pitch,flags,x,y,z"))
                foreach (var s in _steps)
                {
                    var f = s.input;
                    file.WriteLine(FormattableString.Invariant($"{s.tick},{s.player},{s.generation},{s.source},{f.Seq},{f.MoveX:R},{f.MoveY:R},{f.Yaw:R},{f.Pitch:R},{f.Flags},{s.pos.x:R},{s.pos.y:R},{s.pos.z:R}"));
                }
            using (var file = Open("corrections", "seconds,frame,generation,seq,verdict,error_cm"))
                foreach (var a in _acks)
                    file.WriteLine(FormattableString.Invariant($"{a.time:R},{a.frame},{a.generation},{a.seq},{a.verdict},{a.cm:R}"));
            using (var file = Open("hits", "seconds,frame,movement_tick,event_id,attacker,target,source,zone,amount,blocked,parried,guard_broken,killed"))
                foreach (var h in _hits)
                    file.WriteLine(FormattableString.Invariant($"{h.time:R},{h.frame},{h.tick},{h.id},{h.attacker},{h.target},{h.source},{h.zone},{h.amount:R},{h.blocked},{h.parried},{h.broken},{h.killed}"));
            using (var file = Open("session", "duration_s,tick_hz,protocol,development,truncated"))
                file.WriteLine(FormattableString.Invariant($"{duration:R},{NetTuning.TickRate},{NetTuning.ProtocolVersion},{Debug.isDebugBuild},{_truncated}"));
        }

        private StreamWriter Open(string name, string header)
        {
            var writer = new StreamWriter(Path.Combine(_path, name + ".csv"), false, new UTF8Encoding(false));
            writer.WriteLine(header);
            return writer;
        }
    }
}
