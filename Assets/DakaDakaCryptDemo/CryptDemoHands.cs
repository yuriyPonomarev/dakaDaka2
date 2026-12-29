#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Data;
using Emberdelve.Player;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// Shows the study's rigid torch and sword hands in place of the raid's first-person arms. Nothing here decides
    /// anything: the swing that is shown is read from the raid's own weapon rig (combo step, pattern and timing set
    /// by MeleeCombat) and posed with the raid's first-person motion (FirstPersonArmsDriver.CutBlend).
    /// </summary>
    public sealed class CryptDemoHands : MonoBehaviour
    {
        public PlayerRig rig;
        public Transform swordGrip;
        public Transform models;
        [Tooltip("Raised-blade pose shown while the guard is held, in the camera frame.")]
        public Vector3 guardHand = new Vector3(0.16f, -0.16f, 0.50f);
        public Vector3 guardEuler = new Vector3(-70f, -62f, 0f);

        private FirstPersonArmsDriver.CutBlend cut;
        private Vector3 readyHand, modelsHome;
        private Quaternion readyRotation;
        private Renderer[] hidden = new Renderer[0];
        private float hideRefreshAt, guard, bobPhase;

        void Awake()
        {
            if (swordGrip == null) { enabled = false; return; }
            readyHand = swordGrip.localPosition;
            readyRotation = swordGrip.localRotation;
            cut.SetReady(readyHand, readyRotation);
            if (models != null) modelsHome = models.localPosition;
        }

        void LateUpdate()
        {
            ClassLoadout loadout = rig != null ? rig.Loadout : null;
            HideRaidViewModel(loadout);

            WeaponVisualRig visual = loadout != null ? (WeaponVisualRig)loadout.Visual : null;
            ISwingPose pattern = null;
            SwingTiming timing = default;
            float time = 0f;
            WeaponData weapon = loadout != null ? loadout.ActiveWeapon : null;
            bool shown = visual != null && weapon != null && !weapon.IsRanged && visual.TryGetSwing(out pattern, out timing, out time);
            float dt = Time.deltaTime;
            cut.SetReady(readyHand, readyRotation);
            FirstPersonArmsDriver.SwingView pose = cut.Step(shown, pattern, timing, time, false, dt);
            Vector3 hand = pose.Valid ? pose.Hand : readyHand;
            Quaternion rotation = pose.Valid ? pose.Rotation : readyRotation;

            // the guard is the raid's own state; only its picture is ours
            bool guarding = rig != null && rig.IsGuarding && !pose.Valid;
            guard = Mathf.MoveTowards(guard, guarding ? 1f : 0f, (guarding ? 7f : 5f) * dt);
            if (guard > 0f)
            {
                float w = Mathf.SmoothStep(0f, 1f, guard);
                hand = Vector3.Lerp(hand, guardHand, w);
                rotation = Quaternion.Slerp(rotation, Quaternion.Euler(guardEuler), w);
            }
            swordGrip.SetLocalPositionAndRotation(hand, rotation);

            if (models != null && rig != null && rig.Movement != null)
            {
                Vector3 v = rig.Movement.Velocity;
                float walk = Mathf.Clamp01(new Vector2(v.x, v.z).magnitude / 3.6f);
                bobPhase += dt * (4.5f + 5f * walk);
                float breath = Mathf.Sin(Time.time * 1.7f);
                Vector3 bob = new Vector3(Mathf.Sin(bobPhase * 0.5f) * 0.010f, -Mathf.Abs(Mathf.Sin(bobPhase * 0.5f)) * 0.012f, 0f) * walk;
                bob += new Vector3(0f, breath * 0.004f, breath * 0.002f);
                models.localPosition = modelsHome + bob;
            }
        }

        /// <summary>The raid builds its own arms and weapon under the camera rig; they keep working but are not drawn.</summary>
        void HideRaidViewModel(ClassLoadout loadout)
        {
            if (loadout == null) return;
            if (Time.unscaledTime >= hideRefreshAt)
            {
                hideRefreshAt = Time.unscaledTime + 0.5f;
                var found = new System.Collections.Generic.List<Renderer>();
                if (loadout.Visual != null) found.AddRange(loadout.Visual.GetComponentsInChildren<Renderer>(true));
                if (loadout.Arms != null) found.AddRange(loadout.Arms.GetComponentsInChildren<Renderer>(true));
                hidden = found.ToArray();
            }
            for (int i = 0; i < hidden.Length; i++)
                if (hidden[i] != null && !hidden[i].forceRenderingOff) hidden[i].forceRenderingOff = true;
        }

        void OnDisable()
        {
            for (int i = 0; i < hidden.Length; i++)
                if (hidden[i] != null) hidden[i].forceRenderingOff = false;
            if (swordGrip != null) swordGrip.SetLocalPositionAndRotation(readyHand, readyRotation);
        }
    }
}
#endif
