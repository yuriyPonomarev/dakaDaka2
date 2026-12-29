using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.Player
{
    /// <summary>
    /// First person as the reference does it: the local player's own third-person body, with its animation, hands and weapon,
    /// seen from a camera at its eyes. Owner rule, 7 December 2026: "the only difference between first and third person is the
    /// camera's position". The reference's first-person camera sits on its body mesh's `camera` bone, and its weapon on the
    /// body's hand bone (Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md, section 1).
    ///
    /// Runs after the body is posed (PlayerAvatar, RemoteWeaponPresentation at 100). It does three things:
    /// - takes the eye from the posed head (between the model's eye bones, carried in the head bone's frame);
    /// - folds the head away (its bone scaled to nothing) so the camera does not look out through the face;
    /// - puts the camera itself at that eye every frame, so it moves with the head. The camera's turn stays the player's aim: the
    ///   reference's camera bone translates with the body but never rotates (measured in every studied montage).
    ///
    /// The separate camera arms and weapon (<see cref="FirstPersonArmsDriver"/>, the loadout's <see cref="WeaponVisualRig"/>)
    /// still run for the systems that read them but are not drawn; the arms leave their bones unposed meanwhile (<see cref="Covers"/>).
    /// </summary>
    [DefaultExecutionOrder(25000)]
    [DisallowMultipleComponent]
    public sealed class BodyFirstPersonView : MonoBehaviour
    {
        /// <summary>Show the local player's own body in first person instead of the camera arms (the owner's rule: on).</summary>
        public static bool Enabled = true;

        /// <summary>How far the eyes stand in front of the head bone, m (the body yaw frame).</summary>
        public const float EyeForward = .08f;
        /// <summary>How far in front of the eyeball centres the camera stands, m (about an eyeball's radius).</summary>
        public const float EyeSurface = .012f;
        private const float FoldedHead = .001f;
        /// <summary>
        /// A worn part this much of whose skin weight hangs on the head or the neck is head wear (the archer's hood and cowl): while
        /// the head is folded it casts only its shadow. Folding the head bone left the cowl's neck and shoulder skin in front of the
        /// camera (owner, 8 Dec 2026: "why is the archer's hood seen in first person").
        /// </summary>
        public const float HeadWearShare = .5f;
        private readonly List<SkinnedMeshRenderer> _headWear = new List<SkinnedMeshRenderer>();
        private readonly List<ShadowCastingMode> _headWearShadows = new List<ShadowCastingMode>();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IPreviewBody _preview;
        private IPreviewBody _rig => _preview?.Actor() != null ? _preview : null;
#endif
        private Transform _model, _head;
        private Vector3 _eyeInHead = new Vector3(0f, .07f, EyeForward);
        private Vector3 _headScale = Vector3.one;
        private bool _folded;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private CombatEyeView _eyeView;
        private Transform _camera;
        private Vector3 _cameraRest;
        private readonly List<Renderer> _cameraRenderers = new List<Renderer>();
        private readonly List<Light> _cameraLights = new List<Light>();
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Whether a body is drawn for this rig: every rig but the local one, and the local one too while this view is on.</summary>
        public static bool ShowsBody(IPreviewBody rig) => rig != null && (!rig.IsLocallyControlled || (Enabled && Application.isPlaying));
#endif

        /// <summary>Leaves the head drawn (a review renders the body from outside with it; skinning reads the bones once a frame).</summary>
        public bool KeepHead { get; set; }

        /// <summary>The body's head bone (folded while this view is on).</summary>
        public Transform Head => _head;

        /// <summary>How the eye was measured at the last bind (for reviews).</summary>
        public string BindNote { get; private set; } = "";

        /// <summary>The eye point of the posed body (world), or false without a head.</summary>
        public bool TryEye(out Vector3 eye)
        {
            eye = default;
            if (_head == null || _model == null) return false;
            // The eye rides the head bone (its turn and place).
            eye = _head.position + _head.rotation * _eyeInHead;
            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void Bind(IPreviewBody rig, GameObject model)
        {
            _preview = rig;
            BindModel(model, rig != null && rig.Class != null ? rig.Class.standEyeHeight : 1.68f);
        }
#endif

        // The raid supplies the avatar model directly, without a scene controller.
        internal void BindModel(GameObject model, float standEye = 1.68f)
        {
            Unfold();
            _model = model != null ? model.transform : null;
            Animator animator = model != null ? model.GetComponentInChildren<Animator>() : null;
            _head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (_head == null || _model == null) return;
            _headScale = _head.localScale;
        EyeInHead(animator, _model, standEye, out _eyeInHead, out string note);
            BindNote = note;
            FindHeadWear(model, animator.GetBoneTransform(HumanBodyBones.Neck));
        }

        /// <summary>
        /// Where a humanoid body's eyes are in its head bone's frame: between the model's eyeballs (its eye bones, children of the
        /// head), <see cref="EyeSurface"/> in front of them; without eye bones, <paramref name="standEye"/> over the feet and
        /// <see cref="EyeForward"/> ahead. Kept in the head bone's own frame, the animated head carries it, as the reference's body
        /// carries its camera bone. Shared by this view's camera and the body's own aim (RemoteWeaponPresentation: the drawn arrow
        /// points at the middle of the view): one eye for both. Measured on the instance as bound, before the head is folded.
        /// </summary>
        public static bool EyeInHead(Animator animator, Transform model, float standEye, out Vector3 eyeInHead, out string note)
        {
            eyeInHead = new Vector3(0f, .07f, EyeForward); note = "no head";
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null || model == null) return false;
            Transform left = animator.GetBoneTransform(HumanBodyBones.LeftEye) ?? Find(head, "eye.L");
            Transform right = animator.GetBoneTransform(HumanBodyBones.RightEye) ?? Find(head, "eye.R");
            Vector3 world;
            if (left != null && right != null)
            {
                world = (left.position + right.position) * .5f + model.forward * EyeSurface;
                note = "eye bones " + left.name + ", " + right.name;
            }
            else
            {
                world = head.position + model.rotation * new Vector3(0f, Mathf.Max(0f, standEye - model.InverseTransformPoint(head.position).y), EyeForward);
                note = "no eye bones: the class eye height";
            }
            eyeInHead = Quaternion.Inverse(head.rotation) * (world - head.position);
            note += $", eye over the head bone {(world - head.position).y:F3} m, ahead {Vector3.Dot(world - head.position, model.forward):F3} m, eye in head {eyeInHead:F3}";
            return true;
        }

        // The worn parts that are head wear (HeadWearShare of their skin weight on the head, its children or the neck).
        private void FindHeadWear(GameObject model, Transform neck)
        {
            _headWear.Clear(); _headWearShadows.Clear();
            var notes = new List<string>();
            foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mesh = skin.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                Transform[] bones = skin.bones;
                var onHead = new bool[bones.Length];
                bool any = false;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null && (bones[i] == neck || bones[i].IsChildOf(_head))) { onHead[i] = true; any = true; }
                if (!any) continue;
                float head = 0f, all = 0f;
                foreach (BoneWeight1 weight in mesh.GetAllBoneWeights())
                {
                    all += weight.weight;
                    if (weight.boneIndex < onHead.Length && onHead[weight.boneIndex]) head += weight.weight;
                }
                if (all <= 0f || head / all < HeadWearShare) continue;
                _headWear.Add(skin); _headWearShadows.Add(skin.shadowCastingMode);
                notes.Add(skin.name + " " + (head / all).ToString("F2"));
            }
            BindNote += notes.Count > 0 ? ", head wear " + string.Join(", ", notes) : ", no head wear";
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>The body is drawn in place of the camera arms and the camera weapon.</summary>
        public bool Covers => Enabled && isActiveAndEnabled && Application.isPlaying && _rig != null && _rig.IsLocallyControlled && !_rig.IsExtracted && _head != null;
#endif

        // The ECS presentation group drives the same eye and headwear directly after posing.
        internal bool CameraEye(bool firstPerson, out Vector3 eye)
        {
            eye = default;
            if (firstPerson && TryEye(out eye)) { Fold(); return true; }
            Unfold();
            return false;
        }

        internal void RefreshHeadWear(Animator animator)
        {
            if (!_head || !_model || !animator) return;
            Unfold();
            FindHeadWear(_model.gameObject, animator.GetBoneTransform(HumanBodyBones.Neck));
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void LateUpdate()
        {
            if (!Covers) { Release(); Unfold(); return; }
            Camera camera = PreviewScene.AimTransform(_rig) != null ? PreviewScene.AimTransform(_rig).GetComponent<Camera>() : null;
            HideCameraRig(camera);
            if (camera == null || !TryEye(out Vector3 eye)) return;
            Transform cam = camera.transform;
            if (_camera != cam) { Release(); _camera = cam; _cameraRest = cam.localPosition; }
            if (KeepHead) Unfold(); else Fold();
            // The camera is fixed to the eyes (owner, 8 Dec 2026: "bind the camera rigidly to the eyes"): wherever the head goes
            // (a view down bending the body, a lunge, a block, a walk) the view is from inside it. It used to fall back to the look
            // pivot when the eyes stood more than 60 cm from it, and to drop with the pivot's crouch: a view down leaned the head
            // 50 cm ahead and 34 cm down, and the camera jumped back behind the head. The body does not crouch yet, so neither
            // does this view. The camera's turn stays the player's aim; the aim origin stays the pivot (PlayerLook.AimOrigin).
            cam.position = eye;
            if (_eyeView == null) _eyeView = CombatEyeView.For(camera);
            if (_eyeView != null) _eyeView.Offset = Vector3.zero;
        }
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void OnDisable() { Release(); Unfold(); }

        // Gives the camera back its own place under the look pivot.
        private void Release()
        {
            if (_camera != null) _camera.localPosition = _cameraRest;
            _camera = null;
        }
#else
        private void OnDisable() => Unfold();
#endif

        private void Fold()
        {
            if (_head == null) return;
            _head.localScale = _headScale * FoldedHead;
            foreach (SkinnedMeshRenderer skin in _headWear) if (skin != null) skin.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            _folded = true;
        }

        /// <summary>Draws the head again until the next frame's fold (reviews render the body from outside with it).</summary>
        public void Unfold()
        {
            if (!_folded) return;
            if (_head != null) _head.localScale = _headScale;
            for (int i = 0; i < _headWear.Count; i++) if (_headWear[i] != null) _headWear[i].shadowCastingMode = _headWearShadows[i];
            _folded = false;
        }

        // The camera weapon still poses (other systems read it) but neither it nor the camera arms are drawn. Read every frame: a nocked
        // arrow, a held utility item or a new weapon adds renderers under them at any time.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void HideCameraRig(Camera camera)
        {
            Hidden = 0;
            Hide(camera != null ? camera.transform : null);
            Hide(PreviewScene.CameraArms(_rig));
            Hide(PreviewScene.CameraWeapon(_rig));
        }

        /// <summary>How many camera-rig renderers were drawn and turned off this frame (observability for the review).</summary>
        public int Hidden { get; private set; }

        /// <summary>Renderers under the camera, the camera arms and the camera weapon that are drawn now (should be none).</summary>
        public int StillDrawn()
        {
            int drawn = 0;
            Camera camera = _rig != null && PreviewScene.AimTransform(_rig) != null ? PreviewScene.AimTransform(_rig).GetComponent<Camera>() : null;
            var roots = new List<Transform>();
            if (camera != null) roots.Add(camera.transform);
            if (_rig != null && PreviewScene.CameraArms(_rig) != null) roots.Add(PreviewScene.CameraArms(_rig));
            if (_rig != null && PreviewScene.CameraWeapon(_rig) != null) roots.Add(PreviewScene.CameraWeapon(_rig));
            foreach (Transform root in roots)
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
                    if (renderer.enabled) drawn++;
            return drawn;
        }

        private void Hide(Transform root)
        {
            if (root == null) return;
            root.GetComponentsInChildren(true, _cameraRenderers);
            foreach (Renderer renderer in _cameraRenderers) if (renderer != null && renderer.enabled) { renderer.enabled = false; Hidden++; }
            root.GetComponentsInChildren(true, _cameraLights);
            foreach (Light light in _cameraLights) if (light != null && light.enabled) light.enabled = false;
        }
#endif
    }
}
