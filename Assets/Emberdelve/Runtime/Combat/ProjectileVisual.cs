using UnityEngine;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    /// <summary>
    /// Purely cosmetic arrow: a primitive that flies from muzzle to the resolved endpoint.
    /// It carries no damage. When real weapon/art prefabs replace it, only this class changes.
    /// D2: an authority-driven arrow has NO ballistics of its own. The combat authority simulates the flight (fixed
    /// steps, gravity, walls) and places the arrow every frame with <see cref="MoveAuthoritative"/>, between the last
    /// two simulated positions, and ends it with <see cref="FinishAuthoritative"/>; the straight-line mover in Update is
    /// only the legacy path for arrows spawned without an authority.
    /// </summary>
    public sealed class ProjectileVisual : MonoBehaviour
    {
        private Vector3 _target;
        private float _speed;
        private float _visualLength;
        private float _stuckFor;
        private bool _authorityDriven;
        private IProjectileBurst _burst;
        private bool _finished;

        public Vector3 TipPosition => transform.position + transform.forward * (_visualLength * 0.5f);

        public static ProjectileVisual SpawnArrow(Vector3 start, Vector3 end, WeaponData weapon, bool authorityDriven = false)
        {
            if (weapon == null) return null;

            Vector3 delta = end - start;
            if (delta.sqrMagnitude < 0.0001f) return null;

            if (weapon.projectilePrefab != null)
            {
                // A spell projectile (a monster's fireball): its own model, placed by its centre, bursting where the flight ends.
                GameObject model = Instantiate(weapon.projectilePrefab);
                model.name = weapon.projectilePrefab.name + "_Visual";
                ProjectileVisual flying = model.AddComponent<ProjectileVisual>();
                flying.Configure(start, delta.normalized, end, Mathf.Max(2f, weapon.projectileSpeed), 0f);
                flying._authorityDriven = authorityDriven;
                flying._burst = model.GetComponent<IProjectileBurst>();
                return flying;
            }

            float length = Mathf.Max(0.2f, weapon.projectileLength);
            GameObject arrow = CreateModel(weapon, length);
            arrow.name = "Arrow_Visual";
            MakeFlightReadable(arrow, weapon, length);

            ProjectileVisual visual = arrow.AddComponent<ProjectileVisual>();
            visual.Configure(start, delta.normalized, end, Mathf.Max(2f, weapon.projectileSpeed), length);
            visual._authorityDriven = authorityDriven;
            return visual;
        }

        // A 1.2 cm shaft at 40 m/s is a few pixels for a few frames. In flight the model is drawn thicker than the nocked or stuck
        // arrow and leaves a short pale streak; both are cosmetic (the authority's collision radius is weapon data).
        private const float FlightThickness = 2.2f;
        private const float StreakSeconds = 0.28f;
        private const float StreakWidth = 0.06f;

        private static void MakeFlightReadable(GameObject arrow, WeaponData weapon, float length)
        {
            arrow.transform.localScale = new Vector3(FlightThickness, FlightThickness, 1f);
            if (weapon.projectileTrailMaterial == null) return;

            var tail = new GameObject("FlightStreak");
            tail.transform.SetParent(arrow.transform, false);
            tail.transform.localPosition = new Vector3(0f, 0f, -length * 0.5f);
            int ignore = LayerMask.NameToLayer("Ignore Raycast");
            if (ignore >= 0) tail.layer = ignore;
            TrailRenderer streak = tail.AddComponent<TrailRenderer>();
            streak.sharedMaterial = weapon.projectileTrailMaterial;
            streak.time = StreakSeconds;
            streak.minVertexDistance = 0.05f;
            streak.widthMultiplier = 1f;
            streak.widthCurve = new AnimationCurve(new Keyframe(0f, StreakWidth), new Keyframe(1f, 0f));
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.80f), 0f), new GradientColorKey(new Color(1f, 0.80f, 0.55f), 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            streak.colorGradient = gradient;
            streak.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            streak.receiveShadows = false;
            streak.autodestruct = false;
        }

        private static Material _fallbackMaterial;
        private static Mesh _headMesh;

        /// <summary>Shared cosmetic model centered on its length, pointing along local +Z.
        /// Visual thickness is independent of the authority's collision radius.</summary>
        public static GameObject CreateModel(WeaponData weapon, float length)
        {
            var root = new GameObject("ProjectileModel");
            Material shaft = weapon != null ? weapon.shaftMaterial : null;
            Material edge = weapon != null ? weapon.edgeMaterial : null;
            Material feather = weapon != null ? weapon.gripMaterial : null;
            if (shaft == null || edge == null || feather == null)
            {
                if (_fallbackMaterial == null)
                {
                    _fallbackMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    _fallbackMaterial.name = "ProjectileFallback";
                    _fallbackMaterial.SetColor("_BaseColor", new Color(.32f, .25f, .16f));
                }
                if (shaft == null) shaft = _fallbackMaterial;
                if (edge == null) edge = shaft;
                if (feather == null) feather = shaft;
            }
            float head = Mathf.Min(.10f, length * .18f);
            Part(root.transform, "Shaft", new Vector3(0, 0, -head * .5f),
                new Vector3(.012f, .012f, length - head), shaft);
            float tail = -length * .5f + .07f;
            Part(root.transform, "FletchingHorizontal", new Vector3(0, 0, tail),
                new Vector3(.065f, .003f, .105f), feather);
            Part(root.transform, "FletchingVertical", new Vector3(0, 0, tail),
                new Vector3(.003f, .065f, .105f), feather);
            if (_headMesh == null)
            {
                _headMesh = new Mesh { name = "ProjectileBroadhead" };
                _headMesh.vertices = new[] { new Vector3(0,0,.5f), new Vector3(-.5f,0,-.5f),
                    new Vector3(0,.12f,-.5f), new Vector3(.5f,0,-.5f), new Vector3(0,-.12f,-.5f) };
                _headMesh.triangles = new[] { 0,2,1, 0,3,2, 0,4,3, 0,1,4, 1,2,3, 1,3,4 };
                _headMesh.RecalculateNormals();
                _headMesh.RecalculateBounds();
            }
            var tip = new GameObject("Broadhead");
            tip.transform.SetParent(root.transform, false);
            tip.transform.localPosition = new Vector3(0, 0, length * .5f - head * .5f);
            tip.transform.localScale = new Vector3(.045f, .045f, head);
            tip.AddComponent<MeshFilter>().sharedMesh = _headMesh;
            tip.AddComponent<MeshRenderer>().sharedMaterial = edge;
            int ignore = LayerMask.NameToLayer("Ignore Raycast");
            foreach (Transform child in root.GetComponentsInChildren<Transform>())
                if (ignore >= 0) child.gameObject.layer = ignore;
            return root;
        }

        private static void Part(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            Collider collider = part.GetComponent<Collider>();
            collider.enabled = false;
            if (Application.isPlaying) Object.Destroy(collider); else Object.DestroyImmediate(collider);
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>Places the arrow tip at a point of the authority's simulated flight, pointing along its direction of travel.</summary>
        public void MoveAuthoritative(Vector3 position, Vector3 direction)
        {
            SetTipPose(position, direction);
        }

        /// <summary>Ends the flight at <paramref name="position"/>. A spell model bursts there (it then removes itself); an arrow is removed.</summary>
        /// <param name="onBody">The flight ended in a body, a guard or a shield (a burst on a body leaves no fire on the floor).</param>
        /// <param name="burst">False when the flight is dropped without an impact (the authority is going away).</param>
        public void FinishAuthoritative(Vector3 position, bool onBody = false, bool burst = true)
        {
            if (_finished) return;
            _finished = true;
            SetTipPose(position, transform.forward);
            if (burst && _burst != null)
            {
                Destroy(this);
                _burst.Burst(position, onBody);
                return;
            }
            Destroy(gameObject);
        }

        private void Configure(Vector3 start, Vector3 direction, Vector3 end, float speed, float visualLength)
        {
            _visualLength = visualLength;
            SetTipPose(start, direction);
            _target = end;
            _speed = speed;
        }

        private void SetTipPose(Vector3 tip, Vector3 direction)
        {
            if (direction.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(direction);
            transform.position = tip - transform.forward * (_visualLength * 0.5f);
        }

        private void Update()
        {
            if (_authorityDriven) return;
            Vector3 current = TipPosition;
            Vector3 delta = _target - current;

            if (delta.sqrMagnitude <= 0.0001f)
            {
                _stuckFor += Time.deltaTime;
                if (_stuckFor > 1.2f) Destroy(gameObject);
                return;
            }

            float step = Mathf.Min(delta.magnitude, _speed * Time.deltaTime);
            Vector3 next = current + delta.normalized * step;
            SetTipPose(next, delta.normalized);
        }
    }
}
