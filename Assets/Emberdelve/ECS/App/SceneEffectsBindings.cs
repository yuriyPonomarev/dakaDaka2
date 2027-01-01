using DakaDaka.CryptDemo;
using UnityEngine;

namespace Emberdelve.App
{
    internal static class SceneEffectsBindings
    {
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            CisternEffects.CreatePanel = (parent, change, close, water, stone, mistOnly) =>
                new CisternPanel(parent, change, close, water, stone, mistOnly);
        }
    }
}
