using UnityEngine;

namespace Emberdelve.Player
{
    public static partial class BodySwordMotion
    {
        // Original two-hand poses. Longsword montage timings, our chain directions.
        // The feet stay planted. PoseStance yields them to the locomotion layer in motion.
        private static Key Great(float phase, float x, float y, float z, float yaw, float pitch,
            float chest, float hips, float height, float shift, float lean = 6f)
        {
            Vector3 grip = new Vector3(x, y, z);
            Vector3 blade = Direction(yaw, pitch);
            Vector3 support = grip - blade * RemoteWeaponPresentation.SecondHandBelow;
            Quaternion trunk = Quaternion.Euler(lean, chest, 0f);
            Vector3 collar = new Vector3(0f, height - 1.15f, shift + .04f);
            Vector3 Elbow(float side, Vector3 hand) =>
                Vector3.Lerp(collar + trunk * new Vector3(side * .38f, -.26f, -.07f), hand, .33f);
            return new Key
            {
                Phase = phase,
                Pose = new Pose
                {
                    Grip = grip, Blade = blade, Elbow = Elbow(1f, grip),
                    LeftHand = support, LeftElbow = Elbow(-1f, support),
                    ChestYaw = chest, ChestPitch = -lean, PelvisYaw = hips,
                    Body = new Stance
                    {
                        Valid = true, Pelvis = new Vector3(0f, height, shift),
                        PelvisTurn = Quaternion.Euler(0f, hips, 0f),
                        ChestTurn = trunk, HeadTurn = Quaternion.identity,
                        KneeL = new Vector3(-.25f, .5f, .26f + shift),
                        KneeR = new Vector3(.27f, .5f, .09f + shift),
                        AnkleL = new Vector3(-.215f, ReferenceAnkleHeight, .14f),
                        AnkleR = new Vector3(.215f, ReferenceAnkleHeight, -.14f),
                        FootTurnL = Quaternion.Euler(0f, -12f, 0f),
                        FootTurnR = Quaternion.Euler(0f, 22f, 0f)
                    }
                }
            };
        }

        private static Key GreatReady(float phase) => Great(phase, .105f,-.265f,.415f, 140,73, 7,6,.895f,0,3);
        private static Key GreatGuard(float phase) => Great(phase,-.235f,.012f,.23f, 19,-18, -71,-36,.805f,-.035f,4);
        private static Key GreatChamber(float phase) => Great(phase,.32f,-.285f,.23f, -6,8, 58,31,.85f,-.025f);
        private static Key GreatFollow(float phase) => Great(phase,-.30f,-.30f,.29f, -83,-6, -50,-25,.825f,.045f,11);

        private static Key[] GreatBlock(float weight) => new[]
        {
            GreatGuard(0f),
            Great(.23f,-.235f-.06f*weight,.012f-.225f*weight,.23f-.04f*weight,19-14*weight,-18+14*weight,
                -71+32*weight,-36+14*weight,.80f-.03f*weight,-.065f-.045f*weight,4-12*weight),
            Great(.53f,-.235f-.055f*weight,.012f-.345f*weight,.23f-.02f*weight,19-22*weight,-18+8*weight,
                -71+21*weight,-36+11*weight,.80f-.02f*weight,-.065f-.015f*weight,4+6*weight),
            GreatGuard(1f)
        };

