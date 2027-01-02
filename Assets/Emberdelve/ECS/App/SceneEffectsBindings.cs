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
            SceneEffectsPanels.Create = (parent, change, close, kind) => new CisternPanel(parent, change, close, kind);
        }
    }
}
