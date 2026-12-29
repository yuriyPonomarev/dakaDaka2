using UnityEngine;

namespace Emberdelve.Player
{
    public static partial class BodySwordMotion
    {
        // Original poses for Warrior. Coordinates in cm in a single floor frame, +X right, +Z forward.
        // Arm poles are offsets from the moving shoulders. The blade and both contacts travel together,
        // including through an interruption. Only the local costume and arm reach can move the assembly.
        private static Key Great(float phase, (int x, int y, int z) centre, (int yaw, int pitch) axis,
            (int yaw, int lean, int hips) turn, (int x, int y, int z) pelvis,
            (int x, int y, int z) lead, (int x, int y, int z) support, (int x, int y, int z) hand,
            (int riseR, int bearingR, int riseL, int bearingL) shoulders, float brace = 0f, float step = 0f, float spread = 0f)
        {
            Vector3 Cm((int x, int y, int z) v) => new Vector3(v.x, v.y, v.z) * .01f;
            Vector3 grip = Cm(centre) - Vector3.up * 1.68f;
            Vector3 blade = Direction(axis.yaw, axis.pitch);
            Vector3 fingers = Vector3.ProjectOnPlane(Cm(hand), blade).normalized;
            Quaternion chest = Quaternion.Euler(turn.lean, turn.yaw, 0f);
            Vector3 hips = Cm(pelvis);
            // The stance widens into guard. On the thrust the rear foot goes first and the front
            // foot follows. The existing gait takes over both contacts as soon as the player walks.
            float back = Mathf.SmoothStep(0f, 1f, step * 1.6f);
            float front = Mathf.SmoothStep(0f, 1f, (step - .72f) / .28f);
            float turnRight = Mathf.Clamp(turn.hips, -45f, 60f);
            float turnLeft = Mathf.Min(0f, turnRight);
            Vector3 kneeL = hips + new Vector3(-.19f + turnRight * .0019f - .07f * brace, -.4f, .20f + .12f * front - .145f * brace);
            Vector3 kneeR = hips + new Vector3(.20f + turnRight * .0016f, -.4f, .07f - .15f * back);
            return new Key
            {
                Phase = phase,
                Pose = new Pose
                {
                    Grip = grip, Blade = blade, Elbow = GreatShoulder(hips, chest, 1) + Cm(lead),
                    LeftHand = grip - blade * RemoteWeaponPresentation.SecondHandBelow,
                    LeftElbow = GreatShoulder(hips, chest, -1) + Cm(support),
                    HandSpread = spread, RightFingers = fingers, RightPalm = Vector3.Cross(fingers, blade),
                    RightShoulderJoint = GreatShoulder(hips, chest, 1),
                    RightShoulder = new Vector2(shoulders.riseR, shoulders.bearingR),
                    LeftShoulder = new Vector2(shoulders.riseL, shoulders.bearingL),
                    ChestYaw = turn.yaw, ChestPitch = -turn.lean, PelvisYaw = turn.hips,
                    Body = new Stance
                    {
                        Valid = true, Pelvis = hips, PelvisTurn = Quaternion.Euler(0f, turn.hips, 0f),
                        ChestTurn = chest, HeadTurn = Quaternion.Euler(0f, turn.yaw * .13f, 0f),
                        KneeL = kneeL, KneeR = kneeR,
                        AnkleL = new Vector3(-.235f - .08f * brace, ReferenceAnkleHeight + .09f * front * (1f - front), .13f - .11f * brace + .12f * front),
                        AnkleR = new Vector3(.22f + .06f * brace - .05f * back, ReferenceAnkleHeight + .10f * back * (1f - back), -.17f - .07f * brace - .18f * back),
                        FootTurnL = Quaternion.Euler(0f, -10f + turnLeft * .5f + turnRight * .12f, 0f),
                        FootTurnR = Quaternion.Euler(0f, 20f + turnRight * .58f, 0f)
                    }
                }
            };
        }

        internal static Vector3 GreatShoulder(Vector3 hips, Quaternion chest, int side) =>
            hips - Vector3.up * 1.68f + chest * new Vector3(.2f * side, .51f, 0f);

        // These are held loops. Never restart a guard raise when a held block ends.
        private static Pose GreatHold(Pose pose, float seconds, bool guard)
        {
            if (float.IsInfinity(seconds)) return pose;
            float breath = .5f - .5f * Mathf.Cos(2f * Mathf.PI * seconds / 1.6f);
            Vector3 down = new Vector3(guard ? -.008f : 0f, guard ? -.014f : -.008f, -.006f) * breath;
            pose.Grip += down;
            pose.LeftHand += down;
            pose.Body.Pelvis.y -= .004f * breath;
            return pose;
        }

        // A short recovery still needs time to finish the low sweep. The reserved
        // right-to-left pattern only has 54 ms before it can be interrupted.
        private static Key[] GreatShortRecovery(Key[] descending)
        {
            var keys = (Key[])descending.Clone();
            for (int i = 0; i < keys.Length; i++)
            {
                float phase = keys[i].Phase;
                if (phase <= 2f) continue;
                float seconds = phase < 3f ? (phase - 2f) * .727f : .727f + (phase - 3f) * .25f;
                keys[i].Phase = seconds < .054f ? 2f + seconds / .054f : 3f + (seconds - .054f) / .923f;
            }
            return keys;
        }

        // If a reply interrupts a low block, or the next input interrupts the follow-through,
        // take a direct route from the displayed pose. Adding the previous offset to a fast
        // entry would take both steps at once. The attack itself stays on its own clock.
        private static void GreatEntry(Tracker s, bool switched, string state, float dt, ref Pose target)
        {
            bool reply = state == "great_riposte_cut";
            bool raise = state == "guard";
            if (switched)
            {
                s.GreatStart = s.HasShown ? s.Shown : target;
                s.GreatJoin = 0f;
                if (s.HasShown && (s.Shown.Grip - target.Grip).sqrMagnitude > .20f * .20f)
                {
                    if (state == "great_thrust") s.GreatJoin = .30f;
                    else if (raise || reply) s.GreatJoin = .235f;
                }
            }
            if (s.GreatJoin > s.Fade && !float.IsInfinity(dt))
            {
                float u = Mathf.SmoothStep(0f, 1f, s.Fade / s.GreatJoin);
                Pose start = s.GreatStart;
                Quaternion aim = HandTurn(target.RightFingers, target.RightPalm);
                if (state == "great_thrust")
                {
                    // From the high reply the moving entry crosses 180 degrees in the first
                    // tenth of a second. Choose the turning side from the end of the join,
                    // then ease back onto the live hand turn. The grip keeps its own path.
                    Pose end = SampleShownStrike(s.TailMove, s.TailTiming, s.GreatJoin, s.TailPattern);
                    aim = Quaternion.Slerp(HandTurn(end.RightFingers, end.RightPalm), aim, u);
                }
                Quaternion hand = Quaternion.Slerp(HandTurn(start.RightFingers, start.RightPalm), aim, u);
                target = Pose.Lerp(start, target, u);
                if (raise && start.HandSpread > 0f)
                {
                    // Carry the hands forward as the point comes up through the centre.
                    // Moving straight across the torso traps the lower wrist under the lead.
                    float arc = 4f * u * (1f - u) * start.HandSpread;
                    hand = Quaternion.AngleAxis(-72f * arc, Vector3.right) * hand;
                    target.Grip.z += .12f * arc;
                }
                target.RightFingers = hand * Vector3.forward;
                target.RightPalm = hand * Vector3.up;
                target.Blade = hand * Vector3.right;
                target.LeftHand = target.Grip - target.Blade * RemoteWeaponPresentation.SecondHandBelow;
            }

            // Move one foot at a time between the two stances, unloading the sole before
            // turning it. A held block keeps both feet planted until the reply advances.
            if (!(raise || reply || state == "lower") || !s.GreatStart.Body.Valid || float.IsInfinity(dt)) return;
            Stance from = s.GreatStart.Body;
            Stance to = raise ? s.Tables.GuardLoop.Body : s.Tables.Ready.Body;
            float time = s.Fade - (reply ? .06f : 0f);
            float first = Mathf.SmoothStep(0f, 1f, time / .18f);
            float second = Mathf.SmoothStep(0f, 1f, (time - .18f) / .18f);
            float left = raise ? second : first, right = raise ? first : second;
            target.Body.AnkleL = StepFoot(from.AnkleL, to.AnkleL, left);
            target.Body.AnkleR = StepFoot(from.AnkleR, to.AnkleR, right);
            target.Body.FootTurnL = Quaternion.Slerp(from.FootTurnL, to.FootTurnL, left);
            target.Body.FootTurnR = Quaternion.Slerp(from.FootTurnR, to.FootTurnR, right);

            Vector3 StepFoot(Vector3 a, Vector3 b, float t)
            {
                float lift = Mathf.Min(.045f, .45f * Vector3.Distance(a, b));
                return Vector3.Lerp(a, b, t) + Vector3.up * (4f * lift * t * (1f - t));
            }
        }