        private static Set GreatswordSet() => new Set(2, "two-handed sword", GreatReady(0).Pose, GreatGuard(0).Pose,
            new[]
            {
                GreatReady(0),
                Great(.4f,-.105f,-.085f,.42f,42,19,-31,-14,.85f,-.025f),
                Great(.75f,-.212f,-.022f,.30f,23,-14,-64,-32,.805f,-.055f),
                GreatGuard(1)
            },
            new[]
            {
                GreatGuard(0),
                Great(.30f,-.19f,-.045f,.37f,29,-10,-57,-27,.82f,-.04f),
                Great(.68f,.015f,-.215f,.44f,50,53,-9,-5,.87f,-.01f),
                GreatReady(1)
            },
            new[]
            {
                new Move("great_thrust",.723f,new[]
                {
                    GreatReady(0),
                    Great(.25f,.245f,-.29f,.42f,41,61,28,16,.87f,-.015f),
                    Great(.56f,.345f,-.37f,.26f,-6,15,56,30,.845f,-.055f),
                    Great(.88f,.365f,-.35f,.16f,-7,7,77,40,.835f,-.075f),
                    Great(1,.34f,-.325f,.245f,-9,7,57,32,.84f,-.045f),
                    Great(1.48f,.19f,-.215f,.535f,-9,5,14,12,.85f,.045f),
                    Great(1.88f,.105f,-.17f,.68f,-6,4,-18,1,.86f,.105f),
                    Great(2,.105f,-.17f,.68f,-6,4,-18,1,.86f,.105f),
                    Great(2.42f,.18f,-.19f,.56f,-8,6,9,10,.86f,.07f),
                    GreatChamber(3),
                    Great(3.55f,.21f,-.31f,.405f,3,44,26,15,.88f,0),
                    GreatReady(4)
                }),
                new Move("great_slash_rl",.90f,new[]
                {
                    GreatChamber(0),
                    Great(.42f,.30f,-.17f,.34f,55,43,35,18,.87f,-.02f),
                    Great(.78f,.275f,-.08f,.30f,112,21,49,22,.86f,-.04f),
                    Great(1,.32f,-.15f,.36f,72,8,47,19,.845f,-.015f),
                    Great(1.5f,.07f,-.19f,.60f,1,1,-1,-5,.835f,.025f,9),
                    Great(2,-.25f,-.255f,.39f,-65,-5,-42,-23,.825f,.045f,11),
                    GreatFollow(3),
                    Great(3.35f,-.215f,-.36f,.345f,-73,8,-33,-18,.84f,.025f,9),
                    Great(3.7f,.015f,-.335f,.44f,-29,66,-3,-1,.88f,0),
                    GreatReady(4)
                }),
                // The owner chose a left-to-right closing cut. Load on the left after cut two.
                new Move("great_slash_lr",.25f,new[]
                {
                    GreatFollow(0),
                    Great(.35f,-.295f,-.38f,.285f,-111,11,-52,-27,.82f,.01f,10),
                    Great(.76f,-.265f,-.135f,.32f,-110,32,-50,-25,.88f,-.04f,3),
                    Great(1,-.28f,-.205f,.385f,-67,7,-39,-18,.86f,-.015f),
                    Great(1.5f,.045f,-.255f,.61f,0,-3,6,10,.84f,.05f,10),
                    Great(2,.335f,-.31f,.37f,69,-8,51,26,.825f,.04f,12),
                    Great(2.24f,.37f,-.375f,.215f,109,-10,62,32,.82f,.025f,13),
                    Great(2.6f,.285f,-.33f,.34f,99,29,39,22,.85f,.01f),
                    Great(3,.13f,-.27f,.415f,127,69,11,8,.89f,0,4),
                    GreatReady(4)
                }),
                new Move("great_riposte_cut",.70f,new[]
                {
                    GreatGuard(0),
                    Great(.5f,.05f,-.185f,.48f,63,-7,-7,0,.83f,-.035f),
                    Great(1,.24f,-.245f,.44f,44,-18,31,16,.855f,.01f),
                    Great(1.5f,.045f,-.24f,.57f,-7,3,0,-3,.845f,.055f),
                    Great(2,-.225f,-.235f,.405f,-52,32,-39,-20,.83f,.05f,9),
                    Great(3,-.25f,-.25f,.33f,-79,38,-46,-22,.84f,.025f,8),
                    Great(3.5f,-.035f,-.285f,.445f,-42,70,-12,-6,.87f,0),
                    GreatReady(4)
                })
            },
            new[]
            {
                Great(0,.15f,-.20f,.53f,-9,5,10,9,.85f,.04f),
                Great(.25f,.285f,-.105f,.325f,53,48,41,19,.81f,-.06f,-6),
                Great(.54f,.325f,-.42f,.275f,65,21,47,23,.82f,-.04f,11),
                Great(.81f,.19f,-.34f,.425f,35,57,22,12,.87f,0),
                GreatReady(1)
            },
            GreatBlock(.33f), GreatBlock(.64f), GreatBlock(1f));
    }

    // The hilt is a single rigid target. Solve both arms from it after stance, gaze and clavicles,
    // preserving the wrist-to-palm offset even at the turns between strikes.
    public sealed partial class RemoteWeaponPresentation
    {
        private struct HiltArm
        {
            public Vector3 Bend;
            public float Twist, Tilt;
        }
        private HiltArm _hiltRight, _hiltLeft;

        // A fresh pair of arms must not inherit the previous grip, paused strike or guard clock.
        private void ReleaseGreatsword()
        {
            _hiltRight = _hiltLeft = default;
            _table = new BodySwordMotion.Tracker();
            _holdWeight = 0f;
            _cantShiftSet = _swivelSet = _twistSet = _secondSet = false;
        }

