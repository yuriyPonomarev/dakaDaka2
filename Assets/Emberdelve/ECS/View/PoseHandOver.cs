using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// The hand-over from what a body showed to a new motion source (a strike, the next strike of a combo, a reaction, the guard,
    /// a shot), on a pose written as flat numbers.
    /// The step the source changes, the shown pose runs on at the pace it had (none after an impact). From the next step the new
    /// source's own pace is known. The difference between the two and the difference of their paces then die away along the
    /// least-jerk (quintic) curve of the hand-over's length, which ends with no difference, pace or acceleration left
    /// (inertialization). One step later the curve is laid again from the same start with the new source's pace and
    /// acceleration read over three of its steps: a source that starts fast and slows (the guard's raise) otherwise handed
    /// its slowing to a body at rest, which then moved backwards.
    /// Turns (unit quaternions) and directions (unit vectors) are handed over as turns: their difference is the turn from the
    /// target's to the shown one. Taken number by number, a hand turned far between two sources passed close to no turn at all
    /// and flipped (the guard's hand 331 degrees in a frame).
    /// Two earlier versions surged at the start (owner, 7 Dec 2026: no jerk of the weapon or the body anywhere).
    /// A crossfade from the last pose held still started each motion from a standstill, and the body ran after the target.
    /// A critically damped difference spent most of itself in the first two frames.
    /// The reference's clips start already moving (its montages blend them in), so a body at rest has to pick up their pace;
    /// the curve spreads that over the whole hand-over, and the speed rises and falls once.
    /// A source that goes on from where the shown pose is (a shot out of the crossbow's aim, the bow's release out of its hold)
    /// is handed over from its own start instead: the shown pose takes its pace at once and only the start's difference to the
    /// shown pose dies away. Handed over as a new motion, the shot stood still for two frames and then kicked (the crossbow's
    /// grip 0, 2, 5, 2 cm a frame against the reference's 5, 4, 1).
    /// </summary>
    public sealed class PoseHandOver
    {
        private readonly int _count;
        private readonly int[] _turns, _dirs;
        private readonly bool[] _plain;
        private readonly float[] _shown, _before, _lastTarget, _lastTarget2, _x0, _v0, _a0, _pace, _start;
        private readonly Vector3[] _rx0, _rv0, _ra0, _rpace;
        private float _lastDt, _targetDt, _t, _length;
        private bool _hasShown, _hasBefore, _hasLastTarget, _starting, _active, _replan, _pending, _pendingImpact, _pendingStart;

        /// <param name="count">Numbers in a pose.</param>
        /// <param name="turns">Where unit quaternions start (four numbers each).</param>
        /// <param name="dirs">Where unit directions start (three numbers each).</param>
        public PoseHandOver(int count, int[] turns, int[] dirs)
        {
            _count = count;
            _turns = turns ?? new int[0];
            _dirs = dirs ?? new int[0];
            _plain = new bool[count];
            for (int j = 0; j < count; j++) _plain[j] = true;
            foreach (int q in _turns) for (int k = 0; k < 4; k++) _plain[q + k] = false;
            foreach (int d in _dirs) for (int k = 0; k < 3; k++) _plain[d + k] = false;
            _shown = new float[count]; _before = new float[count]; _lastTarget = new float[count]; _lastTarget2 = new float[count];
            _x0 = new float[count]; _v0 = new float[count]; _a0 = new float[count]; _pace = new float[count]; _start = new float[count];
            int rotations = _turns.Length + _dirs.Length;
            _rx0 = new Vector3[rotations]; _rv0 = new Vector3[rotations]; _ra0 = new Vector3[rotations]; _rpace = new Vector3[rotations];
        }

        /// <summary>A hand-over is under way (the shown pose is not yet the target's).</summary>
        public bool Active => _starting || _active || _pending;

        /// <summary>Forget what was shown: the next step shows its target as it is.</summary>
        public void Reset() { _hasShown = _hasBefore = _hasLastTarget = _starting = _active = _replan = _pending = _pendingImpact = _pendingStart = false; }

        /// <summary>
        /// This step's shown numbers into <paramref name="result"/> for <paramref name="target"/>. <paramref name="switched"/>: the
        /// source changed this step; <paramref name="impact"/>: the change is a knock (the pace is lost); <paramref name="seconds"/>:
        /// the hand-over's length; <paramref name="start"/>: the new source's own start, when it goes on from the shown pose.
        /// </summary>
        public void Step(float[] target, bool switched, bool impact, float seconds, float dt, float[] result, float[] start = null)
        {
            if (switched)
            {
                _pending = true; _pendingImpact |= impact; _pendingStart = start != null;
                if (start != null) System.Array.Copy(start, _start, _count);
            }
            if (!(dt > 1e-6f))
            {
                // No time passed: show what was shown (or the target, at the very start); a change waits for the next step.
                System.Array.Copy(_hasShown ? _shown : target, result, _count);
                if (!_hasShown) { System.Array.Copy(target, _shown, _count); _hasShown = true; }
                System.Array.Copy(target, _lastTarget, _count); _hasLastTarget = true;
                return;
            }
            if (_pending && _hasShown && _pendingStart) GoOn(seconds, dt);
            if (_pending && _hasShown && !_pendingStart)
            {
                // This step the shown pose runs on at its own pace.
                float k = !_pendingImpact && _hasBefore && _lastDt > 1e-5f ? 1f / _lastDt : 0f;
                for (int j = 0; j < _count; j++)
                {
                    if (!_plain[j]) continue;
                    _pace[j] = _v0[j] = (_shown[j] - _before[j]) * k;
                    result[j] = _shown[j] + _v0[j] * dt;
                }
                for (int e = 0; e < _turns.Length; e++)
                {
                    int q = _turns[e];
                    Quaternion shown = GetQ(_shown, q);
                    _rpace[e] = _rv0[e] = Between(GetQ(_before, q), shown) * k;
                    SetQ(result, q, Exp(_rv0[e] * dt) * shown);
                }
                for (int e = 0; e < _dirs.Length; e++)
                {
                    int d = _dirs[e], r = _turns.Length + e;
                    Vector3 shown = GetV(_shown, d);
                    _rpace[r] = _rv0[r] = Between(GetV(_before, d), shown) * k;
                    SetV(result, d, Exp(_rv0[r] * dt) * shown);
                }
                _starting = true; _active = false; _length = Mathf.Max(seconds, 2f * dt);
            }
            else if (_starting)
            {
                // The new source's pace is known: the difference and the difference of the paces from here.
                for (int j = 0; j < _count; j++)
                {
                    if (!_plain[j]) continue;
                    float here = _shown[j] + _v0[j] * dt;
                    _x0[j] = here - target[j];
                    _v0[j] -= (target[j] - _lastTarget[j]) / dt;
                    _a0[j] = 0f;
                    result[j] = here;
                }
                for (int e = 0; e < _turns.Length; e++)
                {
                    int q = _turns[e];
                    Quaternion here = Exp(_rv0[e] * dt) * GetQ(_shown, q), now = GetQ(target, q);
                    _rx0[e] = Between(now, here);
                    _rv0[e] -= Between(GetQ(_lastTarget, q), now) / dt;
                    _ra0[e] = Vector3.zero;
                    SetQ(result, q, here);
                }
                for (int e = 0; e < _dirs.Length; e++)
                {
                    int d = _dirs[e], r = _turns.Length + e;
                    Vector3 here = Exp(_rv0[r] * dt) * GetV(_shown, d), now = GetV(target, d);
                    _rx0[r] = Between(now, here);
                    _rv0[r] -= Between(GetV(_lastTarget, d), now) / dt;
                    _ra0[r] = Vector3.zero;
                    SetV(result, d, here);
                }
                _starting = false; _active = true; _replan = true; _t = 0f;
            }
            else if (_active)
            {
                if (_replan) Replan(target, dt);
                _t += dt;
                if (_t >= _length) { _active = false; System.Array.Copy(target, result, _count); }
                else
                {
                    float s = _t / _length, s2 = s * s, s3 = s2 * s, s4 = s3 * s, s5 = s4 * s;
                    // The curve's weights for the start's difference, pace and acceleration.
                    float cx = 1f - 10f * s3 + 15f * s4 - 6f * s5, cv = (s - 6f * s3 + 8f * s4 - 3f * s5) * _length;
                    float ca = (.5f * s2 - 1.5f * s3 + 1.5f * s4 - .5f * s5) * _length * _length;
                    for (int j = 0; j < _count; j++)
                        if (_plain[j]) result[j] = target[j] + _x0[j] * cx + _v0[j] * cv + _a0[j] * ca;
                    for (int e = 0; e < _turns.Length; e++)
                    {
                        int q = _turns[e];
                        SetQ(result, q, Exp(_rx0[e] * cx + _rv0[e] * cv + _ra0[e] * ca) * GetQ(target, q));
                    }
                    for (int e = 0; e < _dirs.Length; e++)
                    {
                        int d = _dirs[e], r = _turns.Length + e;
                        SetV(result, d, Exp(_rx0[r] * cx + _rv0[r] * cv + _ra0[r] * ca) * GetV(target, d));
                    }
                }
            }
            else System.Array.Copy(target, result, _count);
            _pending = _pendingImpact = _pendingStart = false;

            if (_hasShown) { System.Array.Copy(_shown, _before, _count); _hasBefore = true; _lastDt = dt; }
            System.Array.Copy(result, _shown, _count); _hasShown = true;
            System.Array.Copy(_lastTarget, _lastTarget2, _count);
            System.Array.Copy(target, _lastTarget, _count); _hasLastTarget = true; _targetDt = dt;
        }

        // A source that goes on from the shown pose: only its start's difference to the shown pose dies away along the curve
        // (no difference of pace), from this step on.
        private void GoOn(float seconds, float dt)
        {
            for (int j = 0; j < _count; j++)
            {
                if (!_plain[j]) continue;
                _x0[j] = _shown[j] - _start[j]; _v0[j] = 0f; _a0[j] = 0f;
            }
            for (int e = 0; e < _turns.Length; e++)
            {
                int q = _turns[e];
                _rx0[e] = Between(GetQ(_start, q), GetQ(_shown, q)); _rv0[e] = _ra0[e] = Vector3.zero;
            }
            for (int e = 0; e < _dirs.Length; e++)
            {
                int d = _dirs[e], r = _turns.Length + e;
                _rx0[r] = Between(GetV(_start, d), GetV(_shown, d)); _rv0[r] = _ra0[r] = Vector3.zero;
            }
            _starting = false; _active = true; _replan = false; _t = 0f; _length = Mathf.Max(seconds, 2f * dt);
        }

        // The curve laid again from its start (the step after the change) with the new source's pace and acceleration there,
        // read from its targets at the change, at the start and now. The shown pose ran on at an even pace: no acceleration.
        private void Replan(float[] target, float dt)
        {
            _replan = false;
            float h0 = Mathf.Max(_targetDt, 1e-5f), h1 = dt, mid = .5f * (h0 + h1);
            for (int j = 0; j < _count; j++)
            {
                if (!_plain[j]) continue;
                float before = (_lastTarget[j] - _lastTarget2[j]) / h0, after = (target[j] - _lastTarget[j]) / h1;
                _v0[j] = _pace[j] - .5f * (before + after);
                _a0[j] = -(after - before) / mid;
            }
            for (int e = 0; e < _turns.Length; e++)
            {
                int q = _turns[e];
                Quaternion t2 = GetQ(_lastTarget2, q), t1 = GetQ(_lastTarget, q), t0 = GetQ(target, q);
                Vector3 before = Between(t2, t1) / h0, after = Between(t1, t0) / h1;
                _rv0[e] = _rpace[e] - .5f * (before + after);
                _ra0[e] = -(after - before) / mid;
            }
            for (int e = 0; e < _dirs.Length; e++)
            {
                int d = _dirs[e], r = _turns.Length + e;
                Vector3 t2 = GetV(_lastTarget2, d), t1 = GetV(_lastTarget, d), t0 = GetV(target, d);
                Vector3 before = Between(t2, t1) / h0, after = Between(t1, t0) / h1;
                _rv0[r] = _rpace[r] - .5f * (before + after);
                _ra0[r] = -(after - before) / mid;
            }
        }

        /// <summary>What the body ended up showing this step, when the caller changed the result (a weapon put back in a hand).</summary>
        public void Shown(float[] numbers) { if (_hasShown) System.Array.Copy(numbers, _shown, _count); }

        // ---- Turns as rotation vectors (radians about their axis) -------------------------------------------------------

        private static Quaternion GetQ(float[] a, int i)
        {
            float x = a[i], y = a[i + 1], z = a[i + 2], w = a[i + 3], m = Mathf.Sqrt(x * x + y * y + z * z + w * w);
            return m > 1e-6f ? new Quaternion(x / m, y / m, z / m, w / m) : Quaternion.identity;
        }
        private static void SetQ(float[] a, int i, Quaternion q) { a[i] = q.x; a[i + 1] = q.y; a[i + 2] = q.z; a[i + 3] = q.w; }
        private static Vector3 GetV(float[] a, int i) => new Vector3(a[i], a[i + 1], a[i + 2]);
        private static void SetV(float[] a, int i, Vector3 v) { a[i] = v.x; a[i + 1] = v.y; a[i + 2] = v.z; }

        /// <summary>The shortest turn taking <paramref name="from"/> to <paramref name="to"/> (to = turn * from).</summary>
        private static Vector3 Between(Quaternion from, Quaternion to) => Log(to * Quaternion.Inverse(from));

        /// <summary>The shortest turn taking direction <paramref name="from"/> to <paramref name="to"/>.</summary>
        private static Vector3 Between(Vector3 from, Vector3 to)
        {
            if (from.sqrMagnitude < 1e-12f || to.sqrMagnitude < 1e-12f) return Vector3.zero;
            from.Normalize(); to.Normalize();
            Vector3 axis = Vector3.Cross(from, to);
            float s = axis.magnitude, c = Vector3.Dot(from, to);
            if (s > 1e-6f) return axis * (Mathf.Atan2(s, c) / s);
            if (c > 0f) return Vector3.zero;
            Vector3 side = Vector3.Cross(from, Mathf.Abs(from.x) < .9f ? Vector3.right : Vector3.up).normalized;
            return side * Mathf.PI;
        }

        private static Vector3 Log(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var v = new Vector3(q.x, q.y, q.z);
            float s = v.magnitude;
            if (s < 1e-7f) return 2f * v;
            return v * (2f * Mathf.Atan2(s, q.w) / s);
        }

        private static Quaternion Exp(Vector3 r)
        {
            float a = r.magnitude;
            if (a < 1e-7f) return new Quaternion(r.x * .5f, r.y * .5f, r.z * .5f, 1f).normalized;
            float s = Mathf.Sin(a * .5f) / a;
            return new Quaternion(r.x * s, r.y * s, r.z * s, Mathf.Cos(a * .5f));
        }
    }
}
