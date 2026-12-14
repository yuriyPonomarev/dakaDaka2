using UnityEngine;

namespace Emberdelve.Player
{
    public static partial class BodySwordMotion
    {
        // Original two-hand poses. Longsword montage timings, our chain directions.
        // The feet stay planted. PoseStance yields them to the locomotion layer in motion.
        private static Key Great(float phase, float x, float y, float z, float yaw, float pitch,
            float chest, float hips, float height, float shift, float lean = 6f, float high = 0f, float guard = 0f, float thrust = 0f, float roll = 0f)
        {
            Vector3 grip = new Vector3(x, y, z);
            Vector3 blade = Direction(yaw, pitch);
            Vector3 support = grip - blade * RemoteWeaponPresentation.SecondHandBelow;
            Quaternion trunk = Quaternion.Euler(lean, chest, 0f);
            Vector3 collar = new Vector3(0f, height - 1.15f, shift + .04f);
            // The plane in which each arm opens is a property of the action. In particular
            // the elbows rise before the upper cut and fold back beside the head in guard.
            Vector3 Elbow(float side, Vector3 hand)
            {
                bool right = side > 0;
                Vector3 low = Vector3.Lerp(collar + trunk * new Vector3(side * .32f, -.19f, .14f), hand, .18f);
                Vector3 draw = collar + trunk * new Vector3(side * .26f, -.095f, .18f);
                Vector3 cut = collar + new Vector3(right ? .32f : .03f, right ? .13f : .08f, .20f);
                Vector3 block = collar + new Vector3(right ? -.19f : -.31f, right ? .075f : .12f, right ? .19f : -.15f);
                return Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(low, draw, thrust), cut, high), block, guard);
            }
            Vector3 radius = Vector3.Lerp(new Vector3(.55f, -.32f, -.78f), new Vector3(-.84f, -.48f, -.12f), thrust);
            radius = Vector3.Lerp(radius, new Vector3(-.35f, -.94f, -.16f), high);
            radius = Vector3.Lerp(radius, new Vector3(-.66f, -.75f, -.06f), guard);
            radius = Vector3.ProjectOnPlane(radius, blade).normalized;
            Vector3 fingers = Quaternion.AngleAxis(16f + roll, blade) * -radius;
            return new Key
            {
                Phase = phase,
                Pose = new Pose
                {
                    Grip = grip, Blade = blade, Elbow = Elbow(1f, grip),
                    RightFingers = fingers, RightPalm = Vector3.Cross(fingers, blade),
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

        private static Key GreatReady(float phase) => Great(phase, .087f,-.255f,.39f, 140,73, 7,6,.895f,0,3);
        private static Key GreatGuard(float phase) => Great(phase,-.26f,.01f,.165f, 19,-18, -71,-36,.805f,-.035f,4,guard:1f);
        private static Key GreatChamber(float phase) => Great(phase,.32f,-.285f,.23f, -6,8, 58,31,.85f,-.025f,thrust:.60f);
        private static Key GreatFollow(float phase) => Great(phase,-.38f,-.40f,.39f, -34,4, -50,-25,.825f,.045f,11);

        private static Key[] GreatBlock(float weight) => new[]
        {
            GreatGuard(0f),
            Great(.23f,-.26f-.03f*weight,.012f-.225f*weight,.17f-.03f*weight,19-14*weight,-18+14*weight,
                -71+32*weight,-36+14*weight,.80f-.03f*weight,-.065f-.045f*weight,4-12*weight,guard:1f),
            Great(.53f,-.26f-.03f*weight,.012f-.345f*weight,.18f-.015f*weight,19-22*weight,-18+8*weight,
                -71+21*weight,-36+11*weight,.80f-.02f*weight,-.065f-.015f*weight,4+6*weight,guard:1f),
            GreatGuard(1f)
        };

        private static Set GreatswordSet() => new Set(2, "two-handed sword", GreatReady(0).Pose, GreatGuard(0).Pose,
            new[]
            {
                GreatReady(0),
                Great(.4f,-.105f,-.085f,.42f,42,19,-31,-14,.85f,-.025f,guard:.52f),
                Great(.75f,-.212f,-.022f,.30f,23,-14,-64,-32,.805f,-.055f,guard:.92f),
                GreatGuard(1)
            },
            new[]
            {
                GreatGuard(0),
                Great(.30f,-.165f,-.125f,.42f,33,-3,-57,-27,.82f,-.04f,guard:.73f,roll:-9f),
                Great(.68f,.035f,-.305f,.538f,49,61,-9,-5,.87f,-.01f,guard:.13f,roll:-14f),
                Great(.89f,.08f,-.252f,.395f,126,73,5,5,.893f,-.001f),
                GreatReady(1)
            },
            new[]
            {
                new Move("great_thrust",.723f,new[]
                {
                    GreatReady(0),
                    Great(.25f,.245f,-.29f,.42f,41,61,28,16,.87f,-.015f),
                    Great(.56f,.325f,-.37f,.18f,-6,15,56,30,.845f,-.055f,thrust:.78f),
                    // Set the palm direction before extending. Carry it through contact so the
                    // support hand can stay below the leading wrist without a second reach.
                    Great(.88f,.345f,-.365f,.09f,-9,18,77,40,.835f,-.075f,thrust:1f,roll:36f),
                    Great(1,.34f,-.34f,.17f,-9,16,57,32,.84f,-.045f,thrust:1f,roll:40f),
                    Great(1.48f,.118f,-.20f,.645f,-7,-15,14,12,.85f,.045f,thrust:1f,roll:42f),
                    Great(1.88f,-.003f,-.229f,.848f,-6,-19,-18,1,.86f,.105f,thrust:1f,roll:42f),
                    Great(2,-.003f,-.229f,.848f,-6,-19,-18,1,.86f,.105f,thrust:1f,roll:42f),
                    Great(2.42f,.14f,-.19f,.59f,-4,1,9,10,.86f,.07f,thrust:.88f,roll:20f),
                    GreatChamber(3),
                    Great(3.55f,.21f,-.31f,.405f,3,44,26,15,.88f,0),
                    GreatReady(4)
                }),
                new Move("great_slash_rl",.90f,new[]
                {
                    GreatChamber(0),
                    Great(.42f,.30f,-.17f,.34f,55,43,35,18,.87f,-.02f,high:.35f),
                    // Keep both cuffs below the visor as the arms cross the face. The shared
                    // pose clears the sight line before the shoulders turn through centre.
                    Great(.78f,.198f,-.273f,.4345f,89,16,44,22,.86f,-.04f,high:.61f),
                    Great(1,.27f,-.345f,.50f,60,-1,34,19,.845f,-.015f,high:.88f),
                    Great(1.5f,-.035f,-.172f,.535f,17,4,-6,-5,.85f,.025f,6,high:1f),
                    Great(2,-.295f,-.215f,.48f,-30,1,-42,-23,.825f,.045f,9,high:.62f),
                    // Settle into the common return pose before the next windup. A fast tangent
                    // at this boundary used to push both wrists behind the shoulder plane.
                    Great(2.56f,-.35f,-.34f,.39f,-34,3,-49,-25,.825f,.045f,10,high:.16f),
                    GreatFollow(3),
                    Great(3.35f,-.215f,-.36f,.345f,-73,8,-33,-18,.84f,.025f,9),
                    Great(3.7f,.015f,-.335f,.44f,-29,66,-3,-1,.88f,0),
                    GreatReady(4)
                }),
                // The owner chose a left-to-right closing cut. Load on the left after cut two.
                new Move("great_slash_lr",.25f,new[]
                {
                    GreatFollow(0),
                    Great(.35f,-.285f,-.355f,.37f,-73,17,-52,-27,.82f,.01f,10),
                    Great(.76f,-.265f,-.135f,.32f,-82,32,-50,-25,.88f,-.04f,3),
                    Great(1,-.28f,-.205f,.385f,-67,7,-39,-18,.86f,-.015f),
                    Great(1.5f,-.005f,-.27f,.61f,-8,27,6,10,.84f,.05f,10,thrust:.36f),
                    Great(2,.28f,-.385f,.39f,56,6,51,26,.825f,.04f,12),
                    Great(2.24f,.345f,-.36f,.25f,88,-2,62,32,.82f,.025f,13),
                    Great(2.6f,.285f,-.33f,.34f,99,29,39,22,.85f,.01f),
                    Great(3,.13f,-.27f,.415f,127,69,11,8,.89f,0,4),
                    GreatReady(4)
                }),
                new Move("great_riposte_cut",.70f,new[]
                {
                    GreatGuard(0),
                    Great(.5f,.03f,-.284f,.54f,51,5,-7,0,.83f,-.035f,high:.36f,guard:.25f),
                    Great(1,.16f,-.267f,.56f,55,10,31,16,.855f,.01f,high:.76f),
                    Great(1.5f,.012f,-.152f,.614f,16,21,-14,-3,.845f,.055f,high:1f),
                    Great(2,-.233f,-.365f,.69f,-38,30,-39,-20,.83f,.05f,9,high:.56f),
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

    // Each hand is solved from the SAME frame on the prop, including the direction from
    // little finger to index. The solve is entirely in world space before either camera draws.
    public sealed partial class RemoteWeaponPresentation
    {
        private struct HiltArm
        {
            public Vector3 Bend, Knuckles, Fingers;
            public float Twist, Tilt, Flex;
            public Transform Thumb, Base, Tip;
        }
        private HiltArm _hiltRight, _hiltLeft;
        private float _replyTime, _replyBlend;

        private void ReleaseGreatsword()
        {
            _hiltRight = _hiltLeft = default;
            _replyTime = _replyBlend = 0f;
            _table = new BodySwordMotion.Tracker();
            _holdWeight = 0f;
            _cantShiftSet = _swivelSet = _twistSet = _secondSet = false;
        }

        private struct HandFit
        {
            public Vector3 Wrist, Elbow, Bend, Fingers, Knuckles, Palm, Residual;
            public HiltArm State;
        }

        private void PoseGreatsword(Transform sword, Vector3 grip, Vector3 axis, Vector3 rightHint, Vector3 leftHint, float weight)
        {
            if (weight < 1f)
                grip = Vector3.Lerp(_frame.Eye + _frame.Rotation * new Vector3(.105f, -.47f, .34f), grip, weight);
            if (_leftClavicle != null)
            {
                Remember(_leftClavicle);
                SwingMotion.SwingClavicle(_leftClavicle, _leftShoulder, grip - axis * SecondHandBelow, weight, ChestNow);
            }
            Vector3 fingerKey = _frame.Rotation * _table.LastPose.RightFingers;
            float open = 0f, bend = 0f;
            // The arc continues past the action window into the visual return.
            // New input owns the table immediately. Fade only the arm correction
            // over the new pose, without holding the previous action or its clock.
            if ((_swing || _recoil) && _patternId == "great_riposte_cut")
            {
                float time = _recoil ? _timing.Windup + _stopFraction * _timing.Active : _elapsed;
                _replyTime = .833f * time / Mathf.Max(.001f, _timing.Total);
                _replyBlend = _recoil ? 1f - _recoilProgress : 1f;
            }
            else if (_table.TailMove?.PatternId == "great_riposte_cut")
            {
                _replyTime = .833f + _table.TailAt - _table.TailTiming.Total;
                _replyBlend = 1f;
            }
            else if (_replyBlend > 0f)
            {
                _replyTime += _poseDt;
                _replyBlend = Mathf.Max(0f, _replyBlend - _poseDt / .24f);
            }
            if (_replyBlend > 0f && _replyTime < 1.31f)
            {
                float t = _replyTime;
                float influence = weight * Mathf.SmoothStep(0f, 1f, _replyBlend);
                float carry = influence * Mathf.SmoothStep(0f, 1f, (t - .105f) / .35f)
                    * Mathf.SmoothStep(1f, 0f, (t - .83f) / .48f);
                float gather = Mathf.SmoothStep(0f, 1f, (.40f - t) / .105f);
                float sweep = Mathf.SmoothStep(0f, 1f, (t - .34f) / .20f);
                Quaternion aim = _frame.Rotation;
                Vector3 up = aim * Vector3.up;
                // Give the hands space on the approach, then pass the cuff
                // to the side of the sightline as the shoulder comes up.
                Vector3 path = Vector3.Lerp(new Vector3(-.235f, -.13f, .63f), new Vector3(-.45f, .03f, .615f), sweep);
                grip = Vector3.Lerp(grip, _frame.Eye + aim * path, carry);
                float approach = influence * Mathf.SmoothStep(0f, 1f, (t - .155f) / .145f) * gather;
                grip += aim * new Vector3(.085f, -.008f, .03f) * approach;
                // After a heavy block the grip starts below the shoulders. Lead both
                // hands out of that low contact before the torso turns, so the right
                // elbow opens above the wrist instead of rolling underneath it.
                if (_swing && !_recoil && _patternId == "great_riposte_cut" &&
                    _reaction.Kind == Combat.CombatReactionKind.BlockHeavy)
                {
                    float lift = Mathf.SmoothStep(0f, 1f, t / .11f) * Mathf.SmoothStep(1f, 0f, (t - .11f) / .27f);
                    float reach = Mathf.SmoothStep(0f, 1f, (t - .29f) / .11f) * Mathf.SmoothStep(1f, 0f, (t - .4f) / .11f);
                    float blend = influence * Mathf.SmoothStep(0f, 1f, _reaction.Remaining / .2f);
                    grip += aim * (new Vector3(-.02f, .08f, .12f) * lift + new Vector3(-.03f, .06f, .03f) * reach) * blend;
                }
                // Follow through with the support shoulder and both contacts.
                // Unwind them together before the lead arm returns to ready.
                float follow = carry * Mathf.SmoothStep(0f, 1f, (t - .421f) / .121f)
                    * Mathf.SmoothStep(1f, 0f, (t - .86f) / .21f);
                float unwind = carry * Mathf.SmoothStep(0f, 1f, (t - .54f) / .25f);
                // Keep the forearm outside the central sightline as the shoulders
                // turn back. The turn and both contacts follow the same arc.
                grip += aim * (new Vector3(-.16f, .32f, .02f) * follow + new Vector3(.08f, .16f, -.06f) * unwind);
                // Fold both hands back together while the leading elbow is still high.
                // With a new action the shorter correction fades before the carry.
                float fold = influence * influence * Mathf.SmoothStep(1f, 0f, (t - 1.08f) / .11f);
                float drawBack = fold * Mathf.SmoothStep(0f, 1f, (t - .94f) / .10f);
                grip += aim * new Vector3(.045f, .085f, -.10f) * drawBack;
                Quaternion turn = aim * Quaternion.AngleAxis(-21f * drawBack, Vector3.right)
                    * Quaternion.AngleAxis(-5f * drawBack, Vector3.up)
                    * Quaternion.AngleAxis(-19f * unwind, Vector3.right)
                    * Quaternion.AngleAxis(39f * unwind, Vector3.up)
                    * Quaternion.AngleAxis(3f * follow, Vector3.right)
                    * Quaternion.AngleAxis(42f * follow, Vector3.up)
                    * Quaternion.AngleAxis(Mathf.Lerp(1.5f, -29f, sweep) * carry, Vector3.right)
                    * Quaternion.AngleAxis(34f * sweep * carry, Vector3.up) * Quaternion.Inverse(aim);
                axis = turn * axis;
                fingerKey = turn * fingerKey;
                float rise = 5f - 23.5f * gather + 14f * Mathf.SmoothStep(0f, 1f, (t - .433f) / .07f);
                SwingMotion.TurnClavicle(_rightClavicle, _rightShoulder, rise, -27f, carry, ChestNow);
                SwingMotion.TurnClavicle(_leftClavicle, _leftShoulder, 28f, -28f, follow, ChestNow);
                rightHint += up * (carry * Mathf.Max(0f, Vector3.Dot(_frame.Eye - rightHint, up) - .16f));
                leftHint += up * (carry * Mathf.Max(0f, Vector3.Dot(_frame.Eye - leftHint, up) - .22f));
                // Reserve elbow flexion before reaching for the grip. The common
                // reach correction takes both wrists along when the arm opens.
                float tuck = influence * Mathf.SmoothStep(0f, 1f, (t - .12f) / .10f)
                    * Mathf.SmoothStep(0f, 1f, (.39f - t) / .15f);
                bend = 50f * tuck + carry * (26.47f + 23f * Mathf.SmoothStep(0f, 1f, (t - .4f) / .15f));
                // Keep some flexion as the hands descend, then release into ready.
                float release = Mathf.SmoothStep(0f, 1f, (t - .84f) / .2f);
                float reserve = Mathf.Max(52f * fold, 40f * influence * Mathf.SmoothStep(1f, 0f, (t - 1.09f) / .17f));
                bend = Mathf.Max(bend + 4f * unwind, reserve * release);
                open = Mathf.Max(0f, .86f * carry - .075f * drawBack);
            }
            Vector3 original = axis;
            HandFit right = default, left = default;
            Vector3 fingers = Vector3.zero;
            // Keep the handle rigid. If one wrist runs into its limit, move both contacts
            // together before applying either arm. A trial does not advance the arm's clock.
            for (int pass = 0; pass < 10; pass++)
            {
                fingers = Vector3.ProjectOnPlane(fingerKey, axis).normalized;
                if (fingers.sqrMagnitude < .5f) fingers = Vector3.ProjectOnPlane(ChestNow * Vector3.up, axis).normalized;
                float high = Mathf.InverseLerp(.25f, .91f, Vector3.Dot(axis, _frame.Rotation * Vector3.up));
                float separation = Mathf.Lerp(24f, 56f, high);
                Vector3 support = Quaternion.AngleAxis(separation - 32f, axis) * fingers;
                if (pass == 0)
                {
                    Quaternion orientation = Quaternion.LookRotation(axis, Vector3.Cross(axis, fingers)) * Quaternion.Euler(90f, 0f, 0f);
                    grip += OffHead(grip, orientation, _modelLength);
                }
                right = FitHiltArm(0, grip, axis, rightHint, fingers, _hiltRight, open, bend);
                left = FitHiltArm(1, grip - axis * SecondHandBelow, axis, leftHint, support, _hiltLeft);
                if (pass == 9) break;
                Vector3 correction = right.Residual + left.Residual;
                if (Vector3.Dot(right.Residual, left.Residual) > 0f)
                {
                    correction = right.Residual.sqrMagnitude > left.Residual.sqrMagnitude ? right.Residual : left.Residual;
                    // During the rebound the two reach errors trade places. Switching arms
                    // in the first estimate made the hilt kick sideways a second time.
                    // Share that estimate after impact, then settle both contacts as usual.
                    if (pass == 0 && _recoil && _patternId == "great_thrust" && _table.State == "recoil")
                    {
                        float share = Mathf.InverseLerp(.175f, .315f, _recoilProgress);
                        correction = Vector3.Lerp(correction, (right.Residual + left.Residual) * .5f, share);
                    }
                }
                Vector3 mean = (right.Knuckles + left.Knuckles).normalized;
                float error = Vector3.Angle(mean, axis);
                // Stop changing the angle before the final passes to settle both contacts.
                Vector3 next = pass >= 3 ? axis : Vector3.RotateTowards(axis, mean, Mathf.Clamp(error - 9f, 0, 11f) * Mathf.Deg2Rad, 0f);
                next = Vector3.RotateTowards(original, next, 25f * Mathf.Deg2Rad, 0f);
                if (correction.sqrMagnitude < .00000025f && Vector3.Dot(next, axis) > .99999f) break;
                grip += correction;
                axis = next;
            }
            _hiltRight = right.State;
            _hiltLeft = left.State;
            PlaceHiltHand(0, right, ref _hiltRight);
            PlaceHiltHand(1, left, ref _hiltLeft);
            sword.localScale = Vector3.one;
            sword.SetPositionAndRotation(grip, Quaternion.LookRotation(axis, Vector3.Cross(axis, fingers)) * Quaternion.Euler(90f, 0f, 0f));
        }

        private HandFit FitHiltArm(int side, Vector3 target, Vector3 axis, Vector3 pole, Vector3 fingerKey, HiltArm memory,
            float open = 0f, float minBend = 0f)
        {
            bool left = side == 1;
            Transform shoulder = _anatomy.UpperArm[side], elbow = _anatomy.LowerArm[side], wrist = _anatomy.Hand[side];
            Transform index = _anatomy.Index[side], little = _anatomy.Little[side], middle = _anatomy.Middle[side];
            Vector3 offset = middle.position - wrist.position, across = (index.position - little.position).normalized;
            float lateral = Vector3.Dot(offset, across), reach = Vector3.ProjectOnPlane(offset, across).magnitude;
            float neutral = Mathf.Atan2(lateral, reach) * Mathf.Rad2Deg - _anatomy.RestWristSide[side];
            float upper = Vector3.Distance(shoulder.position, elbow.position), lower = Vector3.Distance(elbow.position, wrist.position);
            Vector3 from = shoulder.position;
            Quaternion chest = ChestNow;
            Vector3 preferred = pole - from;
            Vector3 previous = HintFrame * memory.Bend;
            bool known = previous.sqrMagnitude > .5f && !float.IsInfinity(_poseDt);
            Vector3 bend = known ? previous : preferred;
            float handSide = left ? -1f : 1f;
            Vector3 CentreOffset(Vector3 f, Vector3 b) =>
                .8f * (left ? f * offset.magnitude : f * reach + b * lateral) + Vector3.Cross(f, b) * (handSide * .025f);
            Vector3 wristAt = target - CentreOffset(fingerKey, axis);
            Vector3 fingers = fingerKey, knuckles = axis;
            float twist = 0f, tilt = 0f, flex = 0f;
            float minReach = ShortestReach(upper, lower, ElbowMostBent - 3f);
            float maxReach = upper + lower - .002f;
            if (minBend > 0f) maxReach = Mathf.Min(maxReach, ShortestReach(upper, lower, minBend));
            float twistLimit = ForearmTwist - 7f;
            // Prepare the support forearm before the high pass. The opposite branch would
            // turn through the index finger as the upper arm crosses the shoulder line.
            float poleHeight = Vector3.Dot(pole - _frame.Eye, _frame.Rotation * Vector3.up);
            float highPass = left ? Mathf.InverseLerp(-.37f, -.26f, poleHeight) *
                Mathf.InverseLerp(.30f, .70f, Vector3.Dot(fingerKey, _frame.Rotation * Vector3.up)) : 0f;
            // The high cuts lead with raised elbows. A pole alone cannot hold their
            // elevation while the hands travel through the shoulder plane. Bias the
            // existing bend search, keeping the wrist and arm limits in the same solve.
            bool highReply = _replyBlend > 0f && _replyTime < 1.52f && !_recoil;
            bool highCut = highReply || (_swing && _patternId == "great_slash_rl");
            float lift = highCut ? Mathf.InverseLerp(-.34f, -.225f, poleHeight) : 0f;
            Vector3 poseUp = _frame.Rotation * Vector3.up;
            // As the trailing hand crosses the chest, lead the right elbow down before
            // the next windup. Otherwise the upper bend can persist through ready,
            // turning the palm across the hilt on the next thrust.
            float settle = !left && _swing && _patternId == "great_slash_rl" &&
                _elapsed > .5f * (_timing.Windup + _timing.ActiveEnd)
                ? Mathf.InverseLerp(-.20f, -.345f, poleHeight) : 0f;
            // Guide the elbow under the hand as the high reply unwinds. If
            // the wrist reaches guard first, the solve can stay on the raised
            // side of the elbow circle even after the body is back at rest.
            if (!left && highReply)
            {
                // Keep the elbow moving with the wrist after the reach correction
                // ends. A hard exit here can lift the elbow again on a still hand.
                settle = .2f * Mathf.SmoothStep(0f, 1f, (_replyTime - 1.06f) / .27f)
                    * Mathf.SmoothStep(1f, 0f, (_replyTime - 1.32f) / .20f)
                    * Mathf.InverseLerp(-.20f, -.345f, poleHeight);
            }
            Vector3 lastKnuckles = HintFrame * memory.Knuckles;
            Vector3 lastFingers = HintFrame * memory.Fingers;
            // Recompute the elbow circle about the shoulder-to-wrist line as the grip frame
            // converges. Prefer the authored pole while keeping the thumb on the blade side.
            for (int pass = 0; pass < 7; pass++)
            {
                Vector3 delta = wristAt - from;
                float d = Mathf.Clamp(delta.magnitude, minReach, maxReach);
                Vector3 line = delta.normalized;
                wristAt = from + line * d;
                float along = (upper * upper + d * d - lower * lower) / (2f * d);
                float radius = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
                Vector3 center = from + line * along;
                Vector3 desired = Vector3.ProjectOnPlane(preferred, line).normalized;
                Vector3 start = Vector3.ProjectOnPlane(bend, line).normalized;
                if (start.sqrMagnitude < .5f) start = desired;
                Vector3 around = Vector3.Cross(line, start);
                Vector3 reference = Vector3.ProjectOnPlane(previous, line).normalized;
                bool tracking = known && reference.sqrMagnitude > .5f;
                float limit = Mathf.Min(180f, _poseDt * 540f);
                int count = pass == 0 ? (tracking ? Mathf.Min(18, Mathf.CeilToInt((limit + 14f) / 10f)) : 18) : 3;
                float best = float.PositiveInfinity;
                for (int i = -count; i <= count; i++)
                {
                    float angle = i * (pass == 0 ? 10f : 4f / pass) * Mathf.Deg2Rad;
                    Vector3 candidate = start * Mathf.Cos(angle) + around * Mathf.Sin(angle);
                    if (tracking)
                    {
                        float deltaAngle = Vector3.SignedAngle(reference, candidate, line);
                        if (Mathf.Abs(deltaAngle) > limit + 14f)
                            candidate = Quaternion.AngleAxis(Mathf.Sign(deltaAngle) * (limit + 14f), line) * reference;
                    }
                    Vector3 at = center + candidate * radius;
                    Vector3 arm = (at - from).normalized, fore = (wristAt - at).normalized;
                    Vector3 local = HumanJointRanges.InFrame(chest, side, arm);
                    float roll = HumanJointRanges.ArmRoll(local, HumanJointRanges.InFrame(chest, side, fore));
                    float excess = float.IsNaN(roll) ? 0f : Mathf.Max(0f, Mathf.Max(roll - (ShoulderInward - 5f), -ShoulderOutward + 5f - roll));
                    float raised = Mathf.Max(0f, local.y - .58f);
                    float crossed = Mathf.Max(0f, -.65f - local.x) + Mathf.Max(0f, -.84f - local.z);
                    Vector3 thumb = Vector3.ProjectOnPlane(-arm, fore).normalized;
                    Vector3 flat = Vector3.ProjectOnPlane(axis, fore);
                    float turn = Vector3.SignedAngle(thumb, flat, fore);
                    float anticipated = Mathf.Clamp(turn, -twistLimit, twistLimit);
                    anticipated = Mathf.Lerp(anticipated, -twistLimit, highPass);
                    if (tracking) anticipated = Mathf.MoveTowards(memory.Twist, anticipated, _poseDt * 660f);
                    Vector3 accepted = Quaternion.AngleAxis(anticipated, fore) * thumb;
                    float over = Vector3.Angle(accepted, flat) * flat.magnitude;
                    float spike = Mathf.Max(0f, Vector3.Angle(candidate, reference) - limit);
                    if (!tracking) spike = 0f;
                    float lean = 90f - Vector3.Angle(fore, axis) - neutral;
                    float sideOver = Mathf.Max(0f, Mathf.Max(lean - WristUlnar, -WristRadial - lean));
                    float handTurn = tracking ? Mathf.Max(0f, Vector3.Angle(accepted, lastKnuckles) - limit) : 0f;
                    // Score the thumb direction we can actually reach in this frame, including
                    // the turn of the forearm. Keep the elbow away from the pole above the shoulder.
                    float score = 700f * excess * excess + 4500000f * crossed * crossed + 300000f * raised * raised +
                        2f * handTurn * handTurn + 1.75f * over * over + 1.6f * sideOver * sideOver + 60f * spike * spike +
                        1850f * (1f - Vector3.Dot(desired, candidate)) + (tracking ? 2200f * (1f - Vector3.Dot(previous, candidate)) : 0f);
                    float elevation = Vector3.Dot(arm, poseUp);
                    float heightError = elevation - (left ? .36f : .53f);
                    score += 48000f * lift * heightError * heightError;
                    float recoveryError = elevation + .43f;
                    score += 1050000f * settle * recoveryError * recoveryError;
                    if (score >= best) continue;
                    best = score;
                    bend = candidate;
                }
                Vector3 elbowAt = center + bend * radius;
                Vector3 forearm = (wristAt - elbowAt).normalized;
                Vector3 up = Vector3.ProjectOnPlane(from - elbowAt, forearm).normalized;
                Vector3 wanted = Vector3.ProjectOnPlane(axis, forearm);
                float turnWanted = Vector3.SignedAngle(up, wanted, forearm);
                if (known && Mathf.Abs(turnWanted) > 132f && memory.Twist * turnWanted < 0f) turnWanted = -turnWanted;
                twist = Mathf.Clamp(turnWanted, -twistLimit, twistLimit);
                twist = Mathf.Lerp(twist, -twistLimit, highPass);
                if (known)
                {
                    // The plane of a nearly straight elbow can move faster than the hand.
                    // Limit the change in both frames independently.
                    float priorTurn = Vector3.SignedAngle(up, Vector3.ProjectOnPlane(lastKnuckles, forearm), forearm);
                    if (Mathf.Abs(priorTurn) < 121f)
                        twist = Mathf.Clamp(Mathf.MoveTowards(priorTurn, twist, _poseDt * 680f), -twistLimit, twistLimit);
                    twist = Mathf.MoveTowards(memory.Twist, twist, _poseDt * 810f);
                }
                Vector3 thumbLine = Quaternion.AngleAxis(twist, forearm) * up;
                Vector3 lateralAxis = Vector3.Cross(forearm, thumbLine) * handSide;
                // Rotate around the knuckle line too. A wrist bending towards its palm
                // changes the remaining lateral range; account for this projection explicitly.
                float curl = Mathf.Atan2(Vector3.Dot(fingerKey, lateralAxis), Vector3.Dot(fingerKey, forearm)) * Mathf.Rad2Deg;
                if (known && Mathf.Abs(curl) > 150f && memory.Flex * curl < 0f) curl = -curl;
                flex = Mathf.Clamp(curl, -43f, 46f);
                // At the wrap of atan2 return to the same side of the grip as
                // the windup. Apply both angular speed limits after the blend.
                if (open > 0f) flex = Mathf.Lerp(Mathf.Abs(curl) > 150f ? 46f : flex, -37f, open);
                if (known)
                {
                    float old = Mathf.Atan2(Vector3.Dot(lastFingers, lateralAxis), Vector3.Dot(lastFingers, forearm)) * Mathf.Rad2Deg;
                    if (Mathf.Abs(old) < 110f)
                        flex = Mathf.Clamp(Mathf.MoveTowards(old, flex, _poseDt * 540f), -43f, 46f);
                    flex = Mathf.MoveTowards(memory.Flex, flex, _poseDt * 520f);
                }
                float cf = Mathf.Cos(flex * Mathf.Deg2Rad);
                float TiltLimit(float angle) => Mathf.Atan(Mathf.Tan(angle * Mathf.Deg2Rad) * cf);
                tilt = Mathf.Atan2(Vector3.Dot(axis, forearm), Mathf.Max(.12f, Vector3.Dot(axis, thumbLine)));
                tilt = Mathf.Clamp(tilt, TiltLimit(neutral - WristRadial + 6f), TiltLimit(neutral + WristUlnar - 6f));
                if (known) tilt = Mathf.Clamp(Mathf.MoveTowards(memory.Tilt, tilt, _poseDt * 540f * Mathf.Deg2Rad),
                    TiltLimit(neutral - WristRadial + 6f), TiltLimit(neutral + WristUlnar - 6f));
                knuckles = thumbLine * Mathf.Cos(tilt) + forearm * Mathf.Sin(tilt);
                fingers = (forearm * Mathf.Cos(tilt) - thumbLine * Mathf.Sin(tilt)) * cf + lateralAxis * Mathf.Sin(flex * Mathf.Deg2Rad);
                wristAt = target - CentreOffset(fingers, knuckles);
            }
            Vector3 finalLine = (wristAt - from).normalized;
            float finalDistance = Mathf.Clamp(Vector3.Distance(wristAt, from), minReach, maxReach);
            float advance = (upper * upper + finalDistance * finalDistance - lower * lower) / (2f * finalDistance);
            bend = Vector3.ProjectOnPlane(bend, finalLine).normalized;
            Vector3 finalWrist = from + finalLine * finalDistance;
            Vector3 elbowTarget = from + finalLine * advance + bend * Mathf.Sqrt(Mathf.Max(0f, upper * upper - advance * advance));
            Vector3 outward = chest * new Vector3(handSide, 0f, 0f);
            float acrossError = Mathf.Max(0f, Vector3.Dot(from - elbowTarget, outward) - .67f * upper);
            return new HandFit
            {
                Wrist = finalWrist, Residual = finalWrist - wristAt + outward * acrossError,
                Elbow = elbowTarget,
                Bend = bend, Fingers = fingers, Knuckles = knuckles, Palm = Vector3.Cross(fingers, knuckles) * handSide,
                State = new HiltArm
                {
                    Thumb = memory.Thumb, Base = memory.Base, Tip = memory.Tip, Twist = twist, Tilt = tilt, Flex = flex,
                    Bend = Quaternion.Inverse(HintFrame) * bend, Knuckles = Quaternion.Inverse(HintFrame) * knuckles,
                    Fingers = Quaternion.Inverse(HintFrame) * fingers
                }
            };
        }

        private void PlaceHiltHand(int side, HandFit fit, ref HiltArm state)
        {
            bool left = side == 1;
            Transform shoulder = _anatomy.UpperArm[side], elbow = _anatomy.LowerArm[side], wrist = _anatomy.Hand[side];
            Remember(shoulder); Remember(elbow); Remember(wrist);
            // The final palm offset moves the wrist after the last twist estimate.
            // Check the solved forearm on recoil. Swivelling the elbow about the
            // shoulder-to-wrist line preserves both lengths and the closed hand.
            if (left && _recoil && _patternId == "great_thrust")
            {
                Vector3 fore = (fit.Wrist - fit.Elbow).normalized;
                Vector3 up = Vector3.ProjectOnPlane(shoulder.position - fit.Elbow, fore);
                Vector3 acrossHand = Vector3.ProjectOnPlane(fit.Knuckles, fore);
                float turn = Vector3.SignedAngle(up, acrossHand, fore);
                const float safe = ForearmTwist - 1.5f;
                if (Mathf.Abs(turn) > ForearmTwist)
                {
                    float excess = turn - Mathf.Clamp(turn, -safe, safe);
                    Quaternion swivel = Quaternion.AngleAxis(Mathf.Clamp(excess, -7f, 7f), (fit.Wrist - shoulder.position).normalized);
                    fit.Elbow = shoulder.position + swivel * (fit.Elbow - shoulder.position);
                    fit.Bend = swivel * fit.Bend;
                }
            }
            SetArm(left ? _leftArm : _rightArm, shoulder, elbow, wrist, fit.Elbow, fit.Wrist, fit.Bend);
            Vector3 across = (_anatomy.Index[side].position - _anatomy.Little[side].position).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(_anatomy.Middle[side].position - wrist.position, across);
            wrist.rotation = Quaternion.LookRotation(fit.Knuckles, fit.Fingers) * Quaternion.Inverse(Quaternion.LookRotation(across, forward)) * wrist.rotation;
            var joints = left ? _leftFingers : _fingers;
            CloseFist(joints, fit.Fingers, fit.Palm);
            // The ring and little fingers are very close together on the warrior mesh.
            // Stagger the proximal joints and oppose the thumb across the curled fingers.
            for (int digit = 0; digit < 4; digit++)
            {
                Transform root = joints[3 * digit], mid = joints[3 * digit + 1];
                if (root == null || mid == null) continue;
                float curl = (60f + 3f * digit) * Mathf.Deg2Rad;
                float spread = digit == 3 ? -.18f : .07f - .03f * digit;
                Vector3 aim = fit.Fingers * Mathf.Cos(curl) + fit.Palm * Mathf.Sin(curl) + fit.Knuckles * spread;
                root.rotation = Quaternion.FromToRotation(mid.position - root.position, aim) * root.rotation;
            }
            if (state.Thumb == null)
            {
                Animator avatar = wrist.GetComponentInParent<Animator>();
                if (!avatar || !avatar.isHuman) return;
                state.Thumb = avatar.GetBoneTransform(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
                state.Base = avatar.GetBoneTransform(left ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate);
                state.Tip = avatar.GetBoneTransform(left ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal);
            }
            if (state.Thumb == null || state.Base == null || state.Tip == null) return;
            Remember(state.Thumb);
            Remember(state.Base);
            Vector3 near = fit.Fingers * .58f + fit.Knuckles * .44f + fit.Palm * .68f;
            Vector3 far = fit.Fingers * .84f + fit.Knuckles * .13f + fit.Palm * .52f;
            state.Thumb.rotation = Quaternion.FromToRotation(state.Base.position - state.Thumb.position, near) * state.Thumb.rotation;
            state.Base.rotation = Quaternion.FromToRotation(state.Tip.position - state.Base.position, far) * state.Base.rotation;
        }
    }
}