        private void PoseGreatsword(Transform sword, Vector3 grip, Vector3 axis, Vector3 rightHint, Vector3 leftHint, float weight)
        {
            // Lift from a low two-handed carry while the body enters the stance.
            if (weight < 1f)
                grip = Vector3.Lerp(_frame.Eye + _frame.Rotation * new Vector3(.105f, -.47f, .34f), grip, weight);
            Vector3 support = grip - axis * SecondHandBelow;
            if (_leftClavicle != null)
            {
                Remember(_leftClavicle);
                SwingMotion.SwingClavicle(_leftClavicle, _leftShoulder, support, weight, ChestNow);
            }
            Vector3 ClampReach(Vector3 point, int side)
            {
                Vector3 shoulder = _anatomy.UpperArm[side].position;
                float length = _anatomy.UpperArmLength[side] + _anatomy.ForearmLength[side];
                Vector3 delta = point - shoulder;
                return shoulder + delta.normalized * EaseUnder(delta.magnitude, length - .018f, .045f);
            }
            for (int i = 0; i < 2; i++)
            {
                grip = ClampReach(grip, 0);
                grip = ClampReach(grip - axis * SecondHandBelow, 1) + axis * SecondHandBelow;
            }
            Vector3 away = OffHead(grip, Quaternion.LookRotation(axis, Vector3.Cross(axis, ChestNow * Vector3.forward)) *
                Quaternion.Euler(90f, 0f, 0f), _modelLength);
            grip += away;
            FitHiltArm(0, grip, axis, rightHint, ref _hiltRight);
            FitHiltArm(1, grip - axis * SecondHandBelow, axis, leftHint, ref _hiltLeft);
            Vector3 edge = Vector3.ProjectOnPlane(_middle.position - _right.position, axis);
            if (edge.sqrMagnitude < 1e-5f) edge = Vector3.ProjectOnPlane(ChestNow * Vector3.up, axis);
            sword.localScale = Vector3.one;
            sword.SetPositionAndRotation(grip, Quaternion.LookRotation(axis, Vector3.Cross(axis, edge)) * Quaternion.Euler(90f, 0f, 0f));
        }