        // Phase 1 and 2 bracket contact, 3 hands off to the next attack and 4 returns to ready.
        // Angles pass through the back quadrant on the two high turns. Skipping those intermediate
        // directions would make spherical interpolation take the short way across the face.
        private static Set GreatswordSet()
        {
            Key Ready(float phase) => Great(phase, (10, 142, 38), (145, 72), (6, 3, 6), (0, 90, -2), (8, -18, 18), (2, -19, 20), (-2, 3, 9), (9, -17, 13, -15));
            Key Guard(float phase) => Great(phase, (-24, 171, 10), (18, -19), (-91, 4, -52), (0, 78, -15), (-25, 6, 5), (-22, 14, -5), (5, 9, 2), (21, -20, 48, -28), 1);
            Key Chamber(float phase) => Great(phase, (36, 147, 14), (-11, 5), (71, 5, 48), (-5, 85, -4), (26, -3, 2), (26, -5, 1), (6, 8, 1), (20, -40, 13, -18), 0, 1, 1);
            Key High(float phase) => Great(phase, (22, 177, 21), (-3, -6), (68, 4, 44), (-4, 83, -4), (18, 12, 17), (26, 8, -2), (0, 10, 1), (10, -22, 22, -12));
            Key ReplyEnd(float phase) => Great(phase, (25, 179, 20), (352, -6), (65, 6, 43), (-4, 83, -4), (19, 13, 16), (26, 8, -2), (0, 10, 1), (12, -20, 21, -12));
            Key[] raise =
            {
                Ready(0),
                Great(.1875f, (-5, 152, 39), (91, 23), (-19, 4, -9), (0, 87, -5), (-6, -16, 20), (-2, -16, 23), (-3, 8, 6), (9, -12, 15, -14), .16f),
                Great(.375f, (-17, 163, 29), (57, -13), (-51, 5, -25), (-1, 82, -9), (-22, -7, 13), (-23, 5, 13), (0, 9, 6), (15, -13, 27, -21), .55f),
                Great(.6f, (-21, 171, 17), (30, -21), (-80, 4, -45), (0, 79, -14), (-25, 3, 6), (-23, 14, 0), (3, 9, 3), (19, -17, 44, -25), .93f),
                Great(.8125f, (-24, 172, 10), (18, -19), (-93, 3, -54), (0, 78, -15), (-25, 7, 3), (-22, 14, -5), (5, 9, 2), (22, -21, 48, -28), 1),
                Guard(1)
            };
            Key[] lower =
            {
                Guard(0),
                Great(.18f, (-21, 162, 30), (70, 0), (-47, 6, -29), (0, 84, -10), (-22, -4, 17), (-22, -3, 14), (-2, 9, 6), (12, -14, 28, -12), .62f),
                Great(.39f, (-1, 145, 43), (117, 57), (0, 6, 1), (0, 90, -4), (0, -15, 22), (0, -18, 20), (-4, 6, 8), (8, -11, 11, -9), .05f),
                Great(.59f, (7, 142, 41), (136, 70), (12, 5, 8), (0, 91, -2), (6, -18, 19), (4, -20, 18), (-3, 3, 9), (9, -12, 11, -10)),
                Ready(1)
            };
            Key[] reply =
            {
                Guard(0),
                Great(.17417f, (-18, 171, 26), (64, -21), (-69, 4, -33), (0, 83, -7), (-24, 0, 13), (-22, 9, 14), (3, 9, 4), (19, -13, 38, -18)),
                Great(.42042f, (-13, 169, 29), (103, -6), (-37, 4, -16), (0, 85, -5), (-20, -2, 17), (-17, 2, 22), (2, 9, 4), (17, -11, 26, -9)),
                Great(.66066f, (-4, 174, 30), (137, 2), (-13, 5, -6), (0, 84, -4), (-11, 1, 24), (-4, 2, 26), (2, 9, 3), (18, -12, 22, -10)),
                Great(.8048f, (2, 182, 31), (172, 11), (4, 5, 1), (-1, 83, -4), (-5, 4, 26), (6, 3, 27), (2, 10, 2), (15, -15, 22, -11)),
                Great(.9009f, (4, 183, 33), (207, 16), (14, 6, 10), (-1, 83, -4), (0, 8, 26), (14, 5, 24), (1, 10, 3), (14, -16, 22, -12)),
                Great(1, (9, 180, 34), (261, 12), (27, 6, 20), (-2, 83, -4), (3, 10, 26), (20, 5, 18), (2, 10, 3), (13, -18, 22, -12)),
                Great(1.21557f, (15, 180, 32), (316, 1), (38, 6, 31), (-2, 83, -4), (5, 14, 24), (24, 6, 12), (2, 10, 2), (12, -20, 22, -13)),
                Great(1.4012f, (18, 182, 29), (352, -7), (45, 6, 38), (-3, 83, -4), (6, 16, 23), (25, 9, 7), (2, 10, 1), (12, -21, 21, -14)),
                Great(1.7006f, (20, 184, 25), (372, -7), (54, 6, 42), (-3, 83, -4), (11, 15, 22), (26, 9, 3), (1, 10, 1), (13, -21, 21, -13)),
                Great(2, (21, 182, 23), (372, -6), (60, 6, 43), (-4, 83, -4), (15, 14, 19), (26, 8, 0), (1, 10, 1), (14, -21, 21, -12)),
                Great(2.24024f, (22, 182, 21), (365, -6), (64, 6, 44), (-4, 83, -4), (17, 14, 18), (26, 8, -2), (1, 10, 1), (14, -21, 21, -12)),
                Great(2.72072f, (24, 180, 20), (355, -7), (66, 6, 43), (-4, 83, -4), (19, 13, 17), (26, 8, -2), (0, 10, 1), (12, -20, 21, -12)),
                ReplyEnd(3),
                Great(3.18143f, (26, 177, 19), (344, -8), (64, 7, 41), (-4, 83, -4), (19, 11, 16), (26, 8, -1), (0, 10, 1), (14, -20, 21, -12)),
                Great(3.30286f, (27, 164, 19), (325, -7), (58, 7, 38), (-4, 84, -4), (21, 6, 15), (27, 4, 2), (1, 10, 3), (19, -15, 20, -10)),
                Great(3.43143f, (25, 152, 33), (292, 11), (50, 8, 32), (-3, 86, -4), (20, -4, 19), (23, -9, 11), (4, 8, 6), (16, -10, 18, -9)),
                Great(3.53857f, (17, 140, 36), (270, 49), (39, 7, 24), (-2, 89, -4), (14, -13, 20), (12, -20, 15), (4, 4, 8), (9, -7, 15, -8)),
                Great(3.71f, (6, 132, 35), (65, 84), (20, 5, 14), (-1, 90, -3), (7, -20, 17), (0, -24, 11), (-1, 0, 10), (8, -7, 11, -9)),
                Great(3.85286f, (8, 136, 36), (111, 79), (12, 4, 10), (-1, 90, -3), (7, -20, 17), (1, -21, 15), (-2, 2, 10), (7, -10, 12, -12)),
                Ready(4)
            };
            Key[] thrust =
            {
                Ready(0),
                Great(.11266f, (29, 136, 24), (126, 57), (38, 6, 31), (-4, 88, -8), (17, -18, 13), (14, -16, 16), (6, -1, 8), (9, -15, 12, -13), 0, .45f),
                Great(.21996f, (30, 130, 27), (41, 73), (49, 9, 44), (-6, 86, -11), (20, -16, 11), (14, -20, 11), (6, -3, 8), (14, -24, 17, -13), 0, .65f),
                Great(.33262f, (32, 126, 17), (-7, 54), (62, 10, 50), (-6, 85, -12), (22, -16, 5), (15, -22, 6), (7, -4, 6), (16, -26, 15, -15), 0, .76f),
                Great(.4721f, (34, 125, -3), (-7, 22), (80, 10, 59), (-6, 85, -13), (21, -15, -10), (24, -14, 2), (9, -3, 2), (15, -23, 10, -16), 0, .86f),
                Great(.64378f, (34, 126, -15), (-4, 7), (95, 9, 63), (-5, 85, -14), (18, -14, -15), (24, -10, -6), (10, -2, 1), (14, -20, 9, -19), 0, .88f),
                Great(.853f, (36, 129, -24), (-6, 7), (104, 8, 66), (-5, 85, -15), (15, -12, -18), (17, -14, -15), (10, 0, 1), (10, -17, 7, -20), 0, .88f),
                Great(.95494f, (36, 130, -26), (-8, 9), (106, 8, 67), (-5, 86, -15), (15, -11, -19), (14, -16, -16), (10, 0, 1), (9, -17, 7, -22), 0, .9f),
                Great(1, (36, 132, -23), (-8, 9), (103, 8, 65), (-5, 86, -14), (16, -11, -19), (15, -16, -15), (10, 1, 1), (10, -18, 8, -23), 0, .91f),
                Great(1.17904f, (34, 136, -5), (-10, 8), (92, 8, 62), (-5, 87, -12), (22, -11, -9), (17, -19, -7), (10, 1, 1), (12, -20, 9, -24), 0, .93f),
                Great(1.34061f, (30, 141, 22), (-10, 7), (70, 7, 54), (-5, 87, -9), (22, -9, 12), (16, -20, 10), (10, 2, 1), (17, -24, 11, -28), 0, .96f),
                Great(1.53712f, (22, 149, 53), (-9, 6), (28, 8, 37), (-4, 87, -2), (7, -3, 26), (14, -11, 22), (8, 6, 1), (24, -34, 13, -40), 0, 1),
                Great(1.77729f, (14, 154, 68), (-7, 6), (-10, 9, 24), (-3, 87, 4), (-2, 2, 27), (17, 2, 21), (7, 7, 1), (29, -41, 14, -50), 0, 1),
                Great(2, (12, 154, 70), (-7, 6), (-17, 9, 20), (-3, 87, 6), (3, -2, 27), (18, 4, 21), (6, 8, 1), (30, -42, 14, -54), 0, 1),
                Great(2.30035f, (17, 152, 67), (-8, 6), (-9, 8, 22), (-3, 87, 5), (10, -5, 25), (20, 2, 19), (6, 8, 1), (29, -44, 14, -52), 0, 1),
                Great(2.63251f, (27, 150, 45), (-10, 5), (25, 7, 33), (-4, 86, 0), (21, -7, 17), (22, -6, 16), (6, 8, 1), (24, -44, 14, -36), 0, 1, .8f),
                Chamber(3),
                Great(3.20194f, (36, 134, -6), (-5, 10), (87, 8, 54), (-6, 86, -6), (21, -16, -7), (24, -10, -8), (7, 7, -1), (14, -24, 16, -17), 0, .84f, .65f),
                Great(3.36791f, (35, 129, 1), (0, 18), (66, 8, 44), (-4, 87, -6), (19, -20, 1), (22, -15, 0), (9, 4, -1), (9, -19, 17, -15), 0, .65f),
                Great(3.57538f, (24, 131, 28), (-10, 55), (26, 6, 20), (-2, 89, -7), (15, -18, 14), (10, -15, 21), (7, -2, 7), (8, -17, 15, -15), 0, .31f),
                Great(3.78285f, (10, 136, 37), (43, 75), (8, 5, 9), (-1, 90, -4), (10, -19, 17), (0, -18, 21), (0, -2, 10), (8, -17, 13, -15), 0, .08f),
                Ready(4)
            };
            Key[] second =
            {
                Chamber(0),
                Great(.14728f, (33, 142, 25), (-1, 29), (60, 6, 53), (-5, 86, -5), (24, -4, 12), (18, -16, 12), (9, -3, 3), (19, -39, 13, -17), 0, .88f, .4f),
                Great(.30191f, (20, 148, 31), (22, 29), (47, 6, 55), (-5, 86, -6), (19, -1, 20), (16, -13, 18), (-4, -6, 7), (18, -34, 15, -16), 0, .74f),
                Great(.45655f, (15, 159, 34), (52, 33), (33, 6, 47), (-4, 86, -6), (12, -1, 24), (13, -9, 22), (-5, 0, 8), (18, -24, 16, -15), 0, .6f),
                Great(.60825f, (18, 167, 34), (106, 16), (17, 5, 29), (-1, 85, -6), (4, -2, 27), (6, -6, 26), (2, 4, 9), (18, -15, 18, -12), 0, .4f),
                Great(.77025f, (16, 170, 32), (143, 9), (2, 5, 9), (0, 84, -5), (-2, 1, 27), (7, 1, 26), (5, 7, 6), (19, -13, 21, -11), 0, .18f),
                Great(.86892f, (11, 173, 30), (177, 9), (2, 5, 1), (-1, 83, -4), (-3, 5, 27), (12, 7, 24), (6, 8, 1), (18, -13, 22, -11), 0, .08f),
                Great(.9352f, (9, 175, 31), (217, 14), (12, 5, 7), (-1, 83, -4), (0, 8, 26), (16, 7, 21), (4, 9, 1), (15, -14, 22, -11), 0, .04f),
                Great(1, (12, 177, 33), (282, 10), (29, 5, 22), (-2, 83, -4), (3, 11, 25), (22, 6, 16), (2, 10, 1), (12, -17, 22, -12)),
                Great(1.20513f, (19, 178, 31), (344, -5), (46, 4, 37), (-3, 83, -4), (6, 14, 23), (25, 8, 9), (2, 10, 1), (11, -21, 22, -12)),
                Great(1.49573f, (22, 178, 26), (371, -7), (60, 4, 42), (-4, 83, -4), (13, 13, 21), (26, 8, 2), (1, 10, 1), (10, -22, 22, -12)),
                Great(2, (22, 177, 21), (364, -6), (68, 4, 44), (-4, 83, -4), (18, 12, 18), (26, 8, 0), (1, 10, 1), (10, -22, 22, -12)),
                Great(3, (22, 177, 21), (357, -6), (68, 4, 44), (-4, 83, -4), (18, 12, 17), (26, 8, -2), (0, 10, 1), (10, -22, 22, -12)),
                Great(3.23667f, (23, 176, 20), (347, -6), (68, 5, 43), (-4, 83, -4), (19, 12, 17), (26, 8, -2), (0, 10, 1), (11, -22, 22, -12)),
                Great(3.39222f, (24, 172, 21), (336, -6), (68, 6, 40), (-4, 84, -4), (20, 10, 16), (26, 6, 1), (1, 10, 2), (15, -19, 21, -11)),
                Great(3.53667f, (25, 159, 31), (300, 11), (56, 7, 32), (-3, 86, -4), (20, 0, 19), (25, -8, 11), (5, 7, 5), (18, -10, 19, -9)),
                Great(3.64778f, (17, 142, 36), (264, 50), (39, 7, 24), (-2, 89, -4), (15, -13, 19), (12, -20, 14), (4, 4, 8), (9, -7, 15, -8)),
                Great(3.77f, (8, 136, 36), (155, 82), (20, 5, 14), (-1, 90, -3), (7, -20, 17), (0, -24, 11), (-1, 0, 10), (7, -7, 11, -9)),
                Ready(4)
            };
            Key[] third =
            {
                High(0),
                Great(.17173f, (16, 183, 15), (-41, 5), (58, 2, 45), (-2, 86, -7), (15, 14, 19), (26, 9, 4), (2, 10, 1), (19, -21, 24, -13), 0, .25f),
                Great(.34346f, (11, 187, 8), (-78, 15), (52, -2, 45), (0, 88, -8), (14, 15, 18), (24, 12, 8), (2, 10, 1), (27, -21, 26, -11), 0, .53f),
                Great(.48217f, (11, 186, 2), (-108, 16), (52, -3, 43), (1, 89, -9), (17, 15, 15), (23, 14, 9), (1, 10, -1), (29, -21, 28, -11), 0, .62f),
                Great(.62087f, (13, 184, -4), (-135, 10), (53, -4, 39), (1, 90, -10), (20, 13, 12), (21, 13, 11), (1, 10, -2), (29, -20, 29, -10), 0, .67f),
                Great(.76618f, (17, 183, -6), (-159, 5), (49, -5, 32), (0, 90, -10), (21, 9, 15), (18, 12, 17), (2, 10, -2), (28, -19, 29, -13), 0, .68f),
                Great(.89168f, (22, 180, 1), (-176, 4), (41, -5, 24), (-2, 90, -9), (16, 3, 22), (13, 10, 22), (5, 8, -1), (25, -17, 29, -18), 0, .68f),
                Great(1, (23, 177, 21), (-204, 21), (29, -4, 12), (-3, 90, -9), (8, 0, 26), (5, 3, 27), (5, 7, 5), (25, -17, 28, -19), 0, .68f),
                Great(1.19742f, (17, 173, 38), (-244, 42), (19, -1, 1), (-3, 90, -8), (5, -1, 27), (0, -3, 27), (1, 4, 9), (24, -19, 27, -20), 0, .69f),
                Great(1.35622f, (8, 164, 52), (-298, 41), (9, 5, -8), (-3, 89, -7), (0, -2, 28), (-2, -7, 27), (-4, 0, 9), (23, -24, 25, -20), 0, .72f),
                Great(1.51931f, (-6, 154, 60), (-338, 23), (-3, 9, -18), (-2, 88, -5), (-4, -2, 27), (-4, -10, 26), (-7, -3, 5), (21, -30, 24, -19), 0, .75f),
                Great(1.69957f, (-24, 139, 59), (-365, 1), (-23, 12, -23), (-1, 87, -5), (-12, -6, 23), (-9, -14, 23), (-8, -6, 0), (19, -32, 23, -15), 0, .79f),
                Great(1.87124f, (-42, 120, 37), (-392, -17), (-44, 13, -26), (0, 86, -7), (-18, -14, 13), (-16, -18, 13), (-6, -6, -5), (19, -31, 19, -11), 0, .85f),
                Great(2, (-46, 110, 16), (-411, -26), (-60, 13, -26), (2, 85, -9), (-19, -20, 4), (-17, -21, 2), (-2, -6, -8), (19, -28, 15, -10), 0, .88f),
                Great(2.14443f, (-36, 102, -12), (-449, -32), (-73, 14, -33), (4, 84, -11), (-13, -23, -6), (-11, -22, -12), (3, -5, -8), (17, -26, 12, -8), 0, .9f),
                Great(2.30261f, (-34, 101, -13), (-464, -20), (-74, 15, -35), (4, 84, -12), (-15, -22, -4), (-11, -23, -8), (4, -5, -7), (13, -20, 9, -7), 0, .9f),
                Great(2.49519f, (-31, 102, -9), (-470, -5), (-68, 14, -31), (4, 84, -12), (-19, -19, 1), (-9, -25, -6), (1, -10, 0), (10, -18, 8, -6), 0, .86f),
                Great(2.64649f, (-31, 104, 1), (-473, 19), (-58, 12, -23), (4, 84, -11), (-20, -18, 5), (-8, -25, -3), (-5, -5, 6), (10, -17, 9, -12), 0, .78f),
                Great(2.77717f, (-28, 120, 19), (-468, 43), (-44, 10, -14), (3, 86, -10), (-17, -16, 15), (-11, -24, 3), (-6, -3, 8), (11, -16, 10, -15), 0, .58f),
                Great(2.89409f, (-16, 136, 35), (-461, 70), (-27, 8, -6), (2, 88, -8), (-8, -15, 21), (-6, -22, 16), (-5, -1, 8), (13, -11, 11, -15), 0, .32f),
                Great(3, (1, 145, 40), (-535, 80), (-12, 7, 1), (1, 90, -5), (2, -16, 21), (1, -19, 20), (-4, 1, 9), (13, -9, 12, -15), 0, .15f),
                Great(3.412f, (9, 146, 39), (-560, 76), (-3, 5, 5), (0, 90, -3), (7, -18, 20), (4, -18, 19), (-3, 2, 9), (12, -10, 13, -15), 0, .04f),
                Ready(4)
            };
            Key[] weak =
            {
                Guard(0),
                Great(.2f, (-25, 168, 4), (19, -15), (-95, 3, -56), (0, 78, -17), (-26, 6, 0), (-23, 9, -11), (5, 8, 1), (20, -20, 44, -26), 1),
                Great(.48889f, (-25, 171, 6), (18, -17), (-93, 3, -54), (0, 78, -16), (-26, 7, -1), (-23, 11, -9), (5, 9, 1), (21, -20, 46, -27), 1),
                Great(.77778f, (-24, 172, 9), (17, -19), (-91, 4, -52), (0, 78, -15), (-26, 8, 1), (-23, 14, -7), (5, 9, 2), (21, -20, 48, -28), 1),
                Guard(1)
            };
            Key[] mid =
            {
                Guard(0),
                Great(.12764f, (-29, 162, -4), (10, -29), (-100, 3, -60), (0, 77, -19), (-26, 0, -6), (-19, 5, -17), (3, 8, 5), (20, -21, 47, -27), 1),
                Great(.31077f, (-31, 161, -8), (6, -34), (-103, 3, -63), (0, 77, -20), (-26, -2, -7), (-19, 5, -18), (3, 8, 5), (21, -21, 48, -27), 1),
                Great(.55494f, (-30, 163, -7), (5, -35), (-103, 4, -63), (0, 77, -20), (-26, -1, -7), (-20, 7, -17), (3, 8, 5), (21, -21, 48, -27), 1),
                Great(.84351f, (-28, 165, -5), (7, -32), (-100, 4, -60), (0, 77, -19), (-26, 1, -7), (-21, 9, -15), (4, 8, 5), (21, -20, 48, -28), 1),
                Great(1, (-26, 166, -1), (10, -28), (-97, 4, -57), (0, 78, -18), (-26, 2, -5), (-22, 10, -13), (5, 8, 4), (21, -20, 48, -28), 1)
            };
            Key[] heavy =
            {
                Guard(0),
                Great(.08436f, (-29, 143, -5), (9, -2), (-100, 4, -60), (0, 77, -18), (-22, -13, -3), (-18, -15, -12), (3, 10, -1), (14, -20, 28, -23), 1),
                Great(.16871f, (-34, 121, -15), (-15, 2), (-104, 5, -65), (0, 77, -20), (-15, -22, 1), (-3, -23, -14), (-4, 10, -1), (10, -20, 11, -18), 1),
                Great(.27607f, (-36, 108, -19), (-17, -5), (-106, 6, -66), (1, 77, -21), (-10, -25, 4), (2, -24, -13), (-8, 7, -2), (9, -22, 10, -16), 1),
                Great(.42178f, (-37, 107, -20), (-10, -6), (-105, 6, -66), (1, 77, -21), (-9, -25, 4), (2, -24, -13), (-8, 6, -1), (10, -22, 10, -15), 1),
                Great(.59049f, (-38, 112, -20), (-5, -6), (-103, 7, -64), (1, 77, -21), (-10, -25, 1), (-1, -23, -16), (-7, 7, 0), (10, -20, 12, -15), 1),
                Great(.80521f, (-37, 119, -19), (-2, -3), (-101, 6, -62), (1, 77, -20), (-12, -24, -2), (-2, -20, -18), (-6, 8, 0), (11, -19, 17, -17), 1),
                Great(.92025f, (-37, 133, -16), (2, -5), (-98, 6, -60), (0, 77, -19), (-17, -21, -5), (-8, -17, -20), (-3, 10, 1), (13, -19, 26, -21), 1),
                Great(1, (-35, 146, -11), (6, -8), (-96, 6, -57), (0, 77, -18), (-22, -13, -6), (-15, -10, -20), (-1, 10, 1), (16, -20, 35, -24), 1)
            };
            Key[] deflected =
            {
                Great(0, (15, 138, 48), (-12, 43), (34, 6, 27), (1, 88, -6), (6, -5, 26), (2, -24, 13), (3, -7, 7), (18, -16, 12, -36), 0, .42f),
                Great(.09532f, (8, 117, 60), (-4, 22), (0, 9, 3), (3, 86, -1), (-3, -15, 23), (1, -25, 11), (6, -7, 3), (15, -16, 12, -37), 0, .42f),
                Great(.20653f, (1, 101, 56), (1, 14), (-33, 15, -7), (3, 83, -4), (0, -23, 15), (2, -24, 13), (3, -9, 2), (12, -18, 12, -36), 0, .42f),
                Great(.32657f, (-4, 99, 51), (9, 12), (-36, 17, -8), (3, 82, -7), (2, -25, 12), (0, -25, 11), (0, -10, 2), (10, -16, 11, -34), 0, .42f),
                Great(.45896f, (-8, 103, 47), (16, 14), (-25, 16, -4), (4, 83, -8), (-1, -23, 16), (-5, -26, 6), (-2, -9, 3), (9, -14, 10, -33), 0, .4f),
                Great(.60018f, (-7, 115, 46), (23, 31), (-10, 14, 1), (3, 85, -8), (-1, -19, 20), (-9, -25, 7), (-4, -6, 7), (9, -14, 10, -31), 0, .36f),
                Great(.70609f, (-1, 129, 45), (38, 56), (2, 11, 7), (2, 88, -7), (2, -16, 22), (-9, -24, 11), (-3, -3, 9), (9, -14, 11, -27), 0, .28f),
                Great(.80318f, (6, 141, 41), (97, 75), (12, 8, 12), (1, 90, -5), (6, -17, 20), (-3, -22, 14), (-3, 1, 9), (10, -16, 12, -21), 0, .17f),
                Ready(1)
            };
            Key[] follow =
            {
                ReplyEnd(0),
                Great(.23095f, (22, 173, 24), (-28, -11), (57, 7, 42), (-3, 83, -4), (19, 11, 17), (25, 11, 1), (-1, 10, 1), (16, -16, 21, -12)),
                Great(.49654f, (12, 171, 29), (-80, -6), (38, 7, 28), (-3, 83, -4), (15, 7, 22), (24, 10, 9), (-1, 10, 1), (21, -12, 21, -12)),
                Great(.71594f, (2, 170, 30), (-132, 5), (19, 6, 12), (-2, 83, -4), (5, 4, 26), (18, 7, 19), (1, 10, -1), (21, -12, 21, -12)),
                Great(.8545f, (-3, 170, 30), (-181, 12), (0, 5, 0), (-1, 83, -4), (-5, 2, 26), (8, 5, 26), (2, 10, 1), (21, -12, 21, -12)),
                Great(1, (-12, 169, 35), (-275, 13), (-29, 5, -12), (0, 83, -4), (-16, 1, 22), (-13, 1, 23), (-2, 9, 4), (21, -12, 21, -12)),
                Great(1.42537f, (-20, 167, 37), (-337, 0), (-49, 5, -20), (0, 83, -4), (-22, 0, 17), (-20, 3, 18), (-4, 9, 2), (21, -12, 21, -12)),
                Great(2, (-23, 166, 31), (-366, -5), (-61, 5, -25), (0, 83, -4), (-24, 0, 13), (-21, 5, 17), (-4, 9, 1), (21, -12, 21, -12)),
                Great(2.14385f, (-23, 165, 27), (-361, -1), (-61, 5, -25), (0, 83, -5), (-25, -2, 12), (-23, 2, 15), (-5, 9, 0), (21, -12, 21, -12)),
                Great(2.40922f, (-22, 165, 27), (-356, -2), (-59, 5, -24), (0, 83, -5), (-25, -2, 12), (-24, 1, 14), (-5, 9, 1), (21, -12, 21, -12)),
                Great(2.6676f, (-21, 163, 29), (-348, -3), (-55, 6, -21), (0, 83, -5), (-23, -4, 14), (-24, -2, 13), (-5, 8, 2), (20, -12, 21, -12)),
                Great(2.84218f, (-19, 156, 33), (-320, 7), (-43, 6, -13), (0, 84, -5), (-19, -8, 18), (-22, -9, 14), (-6, 7, 4), (17, -11, 18, -12)),
                Great(3, (-10, 148, 38), (-284, 39), (-17, 5, 0), (-1, 87, -4), (-8, -13, 22), (-13, -18, 17), (-6, 4, 8), (13, -10, 14, -11)),
                Great(3.388f, (1, 142, 38), (-264, 65), (2, 4, 9), (-1, 90, -3), (2, -16, 22), (-3, -20, 16), (-4, 2, 9), (10, -11, 12, -11)),
                Ready(4)
            };
            Key[] deflect =
            {
                Guard(0),
                Great(.45f, (-20, 169, 19), (16, -39), (-92, 4, -52), (0, 78, -17), (-25, 7, 7), (-21, 16, 8), (7, 7, 4), (21, -20, 48, -28), 1),
                Great(1, (-14, 166, 19), (59, -58), (-78, 3, -37), (-1, 78, -18), (-25, 4, 5), (-17, 16, 14), (6, 5, 6), (21, -20, 48, -28), 1),
                Great(1.5f, (-12, 166, 18), (79, -51), (-75, 3, -35), (-2, 78, -19), (-25, 3, 4), (-17, 16, 14), (6, 6, 5), (21, -20, 48, -28), 1),
                Great(2, (-14, 167, 17), (78, -47), (-78, 3, -38), (-2, 78, -19), (-25, 4, 3), (-18, 16, 13), (5, 6, 6), (21, -20, 48, -28), 1),
                Great(2.38f, (-17, 169, 15), (60, -44), (-82, 4, -42), (-1, 78, -18), (-25, 6, 2), (-20, 16, 8), (4, 7, 6), (21, -20, 48, -28), 1),
                Great(2.66f, (-20, 171, 12), (38, -34), (-87, 4, -48), (0, 78, -17), (-25, 7, 2), (-22, 15, 3), (4, 8, 4), (21, -20, 48, -28), 1),
                Guard(3)
            };

            return new Set(2, "two-handed sword", Ready(0).Pose, Guard(0).Pose, raise, lower,
                new[]
                {
                    new Move("great_thrust", .723f, thrust),
                    new Move("great_slash_lr", .90f, second),
                    new Move("great_cut_3", .25f, third),
                    new Move("great_riposte_cut", .70f, reply),
                    // Off-chain patterns share the descending action. The last two are standalone
                    // studies only. No combat action or input is registered here.
                    new Move("great_slash_rl", .923f, GreatShortRecovery(third)),
                    new Move("great_overhead", .25f, third),
                    new Move("great_riposte_follow", .25f, follow),
                    new Move("great_deflect", 0f, deflect)
                }, deflected, weak, mid, heavy);
        }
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
        private const float GreatTransferHold = .31f, GreatTransferEnd = .52f;
        private HiltArm _cutRight, _cutLeft;
        private bool _followingCut;
        private float _replyTime, _replyRelease;
        private void ReleaseGreatsword()
        {
            _hiltRight = _hiltLeft = default;
            _cutRight = _cutLeft = default;
            _followingCut = false;
            _replyTime = _replyRelease = 0f;
            _table = new BodySwordMotion.Tracker();
            _holdWeight = 0f;
            _cantShiftSet = _swivelSet = _twistSet = _secondSet = false;
        }

