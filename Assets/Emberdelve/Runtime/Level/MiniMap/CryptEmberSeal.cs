#if UNITY_EDITOR || DEVELOPMENT_BUILD
using LaunchMode = Emberdelve.Components.LaunchMode;
using System.Collections.Generic;
using Emberdelve.Core;
using Emberdelve.Flow;
using Emberdelve.Interaction;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    public sealed class CryptEmberSeal : MonoBehaviour
    {
        DungeonDoorInteractable _door;
        RunDirector _director;
        readonly Dictionary<int,float> _next = new Dictionary<int,float>();
        readonly List<PlayerSession> _targets = new List<PlayerSession>();

        public void Configure(DungeonDoorInteractable door, RunDirector director)
        {
            _door = door;
            _director = director;
            gameObject.SetActive(false);
            door.BindThreshold(gameObject);
        }

        public static bool Touches(Vector3 localFeet) =>
            Mathf.Abs(localFeet.x) <= .99f && Mathf.Abs(localFeet.z) <= .43f &&
            localFeet.y >= -.16f && localFeet.y <= .22f;

        void LateUpdate()
        {
            if (PlayerView.SceneMode == LaunchMode.Client || !_door.IsOpen || _director == null ||
                _director.State != RunState.Running || Time.timeScale <= 0f) return;
            _targets.Clear();
            foreach (var session in _director.Players)
            {
                var rig = session.Rig;
                if (session.Floor != 1 || !session.IsRunning || rig == null || !rig.IsInPlay || rig.IsDead) continue;
                if (_next.TryGetValue(session.PlayerId,out float until) && Time.time < until) continue;
                if (Touches(transform.InverseTransformPoint(rig.transform.position))) _targets.Add(session);
            }
            foreach (var session in _targets)
            {
                _next[session.PlayerId] = Time.time + 1.5f;
                var rig = session.Rig;
                rig.ApplyDamage(new DamageInfo(12f,rig.transform.position,Vector3.zero,transform.position,0,
                    EntityKind.Neutral,DamageType.Fire,false,false,0));
            }
        }
    }
}
#endif
