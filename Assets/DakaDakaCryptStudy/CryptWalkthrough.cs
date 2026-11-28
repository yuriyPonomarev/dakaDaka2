using Emberdelve.Data;
using Emberdelve.Player;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DakaDaka.CryptStudy
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class CryptWalkthrough : MonoBehaviour
    {
        public Camera eyes;
        public float walkingSpeed = 2.8f;
        [SerializeField] private WeaponData weapon;
        [SerializeField] private Transform swordGrip;
        private FirstPersonArmsDriver.CutBlend cut;
        private SwingPatternData pattern;
        private SwingTiming timing;
        private Vector3 readyHand;
        private Quaternion readyRotation;
        private float startedAt, chainExpires;
        private int nextStep;
        private bool queued;

        private CharacterController body;
        private float pitch;
        private float verticalSpeed;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            if (swordGrip == null) return;
            readyHand = swordGrip.localPosition;
            readyRotation = swordGrip.localRotation;
            ResetAttack();
        }

        void Start() { Capture(true); }

        void ResetAttack()
        {
            pattern = null;
            nextStep = 0;
            queued = false;
            cut = default;
            if (swordGrip == null) return;
            cut.SetReady(readyHand, readyRotation);
            swordGrip.SetLocalPositionAndRotation(readyHand, readyRotation);
        }

        // The study previews the raid's weapon data and first-person motion on its rigid grip.
        void UpdateAttack(bool pressed)
        {
            if (swordGrip == null || weapon == null) return;
            float now = Time.time;
            float elapsed = now - startedAt;
            if (pattern != null && elapsed >= timing.Total) pattern = null;
            if (pattern != null && pressed && elapsed >= timing.ActiveEnd && nextStep != 0)
                queued = true;

            if (pattern == null && (pressed || queued))
            {
                int step = now <= chainExpires || queued ? nextStep : 0;
                queued = false;
                int index = weapon.HasComboChain ? weapon.comboSteps[step].patternIndex : 0;
                if (weapon.TryResolveComboStep(step, index, out _, out pattern, out _))
                {
                    timing = weapon.ComboTiming(step, pattern);
                    startedAt = now;
                    elapsed = 0f;
                    nextStep = (step + 1) % weapon.ComboLength;
                    chainExpires = now + timing.ActiveEnd + weapon.ComboWindowAfter(step);
                }
            }
            var pose = cut.Step(pattern != null, pattern, timing, elapsed, false, Time.deltaTime);
            swordGrip.SetLocalPositionAndRotation(pose.Valid ? pose.Hand : readyHand,
                                                  pose.Valid ? pose.Rotation : readyRotation);
        }
        void Capture(bool active)
        {
            Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !active;
        }
        void OnDisable() { ResetAttack(); Capture(false); }
        void Update()
        {
            Vector2 move = Vector2.zero, look = Vector2.zero;
            bool escape = false, click = false;
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard != null)
            {
                move.x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
                move.y = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
                escape = keyboard.escapeKey.wasPressedThisFrame;
            }
            if (mouse != null) { look = mouse.delta.ReadValue() * 0.10f; click = mouse.leftButton.wasPressedThisFrame; }
#elif ENABLE_LEGACY_INPUT_MANAGER
            move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 2.1f;
            escape = Input.GetKeyDown(KeyCode.Escape);
            click = Input.GetMouseButtonDown(0);
#endif
            if (escape) { Capture(false); ResetAttack(); return; }
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (click) Capture(true);
                return;
            }
            UpdateAttack(click);
            transform.Rotate(0, look.x, 0);
            pitch = Mathf.Clamp(pitch - look.y, -78, 78);
            eyes.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            move = Vector2.ClampMagnitude(move, 1);
            if (body.isGrounded && verticalSpeed < 0) verticalSpeed = -1;
            verticalSpeed = Mathf.Max(-28, verticalSpeed - 18 * Time.deltaTime);
            Vector3 planar = transform.right * move.x + transform.forward * move.y;
            body.Move((planar * walkingSpeed + Vector3.up * verticalSpeed) * Time.deltaTime);
        }
    }
}