        // In the high reply the leading arm passes beside the helmet and the
        // support passes in front. Let both collars travel with the turn. Carry
        // the hilt by the leading shoulder's displacement as the arm straightens,
        // keeping the elbow bend and both contacts together. Separate the sleeves
        // on the high pass with a small lift and turn of the shared hand frame.
        private void OpenReplyShoulders(ref Vector3 grip, ref Vector3 rightHint, ref Vector3 leftHint,
            ref Vector3 axis, ref BodySwordMotion.Pose pose)
        {
            if (_table.TailMove?.PatternId == "great_riposte_cut" && !_recoil)
            {
                _replyTime = _table.TailAt;
                _replyRelease = 0f;
            }
            else if (_table.TailMove?.PatternId == "great_slash_lr" && !_recoil &&
                _table.TailAt > SecondAsReply)
            {
                // The second cut ends in the reply's hold (Stand_Attack_02 0.6-1.3 s follows
                // Guard_Attack_01 0.3-1.0 s): the same shoulders, carry and hand frame.
                _replyTime = _table.TailAt - SecondAsReply;
                _replyRelease = 0f;
            }
            else
            {
                // A new input can take over at the top of the pose. Release
                // the collar and neck offsets over the moving hand-off.
                if (_replyTime <= 0f) return;
                _replyRelease += _poseDt;
                if (_replyRelease >= .18f)
                {
                    _replyTime = 0f;
                    return;
                }
            }
            float seconds = _replyTime;
            float leave = Ease(1.24f, 1.03f, seconds) * Ease(.18f, 0f, _replyRelease);
            float pass = Ease(.16f, .29f, seconds) * leave;
            if (pass <= 0f) return;
            float extend = Ease(.30f, .39f, seconds);
            // Draw the chin back while the support sleeve is under the visor.
            // Counter-rotate at the head to keep the direction of gaze.
            if (_neck && _head && _neck != _head)
            {
                Remember(_neck);
                Remember(_head);
                Quaternion look = _head.rotation;
                float tuck = Ease(.17f, .40f, seconds) * leave;
                _neck.rotation = Quaternion.AngleAxis(-21f * tuck, _frame.Rotation * Vector3.right) * _neck.rotation;
                _head.rotation = look;
            }
            float cross = Ease(.23f, .37f, seconds) * leave;
            Vector3 shoulder = _rightShoulder.position;
            CarryShoulder(_rightClavicle, _rightShoulder, new Vector3(1f, 0f, .36f), 25f * pass - 6f * cross);
            CarryShoulder(_leftClavicle, _leftShoulder, new Vector3(.9f, .02f, 1f), 23f * pass + 40f * cross);
            Vector3 travel = _rightShoulder.position - shoulder;
            grip += travel * Mathf.Lerp(.16f, 1f, extend);
            rightHint += _frame.Rotation * Vector3.right * (.12f * pass * (1f - extend));
            leftHint += _frame.Rotation * Vector3.forward * (.19f * pass);
            if (cross <= 0f) return;
            Quaternion frame = _frame.Rotation;
            float lower = Ease(.86f, 1.05f, seconds);
            grip += frame * Vector3.Lerp(new Vector3(.06f, .11f, .18f), new Vector3(-.064f, .108f, -.016f), lower) * cross;
            rightHint += frame * Vector3.Lerp(new Vector3(-.14f, .01f, .04f), new Vector3(0.1f, .105f, -.04f), lower) * cross;
            leftHint += frame * new Vector3(.28f, Mathf.Lerp(.04f, -.04f, lower), .04f) * cross;
            float finish = Ease(.40f, .49f, seconds);
            float settle = Ease(.395f, .475f, seconds) * Ease(.536f, .484f, seconds);
            float rise = Mathf.Lerp(7.5f + 1.5f * finish, 23f, lower);
            float yaw = Mathf.Lerp(-9.5f - 2.5f * finish, -9f, lower) - 4f * settle;
            Quaternion turn = Quaternion.Euler(-rise * cross, yaw * cross, 0f);
            Vector3 local = turn * (Quaternion.Inverse(frame) * axis);
            axis = frame * local;
            // Keep the glove seams apart during the turn, then close the hands
            // back into the carry before the blade comes down.
            float roll = Ease(.29f, .37f, seconds) * Ease(.58f, .49f, seconds);
            pose.HandSpread += (Mathf.Lerp(Mathf.Lerp(1.05f, .70f, extend), 1.4f, lower) + 0.44f * roll) * cross;
            pose.RightFingers = Quaternion.AngleAxis((54f + 24f * roll) * cross, local) * pose.RightFingers;
        }

