#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Combat;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.View;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace DakaDaka.TestKit
{
    public enum TestKitView { FirstPerson, ThirdPerson, FreeCamera }

    /// <summary>
    /// First person is the game's own camera, untouched. Third person and the free camera render through a second
    /// camera of the kit; the game camera keeps its place and its transform, so aiming, attacks and interaction
    /// still come from the character's eyes. The body shown from outside is the game's own PlayerAvatar, the one
    /// other players see; the kit only un-hides it for the local player and feeds it the local swing.
    /// </summary>
    public sealed class TestKitCameras
    {
        public TestKitView View { get; private set; }
        public bool TimeFrozen { get; private set; }
        public float FreeSpeed { get; private set; } = 5f;

        private Camera viewCamera;
        private Camera gameCamera;
        private int gameCameraMask;
        private bool gameCameraMasked;
        private PlayerRig rig;
        private Renderer[] hiddenViewModel = new Renderer[0];
        private float hideRefreshAt;
        private float distance = 3.2f, freeYaw, freePitch, timeScaleBefore = 1f;
        private bool inputSuspended;

        /// <summary>The camera the tester is looking through right now.</summary>
        public Camera Active => View != TestKitView.FirstPerson && viewCamera != null && viewCamera.enabled ? viewCamera : gameCamera;

        private SliceLauncher raid;
        private bool previousFirstPerson;

        public void BindRaid(SliceLauncher session)
        {
            if (View != TestKitView.FirstPerson) Set(TestKitView.FirstPerson);
            if (viewCamera) viewCamera.enabled = false;
            if (TimeFrozen) { Time.timeScale = timeScaleBefore; TimeFrozen = false; }
            rig = null;
            raid = session;
            View = TestKitView.FirstPerson;
            gameCameraMasked = inputSuspended = false;
            gameCamera = raid ? raid.Camera : null;
            previousFirstPerson = raid && raid.FirstPerson;
        }

        public void Bind(PlayerRig localRig)
        {
            if (localRig == rig && (rig == null || gameCamera != null)) return;
            if (View != TestKitView.FirstPerson) Set(TestKitView.FirstPerson);
            rig = localRig;
            gameCamera = rig != null && rig.Look != null ? rig.Look.AimTransform.GetComponent<Camera>() : Camera.main;
        }

        public string Set(TestKitView next)
        {
            if (gameCamera == null) gameCamera = Camera.main;
            if (gameCamera == null) return "Камера игры не найдена";
            if (next == View) return null;

            // leave the current view
            if (View == TestKitView.FreeCamera)
            {
                SuspendInput(false);
                if (TimeFrozen) ToggleTimeFreeze();
            }
            if (raid)
            {
                var world = raid.PresentedClient;
                var pool = world?.GetExistingSystemManaged<ViewSpawnSystem>()?.Pool;
                if (pool != null) pool.FirstPerson = next == TestKitView.FirstPerson && previousFirstPerson;
            }
            if (next == TestKitView.FirstPerson || (raid && next == TestKitView.ThirdPerson))
            {
                if (viewCamera != null) viewCamera.enabled = false;
                if (gameCameraMasked) { gameCamera.cullingMask = gameCameraMask; gameCameraMasked = false; }
                foreach (Renderer r in hiddenViewModel) if (r != null) r.forceRenderingOff = false;
                hiddenViewModel = new Renderer[0];
                View = next;
                return next == TestKitView.ThirdPerson ? "Камера от третьего лица" : "Камера от первого лица";
            }

            EnsureViewCamera();
            if (!gameCameraMasked) { gameCameraMask = gameCamera.cullingMask; gameCamera.cullingMask = 0; gameCameraMasked = true; }
            viewCamera.enabled = true;
            hideRefreshAt = 0f;
            if (next == TestKitView.FreeCamera)
            {
                // start from where the tester was already looking
                Transform from = View == TestKitView.ThirdPerson ? viewCamera.transform : gameCamera.transform;
                viewCamera.transform.SetPositionAndRotation(from.position, from.rotation);
                Vector3 e = from.eulerAngles;
                freeYaw = e.y;
                freePitch = e.x > 180f ? e.x - 360f : e.x;
                SuspendInput(true);
            }
            View = next;
            return next == TestKitView.ThirdPerson ? "Камера: от третьего лица (колесо мыши — дистанция)" : "Свободная камера: WASD, Q/E — вниз/вверх, Shift — быстрее, колесо — скорость, P — стоп-кадр";
        }

        /// <summary>Puts the free camera somewhere exact (photo set-ups, automated checks).</summary>
        public void PlaceFreeCamera(Vector3 position, float yaw, float pitch)
        {
            if (View != TestKitView.FreeCamera) Set(TestKitView.FreeCamera);
            if (viewCamera == null) return;
            freeYaw = yaw;
            freePitch = Mathf.Clamp(pitch, -89f, 89f);
            viewCamera.transform.SetPositionAndRotation(position, Quaternion.Euler(freePitch, freeYaw, 0f));
        }

        public string ToggleTimeFreeze()
        {
            if (!NetLobbyBridge.AllowsOfflineTools) return "Стоп-кадр доступен только в офлайн-игре";
            if (!TimeFrozen) { timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f; Time.timeScale = 0f; TimeFrozen = true; return "Время остановлено"; }
            Time.timeScale = timeScaleBefore;
            TimeFrozen = false;
            return "Время идёт";
        }

        private void SuspendInput(bool suspend)
        {
            if (raid && raid.PresentedClient != null)
            {
                using var query = raid.PresentedClient.EntityManager.CreateEntityQuery(typeof(SliceControl));
                if (query.TryGetSingleton<SliceControl>(out var controls))
                {
                    controls.FreeCamera = suspend;
                    query.SetSingleton(controls);
                }
                return;
            }
            if (rig == null || rig.Input == null || suspend == inputSuspended) return;
            rig.Input.SetGameplayInputEnabled(!suspend);
            inputSuspended = suspend;
        }

        private void EnsureViewCamera()
        {
            if (viewCamera == null)
            {
                var go = new GameObject("TestKit_ViewCamera");
                Object.DontDestroyOnLoad(go);
                viewCamera = go.AddComponent<Camera>();
            }
            viewCamera.CopyFrom(gameCamera);
            viewCamera.cullingMask = gameCameraMasked ? gameCameraMask : gameCamera.cullingMask;
            viewCamera.depth = gameCamera.depth + 10f;
            viewCamera.targetTexture = null;
            viewCamera.tag = "Untagged";
            UniversalAdditionalCameraData from = gameCamera.GetUniversalAdditionalCameraData(), to = viewCamera.GetUniversalAdditionalCameraData();
            to.renderPostProcessing = from.renderPostProcessing;
            to.antialiasing = from.antialiasing;
            to.antialiasingQuality = from.antialiasingQuality;
            to.renderShadows = from.renderShadows;
            to.requiresDepthTexture = from.requiresDepthTexture;
            to.dithering = from.dithering;
        }

        /// <summary>Called late, after the game has placed its own camera and its avatar has hidden itself.</summary>
        public void LateTick()
        {
            if (View == TestKitView.FirstPerson || (raid && View == TestKitView.ThirdPerson) || viewCamera == null || gameCamera == null) return;
            if (!rig && !raid) { Set(TestKitView.FirstPerson); return; }
            float dt = Time.unscaledDeltaTime;
            Mouse mouse = Mouse.current;
            Keyboard keys = Keyboard.current;
            float scroll = mouse != null ? mouse.scroll.ReadValue().y : 0f;

            if (View == TestKitView.ThirdPerson)
            {
                if (Mathf.Abs(scroll) > 0.01f) distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * 0.4f, 1.2f, 8f);
                Quaternion look = gameCamera.transform.rotation;
                Vector3 pivot = rig.transform.position + Vector3.up * 1.5f;
                Vector3 wanted = pivot + look * new Vector3(0.45f, 0.3f, -distance);
                Vector3 dir = wanted - pivot;
                int level = LayerMask.GetMask(GameConfig.LevelLayerName);
                if (level != 0 && Physics.SphereCast(pivot, 0.2f, dir.normalized, out RaycastHit hit, dir.magnitude, level, QueryTriggerInteraction.Ignore))
                    wanted = pivot + dir.normalized * Mathf.Max(0.3f, hit.distance);
                viewCamera.transform.SetPositionAndRotation(wanted, look);
                viewCamera.fieldOfView = gameCamera.fieldOfView;
            }
            else
            {
                if (mouse != null)
                {
                    Vector2 d = mouse.delta.ReadValue() * 0.1f;
                    freeYaw += d.x;
                    freePitch = Mathf.Clamp(freePitch - d.y, -89f, 89f);
                }
                if (Mathf.Abs(scroll) > 0.01f) FreeSpeed = Mathf.Clamp(FreeSpeed * (scroll > 0f ? 1.25f : 0.8f), 0.5f, 60f);
                Quaternion rot = Quaternion.Euler(freePitch, freeYaw, 0f);
                Vector3 move = Vector3.zero;
                if (keys != null)
                {
                    if (keys.wKey.isPressed) move += Vector3.forward;
                    if (keys.sKey.isPressed) move += Vector3.back;
                    if (keys.dKey.isPressed) move += Vector3.right;
                    if (keys.aKey.isPressed) move += Vector3.left;
                    if (keys.eKey.isPressed) move += Vector3.up;
                    if (keys.qKey.isPressed) move += Vector3.down;
                    float speed = FreeSpeed * (keys.leftShiftKey.isPressed ? 4f : 1f) * (keys.leftCtrlKey.isPressed ? 0.25f : 1f);
                    viewCamera.transform.position += rot * move.normalized * (speed * dt);
                }
                viewCamera.transform.rotation = rot;
            }

            if (!raid) { HideViewModel(); ShowBody(); }
        }

        /// <summary>The first-person arms, weapon and anything else hung on the eyes is not drawn from outside.</summary>
        private void HideViewModel()
        {
            if (Time.unscaledTime >= hideRefreshAt)
            {
                hideRefreshAt = Time.unscaledTime + 0.5f;
                Transform eyes = gameCamera.transform.parent != null ? gameCamera.transform.parent : gameCamera.transform;
                var list = new System.Collections.Generic.List<Renderer>(hiddenViewModel);
                foreach (Renderer r in eyes.GetComponentsInChildren<Renderer>(true))
                    if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; list.Add(r); }
                hiddenViewModel = list.ToArray();
            }
        }

        private void ShowBody()
        {
            Transform model = rig.transform.Find("ClassAvatar");
            if (model == null) return;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                if (r != null && !r.enabled) r.enabled = true;

            // The avatar of the local player is never told about its own swings (the network or the bot driver does
            // that for everyone else), so it gets the same call here.
            PlayerAvatar avatar = rig.GetComponent<PlayerAvatar>();
            if (avatar == null) return;
            WeaponData weapon = rig.ActiveWeapon, offhand = rig.OffhandWeapon;
            string main = weapon != null ? weapon.weaponId : "";
            string off = !rig.IsHoldingUtility && offhand != null && (weapon == null || !weapon.twoHanded) ? offhand.weaponId : "";
            MeleeCombat melee = rig.GetComponent<MeleeCombat>();
            if (melee != null && melee.ActivePattern != null && melee.TryGetSwingPresentation(out MeleeSwingStatus swing))
            {
                float stop = Mathf.Clamp01((float)swing.WallContactSample / Mathf.Max(1, swing.SampleCount));
                float recoil = swing.Timing.WallRecoil > 0f
                    ? Mathf.Clamp01((swing.Elapsed - swing.Timing.Windup - swing.Timing.Active * stop) / swing.Timing.WallRecoil) : 1f;
                avatar.PresentCombat(main, off, melee.ActivePattern.patternId, false, !swing.Recoiled, swing.Elapsed,
                    swing.Timing, swing.PresentationFrame, swing.Recoiled, stop, recoil, true);
                return;
            }
            var frame = new SwingFrame(rig.AimOrigin, Quaternion.LookRotation(rig.AimDirection));
            avatar.PresentCombat(main, off, "", rig.IsGuarding, false, 0f, default, frame, bot: true);
        }

        public void Dispose()
        {
            Set(TestKitView.FirstPerson);
            if (viewCamera != null) Object.Destroy(viewCamera.gameObject);
        }
    }
}
#endif
