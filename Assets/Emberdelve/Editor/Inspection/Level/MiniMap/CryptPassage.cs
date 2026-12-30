using System.Collections.Generic;
using Emberdelve.Core;
using Emberdelve.Flow;
using Emberdelve.Interaction;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DakaDaka.CryptDemo
{
    public static class CryptPassage
    {
        public static int Select(MiniMapPlan plan, IReadOnlyList<MiniModuleSpec> modules)
        {
            int best = -1, score = -1;
            for (int i = 0; i < plan.sockets.Count; i++)
            {
                var s = plan.sockets[i];
                if (s.cellB < 0) continue;
                bool spare = s.fill == SocketFill.Wall || s.fill == SocketFill.Rubble;
                if (!spare)
                {
                    // A second arch or door must remain on this exact edge.
                    bool other = false;
                    for (int j = 0; j < plan.sockets.Count; j++)
                    {
                        var alt = plan.sockets[j];
                        if (i != j && s.cellA == alt.cellA && s.cellB == alt.cellB &&
                            (alt.fill == SocketFill.Open || alt.fill == SocketFill.Door)) other = true;
                    }
                    if (!other) continue;
                }
                bool stacks = modules[plan.cellModule[s.cellA]].id == "Library" ||
                              modules[plan.cellModule[s.cellB]].id == "Library";
                int rank = (stacks ? 8 : 0) + (spare ? 4 : 0) + (s.fill == SocketFill.Door ? 1 : 0);
                if (rank > score) { best = i; score = rank; }
            }
            return best;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static DungeonDoorInteractable Install(Transform parent, PlannedSocket socket, MiniMapPlan plan,
            GameObject wall, IPreviewRoomArt art, Emberdelve.Player.IPreviewSealHost director, bool libraryOnB)
        {
            // The handle lives on the reveal facing the library when possible. Positive local
            // Z points through the wall, so the far face cannot reach the handle through stone.
            Vector3 into = libraryOnB ? -socket.intoA : socket.intoA;
            int cell = libraryOnB ? socket.cellB : socket.cellA;
            var rotation = Quaternion.LookRotation(-into);
            var lever = PassageChild(parent, "Hidden passage");
            lever.SetPositionAndRotation(socket.position + rotation * new Vector3(1.23f,1.21f,-.64f), rotation);
            var panel = PassageChild(lever,"Concealed_Stone_Panel");
            panel.position = socket.position;
            foreach (int side in new[] { -1, 1 })
            {
                var face = Object.Instantiate(wall, socket.position, Quaternion.LookRotation(side*into), panel);
                foreach (var col in face.GetComponentsInChildren<Collider>()) col.enabled = false;
            }
            panel.gameObject.layer = LayerMask.NameToLayer(GameConfig.LevelLayerName);
            var blocker = panel.gameObject.AddComponent<BoxCollider>();
            blocker.center = Vector3.up*1.35f;
            blocker.size = new Vector3(2f,2.7f,.94f);
            var probe = PassageChild(lever,"Lever probe");
            probe.gameObject.layer = LayerMask.NameToLayer(GameConfig.InteractLayerName);
            var sensor = probe.gameObject.AddComponent<BoxCollider>();
            sensor.isTrigger = true;
            sensor.center = new Vector3(0,0,-.17f);
            sensor.size = new Vector3(.5f,.77f,.47f);
            art.BuildHandle(lever);
            var volume = PassageChild(lever,"Passage reserve");
            volume.gameObject.layer = 2;
            volume.position = socket.position;
            var bounds = volume.gameObject.AddComponent<BoxCollider>();
            bounds.isTrigger = true;
            bounds.size = new Vector3(2.4f,2.7f,4.2f);
            bounds.center = Vector3.up*1.35f;
            var door = lever.gameObject.AddComponent<DungeonDoorInteractable>();
            door.ConfigureSecret("passage",panel,blocker,sensor,Vector3.up*3.1f);
            door.ConfigureSecretRoom(bounds);
            if (!door.BindModuleCell(cell%plan.width,cell/plan.width))
                throw new System.InvalidOperationException("Invalid crypt passage");
            var trap = art.BuildSeal(lever,socket.position);
            PreviewFloor.InstallSeal(trap,door,director);
            return door;

            static Transform PassageChild(Transform parent, string name)
            {
                var child = new GameObject(name).transform;
                child.SetParent(parent, false);
                return child;
            }
        }
#endif

    }
}