        private void FitHiltArm(int side, Vector3 target, Vector3 axis, Vector3 pole, ref HiltArm memory)
        {
            bool left = side == 1;
            Transform shoulder = _anatomy.UpperArm[side], elbow = _anatomy.LowerArm[side], wrist = _anatomy.Hand[side];
            Remember(shoulder); Remember(elbow); Remember(wrist);
            Transform index = _anatomy.Index[side], little = _anatomy.Little[side], middle = _anatomy.Middle[side];
            Vector3 offset = middle.position - wrist.position, across = (index.position - little.position).normalized;
            float lateral = Vector3.Dot(offset, across), reach = Vector3.ProjectOnPlane(offset, across).magnitude;
            float neutral = Mathf.Atan2(lateral, reach) * Mathf.Rad2Deg - _anatomy.RestWristSide[side];
            float upper = Vector3.Distance(shoulder.position, elbow.position), lower = Vector3.Distance(elbow.position, wrist.position);
            Vector3 from = shoulder.position;
            Quaternion chest = ChestNow;
            Vector3 preferred = pole - from - (ChestNow * Vector3.up) * .06f;
            Vector3 previous = HintFrame * memory.Bend;
            bool known = previous.sqrMagnitude > .5f;
            Vector3 bend = known ? previous : preferred, wristAt = target, elbowAt = from;
            Vector3 fingers = Vector3.zero, knuckles = Vector3.zero, palm = Vector3.zero;
            float twist = 0f, sideAngle = 0f;
            // Wrist location depends on the grip frame. Recompute the elbow circle about the
            // shoulder-to-wrist line as the frame converges. Only the final pose touches the rig.
            for (int pass = 0; pass < 8; pass++)
            {
                Vector3 delta = wristAt - from;
                float d = Mathf.Clamp(delta.magnitude, ShortestReach(upper, lower, ElbowMostBent - 2f), upper + lower - .002f);
                Vector3 line = delta.normalized;
                wristAt = from + line * d;
                float along = (upper * upper + d * d - lower * lower) / (2f * d);
                float radius = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
                Vector3 center = from + line * along;
                Vector3 desired = Vector3.ProjectOnPlane(preferred, line).normalized;
                Vector3 start = Vector3.ProjectOnPlane(bend, line).normalized;
                if (start.sqrMagnitude < .5f) start = desired;
                Vector3 around = Vector3.Cross(line, start);
                float best = float.PositiveInfinity;
                // Near a straight arm there are many almost equivalent elbows. Advance on the
                // current side of the circle, never jump across the body for a better thumb angle.
                Vector3 reference = Vector3.ProjectOnPlane(previous, line).normalized;
                bool tracking = known && reference.sqrMagnitude > .5f && !float.IsInfinity(_poseDt);
                float limit = Mathf.Min(180f, _poseDt * 510f);
                int count = pass == 0 ? (tracking ? Mathf.Min(18, Mathf.CeilToInt(limit / 10f)) : 18) : 3;
                for (int i = -count; i <= count; i++)
                {
                    float angle = i * (pass == 0 ? 10f : 4f / pass) * Mathf.Deg2Rad;
                    Vector3 candidate = start * Mathf.Cos(angle) + around * Mathf.Sin(angle);
                    if (tracking)
                    {
                        float deltaAngle = Vector3.SignedAngle(reference, candidate, line);
                        if (Mathf.Abs(deltaAngle) > limit)
                            candidate = Quaternion.AngleAxis(Mathf.Sign(deltaAngle) * limit, line) * reference;
                    }
                    Vector3 at = center + candidate * radius;
                    Vector3 arm = (at - from).normalized, fore = (wristAt - at).normalized;
                    Vector3 local = HumanJointRanges.InFrame(chest, side, arm);
                    float roll = HumanJointRanges.ArmRoll(local, HumanJointRanges.InFrame(chest, side, fore));
                    // Keep a margin for the final translation from the wrist to the centre of the palm.
                    float excess = float.IsNaN(roll) ? 0f : Mathf.Max(0f, Mathf.Max(roll - (ShoulderInward - 5f), -ShoulderOutward + 5f - roll));
                    float crossed = Mathf.Max(0f, -.65f - local.x) + Mathf.Max(0f, -.84f - local.z);
                    Vector3 thumb = Vector3.ProjectOnPlane(-arm, fore).normalized;
                    Vector3 flat = Vector3.ProjectOnPlane(axis, fore);
                    float turn = Vector3.SignedAngle(thumb, flat, fore);
                    float over = Mathf.Max(0f, Mathf.Abs(turn) - 74f) * flat.magnitude;
                    float score = 160f * excess * excess + 1200000f * crossed * crossed + .035f * over * over +
                        1550f * (1f - Vector3.Dot(desired, candidate)) + (known ? 4050f * (1f - Vector3.Dot(previous, candidate)) : 0f);
                    if (score >= best) continue;
                    best = score;
                    bend = candidate;
                }
                elbowAt = center + bend * radius;
                Vector3 forearm = (wristAt - elbowAt).normalized;
                Vector3 up = Vector3.ProjectOnPlane(from - elbowAt, forearm).normalized;
                Vector3 wanted = Vector3.ProjectOnPlane(axis, forearm);
                twist = Mathf.Clamp(Vector3.SignedAngle(up, wanted, forearm), -76f, 76f);
                if (known) twist = Mathf.MoveTowards(memory.Twist, twist, _poseDt * 480f);
                Vector3 thumbLine = Quaternion.AngleAxis(twist, forearm) * up;
                float tilt = Mathf.Asin(Mathf.Clamp(Vector3.Dot(axis, forearm), -1f, 1f)) * Mathf.Rad2Deg;
                sideAngle = Mathf.Clamp(tilt, neutral - WristRadial + 6f, neutral + WristUlnar - 6f) * Mathf.Deg2Rad;
                if (known) sideAngle = Mathf.MoveTowards(memory.Tilt, sideAngle, _poseDt * 440f * Mathf.Deg2Rad);
                fingers = forearm * Mathf.Cos(sideAngle) - thumbLine * Mathf.Sin(sideAngle);
                knuckles = thumbLine * Mathf.Cos(sideAngle) + forearm * Mathf.Sin(sideAngle);
                palm = Vector3.Cross(fingers, knuckles) * (left ? -1f : 1f);
                wristAt = target - .8f * (left ? fingers * offset.magnitude : fingers * reach + knuckles * lateral) - palm * .025f;
            }
            memory.Twist = twist;
            memory.Tilt = sideAngle;
            // Use the last solved frame for the final wrist placement; do not turn it again.
            Vector3 finalLine = (wristAt - from).normalized;
            float finalDistance = Mathf.Clamp(Vector3.Distance(wristAt, from), ShortestReach(upper, lower, ElbowMostBent - 1f), upper + lower - .001f);
            float advance = (upper * upper + finalDistance * finalDistance - lower * lower) / (2f * finalDistance);
            bend = Vector3.ProjectOnPlane(bend, finalLine).normalized;
            memory.Bend = Quaternion.Inverse(HintFrame) * bend;
            elbowAt = from + finalLine * advance + bend * Mathf.Sqrt(Mathf.Max(0f, upper * upper - advance * advance));
            SetArm(left ? _leftArm : _rightArm, shoulder, elbow, wrist, elbowAt, from + finalLine * finalDistance, bend);
            across = (index.position - little.position).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(middle.position - wrist.position, across);
            wrist.rotation = Quaternion.LookRotation(knuckles, fingers) * Quaternion.Inverse(Quaternion.LookRotation(across, forward)) * wrist.rotation;
            CloseFist(left ? _leftFingers : _fingers, fingers, palm);
        }
    }
}
