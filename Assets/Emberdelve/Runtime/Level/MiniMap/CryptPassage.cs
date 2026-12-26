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

        public static DungeonDoorInteractable Install(Transform parent, PlannedSocket socket, MiniMapPlan plan,
            GameObject wall, CryptRoomDetails art, RunDirector director, bool libraryOnB)
        {
            // The handle lives on the reveal facing the library when possible. Positive local
            // Z points through the wall, so the far face cannot reach the handle through stone.
            Vector3 into = libraryOnB ? -socket.intoA : socket.intoA;
            int cell = libraryOnB ? socket.cellB : socket.cellA;
            var rotation = Quaternion.LookRotation(-into);
            var lever = Child(parent, "Hidden passage");
            lever.SetPositionAndRotation(socket.position + rotation * new Vector3(1.23f,1.21f,-.64f), rotation);
            var panel = Child(lever,"Concealed_Stone_Panel");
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
            var probe = Child(lever,"Lever probe");
            probe.gameObject.layer = LayerMask.NameToLayer(GameConfig.InteractLayerName);
            var sensor = probe.gameObject.AddComponent<BoxCollider>();
            sensor.isTrigger = true;
            sensor.center = new Vector3(0,0,-.17f);
            sensor.size = new Vector3(.5f,.77f,.47f);
            // The spindle sits in a pair of flanged iron ears. +Z points into the reveal.
            Piece(lever,"Anchor",new Vector3(0,0,.088f),new Vector3(.255f,.415f,.186f),art.iron);
            Piece(lever,"Escutcheon",new Vector3(0,0,-.021f),new Vector3(.346f,.53f,.055f),art.iron);
            foreach (float side in new[]{-1f,1f})
            {
                Piece(lever,"Bearing",new Vector3(.078f*side,0,-.119f),new Vector3(.047f,.17f,.17f),art.iron);
                foreach(float y in new[]{-.216f,.216f})
                    Piece(lever,"Stud",new Vector3(.127f*side,y,-.059f),Vector3.one*.034f,art.gold,PrimitiveType.Sphere);
            }
            Piece(lever,"Spindle",new Vector3(0,0,-.18f),new Vector3(.092f,.134f,.092f),art.gold,
                PrimitiveType.Cylinder).localRotation=Quaternion.Euler(0,0,90);
            var handle = Child(lever,"Lever_Handle");
            handle.localPosition = new Vector3(0,0,-.18f);
            Piece(handle,"Tang",new Vector3(0,.095f,0),new Vector3(.048f,.2f,.052f),art.iron);
            Piece(handle,"Grip",new Vector3(0,.272f,0),new Vector3(.075f,.096f,.075f),art.wood,PrimitiveType.Cylinder);
            foreach (float y in new[]{.188f,.355f})
                Piece(handle,"Ferrule",new Vector3(0,y,0),new Vector3(.087f,.014f,.087f),art.gold,PrimitiveType.Cylinder);
            Piece(handle,"Pommel",new Vector3(0,.39f,0),new Vector3(.096f,.082f,.096f),art.iron,PrimitiveType.Sphere);
            CryptRaidLighting.Fill(lever,"Lever glint",lever.TransformPoint(0,.32f,-.73f),new Color(1,.54f,.18f),.8f,2.4f);
            var volume = Child(lever,"Passage reserve");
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
            // A marked hot threshold. The adjoining rooms retain their ordinary routes.
            var trap = Child(lever,"Ember seal");
            trap.position = socket.position;
            Piece(trap,"Scorched iron",new Vector3(0,.012f,0),new Vector3(1.91f,.025f,.86f),art.iron);
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            // A recessed iron grate. Thin visible seams of heat mark both edges of the contact zone.
            void Ember(float x,float z,float w,float depth,float heat)
            {
                int n=vertices.Count;
                vertices.Add(new Vector3(x,.028f,z));
                vertices.Add(new Vector3(x,.028f,z+depth));
                vertices.Add(new Vector3(x+w,.028f,z+depth));
                vertices.Add(new Vector3(x+w,.028f,z));
                triangles.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
                for(int i=0;i<4;i++) colors.Add(i==1 || i==3 ? new Color(heat,.21f,.014f) : new Color(.49f,.033f,.006f));
            }
            for(int i=0;i<15;i++)
            {
                float x=-.90f+.12f*i;
                for(int j=0;j<3;j++)
                    Ember(x+.02f,-.327f+.228f*j,.076f,.195f,1.15f+.31f*((i+j)%3));
            }
            foreach (float z in new[]{-.397f,.374f}) Ember(-.924f,z,1.848f,.022f,1.85f);
            CryptInlay.Build(trap,"Hot coals",vertices,triangles,colors,null);
            CryptRaidLighting.Fill(trap,"Ember light",trap.position+Vector3.up*.29f,new Color(1,.16f,.028f),.72f,2.15f);
            trap.gameObject.AddComponent<CryptEmberSeal>().Configure(door,director);
            return door;
        }

        static Transform Child(Transform parent, string name)
        {
            Transform child = new GameObject(name).transform;
            child.SetParent(parent,false);
            return child;
        }

        static Transform Piece(Transform parent,string label,Vector3 position,Vector3 scale,Material material, PrimitiveType shape=PrimitiveType.Cube)
        {
            var obj = GameObject.CreatePrimitive(shape);
            obj.name = label;
            obj.GetComponent<Collider>().enabled = false;
            obj.transform.SetParent(parent,false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            return obj.transform;
        }
    }
}
