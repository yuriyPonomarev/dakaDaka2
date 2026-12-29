#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Emberdelve.Player;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    public sealed class CryptEmberSeal : MonoBehaviour
    {
        private IPreviewSealDoor _door;
        private Action<Transform> _sample;

        public void Configure(IPreviewSealDoor door, IPreviewSealHost host)
        {
            _door = door;
            _sample = host?.CreateSeal();
            gameObject.SetActive(false);
            door.BindThreshold(gameObject);
        }

        public static bool Touches(Vector3 localFeet) => Emberdelve.Rules.EmberSealRules.Touches(
            localFeet.x, localFeet.y, localFeet.z);

        private void LateUpdate()
        {
            if (_door.IsOpen) _sample?.Invoke(transform);
        }
    }
}
#endif
