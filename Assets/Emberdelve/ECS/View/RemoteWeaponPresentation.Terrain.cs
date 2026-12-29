using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        // Extents from the ankle pivot of the two LowPoly boot meshes in bind pose.
        // Leave 2 mm for the outsole below the rig's zero and 2 mm for skinning.
        private const float BootBack = .070f, BootFront = .210f, BootPad = .004f;
        // A contact belongs to one boot for the whole stance. The toe stays in
        // world space as the heel rises. Only the other boot can take a new step.
        private struct TerrainPlant
        {
            public Vector3 Toe;
            public Quaternion Level;
            public float ToeOverhang;
            public bool NarrowDescent;
        }

        private readonly TerrainPlant[] _terrainPlants = new TerrainPlant[2];
        private readonly Vector3[] _terrainAnkles = new Vector3[2];
        private readonly Quaternion[] _terrainFrames = new Quaternion[2];
        private Vector3 _terrainStart, _terrainRoot;
        private Quaternion _terrainStartFrame;
        private int _terrainSupport;
        private float _terrainCarryTime;
        private float _terrainWeight, _terrainTravel, _terrainDistance, _terrainExit;

        private void PoseTerrainStep(Vector3 travel)
        {
            bool descending = travel.y < 0f && !_postureGrounded && _terrainWeight > 0f;
            travel.y = 0f;
            Vector3 root = transform.position;
            bool walking = _walkWeight > .01f && travel.sqrMagnitude > .00000025f;
            if (_terrainWeight <= 0f && !walking) return;
            if (_lateralWeight > 0f || _turnWeight > 0f || PostureFloorMask == 0 ||
                !TerrainFloor(root, out var center) || center.point.y - root.y > .25f ||
                (!descending && root.y - center.point.y > .25f))
            {
                _terrainWeight = 0f;
                return;
            }

            Vector3 forward = _anatomy.Root.forward;
            Vector3 direction = travel.normalized;
            bool Uneven(Vector3 at) => TerrainFloor(at, out var floor) &&
                (floor.normal.y < .9998f || Mathf.Abs(floor.point.y - center.point.y) > .012f);
            bool ChangesAt(Transform boot) =>
                Uneven(boot.position + forward * BootFront) || Uneven(boot.position - forward * BootBack);
            bool terrain = walking && (center.normal.y < .9998f || ChangesAt(_rightFoot) || ChangesAt(_leftFoot)
                || Uneven(root + direction * 1.65f) || Uneven(root - direction * 1.65f));
            // A descending capsule can clear alternate nosings by more than
            // the normal planting range. Stay in flight until support returns,
            // even as the ray under the centre crosses each new tread.
            bool carrying = _terrainCarryTime > 0f && _terrainWeight > 0f;
            // The centre can briefly lose the next step while the rear of
            // the sole still reaches the preceding one on a narrow flight.
            bool steppingDown = _terrainPlants[0].NarrowDescent || _terrainPlants[1].NarrowDescent;
            bool overLip = descending && steppingDown && !carrying &&
                TerrainFloor(root - forward * .14f, out var tread) && Mathf.Abs(root.y - tread.point.y) < .10f;
            bool falling = descending && !overLip && (carrying || root.y - center.point.y > .25f);
            // The centre ray can see the lower step while the rear of the
            // capsule rests on the lip. Keep the heels on the reachable tread.
            bool resting = !walking && _postureGrounded && root.y - center.point.y > .17f &&
                TerrainFloor(root - forward * .14f, out var lip) && Mathf.Abs(root.y - lip.point.y) < .07f;
            if (falling || resting) terrain = true;
            if (terrain) _terrainExit = .65f;
            else if (walking && _terrainWeight > 0f && _terrainExit > 0f && root != _terrainRoot)
            {
                _terrainExit -= travel.magnitude;
                terrain = true;
            }
            float dt = _poseDt > 0f && _poseDt <= .12f ? _poseDt : .25f;
            bool entering = _terrainWeight <= 0f;
            _terrainWeight = Mathf.MoveTowards(_terrainWeight, terrain ? 1f : 0f, dt * (terrain ? 10f : 3.6f));
            if (_terrainWeight <= 0f) return;
            float weight = Mathf.SmoothStep(0f, 1f, _terrainWeight);
            float leg = _anatomy.ThighLength[0] + _anatomy.ShinLength[0];
            float width = leg * .13f;
            if (falling || resting)
            {
                // Continue the swing after toe-off. The leading foot reaches
                // first, then draws back as the trailing knee comes through.
                _terrainCarryTime = carrying ? _terrainCarryTime + dt : dt;
                float recover = resting ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.19f, .50f, _terrainCarryTime));
                PoseShoeToes(weight);
                // After a short fall one heel may still be a tread too high.
                // Keep it loaded while the other boot clears the lip, then
                // bring it down only once the first sole has touched down.
                int first = 1 - _terrainSupport;
                Vector3 firstToe = _terrainAnkles[first] + _terrainFrames[first] * ToeLocal(first);
                Vector3 remaining = root + Across(first) + forward * .055f - firstToe;
                bool loaded = remaining.y > .015f && remaining.x * remaining.x + remaining.z * remaining.z < .000025f;
                for (int i = 0; i < 2; i++)
                {
                    bool trailing = i == _terrainSupport;
                    float roll = Mathf.Lerp(trailing ? 27f : 5f, 0f, recover);
                    Quaternion target = _anatomy.Root.rotation * Quaternion.Euler(roll, 0f, 0f);
                    Quaternion frame = Quaternion.RotateTowards(_terrainFrames[i], target, 240f * dt);
                    Vector3 toe = _terrainAnkles[i] + _terrainFrames[i] * ToeLocal(i) + (root - _terrainRoot);
                    float lead = trailing ? Mathf.Lerp(-.085f, .14f, recover) : Mathf.Lerp(.30f, .055f, recover);
                    float lift = trailing ? .035f * Mathf.Sin(Mathf.PI * recover) : -.035f;
                    Vector3 goal = root + Across(i) + forward * lead + Vector3.up * (resting ? -.07f : lift);
                    if (resting)
                    {
                        Vector3 offset = Vector3.ProjectOnPlane(goal - toe, Vector3.up);
                        bool hold = trailing && !loaded && offset.sqrMagnitude > .0001f;
                        if (!hold) toe += Vector3.ClampMagnitude(offset, 3f * dt);
                        if (hold)
                        {
                            // A loaded heel may already be rolled up. Lowering
                            // it before the other sole lands can break contact.
                            if (Quaternion.Angle(_terrainFrames[i], _anatomy.Root.rotation) > 10f)
                                frame = _terrainFrames[i];
                            toe.y = goal.y;
                        }
                        else toe.y = Mathf.MoveTowards(toe.y, goal.y, 1.65f * dt);
                        float clearance = !hold && offset.sqrMagnitude > .0001f ? .023f : 0f;
                        Place(i, toe - frame * ToeLocal(i), frame, .002f, clearance);
                    }
                    else
                    {
                        toe = Vector3.MoveTowards(toe, goal, (trailing ? 1.05f : 1.85f) * dt);
                        Place(i, toe - frame * ToeLocal(i), frame, .036f, .016f);
                    }
                }
                _terrainRoot = root;
                return;
            }
            _terrainCarryTime = 0f;
            if (carrying && walking)
            {
                // Rebase the next swing at the actual landing pose. Discard
                // the old stride and its world-space anchor from before flight.
                _terrainSupport = 1 - _terrainSupport;
                int side = _terrainSupport;
                Vector3 contact = _terrainAnkles[side] + _terrainFrames[side] * ToeLocal(side);
                TerrainPlant plant = PlantAt(contact);
                if (contact.y - plant.Toe.y > .10f)
                {
                    // Roll about the ball of the foot without pulling an
                    // overhanging toe backwards onto the previous tread.
                    plant = PlantAt(contact - forward * .09f);
                    plant.ToeOverhang = .09f;
                }
                _terrainPlants[side] = plant;
                _terrainTravel = 0f;
                BeginStride();
            }
            else if (entering)
            {
                for (int i = 0; i < 2; i++)
                {
                    _terrainAnkles[i] = _anatomy.Foot[i].position;
                    _terrainFrames[i] = _anatomy.Foot[i].rotation * Quaternion.Inverse(_anatomy.FootRest[i]);
                }
                _terrainSupport = Vector3.Dot(_terrainAnkles[0] - _terrainAnkles[1], direction) > 0f ? 0 : 1;
                Vector3 first = root + direction * (.13f * leg) + forward * BootFront;
                _terrainPlants[_terrainSupport] = PlantAt(first + Across(_terrainSupport));
                _terrainTravel = 0f;
                BeginStride();
            }
            else if (terrain)
            {
                _terrainTravel += Vector3.ProjectOnPlane(root - _terrainRoot, Vector3.up).magnitude;
                if (_terrainTravel >= _terrainDistance)
                {
                    _terrainTravel -= _terrainDistance;
                    _terrainSupport = 1 - _terrainSupport;
                    BeginStride();
                }
            }
            _terrainRoot = root;
            PoseShoeToes(weight);
            int swing = 1 - _terrainSupport;
            float u = Mathf.Clamp01(_terrainTravel / _terrainDistance);
            if (terrain)
            {
                // Reach from the current hip around the planted toe. When the
                // knee would straighten completely, let the heel roll up.
                int side = _terrainSupport;
                TerrainPlant support = PlantAt(_terrainPlants[side].Toe);
                Vector3 pivot = ToeLocal(side) - Vector3.forward * _terrainPlants[side].ToeOverhang;
                // When the floor itself changes under a loaded foot, the old
                // launch pose is no longer valid. Re-establish double support
                // against the new surfaces before starting another swing.
                if (Mathf.Abs(support.Toe.y - _terrainPlants[side].Toe.y) > .012f)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Vector3 at = _anatomy.Foot[i].position;
                        TerrainPlant contact = PlantAt(at + forward * BootFront);
                        Place(i, contact.Toe - contact.Level * ToeLocal(i), contact.Level);
                        _terrainPlants[i] = contact;
                    }
                    _terrainTravel = 0f;
                    BeginStride();
                    return;
                }
                Vector3 hip = _anatomy.UpperLeg[side].position;
                float length = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .036f;
                float roll = Mathf.SmoothStep(0f, 30f, Mathf.InverseLerp(.35f, 1f, u));
                Vector3 ankle;
                Quaternion frame;
                do
                {
                    frame = support.Level * Quaternion.Euler(roll, 0f, 0f);
                    ankle = support.Toe - frame * pivot;
                    if (Vector3.Distance(hip, ankle) <= length || roll >= 62f) break;
                    roll = Mathf.Min(62f, roll + 2f);
                } while (true);
                // Prefer a gradual roll over demanding full flexion on the
                // frame of touchdown. Keep the toe fixed. If a smaller roll
                // cannot reach the floor at all, contact takes precedence.
                if (!entering)
                {
                    float previous = Vector3.SignedAngle(support.Level * Vector3.forward,
                        _terrainFrames[side] * Vector3.forward, support.Level * Vector3.right);
                    float limited = Mathf.MoveTowards(Mathf.Clamp(previous, 0f, 62f), roll, 720f * dt);
                    float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .002f;
                    while (true)
                    {
                        frame = support.Level * Quaternion.Euler(limited, 0f, 0f);
                        ankle = support.Toe - frame * pivot;
                        if (limited >= roll || Vector3.Distance(hip, ankle) <= reach) break;
                        limited = Mathf.Min(roll, limited + 2f);
                    }
                }
                Place(side, ankle, frame);

                // Carry the other boot along a continuous arc between footprints.
                TerrainPlant landing = _terrainPlants[swing];
                // Reduce peak swing speed on long carries. Preserve a little
                // acceleration at toe-off without concentrating travel mid-air.
                float span = Vector3.ProjectOnPlane(landing.Toe - _terrainStart, Vector3.up).magnitude;
                float ease = .10f * (1f - Mathf.InverseLerp(2f, 2.25f, span / _terrainDistance));
                float path = Mathf.Lerp(u, Mathf.SmoothStep(0f, 1f, u), ease);
                // Raise the boot before starting horizontal travel. Do not lose
                // the fractional transfer time or catch up on the next tick.
                float smooth = Mathf.InverseLerp(.01f, 1f, path);
                float high = Mathf.Sin(Mathf.PI * u);
                // On stairs a straight-line swing hits the riser before the toe has
                // lifted, or leaves the heel over the edge just before touchdown.
                // Give the vertical and horizontal parts of the swing separate timing.
                float heightPhase = smooth;
                float change = landing.Toe.y - _terrainStart.y;
                float riser = Mathf.Abs(landing.Toe.y - support.Toe.y);
                // The second foot still has to clear the last edge when the
                // supporting foot and the target are already on the landing.
                if (riser < .04f) riser = Mathf.Abs(change);
                // A steep, short flight has its own recovery arc and very little
                // room for the foot to accelerate horizontally.
                float stairBlend = center.normal.y >= .9998f && !landing.NarrowDescent
                    ? Mathf.InverseLerp(.04f, .11f, riser) * Mathf.InverseLerp(.175f, .14f, riser) : 0f;
                if (stairBlend > 0f)
                {
                    // Reserve a short interval at toe-off or heel strike.
                    // On descent advance the heel past the lip before lowering
                    // the sole. The extra travel vanishes at both contacts.
                    bool up = change > 0f;
                    float p = up ? 1f - smooth : smooth;
                    float p2 = p * p;
                    float delay = .14f * p * (1f - p2 * p2 * p2) * stairBlend;
                    float heelLead = up ? 0f : 2f * p2 * p2 * (1f - p) * (1f - p) * stairBlend;
                    smooth += up ? -delay : delay + heelLead;
                    heightPhase += (up ? .57f : -.62f) * stairBlend * heightPhase * (1f - heightPhase);
                }
                Vector3 toe = Vector3.Lerp(_terrainStart, landing.Toe, smooth);
                toe.y = Mathf.Lerp(_terrainStart.y, landing.Toe.y, heightPhase);
                float rise = Mathf.Abs(landing.Toe.y - _terrainStart.y);
                float lift = leg * .083f + Mathf.Min(.048f, rise * .22f);
                if (landing.Toe.y < _terrainStart.y)
                    lift = Mathf.Lerp(lift, leg * .062f, Mathf.InverseLerp(.08f, .22f, rise));
                else
                    lift = Mathf.Min(lift, leg * .092f);
                toe.y += high * (lift - .018f * stairBlend);
                Quaternion shoe = Quaternion.Slerp(_terrainStartFrame, landing.Level, smooth);
                // Give the toe room above the next nosing before the transfer.
                float clearance = landing.Toe.y > _terrainStart.y + .05f ? high * .04f : 0f;
                // On descent the target can be two risers below the old toe.
                // Keep the entire moving sole clear of the current tread at
                // both ends of the arc, even during double support.
                float offset = span * Mathf.Min(path, 1f - path);
                clearance = Mathf.Max(clearance, Mathf.Min(.024f, .75f * offset));
                Place(swing, toe - shoe * ToeLocal(swing), shoe, .032f + high * .028f, clearance, high);
            }
            else
            {
                for (int side = 0; side < 2; side++)
                {
                    var foot = _anatomy.Foot[side];
                    // Let the free shoe settle first. The loaded shoe stays at
                    // its world contact while the walk clip blends to idle.
                    bool holding = !walking && side == _terrainSupport;
                    float hold = holding ? Mathf.SmoothStep(0f, 1f, _terrainWeight / .68f) : weight;
                    Vector3 ankle = Vector3.Lerp(foot.position, _terrainAnkles[side] + travel, hold);
                    Quaternion frame = Quaternion.Slerp(foot.rotation * Quaternion.Inverse(_anatomy.FootRest[side]), _terrainFrames[side], hold);
                    if (!walking && BootFloor(ankle, frame, _anatomy.RestAnkleHeight[side] + BootPad, out float plate))
                    {
                        float rest = Mathf.Lerp(.024f, 0f, Mathf.InverseLerp(.50f, .82f, _terrainWeight));
                        float gap = Mathf.Max(0f, ankle.y - plate);
                        ankle.y = plate + (holding ? rest : Mathf.Lerp(rest, gap, weight * weight));
                    }
                    Place(side, ankle, frame);
                }
            }

            Vector3 ToeLocal(int side) => new Vector3(0f, -_anatomy.RestAnkleHeight[side] - BootPad, BootFront);
            Vector3 Across(int side) => _anatomy.Root.right * (side == 0 ? width : -width);

            TerrainPlant PlantAt(Vector3 toe)
            {
                if (!TerrainFloor(toe, out var floor)) floor = center;
                toe.y = floor.point.y;
                Quaternion level = Quaternion.FromToRotation(Vector3.up, floor.normal) * _anatomy.Root.rotation;
                return new TerrainPlant { Toe = toe, Level = level };
            }

            void BeginStride()
            {
                int next = 1 - _terrainSupport;
                _terrainStartFrame = _terrainFrames[next];
                _terrainStart = _terrainAnkles[next] + _terrainStartFrame * ToeLocal(next);
                // Carry fractional travel across the transfer to avoid rounding
                // the step to a whole render frame. Aim farther uphill and
                // nearer downhill so the planted leg can reach the ground.
                _terrainDistance = leg * .68f;
                if (NextTread(next, out var tread, out float stride))
                {
                    _terrainPlants[next] = tread;
                    _terrainDistance = stride;
                    return;
                }
                Vector3 future = root + direction * (_terrainDistance - _terrainTravel);
                float rise = TerrainFloor(future + direction * .24f, out var ahead)
                    ? ahead.point.y - center.point.y : 0f;
                Vector3 goal = future + Across(next) + direction * (.17f * leg + Mathf.Clamp(.42f * rise, -.11f, .09f)) + forward * BootFront;
                TerrainPlant target = PlantAt(goal);
                for (int k = 1; k <= 6; k++)
                {
                    Vector3 axis = target.Level * Vector3.forward;
                    Vector3 heel = target.Toe - axis * (BootFront + BootBack + .012f);
                    Vector3 tip = target.Toe + axis * .04f;
                    // Reserve extra toe room only for a confirmed uphill edge.
                    // A long ray past a short downhill tread may miss altogether.
                    if (TerrainFloor(heel, out var back) && back.point.y <= heel.y + .008f &&
                        TerrainFloor(tip, out var front) && front.point.y <= tip.y + .008f &&
                        (!TerrainFloor(target.Toe + axis * .115f, out var edge) || edge.point.y <= tip.y + .008f)) break;
                    target = PlantAt(goal + direction * ((k + 1) / 2 * (k % 2 == 1 ? -.05f : .05f)));
                }
                // On descent, skipping a tread can leave the ankle below
                // full extension even when pointing straight down. Land on
                // the intervening tread while the capsule is still above it.
                float supportY = _terrainPlants[_terrainSupport].Toe.y;
                if (supportY - target.Toe.y > .18f && TerrainFloor(future, out var under) &&
                    under.point.y > target.Toe.y + .08f)
                {
                    for (int k = 1; k <= 10; k++)
                    {
                        TerrainPlant nearer = PlantAt(target.Toe - direction * (.04f * k));
                        if (nearer.Toe.y < under.point.y - .008f) continue;
                        target = nearer;
                        break;
                    }
                }
                // On the run-out avoid repaying all of a short step in one
                // swing. Only trim the reach when both ends remain supported.
                float excess = Vector3.Dot(target.Toe - _terrainStart, direction) - 2.08f * _terrainDistance;
                if (excess > 0f)
                {
                    TerrainPlant shorter = PlantAt(target.Toe - direction * Mathf.Min(.12f, excess));
                    Vector3 axis = shorter.Level * Vector3.forward;
                    Vector3 heel = shorter.Toe - axis * (BootFront + BootBack + .012f);
                    Vector3 tip = shorter.Toe + axis * .04f;
                    if (Mathf.Abs(shorter.Toe.y - target.Toe.y) < .035f &&
                        TerrainFloor(heel, out var rear) && Mathf.Abs(rear.point.y - heel.y) < .008f &&
                        TerrainFloor(tip, out var front) && Mathf.Abs(front.point.y - tip.y) < .008f)
                        target = shorter;
                }
                if (_terrainPlants[next].ToeOverhang > 0f)
                {
                    // On the first recovery stride the other foot has already
                    // cleared a riser. Keep the rear boot on the nearer flight.
                    float lead = Vector3.Dot(target.Toe - _terrainStart, direction);
                    if (lead > 1.55f * _terrainDistance)
                        target = PlantAt(target.Toe - direction * (lead - 1.55f * _terrainDistance));
                }
                _terrainPlants[next] = target;
            }

            // A fixed stride can skip a tread, then require a nearly vertical
            // shoe to touch down while the capsule still crosses the riser.
            // Find the next flat tread along the receiving boot's lane. Tie the
            // handoff to that edge, leaving the full outsole room to land.
            bool NextTread(int next, out TerrainPlant landing, out float distance)
            {
                landing = default;
                distance = 0f;
                if (Vector3.Dot(direction, forward) < .94f) return false;
                Vector3 from = _terrainPlants[_terrainSupport].Toe + Across(next) - Across(_terrainSupport);
                if (!TerrainFloor(from, out var start) || start.normal.y < .9998f) return false;
                float lo = 0f, hi = 0f, delta = 0f;
                for (int i = 1; i <= 6; i++)
                {
                    hi = i * .105f;
                    if (!TerrainFloor(from + direction * hi, out var probe) || probe.normal.y < .9998f)
                        return false;
                    delta = probe.point.y - start.point.y;
                    if (Mathf.Abs(delta) > .04f) break;
                    lo = hi;
                }
                if (Mathf.Abs(delta) < .04f || Mathf.Abs(delta) > .22f) return false;
                for (int i = 0; i < 5; i++)
                {
                    float mid = (lo + hi) * .5f;
                    if (!TerrainFloor(from + direction * mid, out var probe)) return false;
                    if (Mathf.Abs(probe.point.y - start.point.y) < .02f) lo = mid;
                    else hi = mid;
                }
                Vector3 edge = from + direction * hi;
                // The motor rises before crossing a lip and drops after it.
                // Keep phase continuous across render ticks and avoid a long
                // trailing reach when first encountering a flight of stairs.
                // On closely spaced drops the usual .39 m toe target lands
                // two steps below. Confirm the adjacent lips on both sides
                // and use the shortest footprint that clears the rear edge.
                bool narrow = delta < -.17f && (_postureGrounded || steppingDown) &&
                    _terrainPlants[0].ToeOverhang == 0f && _terrainPlants[1].ToeOverhang == 0f &&
                    TerrainFloor(from - direction * .40f, out var prior) && prior.point.y > start.point.y + .15f &&
                    TerrainFloor(edge + direction * .39f, out var beyond) && beyond.point.y < start.point.y + delta - .15f;
                float transfer = delta > 0f ? -.18f : narrow ? .36f : .28f;
                distance = _terrainTravel + Vector3.Dot(edge - root, direction) + transfer;
                if (distance < (narrow ? .31f : .43f) * leg || distance > .85f * leg) return false;
                if (delta > 0f) distance = Mathf.Min(distance, leg * .68f);
                Vector3 toe = edge + direction * (narrow ? .31f : delta > 0f ? .32f : .39f);
                float y = start.point.y + delta;
                Vector3 heel = toe - forward * (BootFront + BootBack + .012f);
                if (!TerrainFloor(heel, out var back) || Mathf.Abs(back.point.y - y) > .01f ||
                    !TerrainFloor(toe + forward * .035f, out var tip) || Mathf.Abs(tip.point.y - y) > .01f)
                    return false;
                landing = PlantAt(toe);
                landing.NarrowDescent = narrow;
                return Mathf.Abs(landing.Toe.y - y) < .01f;
            }

            void Place(int side, Vector3 ankle, Quaternion frame, float flex = .002f, float clearance = 0f, float swingLift = 0f)
            {
                Transform upper = _anatomy.UpperLeg[side], lower = _anatomy.LowerLeg[side], foot = _anatomy.Foot[side];
                if (BootFloor(ankle, frame, _anatomy.RestAnkleHeight[side] + BootPad, out float plate))
                    ankle.y = Mathf.Max(ankle.y, plate + clearance);
                Vector3 hip = upper.position;
                float span = Vector3.ProjectOnPlane(ankle - hip, Vector3.up).sqrMagnitude;
                float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - flex;
                ankle.y = Mathf.Max(ankle.y, hip.y - Mathf.Sqrt(Mathf.Max(0f, reach * reach - span)));
                Quaternion turn = frame * _anatomy.FootRest[side];
                Vector3 pole = hip + forward * .35f + .5f * Across(side);
                // Keep planted boots exact. Ease the final part of the free leg's
                // reach only between contacts on distinct, horizontal treads.
                bool stairs = terrain && !falling && !resting && walking && center.normal.y >= .9998f &&
                    Mathf.Abs(_terrainPlants[0].Toe.y - _terrainPlants[1].Toe.y) > .04f;
                StanceLeg(side, upper, lower, foot, ankle, Vector3.Lerp(lower.position, pole, weight), turn,
                    stairs ? .10f * weight * Mathf.Clamp01(swingLift) : (float?)null);
                foot.rotation = turn;
                _terrainAnkles[side] = foot.position;
                _terrainFrames[side] = frame;
            }
        }

        // A disabled manual solver is a calculator, never an additional pose writer.
        // Its target and pole live outside the animated hierarchy and follow the actor.
        private OpenIK.TwoBoneIKSolver[] _treadIK;

        private void ReleaseTreadIK()
        {
            if (_treadIK == null) return;
            foreach (var solver in _treadIK)
                if (solver) Discard(solver.gameObject);
            _treadIK = null;
        }

        private bool TryTreadSolution(int side, Transform upper, Transform lower, Transform foot,
            Vector3 target, Vector3 pole, float softness, out Vector3 knee, out Vector3 ankle)
        {
            knee = ankle = default;
            _treadIK ??= new OpenIK.TwoBoneIKSolver[2];
            var solver = _treadIK[side];
            if (!solver || solver.ChainJoints.Count != 3 || solver.ChainJoints[0] != upper || solver.ChainJoints[1] != lower ||
                solver.ChainJoints[2] != foot)
            {
                if (solver) Discard(solver.gameObject);
                var goal = new GameObject(side == 0 ? "Right stair IK" : "Left stair IK")
                    { hideFlags = HideFlags.HideAndDontSave };
                goal.transform.SetParent(transform, false);
                var hint = new GameObject("Knee pole") { hideFlags = HideFlags.HideAndDontSave };
                hint.transform.SetParent(goal.transform, false);
                solver = _treadIK[side] = goal.AddComponent<OpenIK.TwoBoneIKSolver>();
                solver.enabled = false;
                solver.UpdateMode = OpenIK.UpdateMode.Manual;
                solver.ApplyMode = OpenIK.ApplyMode.Manual;
                solver.SolveFromReferencePose = false;
                solver.ResetBeforeAnimation = false;
                solver.StaticSolverConfiguration = true;
                solver.Target = goal.transform;
                solver.SetChain(new[] { upper, lower, foot });
                solver.AddPole(lower, hint.transform);
            }

            solver.Target.position = target;
            solver.Poles[0].Target.position = pole;
            solver.Softness = softness;
            if (!solver.Solve()) return false;
            var joints = solver.LastSolution.WorldPositions;
            knee = joints[1];
            ankle = joints[2];
            // Reject invalid chains and large errors. A stance foot must hit its target.
            return (knee - upper.position).sqrMagnitude > 1e-8f &&
                   (ankle - knee).sqrMagnitude > 1e-8f &&
                   (ankle - target).sqrMagnitude < (softness > 0f ? .0025f : .000001f);
        }

        // Sweep the entire bottom of the boot. An end vertex above a lower tread
        // cannot detect a raised toe cap clipping the next riser by a few millimetres.
        private bool BootFloor(Vector3 ankle, Quaternion frame, float depth, out float y, float inset = 0f)
        {
            const float halfHeight = .024f;
            Vector3 half = new Vector3(.067f - inset, halfHeight, (BootFront + BootBack) * .5f - inset);
            ankle.y = transform.position.y + .6f;
            Vector3 middle = ankle + frame * new Vector3(0f, halfHeight - depth, (BootFront - BootBack) * .5f);
            int count = Physics.BoxCastNonAlloc(middle, half, Vector3.down, _postureHits, frame, 1.15f,
                PostureFloorMask, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = _postureHits[i];
                if (hit.distance <= 0f || hit.distance >= best || hit.transform.IsChildOf(transform)) continue;
                best = hit.distance;
            }
            y = ankle.y - best;
            return !float.IsPositiveInfinity(best);
        }

        private bool TerrainFloor(Vector3 at, out RaycastHit result)
        {
            at.y = transform.position.y + .62f;
            int count = Physics.RaycastNonAlloc(at, Vector3.down, _postureHits, 1.28f,
                PostureFloorMask, QueryTriggerInteraction.Ignore);
            result = default;
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = _postureHits[i];
                if (hit.distance >= best || hit.normal.y < .72f || hit.transform.IsChildOf(transform)) continue;
                best = hit.distance;
                result = hit;
            }
            return !float.IsPositiveInfinity(best);
        }
    }
}
