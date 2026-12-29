using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Interaction
{
    // Cosmetic rigid bodies live outside the authoritative hitbox hierarchy.
    // They never hit actors, block weapon traces or damage another vessel.
    public sealed class PropDebris : MonoBehaviour
    {
        int terrain;
        readonly List<Mesh> owned = new();
        readonly List<Rigidbody> bodies = new();
        PhysicsMaterial surface;

        // Both the supplied barrel and the furnishing variant have a level
        // collider on their model anchor. The latter has no classic behaviour.
        public static bool IsBarrelAnchor(Transform anchor) =>
            anchor.name == "Floor_wine_barrel_01" ||
            (anchor.name == "IntactAnchor" && anchor.parent && anchor.parent.Find("Broken_Staves"));

        internal static PropDebris Create(Transform parent, Vector3 centre)
        {
            var root = new GameObject("Prop debris");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = centre;
            var debris = root.AddComponent<PropDebris>();
            debris.terrain = LayerMask.GetMask("Default", Emberdelve.Components.LegacyLayers.Level);
            debris.surface = new PhysicsMaterial("Broken props")
            {
                bounciness = .34f, bounceCombine = PhysicsMaterialCombine.Maximum,
                staticFriction = .76f, dynamicFriction = .6f
            };
            return debris;
        }

        internal void Throw(Mesh mesh, Material material, Vector3 offset, Quaternion alignment,
            Vector3 direction, bool clay, bool metal)
        {
            owned.Add(mesh);
            var piece = new GameObject(mesh.name);
            piece.transform.SetParent(transform, false);
            piece.transform.SetLocalPositionAndRotation(offset, alignment);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>().sharedMaterial = material;
            Launch(piece, mesh.bounds.size, direction, clay, metal);
        }

        internal static void ScatterBarrel(Transform parent, Vector3 bottom, Quaternion rotation,
            Transform authored, GameObject intact)
        {
            var pieces = authored ? Instantiate(authored.gameObject) : new GameObject("Staves");
            pieces.transform.SetParent(parent,false);
            pieces.transform.SetPositionAndRotation(bottom,rotation);
            pieces.SetActive(true);
            if (!authored)
            {
                var renderer = intact.GetComponentInChildren<MeshRenderer>();
                for (int i = 0; i < 9; ++i)
                {
                    var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    board.name = "Stave";
                    board.transform.SetParent(pieces.transform,false);
                    // ThrowBoards aligns the local Z axis with the barrel height.
                    board.transform.localScale = new Vector3(.18f,.045f,.84f);
                    if (renderer) board.GetComponent<Renderer>().sharedMaterial = renderer.sharedMaterial;
                }
            }
            ThrowBoards(pieces,Vector3.zero);
            Destroy(pieces,18f);
        }

        // Older rooms already have individually modelled boards under Broken_Staves.
        internal static void ThrowBoards(GameObject broken, Vector3 direction)
        {
            if (broken.transform.childCount == 0) return;
            var debris = Create(broken.transform, Vector3.zero);
            int i = 0;
            foreach (Transform plank in broken.GetComponentsInChildren<Transform>())
            {
                if (plank.parent != broken.transform || !plank.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                float angle = i++ * 2.399963f;
                plank.SetParent(debris.transform, false);
                plank.localPosition = new Vector3(.32f * Mathf.Cos(angle), .55f, .32f * Mathf.Sin(angle));
                plank.localRotation = Quaternion.LookRotation(Vector3.up, plank.localPosition.normalized);
                debris.Launch(plank.gameObject, filter.sharedMesh.bounds.size, direction, false, false);
            }
            debris.Settle();
        }

        void Launch(GameObject piece, Vector3 size, Vector3 direction, bool clay, bool metal)
        {
            piece.layer = LayerMask.NameToLayer("Ignore Raycast");
            if (!piece.TryGetComponent<BoxCollider>(out var box)) box = piece.AddComponent<BoxCollider>();
            box.size = Vector3.Max(size * .9f, Vector3.one * .018f);
            box.sharedMaterial = surface;
            var body = piece.AddComponent<Rigidbody>();
            body.excludeLayers = ~terrain;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.maxDepenetrationVelocity = 2f;
            body.mass = clay ? .13f : metal ? .48f : .85f;
            body.linearDamping = .28f;
            body.angularDamping = 1.15f;
            float angle = bodies.Count * 2.399963f;
            var spin = new Vector3(Mathf.Sin(angle), .35f, Mathf.Cos(angle));
            var radial = Vector3.ProjectOnPlane(piece.transform.position - transform.position, Vector3.up);
            var push = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            body.linearVelocity = push * .88f + (radial.normalized + spin * .38f).normalized * (clay ? 2.1f : 1.55f)
                + Vector3.up * ((clay ? 1.65f : 1.2f) + .55f * spin.x);
            body.angularVelocity = spin * (clay ? 10f : metal ? 6f : 5f);
            bodies.Add(body);
        }

        internal void Settle()
        {
            Invoke(nameof(Freeze), 4f);
            Destroy(gameObject, 18f);
        }

        void Freeze()
        {
            foreach (var body in bodies)
            {
                if (!body) continue;
                body.isKinematic = true;
                Destroy(body.GetComponent<Collider>());
                Destroy(body);
            }
            bodies.Clear();
            Destroy(surface);
        }

        void OnDestroy()
        {
            if (surface) Destroy(surface);
            foreach (var mesh in owned) if (mesh) Destroy(mesh);
        }
    }
}
