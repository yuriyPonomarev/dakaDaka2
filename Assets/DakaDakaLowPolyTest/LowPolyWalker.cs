using UnityEngine;
using UnityEngine.InputSystem;

namespace DakaDaka.LowPolyTest
{
    /// <summary>Minimal first-person walker for the low-poly crypt test scene. WASD, mouse, Shift, Space, Esc.</summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class LowPolyWalker : MonoBehaviour
    {
        public Transform eyes;
        public Transform hands;
        public float speed = 3f;
        public float sprintSpeed = 5f;
        public float sensitivity = 0.12f;

        private CharacterController body;
        private Vector3 handsRest;
        private float pitch;
        private float verticalSpeed;
        private float stride;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            if (hands != null) handsRest = hands.localPosition;
            SetCursor(true);
        }

        void Update()
        {
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            if (keys == null || mouse == null || eyes == null) return;

            if (keys.escapeKey.wasPressedThisFrame) SetCursor(false);
            else if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) SetCursor(true);

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 look = mouse.delta.ReadValue() * sensitivity;
                transform.Rotate(0f, look.x, 0f);
                pitch = Mathf.Clamp(pitch - look.y, -80f, 80f);
                eyes.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            Vector3 move = Vector3.zero;
            if (keys.wKey.isPressed) move.z += 1f;
            if (keys.sKey.isPressed) move.z -= 1f;
            if (keys.dKey.isPressed) move.x += 1f;
            if (keys.aKey.isPressed) move.x -= 1f;
            move = transform.TransformDirection(Vector3.ClampMagnitude(move, 1f));
            move *= keys.leftShiftKey.isPressed ? sprintSpeed : speed;

            if (body.isGrounded)
            {
                verticalSpeed = -1f;
                if (keys.spaceKey.wasPressedThisFrame) verticalSpeed = 4.2f;
            }
            else verticalSpeed -= 12f * Time.deltaTime;

            body.Move((move + Vector3.up * verticalSpeed) * Time.deltaTime);

            if (hands == null) return;
            Vector3 planar = body.velocity;
            planar.y = 0f;
            float pace = planar.magnitude;
            stride += pace * Time.deltaTime * 2.2f;
            Vector3 sway = new Vector3(Mathf.Cos(stride) * 0.008f, -Mathf.Abs(Mathf.Sin(stride)) * 0.012f, 0f);
            hands.localPosition = handsRest + sway * Mathf.Clamp01(pace);
        }

        private static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