        private struct HandFit
        {
            public Vector3 Wrist, Elbow, Bend, Fingers, Knuckles, Palm, Residual;
            public HiltArm State;
        }

        /// <summary>Seconds the second cut runs ahead of the reply before both reach the same high hold
        /// (the reference's shoulder line: Stand_Attack_02 0.7/0.8/0.9 s 45/74/84 degrees, Guard_Attack_01
        /// 0.4/0.5/0.6 s 62/78/82).</summary>
        private const float SecondAsReply = .30f;

        // 1 once the second cut has handed its high pass to the reply's shoulders. Its own
        // carry, crossing and settle offsets stand down: they held the hilt in front of the visor
        // (14 Dec 2026: 15-25 cm ahead of the reference, the forearms through each other).
        private float GreatSecondAsReply() => _table.TailMove?.PatternId == "great_slash_lr" ?
            Ease(.40f, .50f, _table.TailAt) : 0f;

        // A straight reach puts the forearm through the lower glove. Open the leading
        // elbow before extension, keep the wrist over the support and carry this space
        // into the next input. Both contact centres stay on the original grip.
        private float GreatReachProgress() => _table.TailMove?.PatternId == "great_thrust" ?
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.95f, 1.14f, _table.TailAt)) : 1f;

        private float GreatCuffClearance(out float outside)
        {
            outside = 0f;
            float t = _table.TailAt;
            if (_table.TailMove?.PatternId == "great_thrust")
            {
                outside = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.48f, 1.75f, t));
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.68f, .92f, t)) *
                    Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.07f, 1.79f, t));
            }
            if (_table.GreatStart.HandSpread <= 0f) return 0f;
            if (_table.TailMove?.PatternId == "great_slash_lr")
            {
                outside = Mathf.SmoothStep(0f, 1f, t / .14f);
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.36f, .20f, t));
            }
            if (_table.State != "guard") return 0f;
            outside = Mathf.SmoothStep(0f, 1f, _table.Fade / .10f);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.32f, .15f, _table.Fade));
        }

        // A little earlier than the return of the hands, let the lead elbow
        // travel behind the grip so it lands on the outside of the next windup.
        private float GreatElbowReturn() => _table.TailMove?.PatternId == "great_slash_lr" ? (1f - GreatSecondAsReply()) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.16f, 1.3f, _table.TailAt)) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.81f, 1.65f, _table.TailAt)) : 0f;

        // Keep the high carry distinct from the short instant the wrists trade sides.
        // On interruption the shoulder rotation continues with the next windup.
        private float GreatHighCarry() => _table.TailMove?.PatternId == "great_slash_lr" ? (1f - GreatSecondAsReply()) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.695f, .835f, _table.TailAt)) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.04f, .88f, _table.TailAt)) : 0f;

        private float GreatHandoff() => _table.TailMove?.PatternId == "great_cut_3" ?
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.46f, .16f, _table.TailAt)) : 0f;

        private float GreatExchange() => _table.TailMove?.PatternId == "great_cut_3" ?
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .115f, _table.TailAt)) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.46f, .22f, _table.TailAt)) : 0f;

        private float GreatHighCrossing() => _table.TailMove?.PatternId == "great_slash_lr" ? (1f - GreatSecondAsReply()) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.46f, .61f, _table.TailAt)) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.64f, 1.33f, _table.TailAt)) : GreatHandoff();

        private float GreatCrossingTurn() => _table.TailMove?.PatternId == "great_cut_3" ?
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.017f, .254f, _table.TailAt)) :
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.72f, .625f, _table.TailAt));

        // The third cut winds up from the hold beside the right temple (Stand_Attack_03 0-0.5 s): the
        // leading elbow out to the right, the support elbow under the chin, the shoulder line at 45-65
        // degrees. Inside it the elbows follow the keys' measured poles; the collar carry and the
        // exchange offsets stand down. The leading shoulder turns in up to 79 (GreatWideRoll), the
        // reference's 84 at 0.1 s.
        private float GreatTempleHold() =>
            _table.TailMove?.PatternId == "great_cut_3" ? Ease(.60f, .45f, _table.TailAt) : 0f;

        // The third cut turns the upper arms past the solvers' 65 degrees, up to the body's range
        // (ShoulderInwardMost; Stand_Attack_03 right arm 103 at 0 s, 100 at 1.4 s). Only
        // the lead arm enters this range early, while setting up the high transfer.
        // Keep 65 on the thrust and the reply where a wider turn crossed the arms.
        private float GreatWideRoll() => _table.TailMove?.PatternId == "great_cut_3" ? 1f : 0f;

        private float GreatHighPass() => _table.TailMove?.PatternId == "great_slash_lr" ? (1f - GreatSecondAsReply()) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.54f, .625f, _table.TailAt)) *
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.79f, .69f, _table.TailAt)) : 0f;

        private void CarryShoulder(Transform collar, Transform shoulder, Vector3 goal, float degrees)
        {
            if (collar == null || shoulder == null) return;
            Remember(collar);
            Quaternion turn = Quaternion.FromToRotation(shoulder.position - collar.position, _frame.Rotation * goal);
            collar.rotation = Quaternion.RotateTowards(Quaternion.identity, turn, degrees) * collar.rotation;
        }

        // Stand_Attack_02 ends above the right shoulder. Keep the lead elbow on
        // the outside while the support comes forward under the visor. On the way
        // into Stand_Attack_03 both contacts travel around the helmet together.
        // On interruption the point instead springs up before the hands come down.
        private float GreatHighTransfer(ref Vector3 grip, ref Vector3 axis, ref Vector3 rightHint,
            ref Vector3 leftHint, in BodySwordMotion.Pose pose)
        {
            float t = _table.TailAt;
            float carry = 0f, exchange = 0f, rebound = 0f;
            if (_table.TailMove?.PatternId == "great_cut_3")
            {
                exchange = Ease(-.077f, .067f, t) * Ease(GreatTransferEnd, GreatTransferHold, t);
                carry = exchange;
            }
            else if (_recoil && _patternId == "great_slash_lr")
            {
                float at = _timing.Windup + _stopFraction * _timing.Active;
                float age = _recoilProgress * _timing.WallRecoil;
                rebound = Ease(.625f, .715f, at) * Ease(0f, .105f, age) * Ease(.54f, .39f, age);
                carry = rebound;
            }
            if (carry <= 0f) return 0f;

            Quaternion frame = _frame.Rotation;
            Vector3 right = new Vector3(.175f, .145f, .155f);
            Vector3 left = new Vector3(.225f, .085f, .090f);
            if (exchange > 0f)
            {
                CarryShoulder(_rightClavicle, _rightShoulder, new Vector3(1f, .10f, .15f), 30f * exchange);
                CarryShoulder(_leftClavicle, _leftShoulder, new Vector3(.12f, .08f, 1f), 35f * exchange);
                grip += frame * new Vector3(.055f, -.062f, .076f) * exchange;
                // Turn the pommel forward with the lower hand while the point
                // crosses to the left. Release into the measured overhead arc.
                float turn = Ease(.35f, .195f, t) * exchange;
                axis = Quaternion.AngleAxis(-32f * turn, frame * Vector3.up) * axis;
                axis = Quaternion.AngleAxis(-12f * turn, Vector3.Cross(frame * Vector3.up, axis)) * axis;
                right = Vector3.Lerp(right, new Vector3(.215f, .145f, .075f), exchange);
                left = Vector3.Lerp(left, new Vector3(.185f, .027f, .235f), exchange);
            }
            if (rebound > 0f)
            {
                CarryShoulder(_rightClavicle, _rightShoulder, new Vector3(1f, .05f, .3f), 24f * rebound);
                grip += frame * new Vector3(.062f, -.015f, .06f) * rebound;
                axis = Vector3.Slerp(axis, frame * new Vector3(.40f, .90f, .16f).normalized, rebound);
                // Back away from the contact to the left first. Going directly up
                // would pull the pommel and the supporting wrist through the lead cuff.
                float age = _recoilProgress * _timing.WallRecoil;
                float arc = Ease(0f, .055f, age) * Ease(.20f, .09f, age);
                axis = (axis - frame * Vector3.right * (.76f * arc)).normalized;
                right = Vector3.Lerp(right, new Vector3(.185f, -.02f, .18f), rebound);
                left = Vector3.Lerp(left, new Vector3(.055f, -.11f, .23f), rebound);
            }
            // Express the new poles in the same frame as the keyed shoulder offsets.
            Vector3 support = BodySwordMotion.GreatShoulder(pose.Body.Pelvis, pose.Body.ChestTurn, -1);
            rightHint = Vector3.Lerp(rightHint, _frame.Eye + frame * (pose.RightShoulderJoint + right), carry);
            leftHint = Vector3.Lerp(leftHint, _frame.Eye + frame * (support + left), carry);
            return carry;
        }

        private void PoseGreatsword(Transform sword, Vector3 grip, Vector3 axis, Vector3 rightHint, Vector3 leftHint, float weight)
        {
            if (weight < 1f)
                grip = Vector3.Lerp(_frame.Eye + _frame.Rotation * new Vector3(.105f, -.47f, .34f), grip, weight);
            var pose = _table.LastPose;
            OpenReplyShoulders(ref grip, ref rightHint, ref leftHint, ref axis, ref pose);
            if (_table.TailMove?.PatternId == "great_thrust" && !_recoil)
            {
                // Roll the gloves apart while drawing in, then raise the point
                // as the wrists pass one another on the way back to ready.
                float at = _table.TailAt;
                pose.HandSpread += Ease(.17f, .36f, at) * Ease(.94f, .74f, at);
                float rise = Ease(1.448f, 1.53f, at) * Ease(1.78f, 1.62f, at);
                if (rise > 0f)
                    axis = Quaternion.AngleAxis(-16f * rise, _frame.Rotation * Vector3.right) * axis;
            }
            float clearance = GreatCuffClearance(out float outside);
            float handoff = GreatReachProgress();
            float t = _table.TailAt;
            // The gauntlets overlap while the handle travels past the ribs. Move
            // both contacts as a unit and unwind through the extended pose.
            if (clearance > 0f && !_recoil)
            {
                bool thrust = _table.TailMove?.PatternId == "great_thrust";
                float reach = thrust ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.89f, .995f, t)) : 1f;
                float drive = thrust ? 1f - .75f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.995f, 1.14f, t)) *
                    Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.43f, 1.19f, t)) : 1f;
                float release = thrust ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.8f, 1.6f, t)) : 1f - outside;
                float slide = reach * clearance * drive * release;
                float returning = thrust ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.12f, 1.21f, t)) : 1f;
                Vector3 shift = Vector3.Lerp(new Vector3(0f, 0f, -.075f), Vector3.zero, returning);
                grip += _frame.Rotation * shift * slide;
                float yaw = Mathf.Lerp(10f, 16f, returning);
                float rise = Mathf.Lerp(14f, 21f, returning);
                axis = _frame.Rotation * Quaternion.Euler(-rise * slide, yaw * slide, 0f) *
                    (Quaternion.Inverse(_frame.Rotation) * axis);
            }
            if (clearance > 0f)
                CarryShoulder(_rightClavicle, _rightShoulder, new Vector3(0f, .27f, 1f),
                    Mathf.Lerp(28f, 42f, handoff) * clearance);
            if (_table.TailMove?.PatternId == "great_slash_lr")
            {
                float settle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.22f, 1.48f, t)) *
                    Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.86f, 1.58f, t));
                grip += _frame.Rotation * new Vector3(.075f, .018f, -.105f) * settle * (1f - GreatSecondAsReply());
            }
            // At the high handoff both arms approach full extension. Let the
            // shoulder girdle rise with the hands to leave room for elbow flexion.
            float wrap = GreatHighCrossing();
            if (wrap > 0f)
            {
                float crossing = GreatCrossingTurn();
                // Give the inside of the leading cuff room as the hands travel
                // behind the head. Move both contacts together with the shoulder.
                float standDown = 1f - GreatTempleHold();
                float carry = GreatHighCarry() * standDown, exchange = GreatExchange() * standDown;
                grip += _frame.Rotation * (new Vector3(0f, 0f, -.05f) * carry +
                    new Vector3(-.035f, -.047f, .045f) * exchange);
                Vector3 sideAxis = Vector3.Cross(_frame.Rotation * Vector3.up, axis).normalized;
                axis = Quaternion.AngleAxis(-(14f * carry + 13f * exchange), sideAxis) * axis;
                CarryShoulder(_rightClavicle, _rightShoulder,
                    Vector3.Lerp(new Vector3(.65f, 1f, .25f), new Vector3(1f, .03f, .89f), crossing),
                    Mathf.Lerp(38f, 41f, crossing) * wrap * standDown);
                CarryShoulder(_leftClavicle, _leftShoulder,
                    Vector3.Lerp(Vector3.up, new Vector3(-1f, .05f, .04f), crossing),
                    Mathf.Lerp(24f, 28f, crossing) * wrap * standDown);
                if (_table.TailMove?.PatternId == "great_slash_lr")
                {
                    float pass = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.58f, .665f, t)) *
                        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.79f, .70f, t));
                    grip += _frame.Rotation * new Vector3(.04f, -.06f, -.05f) * pass;
                    float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.615f, .745f, t));
                    float yaw = Mathf.Lerp(-6.5f, 4.5f, turn) * pass;
                    float rise = Mathf.Lerp(11.5f, -17.5f, turn) * pass;
                    axis = Quaternion.AngleAxis(yaw, _frame.Rotation * Vector3.up) * axis;
                    Vector3 lateral = Vector3.Cross(_frame.Rotation * Vector3.up, axis).normalized;
                    axis = Quaternion.AngleAxis(-rise, lateral) * axis;
                }
            }
            float lateralBend = Mathf.Lerp(.3f, 1.5f, handoff);
            Vector3 elbowSide = _frame.Rotation * new Vector3(Mathf.Lerp(lateralBend, 1f, outside), 1f, 0f);

            // The helmet detour changes which elbow solution the next frame
            // chooses. During the detour only, keep following the keyed cut too,
            // then unwind into its hand frame before the blade becomes active.
            bool overhead = _table.TailMove?.PatternId == "great_cut_3";
            if (overhead && t < GreatTransferEnd)
            {
                if (!_followingCut)
                {
                    _cutRight = _hiltRight;
                    _cutLeft = _hiltLeft;
                    _followingCut = true;
                }
                float release = Ease(GreatTransferHold, GreatTransferEnd, t);
                if (release > 0f)
                {
                    UnwindToCut(ref _hiltRight, _cutRight, release);
                    UnwindToCut(ref _hiltLeft, _cutLeft, release);
                }
                Vector3 target = grip, direction = axis;
                SolveHilt(ref target, ref direction, rightHint, leftHint, pose, clearance, elbowSide, 0f,
                    _cutRight, _cutLeft, out var lead, out var support, out _);
                _cutRight = lead.State;
                _cutLeft = support.State;
            }
            else if (_followingCut)
            {
                if (overhead)
                {
                    _hiltRight = _cutRight;
                    _hiltLeft = _cutLeft;
                }
                _followingCut = false;
            }
            float transfer = GreatHighTransfer(ref grip, ref axis, ref rightHint, ref leftHint, pose);
            SolveHilt(ref grip, ref axis, rightHint, leftHint, pose, clearance, elbowSide, transfer,
                _hiltRight, _hiltLeft, out var right, out var left, out var fingers);
            _hiltRight = right.State;
            _hiltLeft = left.State;
            PlaceHiltHand(0, right, ref _hiltRight);
            PlaceHiltHand(1, left, ref _hiltLeft);
            RollThroughHighCut(grip, axis);
            sword.localScale = Vector3.one;
            sword.SetPositionAndRotation(grip, Quaternion.LookRotation(axis, Vector3.Cross(axis, fingers)) * Quaternion.Euler(90f, 0f, 0f));
        }

        private static void UnwindToCut(ref HiltArm shown, in HiltArm cut, float weight)
        {
            shown.Bend = Vector3.Slerp(shown.Bend, cut.Bend, weight);
            shown.Knuckles = Vector3.Slerp(shown.Knuckles, cut.Knuckles, weight);
            shown.Fingers = Vector3.Slerp(shown.Fingers, cut.Fingers, weight);
            shown.Twist = Mathf.Lerp(shown.Twist, cut.Twist, weight);
            shown.Tilt = Mathf.Lerp(shown.Tilt, cut.Tilt, weight);
            shown.Flex = Mathf.Lerp(shown.Flex, cut.Flex, weight);
        }

        private void SolveHilt(ref Vector3 grip, ref Vector3 axis, Vector3 rightHint, Vector3 leftHint,
            in BodySwordMotion.Pose pose, float clearance, Vector3 elbowSide, float transfer,
            in HiltArm rightMemory, in HiltArm leftMemory, out HandFit right, out HandFit left, out Vector3 fingers)
        {
            // Read the elbow offsets from the turned shoulders, even over walking legs.
            rightHint += _anatomy.UpperArm[0].position - (_frame.Eye + _frame.Rotation * pose.RightShoulderJoint);
            leftHint += _anatomy.UpperArm[1].position - (_frame.Eye + _frame.Rotation *
                BodySwordMotion.GreatShoulder(pose.Body.Pelvis, pose.Body.ChestTurn, -1));
            Vector3 fingerKey = _frame.Rotation * pose.RightFingers;
            // Keep the leading arm slightly bent even at full extension above the head.
            float lift = Mathf.InverseLerp(.20f, .43f, Vector3.Dot((rightHint - _anatomy.UpperArm[0].position).normalized, _frame.Rotation * Vector3.up));
            float bend = 25f * lift;
            Vector3 original = axis;
            right = left = default;
            fingers = Vector3.zero;
            // Keep the handle rigid. If one wrist runs into its limit, move both contacts
            // together before applying either arm. A trial does not advance the arm's clock.
            for (int pass = 0; pass < 10; pass++)
            {
                fingers = Vector3.ProjectOnPlane(fingerKey, axis).normalized;
                if (fingers.sqrMagnitude < .5f) fingers = Vector3.ProjectOnPlane(ChestNow * Vector3.up, axis).normalized;
                float high = Mathf.InverseLerp(.25f, .91f, Vector3.Dot(axis, _frame.Rotation * Vector3.up));
                float separation = Mathf.Lerp(24f, 56f, high);
                // Turn the two palms away from one another as the arms fold beside
                // the chest. Contact centres stay fixed on the handle.
                Vector3 lead = Quaternion.AngleAxis(-44f * pose.HandSpread, axis) * fingers;
                Vector3 support = Quaternion.AngleAxis(separation - 32f + 25f * pose.HandSpread, axis) * fingers;
                if (pass == 0)
                {
                    Quaternion orientation = Quaternion.LookRotation(axis, Vector3.Cross(axis, fingers)) * Quaternion.Euler(90f, 0f, 0f);
                    grip += OffHead(grip, orientation, _modelLength);
                }
                right = FitHiltArm(0, grip, axis, rightHint, lead, rightMemory, clearance, elbowSide, bend, transfer);
                left = FitHiltArm(1, grip - axis * SecondHandBelow, axis, leftHint, support, leftMemory, clearance, elbowSide, 0f, transfer);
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
                next = Vector3.RotateTowards(original, next, Mathf.Lerp(9f, 4f, lift) * (1f - clearance) * Mathf.Deg2Rad, 0f);
                if (correction.sqrMagnitude < .00000025f && Vector3.Dot(next, axis) > .99999f) break;
                grip += correction;
                axis = next;
            }
        }

        // The raised cut rolls the leading cuff past the support thumb. Swivel
        // each chain around its own fixed contact. This leaves both the blade
        // segment and the wrist angles from the solve unchanged.
        private void RollThroughHighCut(Vector3 grip, Vector3 axis)
        {
            if (!_rightClavicle) return;
            Vector3 support = grip - axis * SecondHandBelow;
            if (_table.TailMove?.PatternId == "great_cut_3")
            {
                // Both collars follow the exchange. Keep the lower cuff outside
                // the lead one until the point has swung past the temple.
                float exchange = Ease(.19f, .035f, _table.TailAt);
                if (exchange <= 0f || !_leftClavicle) return;
                Remember(_rightClavicle);
                Remember(_leftClavicle);
                _rightShoulder.rotation = Quaternion.AngleAxis(-17f * exchange, grip - _rightShoulder.position) * _rightShoulder.rotation;
                _rightClavicle.rotation = Quaternion.AngleAxis(18f * exchange, grip - _rightClavicle.position) * _rightClavicle.rotation;
                _leftClavicle.rotation = Quaternion.AngleAxis(14f * exchange, support - _leftClavicle.position) * _leftClavicle.rotation;
                return;
            }

            float t;
            if (_table.TailMove?.PatternId == "great_slash_lr") t = _table.TailAt;
            else if (_recoil && _patternId == "great_slash_lr")
                t = _timing.Windup + _stopFraction * _timing.Active;
            else return;
            float roll = Ease(.615f, .715f, t) * Ease(.935f, .825f, t);
            // Keep the outside elbow through the rebound until the point is
            // upright and the support wrist can drop below the forward hand.
            float age = _recoil ? _recoilProgress * _timing.WallRecoil : 0f;
            roll *= Ease(.235f, .16f, age);
            if (roll <= 0f) return;
            float rebound = Ease(0f, .05f, age);
            Remember(_rightClavicle);
            _rightShoulder.rotation = Quaternion.AngleAxis((-6f - 5f * rebound) * roll, grip - _rightShoulder.position) * _rightShoulder.rotation;
            _rightClavicle.rotation = Quaternion.AngleAxis((15f + 3f * rebound) * roll, grip - _rightClavicle.position) * _rightClavicle.rotation;
            // As the point comes forward, open the supporting collar and give
            // back half that turn at the shoulder. Both pivots use the lower
            // grip, leaving room between the cuffs without steering the blade.
            float forward = Ease(.72f, .79f, t);
            float open = _leftClavicle ? forward * (1f - rebound) : 0f;
            float lowerTurn = Mathf.Lerp(22f, 14f, forward) - 6f * rebound - 3f * open;
            _leftShoulder.rotation = Quaternion.AngleAxis(lowerTurn * roll, support - _leftShoulder.position) * _leftShoulder.rotation;
            if (open > 0f)
            {
                Remember(_leftClavicle);
                _leftClavicle.rotation = Quaternion.AngleAxis(6f * open * roll, support - _leftClavicle.position) * _leftClavicle.rotation;
            }
        }

        private HandFit FitHiltArm(int side, Vector3 target, Vector3 axis, Vector3 pole, Vector3 fingerKey, HiltArm memory,
            float clearance = 0f, Vector3 elbowSide = default, float minBend = 0f, float transfer = 0f)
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
            float entry = clearance > 0f ? GreatReachProgress() : 1f;
            Vector3 poseUp = _frame.Rotation * Vector3.up;
            // Unwind the supporting forearm before its wrist crosses the body on the
            // descending cut. Waiting for the axis to wrap can reverse the knuckle row.
            float lowTurn = left && (_patternId == "great_cut_3" || _patternId == "great_slash_rl" || _patternId == "great_overhead") ? Mathf.InverseLerp(-.02f, -.20f, Vector3.Dot(target - _frame.Eye, _frame.Rotation * Vector3.right)) *
                Mathf.InverseLerp(-.05f, -.25f, Vector3.Dot(target - _frame.Eye, poseUp)) : 0f;
            // Lead with the upper elbow while the support comes under it. A flat
            // turn puts the forearms through one another halfway across the high arc.
            float wrap = GreatHighCrossing();
            float forward = GreatCrossingTurn();
            float highPass = GreatHighPass();
            Vector3 opening = left ? new Vector3(.98f, 0f, .19f) : new Vector3(.4f, 0f, .92f);
            Vector3 direction = Vector3.Lerp(Vector3.right * handSide, opening, forward).normalized;
            float bearing = Mathf.Atan2(direction.z * handSide, direction.x * handSide);
            bearing = Mathf.Lerp(bearing, left ? 1.755f : -Mathf.PI, highPass);
            float carry = GreatHighCarry() * (1f - GreatTempleHold());
            float exchange = GreatExchange() * (1f - GreatTempleHold());
            bearing += (left ? 1.69f : -1.65f) * carry + (left ? -1.50f : -1.96f) * exchange;
            // The outside elbow has two stable solutions on the way down. Go round
            // the ribs before the wrists settle or the next windup starts above them.
            float lowerSleeve = left ? 0f : GreatElbowReturn();
            float handoff = left || _table.TailMove?.PatternId != "great_cut_3" ? 0f :
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.125f, .06f, _table.TailAt));
            // Inside the temple hold the elbows follow the keys' measured poles.
            float temple = GreatTempleHold();
            wrap *= 1f - temple;
            handoff *= 1f - temple;
            lowerSleeve *= 1f - temple;
            Vector3 restore = _frame.Rotation * new Vector3(1f, .6f, -4f);
            float lift = (left ? -.68f : 1.59f) * highPass +
                (left ? -.77f : .86f) * carry + (left ? -.91f : .57f) * exchange;
            Vector3 open = _frame.Rotation * new Vector3(Mathf.Cos(bearing) * handSide, lift, Mathf.Sin(bearing) * handSide).normalized;
            // Reserve enough inward roll for the supporting arm while the guard is held.
            float inwardMargin = left && _guard ? 13f : 5f;
            // Reserve the extra lead-shoulder turn for the short high pass only.
            float inwardLimit = Mathf.Lerp(ShoulderInward, ShoulderInwardMost, Mathf.Max(GreatWideRoll(), left ? 0f : transfer));
            Vector3 away = Vector3.ProjectOnPlane(elbowSide, axis).normalized;
            float elevationTarget = Vector3.Dot(preferred.normalized, poseUp) + .32f * lift;
            float elevationWeight = Mathf.Lerp(60000f, 900000f, Mathf.InverseLerp(.05f, .28f, elevationTarget));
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
                    float excess = float.IsNaN(roll) ? 0f : Mathf.Max(0f, Mathf.Max(roll - (inwardLimit - inwardMargin), -ShoulderOutward + 5f - roll));
                    float raised = Mathf.Max(0f, local.y - .58f);
                    float crossed = Mathf.Max(0f, -.65f - local.x) + Mathf.Max(0f, -.84f - local.z);
                    Vector3 thumb = Vector3.ProjectOnPlane(-arm, fore).normalized;
                    Vector3 flat = Vector3.ProjectOnPlane(axis, fore);
                    float turn = Vector3.SignedAngle(thumb, flat, fore);
                    float anticipated = Mathf.Clamp(turn, -twistLimit, twistLimit);
                    anticipated = Mathf.Lerp(anticipated, twistLimit, lowTurn);
                    if (tracking) anticipated = Mathf.MoveTowards(memory.Twist, anticipated, _poseDt * 1330f);
                    Vector3 accepted = Quaternion.AngleAxis(anticipated, fore) * thumb;
                    float over = Vector3.Angle(accepted, flat) * flat.magnitude;
                    float spike = Mathf.Max(0f, Vector3.Angle(candidate, reference) - limit);
                    if (!tracking) spike = 0f;
                    float lean = 90f - Vector3.Angle(fore, axis) - neutral;
                    float sideOver = Mathf.Max(0f, Mathf.Max(lean - WristUlnar, -WristRadial - lean));
                    float handTurn = tracking ? Mathf.Max(0f, Vector3.Angle(accepted, lastKnuckles) - limit) : 0f;
                    // Score the thumb direction we can actually reach in this frame, including
                    // the turn of the forearm. Follow the authored elbow height through the turn.
                    float score = 700f * excess * excess + 4500000f * crossed * crossed + 300000f * raised * raised +
                        2f * handTurn * handTurn + 1.25f * over * over + 1.6f * sideOver * sideOver + 30f * spike * spike +
                        (11500f + 60000f * Mathf.Max(temple, transfer)) * (1f - Vector3.Dot(desired, candidate)) + (tracking ? 2200f * (1f - Vector3.Dot(previous, candidate)) : 0f);
                    float elevation = Vector3.Dot(arm, poseUp);
                    float heightError = elevation - elevationTarget;
                    score += elevationWeight * heightError * heightError;
                    if (!left && clearance > 0f)
                    {
                        // The inner forearm must clear the line to the supporting hand,
                        // even when a wrist rotation alone would satisfy both contacts.
                        float parallel = Mathf.Max(0f, Vector3.Dot(fore, axis) - .42f);
                        float inward = Mathf.Max(0f, Vector3.Dot(fore, away) + .43f);
                        score += clearance * 270000f * (parallel * parallel + 1.5f * inward * inward);
                    }
                    if (wrap > 0f)
                    {
                        float near = Mathf.Max(0f, Vector3.Dot(fore, open) + .64f);
                        score += wrap * (450000f * near * near + 5500f * excess * excess);
                    }
                    if (handoff > 0f)
                    {
                        // At vertical, a small change of the upper arm can reverse
                        // the shoulder roll. Lead the turn around that pole.
                        float vertical = Mathf.Max(0f, local.y - .89f);
                        score += handoff * 50000000f * vertical * vertical;
                    }
                    if (lowerSleeve > 0f)
                        score += lowerSleeve * 1000000f * (1f - Vector3.Dot(candidate, restore));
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
                twist = Mathf.Lerp(twist, twistLimit, lowTurn);
                if (!left) twist = Mathf.Lerp(twist, Mathf.Lerp(12f, -66f, entry), clearance);
                float highTurn = left ? Mathf.Lerp(28f + 45f * highPass, 60f, highPass) : Mathf.Lerp(73f, -73f, highPass);
                highTurn = Mathf.Lerp(highTurn, left ? -3.4f : -44.7f, exchange);
                twist = Mathf.Lerp(twist, highTurn, wrap * Mathf.Max(forward, .54f * highPass));
                if (known)
                {
                    // The plane of a nearly straight elbow can move faster than the hand.
                    // Limit the change in both frames independently.
                    float priorTurn = Vector3.SignedAngle(up, Vector3.ProjectOnPlane(lastKnuckles, forearm), forearm);
                    if (Mathf.Abs(priorTurn) < 121f)
                        twist = Mathf.Clamp(Mathf.MoveTowards(priorTurn, twist, _poseDt * 1350f), -twistLimit, twistLimit);
                    twist = Mathf.MoveTowards(memory.Twist, twist, _poseDt * 1500f);
                }
                Vector3 thumbLine = Quaternion.AngleAxis(twist, forearm) * up;
                Vector3 lateralAxis = Vector3.Cross(forearm, thumbLine) * handSide;
                // Rotate around the knuckle line too. A wrist bending towards its palm
                // changes the remaining lateral range; account for this projection explicitly.
                float curl = Mathf.Atan2(Vector3.Dot(fingerKey, lateralAxis), Vector3.Dot(fingerKey, forearm)) * Mathf.Rad2Deg;
                if (known && Mathf.Abs(curl) > 150f && memory.Flex * curl < 0f) curl = -curl;
                flex = Mathf.Lerp(Mathf.Clamp(curl, -43f, 46f), left ? Mathf.Lerp(10f, 46f, entry) : 46f, clearance);
                float highFlex = Mathf.Lerp(left ? 5f : 46f, left ? -42f : -33f, forward);
                highFlex = Mathf.Clamp(highFlex + (left ? -3f : -29f) * highPass, -43f, 46f);
                highFlex = Mathf.Lerp(highFlex, left ? 8f : 44f, highPass) +
                    (left ? 39f : -16f) * carry + (left ? 7f : -41f) * exchange;
                flex = Mathf.Lerp(flex, Mathf.Clamp(highFlex, -43f, 46f), wrap);
                if (known)
                {
                    float old = Mathf.Atan2(Vector3.Dot(lastFingers, lateralAxis), Vector3.Dot(lastFingers, forearm)) * Mathf.Rad2Deg;
                    if (Mathf.Abs(old) < 110f)
                        flex = Mathf.Clamp(Mathf.MoveTowards(old, flex, _poseDt * 540f), -43f, 46f);
                    flex = Mathf.MoveTowards(memory.Flex, flex, _poseDt * 880f);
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
            // Keep the lower thumb tucked around the grip as the cuffs pass.
            if (left)
            {
                float tuck = Ease(.23f, .33f, _replyTime) * Ease(.65f, .50f, _replyTime) * Ease(.18f, 0f, _replyRelease);
                near += (fit.Fingers * 0.21f - fit.Knuckles * 0.22f - fit.Palm * .05f) * tuck;
            }
            Vector3 far = fit.Fingers * .84f + fit.Knuckles * .13f + fit.Palm * .52f;
            state.Thumb.rotation = Quaternion.FromToRotation(state.Base.position - state.Thumb.position, near) * state.Thumb.rotation;
            state.Base.rotation = Quaternion.FromToRotation(state.Tip.position - state.Base.position, far) * state.Base.rotation;
        }
    }
}
